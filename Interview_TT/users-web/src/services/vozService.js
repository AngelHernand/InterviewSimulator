import api from './api';

/**
 * Cliente del modulo de voz (MS4). Reusa la instancia de axios, asi que
 * hereda el JWT y el refresco automatico de token.
 *
 * El servicio de voz NO tiene estado: no elige la voz ni recuerda la sesion.
 * El sid viene de la persona que se sorteo al configurar la entrevista.
 */
const vozService = {
  /**
   * Manda un WAV y devuelve el texto mas las metricas de cadencia.
   * El sessionId es opcional y solo sirve para que el servicio publique el
   * evento VozTranscripcion; la transcripcion funciona igual sin el.
   */
  async transcribir(blobWav, sessionId) {
    const form = new FormData();
    form.append('audio', blobWav, 'turno.wav');

    const ruta = sessionId ? `/voz/transcribir?sessionId=${sessionId}` : '/voz/transcribir';
    const response = await api.post(ruta, form, { timeout: 120000 });
    return response.data;
  },

  /**
   * Convierte texto en audio con la voz de la sesion. Devuelve un ArrayBuffer
   * con el WAV, listo para decodeAudioData.
   */
  async sintetizar(texto, vozSid, sessionId) {
    const response = await api.post(
      '/voz/sintetizar',
      { texto, vozSid, sessionId },
      { responseType: 'arraybuffer', timeout: 120000 },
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
