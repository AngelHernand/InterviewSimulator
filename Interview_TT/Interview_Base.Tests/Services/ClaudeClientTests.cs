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

// Forma del cuerpo que ClaudeClient manda a la API de Anthropic. La red está
// simulada: ninguna prueba llama a la API real ni gasta créditos.
public class ClaudeClientTests
{
    private static IConfiguration BuildConfig() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Claude:ApiKey"] = "clave-de-prueba",
            ["Claude:Model"] = "claude-opus-4-7",
            ["Claude:EnableExtendedContext"] = "false"
        }).Build();

    private const string RespuestaValida = """
        {"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-4-7",
         "content":[{"type":"text","text":"Hola"}],"stop_reason":"end_turn",
         "usage":{"input_tokens":10,"output_tokens":2}}
        """;

    private static async Task<JsonElement> CuerpoEnviado(List<ChatMessage> mensajes)
    {
        string? cuerpo = null;
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Strict);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((req, _) =>
                cuerpo = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult())
            .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(RespuestaValida, Encoding.UTF8, "application/json")
            });
        var http = new HttpClient(handler.Object) { BaseAddress = new Uri("https://api.anthropic.com") };
        var client = new ClaudeClient(http, BuildConfig(), NullLogger<ClaudeClient>.Instance);

        var resultado = await client.ChatAsync(new ChatRequest { Messages = mensajes });

        resultado.IsSuccess.Should().BeTrue();
        return JsonDocument.Parse(cuerpo!).RootElement.Clone();
    }

    [Fact]
    public async Task Chat_VariosSystem_CadaUnoEsUnBloqueYSoloElPrimeroSeCachea()
    {
        // La marca de caché en el prompt base, no en la instrucción del turno: si
        // fuera en el último bloque, el prefijo cambiaría en cada turno.
        var cuerpo = await CuerpoEnviado(new()
        {
            new() { Role = "system", Content = "PROMPT BASE" },
            new() { Role = "system", Content = "\n\n=== INSTRUCCIÓN PRIORITARIA ===\nhaz X" },
            new() { Role = "assistant", Content = "Hola, soy Daniela" },
            new() { Role = "user", Content = "Soy Roberto" }
        });

        var system = cuerpo.GetProperty("system");
        system.GetArrayLength().Should().Be(2);

        system[0].GetProperty("text").GetString().Should().Be("PROMPT BASE");
        system[0].GetProperty("cache_control").GetProperty("type").GetString().Should().Be("ephemeral");

        system[1].GetProperty("text").GetString().Should().Be("\n\n=== INSTRUCCIÓN PRIORITARIA ===\nhaz X");
        system[1].TryGetProperty("cache_control", out _).Should().BeFalse();

        var mensajes = cuerpo.GetProperty("messages");
        mensajes.GetArrayLength().Should().Be(2);
        mensajes[0].GetProperty("role").GetString().Should().Be("assistant");
        mensajes[1].GetProperty("role").GetString().Should().Be("user");
    }

    [Fact]
    public async Task Chat_UnSoloSystem_SeCacheaComoAntes()
    {
        var cuerpo = await CuerpoEnviado(new()
        {
            new() { Role = "system", Content = "PROMPT DE EVALUACION" },
            new() { Role = "user", Content = "Evalúa" }
        });

        var system = cuerpo.GetProperty("system");
        system.GetArrayLength().Should().Be(1);
        system[0].GetProperty("text").GetString().Should().Be("PROMPT DE EVALUACION");
        system[0].GetProperty("cache_control").GetProperty("type").GetString().Should().Be("ephemeral");
    }

    [Fact]
    public async Task Chat_SystemVacio_NoMandaBloquesVacios()
    {
        // Anthropic rechaza bloques de texto vacíos con un 400
        var cuerpo = await CuerpoEnviado(new()
        {
            new() { Role = "system", Content = "   " },
            new() { Role = "user", Content = "Hola" }
        });

        cuerpo.TryGetProperty("system", out _).Should().BeFalse();
    }
}
