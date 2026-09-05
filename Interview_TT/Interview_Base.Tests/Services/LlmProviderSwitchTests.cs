using FluentAssertions;
using Interview_Base.Extensions;
using Interview_Base.Services;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Interview_Base.Tests.Services;

// Cubre el interruptor Llm:Provider que decide qué implementación atiende a
// IChatClient. Sin estas pruebas el interruptor quedaba con cobertura cero:
// un cableado mal hecho (por ejemplo registrar por tipo en vez de por factory)
// compila igual y solo revienta en tiempo de ejecución, dentro del contenedor.
public class LlmProviderSwitchTests
{
    private static IConfiguration BuildConfig(string? provider)
    {
        var dict = new Dictionary<string, string?>
        {
            ["Ollama:BaseUrl"] = "http://localhost:11434",
            ["Claude:BaseUrl"] = "https://api.anthropic.com",
            ["Qdrant:BaseUrl"] = "http://localhost:6333",
            // Directorio temporal: evita que el ShadowLogger cree "logs/" en la
            // carpeta de salida de las pruebas.
            ["Shadow:LogDirectory"] = Path.Combine(Path.GetTempPath(), "is-tests-shadow")
        };
        if (provider is not null) dict["Llm:Provider"] = provider;

        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }

    private static IChatClient ResolverChatClient(string? provider)
    {
        var config = BuildConfig(provider);
        var services = new ServiceCollection();
        services.AddSingleton(config);
        services.AddLogging();
        services.AddInterviewServices(config);

        using var provedor = services.BuildServiceProvider();
        using var scope = provedor.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IChatClient>();
    }

    // ── Resolución del enum ──────────────────────────────────────────────

    [Theory]
    [InlineData("claude", ProveedorLlm.Claude)]
    [InlineData("ollama", ProveedorLlm.Ollama)]
    [InlineData("hybrid", ProveedorLlm.Hibrido)]
    [InlineData("hibrido", ProveedorLlm.Hibrido)]
    [InlineData("  HYBRID  ", ProveedorLlm.Hibrido)]
    [InlineData("Ollama", ProveedorLlm.Ollama)]
    public void ResolverProveedorLlm_reconoce_los_valores_validos(string valor, ProveedorLlm esperado)
    {
        ServiceExtensions.ResolverProveedorLlm(BuildConfig(valor)).Should().Be(esperado);
    }

    [Theory]
    [InlineData(null)]     // clave ausente
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("claudee")] // dedazo
    [InlineData("gpt-4")]
    public void ResolverProveedorLlm_degrada_a_claude_ante_un_valor_desconocido(string? valor)
    {
        // Fail-safe deliberado: Claude es el único modo que arranca sin GPU, así
        // que un valor inválido no debe tumbar el stack esperando a Ollama.
        ServiceExtensions.ResolverProveedorLlm(BuildConfig(valor)).Should().Be(ProveedorLlm.Claude);
    }

    [Theory]
    [InlineData("claude", false)]
    [InlineData(null, false)]
    [InlineData("hybrid", true)]
    [InlineData("ollama", true)]
    public void UsaLlmLocal_solo_es_true_cuando_el_proveedor_necesita_ollama(string? valor, bool esperado)
    {
        // De esto depende que el health check de Ollama se registre o no; si se
        // registra sin Ollama vivo, /health responde 503 y api-gateway, que
        // espera service_healthy, nunca arranca.
        ServiceExtensions.UsaLlmLocal(BuildConfig(valor)).Should().Be(esperado);
    }

    // ── Cableado real del contenedor de dependencias ─────────────────────

    [Fact]
    public void Con_provider_claude_IChatClient_resuelve_a_ClaudeClient()
    {
        ResolverChatClient("claude").Should().BeOfType<ClaudeClient>();
    }

    [Fact]
    public void Con_provider_ollama_IChatClient_resuelve_a_OllamaClient()
    {
        ResolverChatClient("ollama").Should().BeOfType<OllamaClient>();
    }

    [Fact]
    public void Con_provider_hybrid_IChatClient_resuelve_al_orquestador_shadow()
    {
        ResolverChatClient("hybrid").Should().BeOfType<HybridChatClient>();
    }

    [Fact]
    public void Sin_configurar_el_proveedor_el_predeterminado_es_solo_API()
    {
        ResolverChatClient(null).Should().BeOfType<ClaudeClient>();
    }

    [Fact]
    public void Los_tres_modos_se_construyen_sin_reventar_por_el_HttpClient_tipado()
    {
        // Registrar IChatClient por tipo en vez de por factory dejaría a los
        // clientes sin su HttpClient configurado y esta resolución lanzaría.
        foreach (var modo in new[] { "claude", "ollama", "hybrid" })
        {
            var act = () => ResolverChatClient(modo);
            act.Should().NotThrow($"el modo {modo} debe poder construirse");
        }
    }
}
