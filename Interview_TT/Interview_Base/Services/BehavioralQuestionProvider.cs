using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Interview_Base.Data;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Services;

public class BehavioralQuestionProvider : IBehavioralQuestionProvider
{
    private readonly ScrapingReadDbContext _context;
    private readonly ILogger<BehavioralQuestionProvider> _logger;

    public BehavioralQuestionProvider(ScrapingReadDbContext context, ILogger<BehavioralQuestionProvider> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<List<BehavioralQuestionContext>> GetRandomQuestionsAsync(int count, string? difficulty = null)
    {
        // Estrategia: una sola CATEGORÍA por entrevista (todas las behaviorals
        // versan sobre el mismo tema → coherencia interna). Entre entrevistas,
        // rota la categoría → variedad. Misma dificultad siempre.
        //
        // Pasos:
        // 1) Listar categorías con preguntas al nivel pedido (con su conteo).
        // 2) Preferir categorías con >= count preguntas. Si las hay, elegir una al azar.
        // 3) Si ninguna alcanza (típico en Senior), elegir la más "rica" y luego
        //    rellenar el faltante con random de OTRAS categorías al mismo nivel.

        var baseQuery = _context.BehavioralQuestions.Where(q => q.IsActive);
        if (!string.IsNullOrWhiteSpace(difficulty))
            baseQuery = baseQuery.Where(q => q.Difficulty == difficulty);

        var categoryCounts = await baseQuery
            .GroupBy(q => q.Category)
            .Select(g => new { Category = g.Key, Count = g.Count() })
            .ToListAsync();

        if (categoryCounts.Count == 0)
        {
            _logger.LogWarning("Behaviorals: sin categorías disponibles a nivel {Difficulty}", difficulty ?? "todas");
            return new List<BehavioralQuestionContext>();
        }

        // Selección de categoría
        string chosenCategory;
        var ricas = categoryCounts.Where(c => c.Count >= count).ToList();
        if (ricas.Count > 0)
        {
            chosenCategory = ricas[Random.Shared.Next(ricas.Count)].Category;
        }
        else
        {
            chosenCategory = categoryCounts
                .OrderByDescending(c => c.Count)
                .First().Category;
        }

        // Tomar hasta count preguntas de la categoría escogida
        var selectedIds = await baseQuery
            .Where(q => q.Category == chosenCategory)
            .OrderBy(_ => EF.Functions.Random())
            .Take(count)
            .Select(q => q.Id)
            .ToListAsync();

        var fueFallback = false;
        if (selectedIds.Count < count)
        {
            // Rellenar el faltante con preguntas random de otras categorías al
            // mismo nivel. Solo se activa en Senior (o niveles con poca densidad).
            fueFallback = true;
            var faltan = count - selectedIds.Count;
            var extraIds = await baseQuery
                .Where(q => q.Category != chosenCategory && !selectedIds.Contains(q.Id))
                .OrderBy(_ => EF.Functions.Random())
                .Take(faltan)
                .Select(q => q.Id)
                .ToListAsync();
            selectedIds.AddRange(extraIds);
        }

        var questions = await _context.BehavioralQuestions
            .Where(q => selectedIds.Contains(q.Id))
            .Include(q => q.EvaluationCriteria.OrderBy(e => e.OrderIndex))
            .Include(q => q.RedFlags)
            .AsNoTracking()
            .ToListAsync();

        _logger.LogInformation(
            "Behaviorals: {Count} preguntas (categoría escogida: '{Category}', dificultad: {Difficulty}, fallback: {Fallback})",
            questions.Count, chosenCategory, difficulty ?? "todas", fueFallback);

        return questions.Select(q => new BehavioralQuestionContext
        {
            QuestionText = q.QuestionText,
            Category = q.Category,
            Competency = q.Competency,
            Difficulty = q.Difficulty,
            EvaluationCriteria = q.EvaluationCriteria.Select(e => e.CriteriaText).ToList(),
            RedFlags = q.RedFlags.Select(r => r.FlagText).ToList()
        }).ToList();
    }

    public async Task<List<string>> GetAvailableCategoriesAsync()
    {
        return await _context.BehavioralQuestions
            .Where(q => q.IsActive)
            .Select(q => q.Category)
            .Distinct()
            .OrderBy(c => c)
            .AsNoTracking()
            .ToListAsync();
    }
}
