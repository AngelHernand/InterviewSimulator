using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using InterviewSimulator.Voz.Core.Interfaces;

namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Protocolo del WebSocket de transcripción en vivo.
///
/// Del navegador llegan:
/// - mensajes binarios: audio PCM float32 little-endian, 16 kHz, mono (los tramos
///   que ya produce el detector de voz);
/// - mensajes de texto: {"tipo":"reiniciar"} al cerrar un turno o descartar lo dicho.
///
/// Al navegador salen:
/// - {"tipo":"parcial","texto":"..."} cada vez que cambia el texto;
/// - {"tipo":"reiniciado"} cuando ya se atendió un reiniciar. Antes de él puede salir
///   un último parcial con las palabras que el modelo aún retenía: el navegador
///   cuenta las confirmaciones para saber a qué turno pertenece cada parcial, porque
///   los que ya iban en camino llegan después de que pidió reiniciar.
///
/// El audio no se guarda: solo se usa para esta vista previa.
/// </summary>
public static class ConexionEnVivo
{
    // Un tramo del detector son 1536 muestras (6 KB). 64 KB son ~2 s de audio: margen de
    // sobra, sin dejar que un solo mensaje acapare el cerrojo de decodificación.
    public const int MaximoBytesPorMensaje = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="sinAudioMaximo">
    /// Sin ningún mensaje durante este tiempo se aborta la conexión. Los ping del
    /// servidor no cuentan: la mantendrían abierta para siempre.
    /// </param>
    public static async Task AtenderAsync(
        WebSocket socket, ISesionEnVivo sesion, TimeSpan sinAudioMaximo, CancellationToken ct)
    {
        var bloque = new byte[64 * 1024];
        using var mensaje = new MemoryStream();
        var ultimo = string.Empty;

        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            mensaje.SetLength(0);
            WebSocketReceiveResult recibido;
            do
            {
                using var espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
                espera.CancelAfter(sinAudioMaximo);
                try
                {
                    recibido = await socket.ReceiveAsync(new ArraySegment<byte>(bloque), espera.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Inactiva: se suelta. El navegador reconecta al volver a hablar.
                    socket.Abort();
                    return;
                }
                if (recibido.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                    return;
                }

                mensaje.Write(bloque, 0, recibido.Count);
                if (mensaje.Length > MaximoBytesPorMensaje)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Mensaje demasiado grande", ct);
                    return;
                }
            }
            while (!recibido.EndOfMessage);

            if (recibido.MessageType == WebSocketMessageType.Binary)
            {
                var muestras = AMuestras(mensaje);
                if (muestras.Length == 0) continue;

                var texto = sesion.Agregar(muestras);
                if (texto != ultimo)
                {
                    ultimo = texto;
                    await EnviarAsync(socket, new { tipo = "parcial", texto }, ct);
                }
            }
            else if (EsReinicio(mensaje))
            {
                // Las últimas palabras del turno se quedan en el modelo hasta que llega
                // más audio: se sueltan antes de empezar de cero, para que el texto que
                // queda en pantalla mientras se procesa la respuesta salga completo.
                var final = sesion.Terminar();
                if (final != ultimo)
                    await EnviarAsync(socket, new { tipo = "parcial", texto = final }, ct);

                sesion.Reiniciar();
                ultimo = string.Empty;
                await EnviarAsync(socket, new { tipo = "reiniciado" }, ct);
            }
        }
    }

    // Fuera del método async: C# 12 no permite Span dentro de uno.
    private static float[] AMuestras(MemoryStream mensaje)
    {
        var bytes = mensaje.GetBuffer().AsSpan(0, (int)mensaje.Length);
        var completas = bytes.Length / sizeof(float) * sizeof(float);
        return MemoryMarshal.Cast<byte, float>(bytes[..completas]).ToArray();
    }

    private static bool EsReinicio(MemoryStream mensaje)
    {
        try
        {
            using var doc = JsonDocument.Parse(mensaje.GetBuffer().AsMemory(0, (int)mensaje.Length));
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("tipo", out var tipo)
                && tipo.ValueKind == JsonValueKind.String
                && tipo.GetString() == "reiniciar";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static Task EnviarAsync(WebSocket socket, object contenido, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(contenido, Json));
        return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, ct);
    }
}
