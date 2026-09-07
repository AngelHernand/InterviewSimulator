using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Core;

/// <summary>Métricas objetivas del ritmo de habla de un fragmento.</summary>
public record Cadencia
{
    public double PalabrasPorMinuto { get; init; }
    public int Palabras { get; init; }
    public int PausasLargas { get; init; }
    public double PausaMasLarga { get; init; }
    public double SegundosHablando { get; init; }
}

/// <summary>
/// Deriva métricas de ritmo a partir de las marcas de tiempo de la
/// transcripción.
///
/// Son MEDICIONES DIRECTAS, no inferencias: "habló a 180 palabras por minuto
/// con tres pausas de más de medio segundo" es un hecho comprobable sobre la
/// señal. Deliberadamente NO se infiere aquí ningún estado emocional; eso es
/// otro problema, mucho más frágil, y no debe mezclarse con este.
///
/// EL DETALLE QUE IMPORTA: los motores tipo Whisper trocean en SUBPALABRAS
/// ("tard" + "es", "acompañ" + "arme"). Contar tokens como si fueran palabras
/// infla la cifra alrededor de un 40 %. Por eso hay que agruparlos antes, y de
/// eso se encarga <see cref="AgruparEnPalabras"/>.
/// </summary>
public static class CalculadoraCadencia
{
    /// <summary>
    /// Hueco mínimo entre palabras para contarlo como pausa. Por debajo de este
    /// umbral son transiciones normales del habla, no titubeos.
    /// </summary>
    public const double UmbralPausaSegundos = 0.5;

    /// <summary>
    /// Reconstruye palabras a partir de los tokens de subpalabra. Cada palabra
    /// hereda el inicio de su primer token y el fin del último.
    /// </summary>
    public static IReadOnlyList<TokenTranscrito> AgruparEnPalabras(IReadOnlyList<TokenTranscrito> tokens)
    {
        var palabras = new List<TokenTranscrito>();

        foreach (var t in tokens)
        {
            // La puntuación suelta no es una palabra ni continúa una.
            var esPuntuacion = t.Texto.All(c => char.IsPunctuation(c) || char.IsSymbol(c));

            if (palabras.Count > 0 && (t.ContinuaPalabra || esPuntuacion))
            {
                var anterior = palabras[^1];
                palabras[^1] = anterior with
                {
                    Texto = esPuntuacion ? anterior.Texto : anterior.Texto + t.Texto,
                    Fin = Math.Max(anterior.Fin, t.Fin)
                };
                continue;
            }

            if (esPuntuacion) continue;

            palabras.Add(t with { Texto = t.Texto.Trim() });
        }

        return palabras.Where(p => p.Texto.Length > 0).ToList();
    }

    /// <summary>
    /// Calcula la cadencia. Devuelve null cuando no hay marcas suficientes:
    /// en Whisper.net las marcas por token son experimentales y pueden faltar,
    /// y es preferible no reportar nada que reportar un número inventado.
    /// </summary>
    public static Cadencia? Calcular(ResultadoTranscripcion transcripcion)
    {
        var palabras = AgruparEnPalabras(transcripcion.Tokens);
        if (palabras.Count < 2) return null;

        var inicio = palabras[0].Inicio;
        var fin = palabras[^1].Fin;
        var ventana = fin - inicio;
        if (ventana <= 0) return null;

        var pausas = new List<double>();
        for (var i = 1; i < palabras.Count; i++)
        {
            var hueco = palabras[i].Inicio - palabras[i - 1].Fin;
            if (hueco > UmbralPausaSegundos) pausas.Add(hueco);
        }

        return new Cadencia
        {
            Palabras = palabras.Count,
            PalabrasPorMinuto = palabras.Count / ventana * 60.0,
            PausasLargas = pausas.Count,
            PausaMasLarga = pausas.Count > 0 ? pausas.Max() : 0,
            SegundosHablando = ventana
        };
    }
}
