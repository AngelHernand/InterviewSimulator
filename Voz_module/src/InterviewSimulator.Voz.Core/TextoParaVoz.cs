using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Deja el texto del entrevistador listo para leerse en voz alta.
///
/// El prompt ya le pide al modelo que escriba como habla. Esto es la red de
/// seguridad para lo que se le escape: un emoji, unas comillas o un asterisco de
/// markdown no se pronuncian, y el sintetizador los lee como ruido o los deletrea.
///
/// Solo quita lo que nunca se dice en voz alta. No toca "C#", "C++", ".NET",
/// "90°", "2^32", cantidades con "$" ni la puntuación, que sí cambia la entonación.
/// Lo que quita lo cambia por un espacio, para que nunca junte dos palabras o dos
/// cifras.
/// </summary>
public static class TextoParaVoz
{
    // Encabezado markdown al inicio de línea: "## Tema"
    private static readonly Regex Encabezado =
        new(@"^[ \t]{0,3}#{1,6}[ \t]+", RegexOptions.Multiline | RegexOptions.Compiled);

    // Viñeta o cita al inicio de línea: "- ", "* ", "• ", "> "
    private static readonly Regex Vineta =
        new(@"^[ \t]*[-*•·>][ \t]+", RegexOptions.Multiline | RegexOptions.Compiled);

    // Comilla simple que abre o cierra; el apóstrofo entre letras (O'Reilly) se queda
    private static readonly Regex ComillaSimple =
        new(@"(?<!\p{L})['‘’]|['‘’](?!\p{L})", RegexOptions.Compiled);

    // "más ." -> "más.", solo cuando el signo cierra (le sigue un espacio o el final):
    // en "usaste .NET" el punto abre una palabra y el espacio se queda.
    private static readonly Regex EspacioAntesDeCierre =
        new(@"[ \t]+([.,;:!?)])(?=\s|$)", RegexOptions.Compiled);

    // "( escalar" -> "(escalar", "¿ qué" -> "¿qué"
    private static readonly Regex EspacioTrasApertura =
        new(@"([(¿¡])[ \t]+", RegexOptions.Compiled);

    private static readonly Regex EspaciosRepetidos = new(@"[ \t]{2,}", RegexOptions.Compiled);
    private static readonly Regex SaltosRepetidos = new(@"\n{3,}", RegexOptions.Compiled);

    public static string Limpiar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

        var s = texto.Replace("\r\n", "\n").Replace('\r', '\n');
        s = Encabezado.Replace(s, string.Empty);
        s = Vineta.Replace(s, string.Empty);

        var sb = new StringBuilder(s.Length);
        foreach (var runa in s.EnumerateRunes())
        {
            // snake_case y __negritas__ también pasan a espacio
            if (runa.Value == '_' || EsImpronunciable(runa))
                sb.Append(' ');
            else
                sb.Append(runa.ToString());
        }

        s = ComillaSimple.Replace(sb.ToString(), " ");
        s = EspaciosRepetidos.Replace(s, " ");
        s = EspacioAntesDeCierre.Replace(s, "$1");
        s = EspacioTrasApertura.Replace(s, "$1");
        s = string.Join('\n', s.Split('\n').Select(linea => linea.Trim()));
        s = SaltosRepetidos.Replace(s, "\n\n");
        return s.Trim();
    }

    private static bool EsImpronunciable(Rune runa)
    {
        var v = runa.Value;
        switch (v)
        {
            case '*' or '`':                                   // markdown
            case '"' or '“' or '”' or '„' or '«' or '»':       // comillas dobles
            case 0x200D:                                       // unión de emojis compuestos
            case 0xFE0E or 0xFE0F:                             // selectores de variante de emoji
            case 0x20E3:                                       // tecla de emoji: 1️⃣
            case 0x3030 or 0x303D or 0x3297 or 0x3299:         // pictogramas sueltos
                return true;
        }

        // Emojis, tonos de piel y banderas: bloques completos de pictogramas
        if (v is >= 0x1F000 and <= 0x1FAFF) return true;
        if (v is >= 0xE0020 and <= 0xE007F) return true;       // etiquetas de banderas regionales

        // Flechas, dingbats y símbolos varios (☺ ★ ❤ ✅). Solo los símbolos: en ese
        // mismo rango están los operadores matemáticos (≤ ≠), que sí se leen. Fuera de
        // él quedan °, ©, ™ y ^, que también se pronuncian.
        return v is >= 0x2190 and <= 0x2BFF
            && Rune.GetUnicodeCategory(runa) == UnicodeCategory.OtherSymbol;
    }
}
