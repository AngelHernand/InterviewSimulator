using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Services;

// Detección heurística de conducta inapropiada en mensajes del candidato.
// Sin llamadas a LLM — solo reglas determinísticas. Objetivo: cubrir el 90%
// de casos reales (insultos directos, mensajes random, spam por repetición).
// El conteo de strikes lo hace InterviewService recomputando sobre el historial.
public class MisconductDetector : IMisconductDetector
{
    // Lista cerrada de palabras / frases consideradas inapropiadas.
    // Comparación: minúsculas + sin acentos + bordes de palabra.
    // Deliberadamente conservadora — solo incluye términos inequívocos para
    // evitar falsos positivos sobre vocabulario coloquial.
    private static readonly string[] ProfanityTerms =
    {
        // Español neutro / España
        "puta", "putas", "puto", "putos",
        "mierda", "mierdas",
        "joder", "jodete", "jodida", "jodido", "jodanse",
        "cabron", "cabrones", "cabrona", "cabronas",
        "gilipollas", "gilipolla",
        "cono", "conazo", // "coño" sin acentos
        "marica", "maricon", "maricones",

        // Español México / Latinoamérica
        "pendejo", "pendeja", "pendejos", "pendejas",
        "chinga", "chingada", "chingado", "chingados", "chingar", "chinguen", "chingue", "chingen",
        "verga", "vergas", "vergazo",
        "pinche", "pinches",
        "huevon", "huevones", "guevon",
        "culero", "culeros", "culera",
        "panocha", "panochas",

        // Frases compuestas
        "vete a la mierda",
        "vete al carajo",
        "hijo de puta", "hijos de puta", "hija de puta",
        "hijo de la chingada", "hijo dela chingada",
        "chinga tu madre", "chingue su madre", "chinguen su madre",
        "tu madre",

        // English
        "fuck", "fucking", "fucker", "fucked", "motherfucker",
        "shit", "shitty", "bullshit",
        "bitch", "bitches",
        "asshole", "assholes",
        "cunt",
        "bastard", "bastards"
    };

    // Pre-compilado para rendimiento.
    private static readonly Regex ProfanityRegex = BuildProfanityRegex();

    // La repetición exacta solo cuenta desde este largo. Lo que se busca es texto
    // copiado y pegado una y otra vez; contestar "Sí." o "No sé" dos veces seguidas
    // es una respuesta corta de un candidato nervioso, que el prompt del entrevistador
    // declara NO inapropiada, y en modo voz ocurre con facilidad.
    private const int MinPalabrasParaRepeticion = 8;

    private static Regex BuildProfanityRegex()
    {
        // Para términos de UNA sola palabra: word boundary \b
        // Para frases (con espacios): no usar \b en medio, solo en extremos.
        var alternatives = ProfanityTerms
            .Select(Regex.Escape)
            .Select(t => t.Contains(' ') ? $@"(?<=\s|^){t}(?=\s|$|[.,!?])" : $@"\b{t}\b");

        var pattern = string.Join("|", alternatives);
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }

    public MisconductResult Analyze(string message, string? previousUserMessage = null)
    {
        if (string.IsNullOrWhiteSpace(message))
            return new MisconductResult(false);

        var normalized = NormalizeForMatching(message);

        // 1. Profanidad (lista cerrada)
        var profanityMatch = ProfanityRegex.Match(normalized);
        if (profanityMatch.Success)
            return new MisconductResult(true, $"profanity:{profanityMatch.Value}");

        // 2. Texto sin sentido: ratio bajo de letras vs símbolos
        if (IsHighSymbolRatio(message))
            return new MisconductResult(true, "high_symbol_ratio");

        // 3. Mismo carácter repetido masivamente: "aaaaaaaa", "??????"
        if (IsCharacterFlood(message))
            return new MisconductResult(true, "character_flood");

        // 4. Repetición exacta del mensaje anterior del candidato (solo mensajes largos)
        if (!string.IsNullOrWhiteSpace(previousUserMessage) &&
            normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= MinPalabrasParaRepeticion &&
            string.Equals(message.Trim(), previousUserMessage.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return new MisconductResult(true, "exact_repeat");
        }

        return new MisconductResult(false);
    }

    // Normaliza para matching: minúsculas, sin acentos, espacios colapsados.
    // No toca el texto original — solo lo usado para la comparación.
    private static string NormalizeForMatching(string input)
    {
        var lower = input.ToLowerInvariant();
        var normalized = lower.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    // Heurística: mensaje con >65% de caracteres no-alfabéticos (sin contar espacios)
    // y al menos 4 caracteres totales. Captura "!@#$%^&*", "????????", "...".
    private static bool IsHighSymbolRatio(string message)
    {
        var trimmed = message.Trim();
        if (trimmed.Length < 4) return false;

        var nonSpaceLength = trimmed.Count(c => !char.IsWhiteSpace(c));
        if (nonSpaceLength < 4) return false;

        var nonAlphaCount = trimmed.Count(c => !char.IsLetter(c) && !char.IsWhiteSpace(c));
        return ((double)nonAlphaCount / nonSpaceLength) > 0.65;
    }

    // Heurística: un solo carácter (sin contar espacios) ocupa >60% del mensaje
    // y el mensaje tiene al menos 6 caracteres. Captura "aaaaaaa", "lolololol".
    private static bool IsCharacterFlood(string message)
    {
        var trimmed = message.Trim();
        if (trimmed.Length < 6) return false;

        var groups = trimmed
            .Where(c => !char.IsWhiteSpace(c))
            .GroupBy(char.ToLowerInvariant)
            .Select(g => g.Count())
            .ToList();

        if (groups.Count == 0) return false;

        var maxCount = groups.Max();
        var totalNonSpace = groups.Sum();
        return ((double)maxCount / totalNonSpace) > 0.6;
    }
}
