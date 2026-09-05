using FluentAssertions;
using Interview_Base.Data;
using Interview_Base.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Interview_Base.Tests.Services;

// Usa SQLite InMemory porque BehavioralQuestionProvider depende de
// EF.Functions.Random(), que el provider InMemory de EF Core no traduce.
// SQLite sí lo mapea a la función nativa random().
public class BehavioralQuestionProviderTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ScrapingReadDbContext _context;

    public BehavioralQuestionProviderTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<ScrapingReadDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ScrapingReadDbContext(options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void SeedQuestions(IEnumerable<(string Cat, string Comp, string Diff, bool Active)> defs)
    {
        int id = 1;
        foreach (var (cat, comp, diff, active) in defs)
        {
            _context.BehavioralQuestions.Add(new BehavioralQuestionEntity
            {
                Id = id++,
                QuestionText = $"Pregunta {cat}-{id}",
                Category = cat,
                Competency = comp,
                EvaluationMethod = "STAR",
                Difficulty = diff,
                IsActive = active
            });
        }
        _context.SaveChanges();
    }

    private BehavioralQuestionProvider BuildProvider() =>
        new(_context, NullLogger<BehavioralQuestionProvider>.Instance);

    [Fact]
    public async Task GetRandom_SinDatos_DebeRetornarListaVacia()
    {
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Mid");

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetRandom_CategoriaConSuficientes_DebeRetornarTodosDeMismaCategoria()
    {
        // 1 categoría rica con 10 preguntas Mid
        var defs = Enumerable.Range(0, 10)
            .Select(_ => ("Liderazgo", "Toma de decisiones", "Mid", true)).ToList();
        SeedQuestions(defs);
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Mid");

        result.Should().HaveCount(5);
        result.Should().OnlyContain(q => q.Category == "Liderazgo");
    }

    [Fact]
    public async Task GetRandom_FiltraPorDificultad()
    {
        SeedQuestions(new[]
        {
            ("Liderazgo", "Comp1", "Junior", true),
            ("Liderazgo", "Comp1", "Junior", true),
            ("Liderazgo", "Comp1", "Junior", true),
            ("Liderazgo", "Comp1", "Junior", true),
            ("Liderazgo", "Comp1", "Junior", true),
            ("Liderazgo", "Comp1", "Senior", true)
        });
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Junior");

        result.Should().HaveCount(5);
        result.Should().OnlyContain(q => q.Difficulty == "Junior");
    }

    [Fact]
    public async Task GetRandom_IgnoraInactivas()
    {
        SeedQuestions(new[]
        {
            ("Liderazgo", "Comp1", "Mid", false),
            ("Liderazgo", "Comp1", "Mid", false),
            ("Liderazgo", "Comp1", "Mid", true),
            ("Liderazgo", "Comp1", "Mid", true)
        });
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Mid");

        result.Should().HaveCount(2); // sólo las dos activas
    }

    [Fact]
    public async Task GetRandom_NingunaCategoriaAlcanza_DebeUsarFallbackOtrasCategorias()
    {
        // Ninguna categoría tiene 5 preguntas Senior. Se elige la más rica (3 de Comunicación)
        // y se completa con random de otras categorías al mismo nivel.
        SeedQuestions(new[]
        {
            ("Comunicación", "C1", "Senior", true),
            ("Comunicación", "C1", "Senior", true),
            ("Comunicación", "C1", "Senior", true),
            ("Liderazgo",     "L1", "Senior", true),
            ("Liderazgo",     "L1", "Senior", true),
            ("Adaptabilidad", "A1", "Senior", true),
            ("Adaptabilidad", "A1", "Senior", true)
        });
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Senior");

        result.Should().HaveCount(5);
        // La categoría más rica debe estar representada con sus 3 preguntas
        result.Count(q => q.Category == "Comunicación").Should().Be(3);
        // Las otras 2 vienen de las otras categorías
        result.Count(q => q.Category != "Comunicación").Should().Be(2);
    }

    [Fact]
    public async Task GetRandom_PideMasDeLasDisponiblesGlobalmente_DebeRetornarLoQueHaya()
    {
        SeedQuestions(new[]
        {
            ("Liderazgo", "Comp1", "Mid", true),
            ("Liderazgo", "Comp1", "Mid", true)
        });
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(10, "Mid");

        result.Should().HaveCount(2); // no inventa, devuelve lo existente
    }

    [Fact]
    public async Task GetAvailableCategories_DebeRetornarDistintasOrdenadasYSoloActivas()
    {
        SeedQuestions(new[]
        {
            ("Liderazgo",     "C1", "Mid", true),
            ("Comunicación",  "C2", "Mid", true),
            ("Comunicación",  "C2", "Mid", true),
            ("Adaptabilidad", "C3", "Mid", false), // inactiva — no debe aparecer
            ("Resolución",    "C4", "Mid", true)
        });
        var provider = BuildProvider();

        var result = await provider.GetAvailableCategoriesAsync();

        result.Should().BeEquivalentTo(new[] { "Comunicación", "Liderazgo", "Resolución" });
        result.Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task GetRandom_VariasCategoriasRicas_DebeElegirSoloUna()
    {
        // 2 categorías cada una con 6 preguntas Mid — el provider debe elegir UNA al azar
        var defs = new List<(string, string, string, bool)>();
        for (int i = 0; i < 6; i++) defs.Add(("Liderazgo",    "C1", "Mid", true));
        for (int i = 0; i < 6; i++) defs.Add(("Comunicación", "C2", "Mid", true));
        SeedQuestions(defs);
        var provider = BuildProvider();

        var result = await provider.GetRandomQuestionsAsync(5, "Mid");

        result.Should().HaveCount(5);
        result.Select(q => q.Category).Distinct().Should().HaveCount(1,
            "todas las preguntas deben venir de la misma categoría escogida (estrategia 1-categoría-por-entrevista)");
    }
}
