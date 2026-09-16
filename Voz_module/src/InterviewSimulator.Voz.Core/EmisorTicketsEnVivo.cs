using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Tickets de un solo uso para abrir la conexión de transcripción en vivo.
///
/// El navegador no puede mandar la cabecera Authorization al abrir un WebSocket, y
/// poner el JWT en la URL lo dejaría escrito en los logs de nginx. En su lugar, el
/// navegador pide un ticket con su JWT por la vía normal, y lo gasta al conectar:
/// sirve una sola vez y caduca en segundos, así que aunque quede en un log ya no
/// abre nada. El navegador lo usa milisegundos después de recibirlo: 15 s sobran.
/// </summary>
public sealed class EmisorTicketsEnVivo
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _vigentes = new();
    private readonly TimeProvider _reloj;
    private readonly TimeSpan _vigencia;

    public EmisorTicketsEnVivo(TimeProvider? reloj = null, TimeSpan? vigencia = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _vigencia = vigencia ?? TimeSpan.FromSeconds(15);
    }

    public string Emitir()
    {
        Limpiar();
        var ticket = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _vigentes[ticket] = _reloj.GetUtcNow() + _vigencia;
        return ticket;
    }

    /// <summary>true si el ticket existía y no había caducado. Después ya no sirve.</summary>
    public bool Canjear(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket)) return false;
        return _vigentes.TryRemove(ticket, out var expira) && expira > _reloj.GetUtcNow();
    }

    private void Limpiar()
    {
        var ahora = _reloj.GetUtcNow();
        foreach (var (ticket, expira) in _vigentes)
        {
            if (expira <= ahora) _vigentes.TryRemove(ticket, out _);
        }
    }
}
