using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using InterviewSimulator.Scraping.Core.Interfaces;

namespace InterviewSimulator.Scraping.Data;

public class CatalogReconciler : ICatalogReconciler
{
    private readonly CatalogDbContext _usersDb;
    private readonly ILogger<CatalogReconciler> _logger;

    public CatalogReconciler(CatalogDbContext usersDb, ILogger<CatalogReconciler> logger)
    {
        _usersDb = usersDb;
        _logger = logger;
    }

    public async Task<int> ReconcileScrapedTechnologiesAsync(CancellationToken ct = default)
    {
        try
        {
            // Cross-DB UPDATE. Requiere que el login (SA en docker-compose)
            // tenga acceso a ambas bases — se cumple con el usuario por defecto.
            var rows = await _usersDb.Database.ExecuteSqlRawAsync(@"
                UPDATE Technologies
                SET IsScraped = 1,
                    LastScrapedAt = GETUTCDATE()
                WHERE Name IN (
                    SELECT DISTINCT Technology
                    FROM InterviewSimulator.dbo.ScrapedQuestions
                    WHERE Technology IS NOT NULL AND Technology <> ''
                )", ct);

            _logger.LogInformation(
                "CatalogReconciler: {Rows} tecnologías del catálogo marcadas como IsScraped=true.",
                rows);
            return rows;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "CatalogReconciler: no se pudo reconciliar catálogo (¿UsersDB accesible y tabla Technologies creada?). Continuo.");
            return 0;
        }
    }
}
