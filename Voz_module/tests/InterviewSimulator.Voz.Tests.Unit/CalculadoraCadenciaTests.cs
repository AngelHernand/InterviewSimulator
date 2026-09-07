using FluentAssertions;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Tests.Unit;

/// <summary>
/// Cubre la reconstrucción de palabras a partir de subpalabras y las métricas
/// que se derivan de ella. Es la lógica más fácil de equivocar de todo el
/// módulo: contar tokens en vez de palabras infla el ritmo cerca de un 40 %,
/// y ese error no rompe nada — solo produce cifras falsas en el reporte.
/// </summary>
public class CalculadoraCadenciaTests
{
    private static TokenTranscrito Tok(string texto, double ini, double fin, bool continua = false)
        => new() { Texto = texto, Inicio = ini, Fin = fin, ContinuaPalabra = continua };

    // ── Agrupación de subpalabras ────────────────────────────────────────

    [Fact]
    public void Agrupa_las_subpalabras_en_una_sola_palabra()
    {
        // Caso real observado en la Fase 0: Whisper parte "tardes" en "tard"+"es".
        // "tard" ABRE palabra (en la salida real llega con espacio a la
        // izquierda); solo "es" la continúa.
        var tokens = new[]
        {
            Tok("Buenas", 0.10, 0.50),
            Tok("tard",   0.55, 0.80),
            Tok("es",     0.80, 0.95, continua: true)
        };

        var palabras = CalculadoraCadencia.AgruparEnPalabras(tokens);

        palabras.Should().HaveCount(2);
        palabras[1].Texto.Should().Be("tardes");
        palabras[1].Inicio.Should().Be(0.55, "la palabra empieza donde empezó su primer fragmento");
        palabras[1].Fin.Should().Be(0.95, "y termina donde terminó el último");
    }

    [Fact]
    public void La_puntuacion_no_cuenta_como_palabra()
    {
        var tokens = new[]
        {
            Tok("Hola", 0.10, 0.30),
            Tok(",",    0.30, 0.35),
            Tok("qué",  0.50, 0.70),
            Tok("tal",  0.70, 0.90),
            Tok("?",    0.90, 0.95)
        };

        var palabras = CalculadoraCadencia.AgruparEnPalabras(tokens);

        palabras.Should().HaveCount(3);
        palabras.Select(p => p.Texto).Should().BeEquivalentTo(new[] { "Hola", "qué", "tal" });
    }

    [Fact]
    public void Sin_tokens_no_hay_palabras()
    {
        CalculadoraCadencia.AgruparEnPalabras(Array.Empty<TokenTranscrito>()).Should().BeEmpty();
    }

    // ── Métricas ─────────────────────────────────────────────────────────

    [Fact]
    public void Cuenta_palabras_reales_y_no_tokens()
    {
        // 6 tokens que son 3 palabras: si contara tokens, el ritmo saldría al doble.
        var transcripcion = new ResultadoTranscripcion
        {
            Tokens = new[]
            {
                Tok("acompañ", 0.0, 0.4),
                Tok("arme",    0.4, 0.7, continua: true),
                Tok("es",      1.0, 1.2),
                Tok("un",      1.2, 1.4),
                Tok("gust",    1.4, 1.7),
                Tok("o",       1.7, 1.8, continua: true)
            }
        };

        var cadencia = CalculadoraCadencia.Calcular(transcripcion);

        cadencia.Should().NotBeNull();
        cadencia!.Palabras.Should().Be(4, "acompañarme, es, un, gusto");
    }

    [Fact]
    public void Detecta_las_pausas_largas_y_reporta_la_mayor()
    {
        var transcripcion = new ResultadoTranscripcion
        {
            Tokens = new[]
            {
                Tok("Pues", 0.0, 0.3),
                Tok("yo",   2.0, 2.2),   // hueco de 1.7 s: pausa larga
                Tok("creo", 2.3, 2.6),   // hueco de 0.1 s: transición normal
                Tok("que",  3.5, 3.7)    // hueco de 0.9 s: pausa larga
            }
        };

        var cadencia = CalculadoraCadencia.Calcular(transcripcion);

        cadencia!.PausasLargas.Should().Be(2);
        cadencia.PausaMasLarga.Should().BeApproximately(1.7, 0.001);
    }

    [Fact]
    public void El_ritmo_se_mide_sobre_la_ventana_hablada()
    {
        // 4 palabras en 2 segundos exactos = 120 palabras por minuto.
        var transcripcion = new ResultadoTranscripcion
        {
            Tokens = new[]
            {
                Tok("una",    0.0, 0.4),
                Tok("dos",    0.5, 0.9),
                Tok("tres",   1.0, 1.4),
                Tok("cuatro", 1.5, 2.0)
            }
        };

        var cadencia = CalculadoraCadencia.Calcular(transcripcion);

        cadencia!.SegundosHablando.Should().BeApproximately(2.0, 0.001);
        cadencia.PalabrasPorMinuto.Should().BeApproximately(120.0, 0.001);
    }

    [Fact]
    public void Sin_marcas_de_tiempo_devuelve_null_en_vez_de_inventar_una_cifra()
    {
        // Las marcas por token son experimentales en Whisper.net y pueden
        // faltar. Preferimos no reportar a reportar algo falso.
        var transcripcion = new ResultadoTranscripcion
        {
            Texto = "Hay texto pero no hay marcas de tiempo",
            Tokens = Array.Empty<TokenTranscrito>()
        };

        CalculadoraCadencia.Calcular(transcripcion).Should().BeNull();
    }

    [Fact]
    public void Con_una_sola_palabra_no_hay_ritmo_que_medir()
    {
        var transcripcion = new ResultadoTranscripcion { Tokens = new[] { Tok("Hola", 0.0, 0.4) } };
        CalculadoraCadencia.Calcular(transcripcion).Should().BeNull();
    }
}
