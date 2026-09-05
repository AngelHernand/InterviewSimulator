using FluentAssertions;
using Interview_Base.Models.Interview;
using Interview_Base.Services;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Interview_Base.Tests.Services;

public class LlmRerankerTests
{
    private readonly Mock<IChatClient> _chatMock = new();

    private static List<QdrantSearchResult> BuildCandidates(int count)
    {
        var list = new List<QdrantSearchResult>();
        for (int i = 0; i < count; i++)
        {
            list.Add(new QdrantSearchResult
            {
                Text = $"Candidato {i + 1} contenido",
                QuestionText = $"Pregunta {i + 1}",
                Category = "Technical",
                DifficultyLevel = "Mid",
                SourceName = "test"
            });
        }
        return list;
    }

    private LlmReranker BuildReranker(bool enabled = true)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Interview:Reranking:Enabled"] = enabled ? "true" : "false",
                ["Interview:Reranking:MaxChunkChars"] = "300"
            }).Build();
        return new LlmReranker(_chatMock.Object, config, NullLogger<LlmReranker>.Instance);
    }

    [Fact]
    public void Enabled_PorDefecto_DebeSerTrue()
    {
        var config = new ConfigurationBuilder().Build();
        var reranker = new LlmReranker(_chatMock.Object, config, NullLogger<LlmReranker>.Instance);

        reranker.Enabled.Should().BeTrue();
    }

    [Fact]
    public void Enabled_ConfigFalse_DebeSerFalse()
    {
        var reranker = BuildReranker(enabled: false);

        reranker.Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task Rerank_Deshabilitado_DebeRetornarPrimerosTopK_SinLlamarLLM()
    {
        var reranker = BuildReranker(enabled: false);
        var candidates = BuildCandidates(20);

        var result = await reranker.RerankAsync("query", candidates, 5);

        result.Should().HaveCount(5);
        result[0].Text.Should().Be("Candidato 1 contenido");
        _chatMock.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Rerank_CandidatosMenorOIgualTopK_DebeRetornarSinLlamarLLM()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(5);

        var result = await reranker.RerankAsync("query", candidates, 10);

        result.Should().HaveCount(5);
        _chatMock.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Rerank_RespuestaJsonValida_DebeReordenarYRetornarTopK()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        // El LLM devuelve los índices 1-based en el orden 5, 1, 3, 7, 2 → quedan los 5 primeros tras toparTopK=3
        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "[5, 1, 3, 7, 2]" });

        var result = await reranker.RerankAsync("query", candidates, 3);

        result.Should().HaveCount(3);
        result[0].QuestionText.Should().Be("Pregunta 5");
        result[1].QuestionText.Should().Be("Pregunta 1");
        result[2].QuestionText.Should().Be("Pregunta 3");
    }

    [Fact]
    public async Task Rerank_RespuestaJsonInvalida_DebeRetornarOrdenOriginal()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "el modelo dijo cualquier cosa pero sin formato JSON" });

        var result = await reranker.RerankAsync("query", candidates, 5);

        result.Should().HaveCount(5);
        result[0].QuestionText.Should().Be("Pregunta 1");
        result[4].QuestionText.Should().Be("Pregunta 5");
    }

    [Fact]
    public async Task Rerank_LlmTiraExcepcion_DebeDegradarseAOrdenOriginal()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("LLM cayó"));

        var result = await reranker.RerankAsync("query", candidates, 5);

        result.Should().HaveCount(5);
        result[0].QuestionText.Should().Be("Pregunta 1");
    }

    [Fact]
    public async Task Rerank_IndicesFueraDeRango_DebeFiltrarYPaddearConOriginales()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        // Solo el 99 es inválido — el 3 y el 7 sí existen, llenamos hasta 5
        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "[3, 99, 7]" });

        var result = await reranker.RerankAsync("query", candidates, 5);

        result.Should().HaveCount(5);
        result[0].QuestionText.Should().Be("Pregunta 3");
        result[1].QuestionText.Should().Be("Pregunta 7");
        // Los siguientes son del orden original sin duplicar
        result.Skip(2).Select(r => r.QuestionText).Should().NotContain(new[] { "Pregunta 3", "Pregunta 7" });
    }

    [Fact]
    public async Task Rerank_IndicesDuplicados_DebeDeduplicar()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "[2, 2, 2, 5, 5]" });

        var result = await reranker.RerankAsync("query", candidates, 5);

        result.Should().HaveCount(5);
        result[0].QuestionText.Should().Be("Pregunta 2");
        result[1].QuestionText.Should().Be("Pregunta 5");
        // Los 3 restantes vienen del orden original (no duplican 2 ni 5)
        var nombres = result.Select(r => r.QuestionText).ToList();
        nombres.Distinct().Should().HaveCount(5);
    }

    [Fact]
    public async Task Rerank_RespuestaJsonEnvueltaEnTexto_DebeExtraerArray()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(10);

        // El LLM a veces antepone explicaciones — el regex debe extraer el primer [...]
        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Aquí está el orden: [4, 2, 9] como solicitaste." });

        var result = await reranker.RerankAsync("query", candidates, 3);

        result.Should().HaveCount(3);
        result[0].QuestionText.Should().Be("Pregunta 4");
        result[1].QuestionText.Should().Be("Pregunta 2");
        result[2].QuestionText.Should().Be("Pregunta 9");
    }

    [Fact]
    public async Task Rerank_DebeUsarTemperaturaDeterministaCero()
    {
        var reranker = BuildReranker();
        var candidates = BuildCandidates(15);

        ChatRequest? requestCapturado = null;
        _chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((req, _) => requestCapturado = req)
            .ReturnsAsync(new ChatResult { Content = "[1,2,3,4,5]" });

        await reranker.RerankAsync("query", candidates, 5);

        requestCapturado.Should().NotBeNull();
        requestCapturado!.Temperature.Should().Be(0.0f);
        requestCapturado.Stage.Should().Be("rerank");
    }
}
