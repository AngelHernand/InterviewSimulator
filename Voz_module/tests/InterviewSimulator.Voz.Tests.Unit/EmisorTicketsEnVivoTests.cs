using FluentAssertions;
using InterviewSimulator.Voz.Core;

namespace InterviewSimulator.Voz.Tests.Unit;

/// <summary>
/// El ticket reemplaza al JWT al abrir el WebSocket de transcripción en vivo: si
/// sirviera dos veces o no caducara, quien lo leyera en un log podría conectarse.
/// </summary>
public class EmisorTicketsEnVivoTests
{
    private sealed class RelojFalso : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    [Fact]
    public void Cada_ticket_es_distinto_y_sirve_para_la_url()
    {
        var emisor = new EmisorTicketsEnVivo();

        var a = emisor.Emitir();
        var b = emisor.Emitir();

        a.Should().NotBe(b);
        a.Should().MatchRegex("^[A-Za-z0-9_-]{40,}$");   // base64url: sin + / =
    }

    [Fact]
    public void Un_ticket_solo_sirve_una_vez()
    {
        var emisor = new EmisorTicketsEnVivo();
        var ticket = emisor.Emitir();

        emisor.Canjear(ticket).Should().BeTrue();
        emisor.Canjear(ticket).Should().BeFalse();
    }

    [Fact]
    public void Un_ticket_caducado_no_sirve()
    {
        var reloj = new RelojFalso();
        var emisor = new EmisorTicketsEnVivo(reloj, TimeSpan.FromSeconds(60));
        var ticket = emisor.Emitir();

        reloj.Ahora += TimeSpan.FromSeconds(61);

        emisor.Canjear(ticket).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("inventado")]
    public void Un_ticket_vacio_o_desconocido_no_sirve(string? ticket)
    {
        new EmisorTicketsEnVivo().Canjear(ticket).Should().BeFalse();
    }
}
