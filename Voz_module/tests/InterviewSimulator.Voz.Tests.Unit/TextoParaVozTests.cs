using FluentAssertions;
using InterviewSimulator.Voz.Core;

namespace InterviewSimulator.Voz.Tests.Unit;

/// <summary>
/// El entrevistador solo habla: lo que no se pronuncia no debe llegar al
/// sintetizador. Los casos salen de respuestas reales del modelo, como
/// «Je, "sí" me deja con ganas de más 😄».
/// </summary>
public class TextoParaVozTests
{
    [Theory]
    [InlineData("Je, \"sí\" me deja con ganas de más 😄.", "Je, sí me deja con ganas de más.")]
    [InlineData("¡Hola! 👋🏽 Soy Andrés", "¡Hola! Soy Andrés")]
    [InlineData("Muy bien 👨‍💻 sigamos", "Muy bien sigamos")]
    [InlineData("Me gusta ❤️ tu enfoque ✅", "Me gusta tu enfoque")]
    [InlineData("«Excelente» respuesta", "Excelente respuesta")]
    [InlineData("Dijiste “escalar” y ‘medir’", "Dijiste escalar y medir")]
    [InlineData("Lo llamaste (“escalar”) ayer", "Lo llamaste (escalar) ayer")]
    [InlineData("Excelente🎉respuesta", "Excelente respuesta")]
    public void Quita_emojis_y_comillas(string entrada, string esperado)
    {
        TextoParaVoz.Limpiar(entrada).Should().Be(esperado);
    }

    [Theory]
    [InlineData("**Muy bien**, cuéntame más", "Muy bien, cuéntame más")]
    [InlineData("Usa `async` y `await`", "Usa async y await")]
    [InlineData("## Siguiente tema\nHáblame de Docker", "Siguiente tema\nHáblame de Docker")]
    [InlineData("- Primero esto\n- Luego aquello", "Primero esto\nLuego aquello")]
    [InlineData("> Una cita\nY sigo", "Una cita\nY sigo")]
    [InlineData("Una variable en snake_case", "Una variable en snake case")]
    public void Quita_el_formato_markdown(string entrada, string esperado)
    {
        TextoParaVoz.Limpiar(entrada).Should().Be(esperado);
    }

    [Theory]
    [InlineData("Trabajas con C# y ASP.NET Core, ¿cierto?")]
    [InlineData("Usaste .NET Core en producción.")]
    [InlineData("Usamos C++ y Node.js en producción.")]
    [InlineData("El servicio cuesta $100 al mes.")]
    [InlineData("Lo leí en O'Reilly.")]
    [InlineData("¿Qué harías (en ese caso) con 3 réplicas?")]
    [InlineData("Paso 1. Medir; paso 2. Optimizar.")]
    [InlineData("Rota la matriz 90°.")]
    [InlineData("Son 2^32 direcciones.")]
    [InlineData("Que el total sea ≤ 10 y ≠ 0.")]
    [InlineData("Es una marca registrada ™ de Oracle ©.")]
    public void No_toca_lo_que_si_se_pronuncia(string texto)
    {
        TextoParaVoz.Limpiar(texto).Should().Be(texto);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("😄👍")]
    [InlineData("**  **")]
    public void Si_no_queda_nada_que_decir_devuelve_vacio(string? entrada)
    {
        TextoParaVoz.Limpiar(entrada).Should().BeEmpty();
    }

    [Fact]
    public void Normaliza_espacios_y_saltos_de_linea()
    {
        TextoParaVoz.Limpiar("Hola    mundo\r\n\r\n\r\n\r\nSegunda   línea  ")
            .Should().Be("Hola mundo\n\nSegunda línea");
    }
}
