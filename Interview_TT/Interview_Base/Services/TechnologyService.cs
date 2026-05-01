using Microsoft.EntityFrameworkCore;
using Interview_Base.Data;
using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Technology;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Services;

public class TechnologyService : ITechnologyService
{
    private readonly UsersDbContext _users;
    private readonly IServiceProvider _serviceProvider;

    public TechnologyService(UsersDbContext users, IServiceProvider serviceProvider)
    {
        _users = users;
        _serviceProvider = serviceProvider;
    }

    public async Task<ApiResponseDto<List<TechnologyStatusDto>>> GetScrapingStatusAsync()
    {
        var techs = await _users.Technologies
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new TechnologyStatusDto
            {
                Id = t.Id,
                Name = t.Name,
                Category = t.Category,
                IsScraped = t.IsScraped,
                LastScrapedAt = t.LastScrapedAt,
                DocumentCount = 0
            })
            .ToListAsync();

        // Contar documentos por tecnología desde la DB del scraping (si disponible).
        // ScrapingReadDbContext sólo se registra cuando hay ConnectionStrings:ScrapingConnection.
        var scraping = _serviceProvider.GetService(typeof(ScrapingReadDbContext)) as ScrapingReadDbContext;
        if (scraping is not null && techs.Count > 0)
        {
            try
            {
                var names = techs.Select(t => t.Name).ToList();
                var counts = await scraping.ScrapedQuestions
                    .Where(q => q.Technology != null && names.Contains(q.Technology))
                    .GroupBy(q => q.Technology)
                    .Select(g => new { Tech = g.Key, Count = g.Count() })
                    .ToListAsync();

                var byName = counts.ToDictionary(
                    c => c.Tech!,
                    c => c.Count,
                    StringComparer.OrdinalIgnoreCase);

                foreach (var t in techs)
                    if (byName.TryGetValue(t.Name, out var cnt))
                        t.DocumentCount = cnt;
            }
            catch
            {
                // DB del scraping no alcanzable — dejamos DocumentCount=0 y seguimos.
            }
        }

        return ApiResponseDto<List<TechnologyStatusDto>>.Ok(techs);
    }
}
