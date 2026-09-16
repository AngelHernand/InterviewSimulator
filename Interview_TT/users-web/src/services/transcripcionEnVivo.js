/**
 * Vista previa de lo que dice el candidato mientras habla.
 *
 * Los tramos de audio del detector de voz viajan por un WebSocket al servicio de
 * voz, que los va transcribiendo con un modelo de streaming y devuelve el texto
 * parcial. Es SOLO una vista previa: el texto que se guarda y se manda al
 * entrevistador sigue siendo el de la transcripción completa (Whisper) al terminar
 * el turno. Si esta conexión falla, la entrevista sigue igual, sin el texto en vivo.
 *
 * Dos textos:
 * - vivo: lo que dice ahora, desde el último corte;
 * - congelado: lo que dijo en el turno que ya se envió, mientras llega su
 *   transcripción definitiva.
 *
 * Al cortar o descartar se pide reiniciar al servidor, que confirma con
 * "reiniciado". Los parciales que ya venían en camino llegan DESPUÉS de pedirlo:
 * contando confirmaciones se sabe a qué tramo pertenece cada uno, y no se mezcla el
 * turno anterior con el nuevo.
 */

// Mientras se abre la conexión los tramos esperan; más de ~10 s de audio no se
// guardan (cada tramo del detector son 96 ms).
const MAXIMO_EN_COLA = 105;

// Tras un fallo se espera 5 s, luego 10 s... Si tres conexiones seguidas no llegan a
// abrirse (servicio lleno, modelo que no carga), se deja de intentar hasta la próxima
// vez que se reanude la entrevista: cada intento es una petición más al gateway.
const ESPERA_REINTENTO_MS = 5000;
const ESPERA_REINTENTO_MAXIMA_MS = 60000;
const FALLOS_PARA_RENDIRSE = 3;

const limpiar = (texto) => (typeof texto === 'string' ? texto.replace(/\s+/g, ' ').trim() : '');

function urlDeConexion(ticket) {
  const { protocol, host } = window.location;
  const esquema = protocol === 'https:' ? 'wss' : 'ws';
  return `${esquema}://${host}/api/voz/vivo?ticket=${encodeURIComponent(ticket)}`;
}

/**
 * @param {object} opciones
 * @param {() => Promise<string>} opciones.obtenerTicket pide un ticket de un solo uso (con el JWT)
 * @param {(textos: {vivo: string, congelado: string}) => void} opciones.onTexto
 * @param {typeof WebSocket} [opciones.WebSocketImpl]
 * @param {() => number} [opciones.ahora]
 */
export function crearTranscripcionEnVivo({
  obtenerTicket,
  onTexto,
  WebSocketImpl = globalThis.WebSocket,
  ahora = () => Date.now(),
}) {
  let socket = null;
  let conectando = false;
  let cerrada = false;
  let deshabilitada = !WebSocketImpl;
  let reintentarDesde = 0;
  let fallosSeguidos = 0;
  let cola = [];

  let vivo = '';
  let congelado = '';
  // Reinicios pedidos y confirmados en ESTA conexión. Un parcial pertenece al tramo
  // número `confirmados`; el tramo actual es el número `pedidos`.
  let pedidos = 0;
  let confirmados = 0;
  let tramoCongelado = -1;

  const emitir = () => {
    if (!cerrada) onTexto?.({ vivo, congelado });
  };

  const abierta = () => socket !== null && socket.readyState === WebSocketImpl.OPEN;

  function alMensaje(evento) {
    if (typeof evento.data !== 'string') return;
    let mensaje;
    try {
      mensaje = JSON.parse(evento.data);
    } catch {
      return;
    }

    if (mensaje?.tipo === 'reiniciado') {
      if (confirmados < pedidos) confirmados += 1;
      return;
    }
    if (mensaje?.tipo !== 'parcial') return;

    const texto = limpiar(mensaje.texto);
    if (confirmados === pedidos) {
      if (texto === vivo) return;
      vivo = texto;
    } else if (confirmados === tramoCongelado) {
      if (texto === congelado) return;
      congelado = texto;
    } else {
      return;   // de un tramo descartado
    }
    emitir();
  }

  function anotarFallo() {
    fallosSeguidos += 1;
    if (fallosSeguidos >= FALLOS_PARA_RENDIRSE) deshabilitada = true;
    const espera = ESPERA_REINTENTO_MS * 2 ** (fallosSeguidos - 1);
    reintentarDesde = ahora() + Math.min(espera, ESPERA_REINTENTO_MAXIMA_MS);
    cola = [];
  }

  function alCerrarse(este, abrio) {
    if (socket !== este) return;
    socket = null;
    cola = [];
    // Lo que el servidor tenía de este tramo se perdió con la conexión. El texto
    // congelado se queda: sigue siendo lo que dijo en el turno en proceso.
    pedidos = 0;
    confirmados = 0;
    tramoCongelado = -1;
    if (abrio) reintentarDesde = ahora() + ESPERA_REINTENTO_MS;
    else anotarFallo();
    if (vivo) {
      vivo = '';
      emitir();
    }
  }

  async function conectar() {
    if (cerrada || deshabilitada || conectando || socket || ahora() < reintentarDesde) return;
    conectando = true;
    let ticket;
    try {
      ticket = await obtenerTicket();
    } catch (e) {
      // 400: el servidor no tiene el modelo instalado; no tiene caso seguir pidiendo.
      if (e?.response?.status === 400) deshabilitada = true;
      anotarFallo();
      return;
    } finally {
      conectando = false;
    }
    if (cerrada) {
      cola = [];
      return;
    }
    if (!ticket) {
      anotarFallo();
      return;
    }

    const este = new WebSocketImpl(urlDeConexion(ticket));
    este.binaryType = 'arraybuffer';
    socket = este;
    pedidos = 0;
    confirmados = 0;
    tramoCongelado = -1;

    let abrio = false;
    este.onopen = () => {
      if (socket !== este) return;
      abrio = true;
      fallosSeguidos = 0;
      for (const tramo of cola) este.send(tramo);
      cola = [];
    };
    este.onmessage = (evento) => {
      if (socket === este) alMensaje(evento);
    };
    este.onerror = () => {};   // el cierre llega después y ahí se atiende
    este.onclose = () => alCerrarse(este, abrio);
  }

  // Pide al servidor empezar de cero. Si no hay conexión abierta, lo que esperaba
  // en la cola era del tramo que se deja atrás: se tira y no hace falta pedir nada.
  function reiniciarServidor() {
    if (abierta()) {
      pedidos += 1;
      socket.send(JSON.stringify({ tipo: 'reiniciar' }));
    } else {
      cola = [];
    }
  }

  return {
    /** Abre la conexión de antemano, para que la primera palabra no espere al ticket. */
    preparar() {
      void conectar();
    },

    /** Un tramo de voz confirmada (Float32Array de 16 kHz). */
    enviar(tramo) {
      if (cerrada || deshabilitada) return;
      if (abierta()) {
        socket.send(tramo);
        return;
      }
      cola.push(tramo);
      if (cola.length > MAXIMO_EN_COLA) cola.shift();
      void conectar();
    },

    /** Terminó el turno: su texto queda congelado hasta soltarCongelado(). */
    cortarTurno() {
      if (cerrada) return;
      const hayConexion = abierta();
      tramoCongelado = hayConexion ? pedidos : -1;
      congelado = vivo;
      vivo = '';
      reiniciarServidor();
      emitir();
    },

    /** Lo dicho desde el último corte no se va a enviar: se borra. */
    descartar() {
      if (cerrada) return;
      vivo = '';
      reiniciarServidor();
      emitir();
    },

    /** Llegó la transcripción definitiva del turno (o el turno terminó sin ella). */
    soltarCongelado() {
      if (cerrada) return;
      tramoCongelado = -1;
      if (!congelado) return;
      congelado = '';
      emitir();
    },

    cerrar() {
      cerrada = true;
      cola = [];
      const viejo = socket;
      socket = null;
      if (viejo) {
        viejo.onopen = null;
        viejo.onmessage = null;
        viejo.onclose = null;
        try {
          viejo.close(1000);
        } catch {
          // ya estaba cerrado
        }
      }
    },
  };
}

export default crearTranscripcionEnVivo;
