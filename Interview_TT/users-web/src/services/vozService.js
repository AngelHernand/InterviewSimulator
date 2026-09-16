import api from './api';

// nginx corta a los 300 s (proxy_read_timeout): esperar mas no serviria de nada.
const TIMEOUT_TRANSCRIPCION_MS = 290000;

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

    // Se espera hasta el corte de nginx. Antes el tiempo se calculaba suponiendo
    // que Whisper iba mas rapido que el audio, y con la laptop en bateria dos turnos
    // pasaron de 120 s y se perdieron sin que el candidato lo supiera.
    const timeout = TIMEOUT_TRANSCRIPCION_MS;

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

  /**
   * Ticket de un solo uso para abrir la transcripcion en vivo. El WebSocket no puede
   * llevar la cabecera Authorization: el ticket se pide aqui con el JWT y se gasta
   * al conectar. Un fallo no se anuncia: la entrevista sigue sin el texto en vivo.
   */
  async ticketEnVivo() {
    const response = await api.post('/voz/vivo/ticket', null, { silencioso: true, timeout: 10000 });
    return response.data?.data?.ticket;
  },

  /** Catalogo de las 10 voces, con su genero y descripcion. */
  async obtenerVoces() {
    const response = await api.get('/voz/voces');
    return response.data;
  },
};

export default vozService;
