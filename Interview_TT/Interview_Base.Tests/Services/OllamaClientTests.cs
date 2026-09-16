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

public class OllamaClientTests
{
    private static IConfiguration BuildConfig(Dictionary<string, string?>? overrides = null)
    {
        var dict = new Dictionary<string, string?>
        {
            ["Ollama:Model"] = "qwen2.5:7b",
            ["Ollama:Temperature"] = "0.7",
            ["Ollama:MaxTokens"] = "1024",
            ["Ollama:NumCtx"] = "16384"
        };
        if (overrides is not null)
            foreach (var (k, v) in overrides) dict[k] = v;
        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }

    private static (HttpClient http, Mock<HttpMessageHandler> handler) BuildHttp(
        HttpStatusCode status, string body)
    {
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Strict);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });

        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:11434") };
        return (http, handler);
    }

    private static string ValidOllamaResponse(string content, int promptTokens = 100, int evalTokens = 50) =>
        JsonSerializer.Serialize(new
        {
            model = "qwen2.5:7b",
            message = new { role = "assistant", content = content },
            done = true,
            done_reason = "stop",
            prompt_eval_count = promptTokens,
            eval_count = evalTokens
        });

    [Fact]
    public async Task Generate_RespuestaValida_DebeRetornarContenido()
    {
        var (http, _) = BuildHttp(HttpStatusCode.OK, ValidOllamaResponse("Hola candidato."));
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var result = await client.GenerateAsync(new OllamaRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        result.Should().Be("Hola candidato.");
    }

    [Fact]
    public async Task Chat_RespuestaValida_DebeRetornarChatResultConMetricas()
    {
        var (http, _) = BuildHttp(HttpStatusCode.OK, ValidOllamaResponse("Respuesta", 200, 80));
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var result = await client.ChatAsync(new ChatRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        result.IsSuccess.Should().BeTrue();
        result.Content.Should().Be("Respuesta");
        result.PromptTokens.Should().Be(200);
        result.CompletionTokens.Should().Be(80);
        result.Model.Should().Be("qwen2.5:7b");
        result.LatencyMs.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task Chat_HttpError_DebeRetornarChatResultConError()
    {
        var (http, _) = BuildHttp(HttpStatusCode.InternalServerError, "Internal error");
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var result = await client.ChatAsync(new ChatRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().NotBeNullOrEmpty();
        result.Content.Should().BeEmpty();
    }

    [Fact]
    public async Task Chat_RespuestaConContenidoVacio_NoEsExitoso()
    {
        var (http, _) = BuildHttp(HttpStatusCode.OK, ValidOllamaResponse(""));
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var result = await client.ChatAsync(new ChatRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        // No tira excepción pero IsSuccess es false (Content vacío)
        result.IsSuccess.Should().BeFalse();
        result.Content.Should().BeEmpty();
    }

    [Fact]
    public async Task Generate_DebeUsarModeloDeConfigCuandoRequestNoLoEspecifica()
    {
        // Verifica el bug-fix histórico: antes el default literal "llama3.1:8b" en
        // OllamaRequest.Model hacía que el override por env/config nunca se aplicara
        // (??= jamás disparaba). Hoy Model es nullable y debe respetarse el config.
        var configCustom = BuildConfig(new() { ["Ollama:Model"] = "modelo-personalizado:latest" });

        HttpRequestMessage? capturedRequest = null;
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((req, _) => capturedRequest = req)
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ValidOllamaResponse("ok"), Encoding.UTF8, "application/json")
            });

        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaClient(http, configCustom, NullLogger<OllamaClient>.Instance);

        await client.GenerateAsync(new OllamaRequest
        {
            Model = null,  // explícitamente sin modelo, debe tomar del config
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        capturedRequest.Should().NotBeNull();
        var bodyJson = await capturedRequest!.Content!.ReadAsStringAsync();
        bodyJson.Should().Contain("\"model\":\"modelo-personalizado:latest\"");
    }

    [Fact]
    public async Task Chat_TemperaturaCero_NoDebeSerSobreescritaPorDefault()
    {
        // Bug-fix histórico: Temperature=0.0f del LlmReranker se trataba como
        // "no especificado" (sentinel == 0) y se sobrescribía con 0.7. Hoy es nullable.
        HttpRequestMessage? capturedRequest = null;
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((req, _) => capturedRequest = req)
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ValidOllamaResponse("ok"), Encoding.UTF8, "application/json")
            });

        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        await client.ChatAsync(new ChatRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } },
            Temperature = 0.0f
        });

        capturedRequest.Should().NotBeNull();
        var bodyJson = await capturedRequest!.Content!.ReadAsStringAsync();
        bodyJson.Should().Contain("\"temperature\":0");
    }

    [Fact]
    public async Task Chat_SystemConsecutivos_SeUnenEnUnoConElMismoTexto()
    {
        // El orquestador manda el prompt base y la instrucción del turno por separado
        // (para la caché de Claude); el modelo local debe seguir recibiendo un solo
        // system con exactamente la cadena de antes.
        HttpRequestMessage? capturedRequest = null;
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Strict);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((req, _) => capturedRequest = req)
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ValidOllamaResponse("ok"), Encoding.UTF8, "application/json")
            });
        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        await client.ChatAsync(new ChatRequest
        {
            Messages = new()
            {
                new() { Role = "system", Content = "PROMPT BASE" },
                new() { Role = "system", Content = "\n\n=== INSTRUCCIÓN PRIORITARIA ===\nhaz X" },
                new() { Role = "assistant", Content = "Hola" },
                new() { Role = "user", Content = "Soy Roberto" }
            }
        });

        var bodyJson = await capturedRequest!.Content!.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(bodyJson);
        var mensajes = doc.RootElement.GetProperty("messages");
        mensajes.GetArrayLength().Should().Be(3);
        mensajes[0].GetProperty("role").GetString().Should().Be("system");
        mensajes[0].GetProperty("content").GetString()
            .Should().Be("PROMPT BASE\n\n=== INSTRUCCIÓN PRIORITARIA ===\nhaz X");
        mensajes[1].GetProperty("role").GetString().Should().Be("assistant");
        mensajes[2].GetProperty("role").GetString().Should().Be("user");
    }

    [Fact]
    public async Task IsAvailable_RespuestaOK_DebeRetornarTrue()
    {
        var (http, _) = BuildHttp(HttpStatusCode.OK, "{ \"models\": [] }");
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var available = await client.IsAvailableAsync();

        available.Should().BeTrue();
    }

    [Fact]
    public async Task IsAvailable_HttpError_DebeRetornarFalse()
    {
        var (http, _) = BuildHttp(HttpStatusCode.ServiceUnavailable, "down");
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var available = await client.IsAvailableAsync();

        available.Should().BeFalse();
    }

    [Fact]
    public async Task Chat_ExcepcionDeRed_DebeRetornarChatResultConError()
    {
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost:11434") };
        var client = new OllamaClient(http, BuildConfig(), NullLogger<OllamaClient>.Instance);

        var result = await client.ChatAsync(new ChatRequest
        {
            Messages = new() { new() { Role = "user", Content = "Hola" } }
        });

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Connection refused");
    }
}
