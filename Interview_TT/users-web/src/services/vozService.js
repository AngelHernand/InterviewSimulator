import api from './api';

// WAV PCM de 16 kHz, mono, 16 bits: 32 000 bytes por segundo de audio.
const BYTES_POR_SEGUNDO = 32000;
const TIMEOUT_MINIMO_MS = 120000;
// nginx corta a los 300 s (proxy_read_timeout): esperar mas no serviria de nada.
const TIMEOUT_MAXIMO_MS = 290000;

/**
 * Cliente del modulo de voz (MS4). Reusa la instancia de axios, asi que hereda
 * el JWT y el refresco automatico de token.
 *
 * El servicio de voz NO tiene estado: no elige la voz ni recuerda la sesion.
 * El sid viene de la persona que se sorteo al configurar la entrevista.
 */
const vozService = {
  /**
   * Manda un WAV y devuelve el texto mas las metricas de cadencia. El sessionId
   * es opcional y solo sirve para que el servicio publique VozTranscripcion.
   *
   * @param {Blob} blobWav
   * @param {string} [sessionId]
   * @param {{ signal?: AbortSignal }} [opciones]
   */
  async transcribir(blobWav, sessionId, { signal } = {}) {
    const form = new FormData();
    form.append('audio', blobWav, 'turno.wav');

    const ruta = sessionId
      ? `/voz/transcribir?sessionId=${encodeURIComponent(sessionId)}`
      : '/voz/transcribir';

    // Un turno largo tarda en transcribirse: dentro del contenedor Whisper va a
    // ~1.5x tiempo real. Se dan 2 s por segundo de audio mas un margen, sin
    // pasar del corte de nginx.
    const segundos = Math.max(0, (blobWav.size - 44) / BYTES_POR_SEGUNDO);
    const timeout = Math.min(
      TIMEOUT_MAXIMO_MS,
      Math.max(TIMEOUT_MINIMO_MS, Math.round(segundos * 2000) + 30000),
    );

    const response = await api.post(ruta, form, {
      timeout,
      signal,
      // `api` declara 'Content-Type: application/json' para todas las
      // peticiones. Con esa cabecera axios 1.x NO manda el FormData: lo
      // serializa a JSON ('{"audio":{}}') y el servidor responde 415, asi que
      // ningun turno hablado llegaba a transcribirse. Declarar multipart deja el
      // FormData intacto; el navegador reemplaza luego la cabecera por la suya,
      // con el boundary correcto.
      headers: { 'Content-Type': 'multipart/form-data' },
    });
    return response.data;
  },

  /**
   * Convierte texto en audio con la voz de la sesion. Devuelve un ArrayBuffer
   * con el WAV, listo para decodeAudioData.
   *
   * @param {string} texto
   * @param {number} vozSid
   * @param {string} [sessionId]
   * @param {{ signal?: AbortSignal }} [opciones]
   */
  async sintetizar(texto, vozSid, sessionId, { signal } = {}) {
    const response = await api.post(
      '/voz/sintetizar',
      { texto, vozSid, sessionId },
      { responseType: 'arraybuffer', timeout: 120000, signal },
    );
    return response.data;
  },

  /** Catalogo de las 10 voces, con su genero y descripcion. */
  async obtenerVoces() {
    const response = await api.get('/voz/voces');
    return response.data;
  },
};

export default vozService;
