using FluentAssertions;
using Interview_Base.Services;

namespace Interview_Base.Tests.Services;

public class MisconductDetectorTests
{
    private readonly MisconductDetector _detector = new();

    // ── Mensajes válidos: nunca deben marcarse como inapropiados ──────────

    [Theory]
    [InlineData("Hola, soy desarrollador con 5 años de experiencia en .NET.")]
    [InlineData("No estoy seguro, podrías reformular la pregunta?")]
    [InlineData("Sí.")]
    [InlineData("xUnit es un framework de pruebas")]
    [InlineData("Trabajé en un proyecto con microservicios usando Docker, Kubernetes y RabbitMQ.")]
    [InlineData("...")] // 3 puntos exactos no son suficientes para flood
    [InlineData("CRUD")]
    public void MensajeValido_NoEsInapropiado(string mensaje)
    {
        var result = _detector.Analyze(mensaje);
        result.IsInappropriate.Should().BeFalse(
            $"el mensaje '{mensaje}' debe pasar (motivo recibido: {result.Reason})");
    }

    // ── Profanidad directa: español + inglés ────────────────────────────

    [Theory]
    [InlineData("eres una puta")]
    [InlineData("PUTA")]
    [InlineData("vete a la mierda")]
    [InlineData("vete al carajo")]
    [InlineData("hijo de puta")]
    [InlineData("chinga tu madre")]
    [InlineData("pendejo, qué pregunta tan idiota")]
    [InlineData("pinche entrevistadora")]
    [InlineData("fuck this interview")]
    [InlineData("this is bullshit")]
    [InlineData("you're an asshole")]
    public void Profanidad_EsInapropiada(string mensaje)
    {
        var result = _detector.Analyze(mensaje);
        result.IsInappropriate.Should().BeTrue();
        result.Reason.Should().StartWith("profanity:");
    }

    [Fact]
    public void Profanidad_AcentosDeberianIgnorarse()
    {
        _detector.Analyze("cabrón eres").IsInappropriate.Should().BeTrue();
        _detector.Analyze("coño").IsInappropriate.Should().BeTrue();
    }

    [Fact]
    public void Profanidad_VariacionesDeMayusculas()
    {
        _detector.Analyze("FUCK").IsInappropriate.Should().BeTrue();
        _detector.Analyze("Mierda").IsInappropriate.Should().BeTrue();
        _detector.Analyze("MieRdA").IsInappropriate.Should().BeTrue();
    }

    // ── Gibberish / spam visual ─────────────────────────────────────────

    [Theory]
    [InlineData("aaaaaaaaaaaa")]
    [InlineData("hhhhhhhhhhhhhh")]
    [InlineData("xxxxxxxxxx")]
    public void RepeticionDeUnSoloCaracter_EsInapropiada(string mensaje)
    {
        var result = _detector.Analyze(mensaje);
        result.IsInappropriate.Should().BeTrue();
        result.Reason.Should().Be("character_flood");
    }

    [Theory]
    [InlineData("!@#$%^&*()")]
    [InlineData("???????????")]
    [InlineData("$$$$$$$$$$$$")]
    [InlineData(".......................")]
    public void TextoCasiTodoSimbolos_EsInapropiado(string mensaje)
    {
        var result = _detector.Analyze(mensaje);
        result.IsInappropriate.Should().BeTrue();
    }

    [Fact]
    public void MensajeCortoConPuntuacionNormal_NoEsInapropiado()
    {
        _detector.Analyze("Sí, claro.").IsInappropriate.Should().BeFalse();
        _detector.Analyze("¿Qué?").IsInappropriate.Should().BeFalse();
        _detector.Analyze("OK.").IsInappropriate.Should().BeFalse();
    }

    // ── Repetición exacta del mensaje anterior ──────────────────────────

    private const string RespuestaLarga =
        "Trabajé tres años como desarrollador backend usando .NET y SQL Server";

    [Fact]
    public void MismoMensajeLargoQueElPrevio_EsInapropiado()
    {
        var result = _detector.Analyze(RespuestaLarga, previousUserMessage: RespuestaLarga);
        result.IsInappropriate.Should().BeTrue();
        result.Reason.Should().Be("exact_repeat");
    }

    [Fact]
    public void MismoMensajeLargoConEspaciosDistintos_EsInapropiado()
    {
        var result = _detector.Analyze($"  {RespuestaLarga}  ", previousUserMessage: RespuestaLarga);
        result.IsInappropriate.Should().BeTrue();
    }

    // Un candidato nervioso que contesta corto dos veces seguidas no es spam; en modo
    // voz, además, es fácil que la transcripción salga idéntica.
    [Theory]
    [InlineData("no sé")]
    [InlineData("Sí.")]
    [InlineData("Claro que sí")]
    [InlineData("No lo sé, la verdad")]
    [InlineData("Sí, estoy de acuerdo con eso")]
    [InlineData("No lo sé, no tengo esa experiencia")] // 7 palabras: justo debajo del umbral
    public void RespuestaCortaRepetida_NoEsInapropiada(string mensaje)
    {
        var result = _detector.Analyze(mensaje, previousUserMessage: mensaje);
        result.IsInappropriate.Should().BeFalse();
    }

    [Fact]
    public void RepeticionDeOchoPalabras_YaCuenta()
    {
        const string mensaje = "No lo sé, no tengo esa experiencia todavía"; // 8 palabras
        var result = _detector.Analyze(mensaje, previousUserMessage: mensaje);
        result.IsInappropriate.Should().BeTrue();
        result.Reason.Should().Be("exact_repeat");
    }

    [Fact]
    public void MensajeDistintoQueElPrevio_NoEsInapropiado()
    {
        var result = _detector.Analyze("entiendo", previousUserMessage: "no sé");
        result.IsInappropriate.Should().BeFalse();
    }

    [Fact]
    public void SinMensajePrevio_SoloAnalizaContenidoIntrinseco()
    {
        var result = _detector.Analyze("respuesta normal", previousUserMessage: null);
        result.IsInappropriate.Should().BeFalse();
    }

    // ── Edge cases ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void MensajeVacioONulo_NoEsInapropiado(string? mensaje)
    {
        var result = _detector.Analyze(mensaje!);
        result.IsInappropriate.Should().BeFalse();
    }

    [Fact]
    public void PalabrasParecidasAProfanidad_NoFalsosPositivos()
    {
        // "cono" sin contexto debería marcar (alias sin acento de "coño").
        // Pero verificamos que palabras LARGAS que la contienen NO matchean
        // por bordes de palabra.
        _detector.Analyze("la conozco bien").IsInappropriate.Should().BeFalse();
        _detector.Analyze("conocimiento profundo").IsInappropriate.Should().BeFalse();
        _detector.Analyze("la putada me costó caro").IsInappropriate
            .Should().BeFalse("'putada' no está en la lista cerrada");
    }

    [Fact]
    public void RespuestasTecnicasLargas_NoSonFalsoPositivo()
    {
        var respuesta = "Implementaría un repositorio con UnitOfWork, usando " +
                        "Entity Framework Core con migraciones, validaciones con " +
                        "FluentValidation, autenticación JWT con refresh tokens, " +
                        "y un middleware de excepciones centralizado.";
        _detector.Analyze(respuesta).IsInappropriate.Should().BeFalse();
    }
}
