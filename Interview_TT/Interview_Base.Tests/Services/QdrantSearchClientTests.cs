using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Interview_Base.Models.Interview;
using Interview_Base.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;

namespace Interview_Base.Tests.Services;

public class QdrantSearchClientTests
{
    private static IConfiguration BuildConfig() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Qdrant:CollectionName"] = "interview_questions"
        }).Build();

    private static (HttpClient http, Mock<HttpMessageHandler> handler, List<HttpRequestMessage> captured)
        BuildHttp(HttpStatusCode status, string body)
    {
        var captured = new List<HttpRequestMessage>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>(async (req, _) =>
            {
                // Clonar el body porque ReadAsStringAsync solo se puede una vez
                var copy = new HttpRequestMessage(req.Method, req.RequestUri);
                if (req.Content is not null)
                {
                    var raw = await req.Content.ReadAsStringAsync();
                    copy.Content = new StringContent(raw, Encoding.UTF8, "application/json");
                }
                captured.Add(copy);
            })
            .ReturnsAsync(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });

        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:6333") };
        return (http, handler, captured);
    }

    private static string BuildScrollResponse(int pointCount)
    {
        var points = new List<object>();
        for (int i = 0; i < pointCount; i++)
        {
            points.Add(new
            {
                id = i,
                payload = new Dictionary<string, object>
                {
                    ["text"] = $"chunk de texto {i}",
                    ["question_text"] = $"pregunta {i}",
                    ["category"] = "Technical",
                    ["difficulty_level"] = "Mid",
                    ["source_name"] = "leetcode"
                }
            });
        }
        return JsonSerializer.Serialize(new
        {
            result = new { points, next_page_offset = (object?)null }
        });
    }

    [Fact]
    public async Task Search_RespuestaOk_DebeDeserializarPointsAResults()
    {
        var (http, _, _) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(20));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        var result = await client.SearchAsync(new QdrantSearchRequest
        {
            Category = "Technical",
            DifficultyLevel = "Mid",
            Limit = 5
        });

        result.Should().HaveCount(5);
        result.Should().OnlyContain(r => r.Category == "Technical");
        result.Should().OnlyContain(r => r.SourceName == "leetcode");
    }

    [Fact]
    public async Task Search_SinResultados_DebeRetornarListaVacia()
    {
        var (http, _, _) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(0));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        var result = await client.SearchAsync(new QdrantSearchRequest { Limit = 10 });

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_HttpError_DebeLanzarExcepcion()
    {
        var (http, _, _) = BuildHttp(HttpStatusCode.NotFound, "Collection not found");
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        var act = async () => await client.SearchAsync(new QdrantSearchRequest { Limit = 5 });

        // El cliente delega al caller (InterviewService captura y degrada graciosamente)
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task Search_ConCategoriaYDificultad_DebeAgregarFiltroMust()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(5));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest
        {
            Category = "Technical",
            DifficultyLevel = "Senior",
            Limit = 5
        });

        captured.Should().HaveCount(1);
        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"must\":");
        body.Should().Contain("\"category\"");
        body.Should().Contain("\"Technical\"");
        body.Should().Contain("\"difficulty_level\"");
        body.Should().Contain("\"Senior\"");
        body.Should().Contain("\"should\":null"); // sin condiciones OR (only Must)
    }

    [Fact]
    public async Task Search_ConVariasTechs_DebeUsarShouldOR()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(5));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest
        {
            Category = "Technical",
            DifficultyLevel = "Mid",
            Technologies = new List<string> { "Java", "Spring", "PostgreSQL" },
            Limit = 5
        });

        captured.Should().HaveCount(1);
        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"should\":");
        body.Should().Contain("\"Java\"");
        body.Should().Contain("\"Spring\"");
        body.Should().Contain("\"PostgreSQL\"");
    }

    [Fact]
    public async Task Search_UnaSolaTech_DebeUsarMustNoShould()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(5));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest
        {
            Technologies = new List<string> { "Java" },
            Limit = 5
        });

        captured.Should().HaveCount(1);
        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"Java\"");
        body.Should().Contain("\"must\":");
        body.Should().Contain("\"should\":null");
    }

    [Fact]
    public async Task Search_TechnologyLegacy_DebeUsarMust()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(5));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest
        {
            Technology = "Python",
            Limit = 5
        });

        captured.Should().HaveCount(1);
        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"Python\"");
        body.Should().Contain("\"must\":");
        body.Should().Contain("\"should\":null");
    }

    [Fact]
    public async Task Search_DebePedirOverFetchPara_AleatorizarSeleccion()
    {
        // Verifica que pide fetchLimit = min(Limit*4, 100) — diseño documentado para
        // permitir aleatorización del pool sin perder cobertura.
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(40));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest { Limit = 10 });

        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"limit\":40"); // 10 * 4
    }

    [Fact]
    public async Task Search_DebeLimitarOverFetchA100()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(100));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest { Limit = 50 });

        var body = await captured[0].Content!.ReadAsStringAsync();
        body.Should().Contain("\"limit\":100"); // tope de 100, no 200
    }

    [Fact]
    public async Task Search_TechsDuplicadasYWhitespace_DebeNormalizar()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(5));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest
        {
            Technologies = new List<string> { "Java", "java", "  ", "JAVA", "Spring" },
            Limit = 5
        });

        var body = await captured[0].Content!.ReadAsStringAsync();
        // Debe quedar Java (cualquiera de las 3 variantes) + Spring → 2 condiciones, no 5
        var occurrencesShould = body.Split("\"key\":\"tags\"").Length - 1;
        occurrencesShould.Should().Be(2);
    }

    [Fact]
    public async Task Search_DebeGolpearEndpointDeColeccionConfigurada()
    {
        var (http, _, captured) = BuildHttp(HttpStatusCode.OK, BuildScrollResponse(0));
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        await client.SearchAsync(new QdrantSearchRequest { Limit = 5 });

        captured.Should().HaveCount(1);
        captured[0].RequestUri!.AbsolutePath.Should().Be("/collections/interview_questions/points/scroll");
        captured[0].Method.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task IsAvailable_RespuestaOk_DebeRetornarTrue()
    {
        var (http, _, _) = BuildHttp(HttpStatusCode.OK, "{\"result\":{\"collections\":[]}}");
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        var available = await client.IsAvailableAsync();

        available.Should().BeTrue();
    }

    [Fact]
    public async Task IsAvailable_HttpError_DebeRetornarFalse()
    {
        var (http, _, _) = BuildHttp(HttpStatusCode.ServiceUnavailable, "down");
        var client = new QdrantSearchClient(http, BuildConfig(), NullLogger<QdrantSearchClient>.Instance);

        var available = await client.IsAvailableAsync();

        available.Should().BeFalse();
    }
}
