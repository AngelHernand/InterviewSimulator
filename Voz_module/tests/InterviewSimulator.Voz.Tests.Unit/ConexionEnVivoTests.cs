using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Interfaces;

namespace InterviewSimulator.Voz.Tests.Unit;

/// <summary>
/// El navegador decide a qué turno pertenece cada texto contando las confirmaciones
/// de reinicio. Si el servidor no soltara las últimas palabras antes de confirmar, o
/// confirmara sin haber reiniciado, el texto de una respuesta se pegaría a la siguiente.
/// </summary>
public class ConexionEnVivoTests
{
    private sealed class SesionFalsa : ISesionEnVivo
    {
        public Queue<string> Textos { get; } = new();
        public string TextoAlTerminar { get; set; } = string.Empty;
        public List<string> Llamadas { get; } = new();

        public string Agregar(float[] muestras)
        {
            Llamadas.Add($"agregar:{muestras.Length}");
            return Textos.Count > 0 ? Textos.Dequeue() : string.Empty;
        }

        public string Terminar()
        {
            Llamadas.Add("terminar");
            return TextoAlTerminar;
        }

        public void Reiniciar() => Llamadas.Add("reiniciar");

        public void Dispose() { }
    }

    /// <summary>Entrega los mensajes guardados y luego un cierre; anota lo que se envía.</summary>
    private sealed class SocketFalso : WebSocket
    {
        private readonly Queue<(byte[] Datos, WebSocketMessageType Tipo)> _entrantes = new();
        private WebSocketState _estado = WebSocketState.Open;

        public List<string> Enviados { get; } = new();
        public WebSocketCloseStatus? Cierre { get; private set; }

        public SocketFalso Binario(int muestras)
        {
            _entrantes.Enqueue((new byte[muestras * sizeof(float)], WebSocketMessageType.Binary));
            return this;
        }

        public SocketFalso Texto(string texto)
        {
            _entrantes.Enqueue((Encoding.UTF8.GetBytes(texto), WebSocketMessageType.Text));
            return this;
        }

        public SocketFalso BinarioDeBytes(int bytes)
        {
            _entrantes.Enqueue((new byte[bytes], WebSocketMessageType.Binary));
            return this;
        }

        public override WebSocketCloseStatus? CloseStatus => Cierre;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _estado;
        public override string? SubProtocol => null;

        public override void Abort() => _estado = WebSocketState.Aborted;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            Cierre = closeStatus;
            _estado = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
            => CloseAsync(closeStatus, statusDescription, cancellationToken);

        public override void Dispose() { }

        /// <summary>Al acabarse los mensajes no cierra: se queda abierto sin mandar nada.</summary>
        public bool QuedarseCallado { get; init; }

        private static async Task<WebSocketReceiveResult> EsperarPorSiempre(CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("inalcanzable");
        }

        // Cada mensaje sale entero en una sola lectura si cabe, o en varias si no.
        private (byte[] Datos, WebSocketMessageType Tipo)? _actual;
        private int _leidos;

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (_actual is null)
            {
                if (_entrantes.Count == 0 && QuedarseCallado)
                    return EsperarPorSiempre(cancellationToken);
                if (_entrantes.Count == 0)
                    return Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
                _actual = _entrantes.Dequeue();
                _leidos = 0;
            }

            var (datos, tipo) = _actual.Value;
            var n = Math.Min(buffer.Count, datos.Length - _leidos);
            Array.Copy(datos, _leidos, buffer.Array!, buffer.Offset, n);
            _leidos += n;
            var fin = _leidos == datos.Length;
            if (fin) _actual = null;
            return Task.FromResult(new WebSocketReceiveResult(n, tipo, fin));
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            Enviados.Add(Encoding.UTF8.GetString(buffer.Array!, buffer.Offset, buffer.Count));
            return Task.CompletedTask;
        }
    }

    private static string Parcial(string texto) => JsonSerializer.Serialize(new { tipo = "parcial", texto });
    private const string Reiniciado = "{\"tipo\":\"reiniciado\"}";

    [Fact]
    public async Task Manda_el_texto_solo_cuando_cambia()
    {
        var sesion = new SesionFalsa();
        foreach (var t in new[] { "", "Hola", "Hola", "Hola mundo" }) sesion.Textos.Enqueue(t);
        var socket = new SocketFalso().Binario(1536).Binario(1536).Binario(1536).Binario(1536);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        socket.Enviados.Should().Equal(Parcial("Hola"), Parcial("Hola mundo"));
        sesion.Llamadas.Should().Equal("agregar:1536", "agregar:1536", "agregar:1536", "agregar:1536");
        socket.Cierre.Should().Be(WebSocketCloseStatus.NormalClosure);
    }

    [Fact]
    public async Task Al_reiniciar_suelta_las_ultimas_palabras_y_luego_confirma()
    {
        var sesion = new SesionFalsa { TextoAlTerminar = "Hola mundo entero" };
        sesion.Textos.Enqueue("Hola mundo");
        sesion.Textos.Enqueue("Otra");
        var socket = new SocketFalso()
            .Binario(1536)
            .Texto("{\"tipo\":\"reiniciar\"}")
            .Binario(1536);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        socket.Enviados.Should().Equal(
            Parcial("Hola mundo"),
            Parcial("Hola mundo entero"),
            Reiniciado,
            Parcial("Otra"));
        sesion.Llamadas.Should().Equal("agregar:1536", "terminar", "reiniciar", "agregar:1536");
    }

    [Fact]
    public async Task Tras_reiniciar_el_mismo_texto_se_vuelve_a_mandar()
    {
        // El turno nuevo empieza vacío: si dice lo mismo que el anterior, el
        // navegador igual necesita recibirlo.
        var sesion = new SesionFalsa { TextoAlTerminar = "Sí" };
        sesion.Textos.Enqueue("Sí");
        sesion.Textos.Enqueue("Sí");
        var socket = new SocketFalso().Binario(10).Texto("{\"tipo\":\"reiniciar\"}").Binario(10);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        socket.Enviados.Should().Equal(Parcial("Sí"), Reiniciado, Parcial("Sí"));
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{\"tipo\":\"otra cosa\"}")]
    [InlineData("[1,2]")]
    [InlineData("{\"tipo\":5}")]
    public async Task Un_texto_que_no_es_reiniciar_se_ignora(string texto)
    {
        var sesion = new SesionFalsa();
        var socket = new SocketFalso().Texto(texto);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        socket.Enviados.Should().BeEmpty();
        sesion.Llamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_mensaje_demasiado_grande_cierra_la_conexion()
    {
        var sesion = new SesionFalsa();
        var socket = new SocketFalso().BinarioDeBytes(ConexionEnVivo.MaximoBytesPorMensaje + 8);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        socket.Cierre.Should().Be(WebSocketCloseStatus.MessageTooBig);
        sesion.Llamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Los_bytes_sueltos_que_no_completan_una_muestra_se_descartan()
    {
        var sesion = new SesionFalsa();
        var socket = new SocketFalso().BinarioDeBytes(3).BinarioDeBytes(4 * 5 + 2);

        await ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), CancellationToken.None);

        sesion.Llamadas.Should().Equal("agregar:5");
    }

    [Fact]
    public async Task Una_conexion_sin_audio_se_suelta_al_vencer_el_plazo()
    {
        // Los ping del servidor mantienen viva la conexión ante nginx y el gateway: sin
        // este plazo, una pestaña que dejó de mandar audio ocuparía un lugar para siempre.
        var sesion = new SesionFalsa();
        sesion.Textos.Enqueue("Hola");
        var socket = new SocketFalso { QuedarseCallado = true }.Binario(1536);

        var atender = ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromMilliseconds(100), CancellationToken.None);
        var termino = await Task.WhenAny(atender, Task.Delay(TimeSpan.FromSeconds(5)));

        termino.Should().BeSameAs(atender);
        await atender;
        socket.State.Should().Be(WebSocketState.Aborted);
        socket.Enviados.Should().Equal(Parcial("Hola"));
    }

    [Fact]
    public async Task Si_el_servicio_se_apaga_la_cancelacion_no_se_confunde_con_inactividad()
    {
        var sesion = new SesionFalsa();
        var socket = new SocketFalso { QuedarseCallado = true };
        using var apagado = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var atender = () => ConexionEnVivo.AtenderAsync(socket, sesion, TimeSpan.FromSeconds(30), apagado.Token);

        await atender.Should().ThrowAsync<OperationCanceledException>();
        socket.State.Should().Be(WebSocketState.Open);
    }
}

/// <summary>El tope de conexiones en vivo no debe dejar pasar de más ni quedarse con lugares ocupados.</summary>
public class LimiteSesionesEnVivoTests
{
    [Fact]
    public void Deja_entrar_hasta_el_maximo_y_libera_al_salir()
    {
        var limite = new LimiteSesionesEnVivo(2);

        limite.IntentarEntrar().Should().BeTrue();
        limite.IntentarEntrar().Should().BeTrue();
        limite.IntentarEntrar().Should().BeFalse();

        limite.Salir();
        limite.IntentarEntrar().Should().BeTrue();
        limite.Abiertas.Should().Be(2);
    }

    [Fact]
    public void Salir_de_mas_no_deja_la_cuenta_negativa()
    {
        var limite = new LimiteSesionesEnVivo(1);
        limite.Salir();

        limite.IntentarEntrar().Should().BeTrue();
        limite.IntentarEntrar().Should().BeFalse();
    }

    [Fact]
    public async Task Con_muchas_conexiones_a_la_vez_nunca_pasa_del_maximo()
    {
        var limite = new LimiteSesionesEnVivo(4);
        var dentro = 0;
        var maximoVisto = 0;

        await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < 50; i++)
            {
                if (!limite.IntentarEntrar()) continue;
                var ahora = Interlocked.Increment(ref dentro);
                int visto;
                do { visto = maximoVisto; }
                while (ahora > visto && Interlocked.CompareExchange(ref maximoVisto, ahora, visto) != visto);
                await Task.Yield();
                Interlocked.Decrement(ref dentro);
                limite.Salir();
            }
        })));

        maximoVisto.Should().BeLessThanOrEqualTo(4);
        limite.Abiertas.Should().Be(0);
    }
}
