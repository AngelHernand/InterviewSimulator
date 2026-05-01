using Microsoft.EntityFrameworkCore;
using Interview_Base.Data;
using Interview_Base.Models.Profiles;

namespace Interview_Base.Services.Seeding;

/// <summary>
/// Seeder idempotente del catálogo de perfiles de TI.
/// Corre una vez al arrancar la API: si no hay áreas, inserta todo el catálogo
/// y reconcilia IsScraped=true contra las tecnologías que ya tienen contenido
/// scrapeado (lectura de ScrapedQuestions en la DB InterviewSimulator).
/// </summary>
public class ITProfileSeederHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ITProfileSeederHostedService> _logger;

    public ITProfileSeederHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<ITProfileSeederHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();

            if (await db.ITAreas.AnyAsync(cancellationToken))
            {
                _logger.LogInformation("ITProfileSeeder: catálogo ya poblado, skip.");
            }
            else
            {
                await SeedCatalogAsync(db, cancellationToken);
            }

            // Reconciliación con datos scrapeados — se corre siempre (barato)
            await ReconcileScrapedAsync(scope, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ITProfileSeeder falló; continúa el arranque de la API.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedCatalogAsync(UsersDbContext db, CancellationToken ct)
    {
        _logger.LogInformation("ITProfileSeeder: insertando catálogo inicial...");

        // 1) Áreas
        var areasByName = new Dictionary<string, ITArea>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in ProfileSeedData.Areas)
        {
            var entity = new ITArea { Name = a.Name, ColorHex = a.ColorHex };
            db.ITAreas.Add(entity);
            areasByName[a.Name] = entity;
        }
        await db.SaveChangesAsync(ct);

        // 2) Technologies únicas (DISTINCT por nombre)
        var allTechNames = ProfileSeedData.Profiles
            .SelectMany(p => p.CoreTechs.Concat(p.ComplementaryTechs))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var techsByName = new Dictionary<string, Technology>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in allTechNames)
        {
            var entity = new Technology
            {
                Name = name,
                Category = ProfileSeedData.CategoryOf(name),
                IsScraped = false
            };
            db.Technologies.Add(entity);
            techsByName[name] = entity;
        }
        await db.SaveChangesAsync(ct);

        // 3) Profiles + 4) ProfileTechnologies + 5) ProfileLevels + 6) ProfileCertifications
        foreach (var p in ProfileSeedData.Profiles)
        {
            if (!areasByName.TryGetValue(p.AreaName, out var area))
            {
                _logger.LogWarning("ITProfileSeeder: área '{Area}' no encontrada para perfil '{Profile}'.", p.AreaName, p.Name);
                continue;
            }

            var profile = new ITProfile
            {
                Name = p.Name,
                Icon = p.Icon,
                Description = p.Description,
                ITAreaId = area.Id
            };
            db.ITProfiles.Add(profile);
            await db.SaveChangesAsync(ct); // necesitamos el Id para FKs

            // Levels
            foreach (var level in p.Levels)
            {
                db.ProfileLevels.Add(new ProfileLevel
                {
                    ITProfileId = profile.Id,
                    Level = level
                });
            }

            // Technologies (core + complementary)
            foreach (var techName in p.CoreTechs)
            {
                if (!techsByName.TryGetValue(techName, out var tech)) continue;
                db.ProfileTechnologies.Add(new ProfileTechnology
                {
                    ITProfileId = profile.Id,
                    TechnologyId = tech.Id,
                    IsCore = true,
                    MinLevel = SeniorityLevel.Junior
                });
            }
            foreach (var techName in p.ComplementaryTechs)
            {
                if (!techsByName.TryGetValue(techName, out var tech)) continue;
                // Evitar duplicados si una tech aparece en ambos (no debería)
                var exists = await db.ProfileTechnologies
                    .AnyAsync(pt => pt.ITProfileId == profile.Id && pt.TechnologyId == tech.Id, ct);
                if (exists) continue;

                db.ProfileTechnologies.Add(new ProfileTechnology
                {
                    ITProfileId = profile.Id,
                    TechnologyId = tech.Id,
                    IsCore = false,
                    MinLevel = SeniorityLevel.Junior
                });
            }

            // Certifications
            foreach (var cert in p.Certifications)
            {
                db.ProfileCertifications.Add(new ProfileCertification
                {
                    ITProfileId = profile.Id,
                    Name = cert
                });
            }

            await db.SaveChangesAsync(ct);
        }

        _logger.LogInformation(
            "ITProfileSeeder: OK — {Areas} áreas, {Profiles} perfiles, {Techs} tecnologías insertadas.",
            ProfileSeedData.Areas.Length, ProfileSeedData.Profiles.Length, allTechNames.Count);
    }

    private async Task ReconcileScrapedAsync(IServiceScope scope, CancellationToken ct)
    {
        var db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();
        var scraping = scope.ServiceProvider.GetService<ScrapingReadDbContext>();

        if (scraping is null)
        {
            _logger.LogInformation("ITProfileSeeder: ScrapingReadDbContext no registrado; skip reconciliación.");
            return;
        }

        List<string> scrapedNames;
        try
        {
            scrapedNames = await scraping.ScrapedQuestions
                .Where(q => q.Technology != null && q.Technology != "")
                .Select(q => q.Technology!)
                .Distinct()
                .ToListAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ITProfileSeeder: no se pudo leer ScrapedQuestions (DB aún no disponible). Skip.");
            return;
        }

        if (scrapedNames.Count == 0) return;

        // Match case-insensitive: Technologies.Name IN scrapedNames
        var lowerSet = scrapedNames.Select(n => n.ToLowerInvariant()).ToHashSet();

        var techs = await db.Technologies
            .Where(t => !t.IsScraped)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var updated = 0;
        foreach (var t in techs)
        {
            if (lowerSet.Contains(t.Name.ToLowerInvariant()))
            {
                t.IsScraped = true;
                t.LastScrapedAt = now;
                updated++;
            }
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "ITProfileSeeder: reconciliación con ScrapedQuestions — {Count} tecnologías marcadas como IsScraped=true.",
                updated);
        }
    }
}
