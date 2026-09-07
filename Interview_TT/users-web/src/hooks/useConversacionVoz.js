import { useCallback, useEffect, useRef, useState } from 'react';
import { MicVAD, utils } from '@ricky0123/vad-web';

/**
 * Conversacion hablada continua: sin boton de grabar.
 *
 * El microfono queda abierto y Silero VAD decide, trozo a trozo, si hay voz.
 * Cuando detecta que el candidato lleva callado el tiempo de "redencion",
 * cierra el turno y dispara la cadena transcribir -> LLM -> sintetizar.
 *
 * EL VAD NO ES UNA OPTIMIZACION, ES UNA GUARDA. Whisper alucina texto cuando
 * se le entrega silencio (Koenecke et al., FAccT 2024). Con el VAD delante, el
 * silencio nunca sale del navegador: lo que no supera minSpeechMs dispara
 * onVADMisfire y se descarta sin salir a la red.
 */

// Los archivos .onnx, .wasm y .mjs se sirven desde public/vad con ruta
// ABSOLUTA. La documentacion del paquete dice que por omision los busca en un
// CDN; el codigo publicado dice otra cosa: el default es './', relativo al
// documento. Con una ruta anidada eso serian 404 silenciosos y un
// "no available backend found" sin explicacion.
const RUTA_ASSETS = '/vad/';

// Umbrales normales de deteccion.
const NORMAL = {
  positiveSpeechThreshold: 0.5,
  negativeSpeechThreshold: 0.35,
  minSpeechMs: 400,
};

// Mientras habla el entrevistador subimos el umbral: aunque getUserMedia pida
// cancelacion de eco, algo del altavoz se cuela al microfono y no queremos que
// el sistema se interrumpa a si mismo.
const ANTIECO = {
  positiveSpeechThreshold: 0.85,
  negativeSpeechThreshold: 0.7,
  minSpeechMs: 700,
};

/**
 * @param {object} opciones
 * @param {number} opciones.vozSid            voz de la persona de esta sesion
 * @param {(datos: {texto: string, cadencia: object|null}) => Promise<string|null>} opciones.responder
 *        recibe lo que dijo el candidato y devuelve lo que contesta el entrevistador
 * @param {number} [opciones.silencioMs=700]  silencio que cierra el turno
 */
export function useConversacionVoz({ vozSid, responder, silencioMs = 700 }) {
  const vadRef = useRef(null);
  const ctxRef = useRef(null);
  const fuenteRef = useRef(null);     // nodo del audio del entrevistador
  const gananciaRef = useRef(null);
  const sonandoRef = useRef(false);   // esta hablando el entrevistador?
  const ocupadoRef = useRef(false);   // hay un turno en proceso?

  // Ref para que el callback del VAD siempre vea la ultima version de
  // responder sin tener que recrear el VAD en cada render.
  const responderRef = useRef(responder);
  responderRef.current = responder;

  const vozRef = useRef(vozSid);
  vozRef.current = vozSid;

  const [estado, setEstado] = useState('inactivo');
  const [error, setError] = useState(null);

  // ── Barge-in: callar al entrevistador cuando el candidato interrumpe ──
  const callarEntrevistador = useCallback(() => {
    const ctx = ctxRef.current;
    const fuente = fuenteRef.current;
    const ganancia = gananciaRef.current;
    if (!ctx || !fuente || !ganancia) return;

    // Rampa de 50 ms en vez de corte seco: un stop() inmediato produce un
    // chasquido audible bastante desagradable.
    const t = ctx.currentTime;
    ganancia.gain.cancelScheduledValues(t);
    ganancia.gain.setValueAtTime(ganancia.gain.value, t);
    ganancia.gain.linearRampToValueAtTime(0.0001, t + 0.05);
    try {
      fuente.stop(t + 0.06);
    } catch {
      // ya habia terminado por su cuenta
    }
    fuenteRef.current = null;
    sonandoRef.current = false;
  }, []);

  const reproducir = useCallback(async (arrayBuffer) => {
    const ctx = ctxRef.current;
    if (!ctx) return;

    const buffer = await ctx.decodeAudioData(arrayBuffer.slice(0));
    const fuente = ctx.createBufferSource();
    const ganancia = ctx.createGain();
    fuente.buffer = buffer;
    fuente.connect(ganancia).connect(ctx.destination);

    fuenteRef.current = fuente;
    gananciaRef.current = ganancia;
    sonandoRef.current = true;
    vadRef.current?.setOptions(ANTIECO);
    setEstado('hablando');

    await new Promise((resolver) => {
      fuente.onended = () => resolver();
      fuente.start();
    });

    sonandoRef.current = false;
    fuenteRef.current = null;
    vadRef.current?.setOptions(NORMAL);
    setEstado('escuchando');
  }, []);

  const procesarTurno = useCallback(async (muestras) => {
    // Si todavia estamos resolviendo el turno anterior, ignoramos este.
    if (ocupadoRef.current) return;

    // Segunda guarda contra la alucinacion: menos de 400 ms no es una
    // respuesta, es un carraspeo.
    if (muestras.length / 16000 < 0.4) return;

    ocupadoRef.current = true;
    try {
      setEstado('transcribiendo');

      // Los cinco argumentos son obligatorios: encodeWAV(muestras) a secas
      // produce un WAV float32 de 32 bits que el backend no acepta.
      const wav = utils.encodeWAV(muestras, 1, 16000, 1, 16);
      const blob = new Blob([wav], { type: 'audio/wav' });

      setEstado('pensando');
      const respuesta = await responderRef.current({ blob });
      if (!respuesta) {
        setEstado('escuchando');
        return;
      }

      setEstado('reproduciendo');
      await reproducir(respuesta);
    } catch (e) {
      setError(e?.message ?? String(e));
      setEstado('escuchando');
    } finally {
      ocupadoRef.current = false;
    }
  }, [reproducir]);

  /**
   * Debe llamarse DESDE UN CLIC del usuario. Ese gesto resuelve dos cosas a la
   * vez: dispara el permiso del microfono y desbloquea la politica de autoplay
   * (un AudioContext creado sin gesto previo nace suspendido).
   */
  const iniciar = useCallback(async () => {
    if (vadRef.current) return;

    try {
      setEstado('cargando');

      // Un solo AudioContext para capturar y reproducir: comparten reloj de
      // muestra, que es lo que hace manejable el barge-in.
      const ctx = new AudioContext();
      await ctx.resume();   // la biblioteca nunca lo llama por su cuenta
      ctxRef.current = ctx;

      const vad = await MicVAD.new({
        // 'v5' tiene el issue abierto #262: no recibe su ventana de contexto y
        // se degrada justo con voz baja. Un candidato nervioso habla bajo.
        model: 'legacy',
        startOnLoad: false,           // MicVAD.new arranca solo por omision
        baseAssetPath: RUTA_ASSETS,
        onnxWASMBasePath: RUTA_ASSETS,
        audioContext: ctx,
        ortConfig: (ort) => {
          ort.env.wasm.numThreads = 1;
          ort.env.logLevel = 'error';
        },
        redemptionMs: silencioMs,     // silencio que cierra el turno
        preSpeechPadMs: 500,          // se antepone al segmento: no corta la 1a silaba
        ...NORMAL,
        getStream: () => navigator.mediaDevices.getUserMedia({
          audio: {
            channelCount: 1,
            echoCancellation: true,
            noiseSuppression: true,
            autoGainControl: true,
          },
        }),
        // Por omision pause() apaga el microfono. En modo conversacion lo
        // queremos siempre vivo, o el barge-in seria imposible.
        pauseStream: async () => {},
        resumeStream: async (stream) => stream,

        onSpeechRealStart: () => {
          if (sonandoRef.current) callarEntrevistador();
        },
        onSpeechEnd: (muestras) => { void procesarTurno(muestras); },
        onVADMisfire: () => {},       // ruido corto: se descarta y no sale a la red
      });

      vadRef.current = vad;
      await vad.start();
      setEstado('escuchando');
    } catch (e) {
      setError(e?.message ?? String(e));
      setEstado('error');
    }
  }, [callarEntrevistador, procesarTurno, silencioMs]);

  const detener = useCallback(async () => {
    callarEntrevistador();
    const vad = vadRef.current;
    vadRef.current = null;
    await vad?.destroy();
    setEstado('inactivo');
  }, [callarEntrevistador]);

  useEffect(() => () => {
    const vad = vadRef.current;
    const ctx = ctxRef.current;
    vadRef.current = null;
    ctxRef.current = null;
    void vad?.destroy();
    void ctx?.close();
  }, []);

  return { estado, error, iniciar, detener, callarEntrevistador };
}

export default useConversacionVoz;
