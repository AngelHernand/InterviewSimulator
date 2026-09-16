import { useCallback, useEffect, useRef, useState } from 'react';
import { MicVAD, utils } from '@ricky0123/vad-web';
import { mensajeDeError } from '../services/errores';

/**
 * Conversacion hablada continua: sin boton de grabar.
 *
 * El microfono queda abierto y Silero VAD decide, tramo a tramo, si hay voz.
 * Cada vez que el candidato calla, el detector entrega un segmento. El turno NO
 * se envia en ese momento: se espera una pausa extra de confirmacion, y si el
 * candidato retoma dentro de ella, el segmento nuevo se une al anterior y sale
 * todo junto. Asi una pausa para pensar no parte la respuesta en dos.
 *
 * EL VAD ES UNA GUARDA, NO UNA OPTIMIZACION. Whisper alucina texto cuando se le
 * entrega silencio (Koenecke et al., FAccT 2024). Con el detector delante el
 * silencio nunca sale del navegador: lo que no alcanza minSpeechMs dispara
 * onVADMisfire y se descarta sin salir a la red.
 */

// Los .onnx, .wasm y .mjs se sirven desde public/vad con ruta ABSOLUTA. El valor
// por omision del paquete es './', relativo al documento: con una ruta anidada
// serian 404 silenciosos y un "no available backend found" sin explicacion.
const RUTA_ASSETS = '/vad/';

// ── Tiempos del turno ───────────────────────────────────────────────────────
// Con el modelo legacy cada tramo dura 96 ms y los ms se redondean hacia abajo a
// tramos. Medido ejecutando el FrameProcessor instalado con probabilidades
// sinteticas: con redemptionMs de 700, una pausa de 1 s ya partia la respuesta en
// dos segmentos, y cada uno se mandaba como respuesta completa.
//
// SILENCIO_MS cierra cada segmento del detector (8 tramos = 768 ms).
// PAUSA_FIN_TURNO_MS es la espera adicional antes de dar el turno por terminado.
// Medido con el detector real: pausas de hasta ~1.8 s quedan en el mismo turno y
// a partir de ~1.9 s se parten. El precio es ~1.2 s mas de espera por turno. Una
// pausa mayor todavia parte la respuesta: el detector mide silencio, no
// intencion, y eso no tiene arreglo solo con VAD.
const SILENCIO_MS = 800;
const PAUSA_FIN_TURNO_MS = 1200;

// Si el AudioContext se suspende o se cierra, onended no llega nunca y el turno
// quedaria colgado. Pasada la duracion del audio mas este margen, la
// reproduccion se da por terminada de todos modos.
const MARGEN_SEGURIDAD_MS = 3000;

// El eco del altavoz puede seguir llegando al microfono unos cientos de ms
// despues de onended. Durante esta cola se mantienen los umbrales anti-eco.
const COLA_ANTIECO_MS = 300;

// Si el navegador suspende el audio y no se logra reanudar en este tiempo, se
// avisa: el detector corre sobre ese mismo contexto y quedaria sordo.
const ESPERA_REANUDAR_MS = 1500;

// Umbrales normales. minSpeechMs de 250 (2 tramos): con 400, un "si" o un "no"
// cortos se tomaban por ruido y el candidato quedaba esperando. Probado con el
// FrameProcessor instalado: "Si.", "No." y "Claro." pasan; ruido rosa, teclado y
// respiracion siguen sin disparar.
const NORMAL = {
  positiveSpeechThreshold: 0.5,
  negativeSpeechThreshold: 0.35,
  minSpeechMs: 250,
};

// Mientras habla el entrevistador se endurecen los umbrales: aunque se pida
// cancelacion de eco, algo del altavoz se cuela al microfono y el sistema no
// debe interrumpirse a si mismo. setOptions recalcula los tramos en caliente.
const ANTIECO = {
  positiveSpeechThreshold: 0.85,
  negativeSpeechThreshold: 0.7,
  minSpeechMs: 700,
};

// Tramos que se guardan antes de que arranque la voz, para que el texto en vivo no
// pierda la primera sílaba: 5 tramos de 96 ms, lo mismo que preSpeechPadMs.
const TRAMOS_PREVIOS = 5;

class Cancelado extends Error {}

// La respuesta hablada llega como una lista de frases, cada una con la función que
// pide su audio: { audios: [(signal) => Promise<ArrayBuffer>] }. Un { wav } suelto
// se acepta como una sola frase.
function audiosDe(resultado) {
  if (Array.isArray(resultado?.audios)) return resultado.audios;
  if (resultado?.wav) return [() => resultado.wav];
  return [];
}

function concatenar(partes) {
  if (partes.length === 1) return partes[0];
  const total = partes.reduce((n, parte) => n + parte.length, 0);
  const salida = new Float32Array(total);
  let desde = 0;
  for (const parte of partes) {
    salida.set(parte, desde);
    desde += parte.length;
  }
  return salida;
}

function textoDeInicio(e) {
  switch (e?.name) {
    case 'NotAllowedError':
    case 'SecurityError':
      return 'No se dio permiso para usar el micrófono. Actívalo desde el candado de la barra de direcciones y vuelve a intentar.';
    case 'NotFoundError':
    case 'OverconstrainedError':
      return 'No se encontró un micrófono conectado.';
    case 'NotReadableError':
      return 'El micrófono está ocupado por otra aplicación.';
    default:
      return e?.message ?? String(e);
  }
}

function textoDeError(e) {
  return e?.response ? mensajeDeError(e) : (e?.message ?? String(e));
}

/**
 * Toda la maquinaria mutable vive en este cierre, fuera del ciclo de render de
 * React. Asi los callbacks del detector, los temporizadores y las promesas de
 * reproduccion comparten el mismo estado sin cadenas de dependencias entre
 * useCallback. React solo recibe lo que se pinta: estado, error y aviso.
 *
 * La "epoca" es la defensa contra respuestas tardias: iniciar y liberar la
 * incrementan, y todo lo asincrono comprueba al volver de cada espera que sigue
 * siendo la suya. Si no lo es, abandona sin tocar nada.
 */
function crearMotor({ propsRef, setEstado, setError, setAviso }) {
  let epoca = 0;
  let desmontado = false;

  let vad = null;
  let ctx = null;
  let stream = null;

  let fuente = null;
  let ganancia = null;
  let terminarReproduccion = null;

  let sonando = false;
  let ocupado = false;     // hay un turno en curso: desde que se toma el audio hasta que termina de sonar
  let bloqueado = false;   // el padre retiene los turnos, por ejemplo mientras se envia texto
  let enSegmento = false;  // el detector tiene un segmento abierto: de onSpeechStart a su cierre
  let hablaConfirmada = false;  // ese segmento ya alcanzo minSpeechMs (RealStart): es voz, no eco
  let interrumpido = false;     // el candidato hablo encima de la respuesta en curso
  let respondiendo = false;     // ya sono una frase y faltan otras: el hueco sigue siendo respuesta
  // Cuantos pendientes habia cuando empezo a sonar la respuesta: lo dicho ANTES no la
  // contesta y se descarta; lo dicho despues (interrumpiendo) si es su respuesta.
  let pendientesAlSonar = null;

  // Peticiones de turno sin resolver. NO depende de la epoca: una llamada al LLM
  // que ya salio no se puede cancelar, y mientras siga pendiente la pagina no debe
  // permitir otro envio ni finalizar, aunque se haya apagado el microfono.
  let enVuelo = 0;
  // La despedida esta sonando: nadie debe escribir ni finalizar encima de ella.
  let retenerOcupado = false;

  let normalPendiente = false;
  let colaAntieco = null;
  let pausadoPorNavegador = false;

  let segmentos = [];   // lo que forma el turno actual
  let pendientes = [];  // voz que termino mientras habia otro turno en curso
  let previos = [];     // ultimos tramos antes de que empiece la voz (texto en vivo)
  let enEspera = [];    // tramos del segmento abierto que aun no se confirman como voz
  let temporizador = null;
  let control = null;   // AbortController de las peticiones del turno en vuelo

  const esperasSegmento = new Set();
  const esperasDesbloqueo = new Set();
  let dejarDeVigilar = null;

  const opcion = (nombre, porOmision) => propsRef.current?.[nombre] ?? porOmision;

  function sincronizarOcupado() {
    propsRef.current?.onOcupadoChange?.(enVuelo > 0 || retenerOcupado);
  }

  // Barge-in: rampa de 50 ms en vez de corte seco, que chasquea.
  function callarEntrevistador() {
    if (ctx && fuente && ganancia) {
      const t = ctx.currentTime;
      ganancia.gain.cancelScheduledValues(t);
      ganancia.gain.setValueAtTime(ganancia.gain.value, t);
      ganancia.gain.linearRampToValueAtTime(0.0001, t + 0.05);
      try {
        fuente.stop(t + 0.06);
      } catch {
        // ya habia terminado por su cuenta
      }
    }
    fuente = null;
    sonando = false;
    terminarReproduccion?.();
  }

  // ── Umbrales ──────────────────────────────────────────────────────────────
  // RealStart se dispara con igualdad EXACTA (speechFrameCount === minSpeechFrames)
  // y el cierre del segmento se evalua con los umbrales vigentes en ese momento.
  // Bajar a NORMAL con un segmento abierto convertia el eco de la cola del
  // entrevistador en un turno del candidato. Por eso no se cambia a mitad de un
  // segmento sin confirmar: se deja pendiente hasta que cierre. Si el segmento ya
  // disparo RealStart (el candidato interrumpio), bajar es seguro: el conteo de
  // tramos solo crece, asi que su cierre sera SpeechEnd con cualquier umbral.
  function aplicarUmbralesNormales() {
    if (!vad || sonando) return;
    if (enSegmento && !hablaConfirmada) {
      normalPendiente = true;
      return;
    }
    normalPendiente = false;
    vad.setOptions(NORMAL);
  }

  function aplicarNormalSiPendiente() {
    if (normalPendiente && !sonando && vad) {
      normalPendiente = false;
      vad.setOptions(NORMAL);
    }
  }

  // ── Texto en vivo ─────────────────────────────────────────────────────────
  // Solo sale audio que el detector ya confirmo como voz (RealStart). Si saliera
  // desde el primer tramo, el eco del entrevistador o una tos aparecerian un instante
  // en pantalla como si el candidato los hubiera dicho. El detector avisa del tramo
  // ANTES que del inicio o fin del segmento que ese tramo provoca.
  function alTramoProcesado(tramo) {
    if (!enSegmento) {
      previos.push(tramo);
      if (previos.length > TRAMOS_PREVIOS) previos.shift();
      return;
    }
    if (hablaConfirmada) propsRef.current?.onAudioEnVivo?.(tramo);
    else enEspera.push(tramo);
  }

  function soltarTramosEnEspera() {
    const tramos = enEspera;
    enEspera = [];
    for (const tramo of tramos) propsRef.current?.onAudioEnVivo?.(tramo);
  }

  // Lo que el candidato dijo mientras los turnos estaban retenidos ya no se va a enviar.
  // Con un segmento abierto no se avisa: borraria el principio de lo que esta diciendo,
  // que si se conserva.
  function avisarDescarteSiNoQuedaVoz() {
    if (segmentos.length === 0 && pendientes.length === 0 && !enSegmento) {
      propsRef.current?.onDescarteDeVoz?.();
    }
  }

  // ── Segmentos ─────────────────────────────────────────────────────────────
  function resolverEsperasSegmento(desenlace) {
    for (const resolver of esperasSegmento) resolver(desenlace);
    esperasSegmento.clear();
  }

  function esperarCierreDeSegmento() {
    if (!enSegmento) return Promise.resolve('sin-segmento');
    return new Promise((resolver) => esperasSegmento.add(resolver));
  }

  function cancelarEnvio() {
    if (temporizador) {
      clearTimeout(temporizador);
      temporizador = null;
    }
  }

  function programarEnvio() {
    cancelarEnvio();
    // Nunca con el candidato a media frase: al cerrar el segmento se reprograma.
    // Tampoco con una peticion anterior en vuelo: al resolverse se reprograma.
    if (!vad || enSegmento || ocupado || bloqueado || enVuelo > 0 || segmentos.length === 0) return;
    temporizador = setTimeout(() => {
      temporizador = null;
      void enviarTurno();
    }, opcion('pausaFinTurnoMs', PAUSA_FIN_TURNO_MS));
  }

  function recuperarPendientes() {
    if (pendientes.length > 0) {
      segmentos = segmentos.concat(pendientes);
      pendientes = [];
    }
  }

  function alTerminarSegmento(muestras) {
    // La voz que termina con un turno en curso no se tira: se guarda, y al
    // resolverse el turno se decide si continua la misma respuesta.
    if (ocupado || bloqueado) {
      pendientes.push(muestras);
      return;
    }
    segmentos.push(muestras);
    programarEnvio();
  }

  function esperarDesbloqueoPara(signal) {
    if (!bloqueado || signal?.aborted) return Promise.resolve();
    return new Promise((resolver) => {
      const listo = () => {
        esperasDesbloqueo.delete(listo);
        signal?.removeEventListener?.('abort', listo);
        resolver();
      };
      esperasDesbloqueo.add(listo);
      signal?.addEventListener?.('abort', listo, { once: true });
    });
  }

  // ── Reproduccion ──────────────────────────────────────────────────────────
  async function reproducir(datos, miEpoca, { esperarSilencio = false, hayMas = false } = {}) {
    const contexto = ctx;
    if (!contexto || miEpoca !== epoca) return false;

    // Si el detector tiene un segmento abierto, se espera a saber que era. Voz:
    // el candidato retomo la palabra y no se le encima la respuesta. Ruido (una
    // tos, el teclado): la respuesta suena normal. Con esperarSilencio (lo que el
    // entrevistador dice sin turno previo, como el saludo) solo se espera a que
    // calle: descartarlo dejaria al candidato sin oirlo nunca.
    const puedeSonar = async () => {
      while (enSegmento) {
        const desenlace = await esperarCierreDeSegmento();
        if (miEpoca !== epoca) return false;
        if (desenlace !== 'ruido' && !esperarSilencio) return false;
      }
      // Si el candidato de verdad empezo a hablar entre dos frases, lo que falta ya no se dice
      return miEpoca === epoca && ctx === contexto && !interrumpido;
    };

    if (!(await puedeSonar())) return false;

    let buffer;
    try {
      buffer = await contexto.decodeAudioData(datos.slice(0));
    } catch {
      return false;   // WAV vacio o corrupto: el texto ya esta en pantalla
    }
    if (!(await puedeSonar())) return false;

    const nodo = contexto.createBufferSource();
    const gan = contexto.createGain();
    nodo.buffer = buffer;
    nodo.connect(gan).connect(contexto.destination);

    fuente = nodo;
    ganancia = gan;
    sonando = true;
    if (pendientesAlSonar === null) {
      pendientesAlSonar = pendientes.length;
      // Lo dicho antes de que empiece a sonar se descartara al terminar (volverAEscuchar).
      // Para el texto en vivo se avisa justo aqui, en el borde: no hay segmento abierto
      // (puedeSonar espero a que cerrara), asi que lo que la vista previa acumulo desde
      // el ultimo corte es exactamente lo que se descarta, y lo que diga desde ahora
      // (interrumpiendo) empieza limpio y si se conserva.
      if (pendientes.length > 0 && segmentos.length === 0) propsRef.current?.onDescarteDeVoz?.();
    }
    clearTimeout(colaAntieco);
    colaAntieco = null;
    normalPendiente = false;
    vad?.setOptions(ANTIECO);
    setEstado('hablando');

    await new Promise((resolver) => {
      let hecho = false;
      let seguro = null;

      const alCambiarEstado = () => {
        if (contexto.state === 'suspended') contexto.resume().catch(() => {});
        else if (contexto.state === 'closed') terminar(true);
      };

      const terminar = (forzado) => {
        if (hecho) return;
        hecho = true;
        clearTimeout(seguro);
        contexto.removeEventListener?.('statechange', alCambiarEstado);
        if (terminarReproduccion === finNormal) terminarReproduccion = null;
        if (forzado) {
          // Salida por tiempo o por cierre: si el contexto se reanudara despues, el
          // nodo seguiria sonando encima del siguiente turno y ya sin anti-eco.
          try {
            nodo.stop();
          } catch {
            // ya no sonaba
          }
          try {
            nodo.disconnect();
          } catch {
            // ya desconectado
          }
        }
        resolver();
      };

      const finNormal = () => terminar(false);

      // onended no llega si el contexto se suspende o se cierra: sin estas dos
      // salidas el turno quedaba colgado y ni apagar el microfono lo arreglaba.
      seguro = setTimeout(
        () => terminar(true),
        (buffer.duration || 0) * 1000 + opcion('margenSeguridadMs', MARGEN_SEGURIDAD_MS),
      );
      contexto.addEventListener?.('statechange', alCambiarEstado);
      terminarReproduccion = finNormal;
      nodo.onended = finNormal;
      nodo.start();
    });

    if (fuente === nodo) fuente = null;
    sonando = false;
    // Con mas frases por decir, el hueco hasta la siguiente sigue siendo respuesta: se
    // quedan los umbrales anti-eco. Si bajaran a los normales, un "aja" corto en el
    // hueco cortaba la pregunta o se mandaba como respuesta a algo que no habia oido.
    if (miEpoca === epoca && !hayMas) programarColaAntieco();
    return true;
  }

  // El eco del altavoz sigue llegando unos cientos de ms despues de terminar: los
  // umbrales anti-eco se mantienen esa cola antes de volver a los normales.
  function programarColaAntieco() {
    clearTimeout(colaAntieco);
    colaAntieco = setTimeout(() => {
      colaAntieco = null;
      aplicarUmbralesNormales();
    }, opcion('colaAntiecoMs', COLA_ANTIECO_MS));
  }

  // ── Respuesta hablada por frases ──────────────────────────────────────────
  /**
   * Dice una respuesta partida en frases. Cada frase se pide al servidor en cuanto
   * termina de sintetizarse la anterior (el servidor las atiende de una en una), asi
   * que la siguiente suele estar lista antes de que acabe de sonar la actual. La
   * primera suena sin esperar a las demas: antes la respuesta se generaba completa
   * antes de decir nada (12 a 16 s medidos con respuestas de ~26 s de audio).
   *
   * Si el candidato interrumpe, o de verdad empieza a hablar entre dos frases, el
   * resto ya no se dice y se cancelan las sintesis pendientes. Un sonido corto en el
   * hueco ("aja") no alcanza: con los umbrales anti-eco es un falso disparo, se
   * espera a que termine y la frase siguiente se dice. Devuelve true si sono al
   * menos una frase.
   */
  async function decirFrases(obtenedores, miEpoca, miControl, { esperarSilencio = false } = {}) {
    pendientesAlSonar = null;
    interrumpido = false;
    respondiendo = false;
    if (obtenedores.length === 0) return false;

    const pedidos = [];
    let anterior = Promise.resolve();
    for (const obtener of obtenedores) {
      const pedido = anterior.then(() => (miControl.signal.aborted ? null : obtener(miControl.signal)));
      pedido.catch(() => {});   // el error se atiende al llegar a esa frase
      pedidos.push(pedido);
      anterior = pedido.catch(() => null);
    }

    setEstado('sintetizando');
    let sono = false;
    for (let i = 0; i < pedidos.length; i += 1) {
      let wav;
      try {
        wav = await pedidos[i];
      } catch (e) {
        if (miEpoca === epoca && !miControl.signal.aborted) setError(textoDeError(e));
        break;
      }
      if (miEpoca !== epoca || miControl.signal.aborted || !wav || interrumpido) break;

      // La primera frase espera a que el candidato calle solo si se pide (el saludo no
      // debe perderse; la respuesta a un turno no se le encima si retomo la palabra).
      // Las siguientes siempre esperan: si era voz de verdad, interrumpido las corta.
      const sonoFrase = await reproducir(wav, miEpoca, {
        esperarSilencio: i === 0 ? esperarSilencio : true,
        hayMas: i < pedidos.length - 1,
      });
      if (!sonoFrase) break;
      sono = true;
      respondiendo = true;
      if (interrumpido) break;
    }
    respondiendo = false;

    // Si la respuesta quedo a medias, la cola anti-eco no se programo al terminar la
    // ultima frase que sono: corre desde aqui.
    if (sono && miEpoca === epoca) programarColaAntieco();

    // Lo que falte por sintetizar ya no se va a decir: se libera al servidor.
    if (!miControl.signal.aborted) miControl.abort();
    return sono;
  }

  // ── Turnos ────────────────────────────────────────────────────────────────
  function notificarFinalizada() {
    // Al salir de la pagina no se dispara la evaluacion por una respuesta tardia.
    if (!desmontado) propsRef.current?.onFinalizada?.();
    retenerOcupado = false;
    sincronizarOcupado();
  }

  // La despedida llego despues de apagar el microfono. Si el candidato ya lo habia
  // vuelto a encender, se apaga antes de pedir la evaluacion: un "gracias" abriria
  // otro turno del LLM que queda fuera de ella.
  async function finalizarFueraDeTurno() {
    if (vad) {
      await liberar();
      setEstado('inactivo');
    }
    notificarFinalizada();
  }

  async function enviarTurno() {
    if (!vad || ocupado || bloqueado || enSegmento || enVuelo > 0 || segmentos.length === 0) return;

    const muestras = concatenar(segmentos);
    segmentos = [];
    // Lo que diga desde aqui es otro turno: el texto en vivo de este se congela.
    propsRef.current?.onFinDeTurno?.();

    const miEpoca = epoca;
    const miControl = new AbortController();
    control = miControl;
    ocupado = true;
    enVuelo += 1;
    sincronizarOcupado();
    setError(null);
    setAviso(null);

    let resultado = null;
    let falla = null;
    try {
      setEstado('transcribiendo');
      // Los cinco argumentos son obligatorios: encodeWAV(muestras) a secas
      // produce un WAV float32 que el backend no acepta.
      const wav = utils.encodeWAV(muestras, 1, 16000, 1, 16);
      const blob = new Blob([wav], { type: 'audio/wav' });
      const onFase = (fase) => {
        if (miEpoca === epoca) setEstado(fase);
      };
      const esperarDesbloqueo = () => esperarDesbloqueoPara(miControl.signal);
      resultado = await propsRef.current.responder({ blob, signal: miControl.signal, onFase, esperarDesbloqueo });
    } catch (e) {
      falla = e;
    } finally {
      enVuelo -= 1;
    }

    const finalizada = Boolean(resultado?.finalizada);
    if (finalizada) retenerOcupado = true;
    sincronizarOcupado();

    if (miEpoca !== epoca) {
      // Se apago el microfono a mitad del turno: la respuesta tardia no suena. Pero
      // si era la despedida, la entrevista ya termino en el servidor y hay que
      // pedir la evaluacion igual.
      if (finalizada) {
        await finalizarFueraDeTurno();
      } else if (vad && !ocupado) {
        // El microfono se volvio a encender con esta peticion en vuelo: lo que el
        // candidato dijo entre tanto quedo esperando y ahora sale.
        programarEnvio();
      }
      return;
    }

    if (falla && !miControl.signal.aborted) setError(textoDeError(falla));

    const sono = await decirFrases(audiosDe(resultado), miEpoca, miControl);
    if (control === miControl) control = null;
    if (miEpoca !== epoca) {
      if (finalizada) await finalizarFueraDeTurno();
      return;
    }

    ocupado = false;

    if (finalizada) {
      // La despedida ya sono. Se apaga el microfono ANTES de pedir la evaluacion:
      // si quedara abierto, un "gracias" abriria otro turno del LLM que se cobra y
      // queda fuera de la evaluacion.
      await liberar();
      setEstado('inactivo');
      notificarFinalizada();
      return;
    }

    volverAEscuchar(sono);
  }

  // Después de que el entrevistador habló (o lo intentó), el turno es del candidato.
  function volverAEscuchar(sono) {
    setEstado('escuchando');

    // Lo que el candidato termino de decir ANTES de que empezara a sonar la
    // respuesta no la contesta: pegarlo a la respuesta siguiente mezclaria dos
    // turnos distintos en un solo audio. Lo que dijo despues (interrumpiendo, o
    // entre dos frases) si es su respuesta y continua. Sin respuesta hablada de por
    // medio, todo continua la misma respuesta.
    const antes = sono ? Math.min(pendientesAlSonar ?? pendientes.length, pendientes.length) : 0;
    if (antes > 0) {
      pendientes = pendientes.slice(antes);
      setAviso('voz-descartada');   // el texto en vivo ya se descarto al empezar a sonar
    }
    recuperarPendientes();
    programarEnvio();
  }

  /**
   * El entrevistador habla sin que el candidato haya dicho nada antes: el saludo al
   * comenzar o la pregunta pendiente al reanudar. Recibe las frases como funciones
   * que piden su audio (o una sola funcion). Se comporta igual que la respuesta de
   * un turno: el candidato puede interrumpirla hablando, y lo que diga mientras el
   * audio se prepara sigue las mismas reglas. Devuelve true si llego a sonar.
   */
  async function decir(obtenerAudios) {
    if (!vad || ocupado) return false;
    const obtenedores = (Array.isArray(obtenerAudios) ? obtenerAudios : [obtenerAudios]).filter(Boolean);

    const miEpoca = epoca;
    const miControl = new AbortController();
    control = miControl;
    ocupado = true;
    setError(null);
    setAviso(null);

    const sono = await decirFrases(obtenedores, miEpoca, miControl, { esperarSilencio: true });
    if (control === miControl) control = null;
    if (miEpoca !== epoca) return sono;   // se pausó mientras hablaba o se preparaba

    ocupado = false;
    volverAEscuchar(sono);
    return sono;
  }

  // ── Ciclo de vida ─────────────────────────────────────────────────────────
  // destroy() de @ricky0123/vad-web 0.0.30 lanza si el microfono o el worklet no
  // llegaron a existir, y lo hace ANTES de liberar el modelo: tras cada arranque
  // fallido la sesion ONNX quedaba viva en la memoria WASM hasta recargar.
  async function soltarInstancia(instancia) {
    if (!instancia) return;
    let liberado = false;
    const estadoInicial = instancia.initializationState;
    if (estadoInicial === undefined || estadoInicial === 'initialized') {
      try {
        await instancia.destroy();
        liberado = true;
      } catch {
        // arranque incompleto
      }
    }
    if (!liberado) {
      try {
        await instancia.model?.release?.();
      } catch {
        // ya estaba liberado
      }
    }
  }

  // El detector corre sobre el mismo AudioContext. Si el navegador lo suspende
  // (al cambiar de dispositivo de audio, o en Safari al ocultar la pestana), el
  // detector queda sordo aunque la pantalla diga "escuchando".
  function vigilarContexto(contexto, miEpoca) {
    let temporizadorAviso = null;

    const intentar = () => {
      if (miEpoca !== epoca || contexto.state !== 'suspended') return;
      contexto.resume().catch(() => {});
      clearTimeout(temporizadorAviso);
      temporizadorAviso = setTimeout(() => {
        if (miEpoca === epoca && contexto.state === 'suspended') {
          pausadoPorNavegador = true;
          setError('El navegador pausó el audio del micrófono. Toca la página para reanudarlo; si sigue sin escucharte, pulsa Pausar entrevista y luego Reanudar entrevista.');
        }
      }, opcion('esperaReanudarMs', ESPERA_REANUDAR_MS));
    };

    const alCambiar = () => {
      if (miEpoca !== epoca) return;
      if (contexto.state === 'running' && pausadoPorNavegador) {
        pausadoPorNavegador = false;
        setError(null);
      }
      intentar();
    };

    contexto.addEventListener?.('statechange', alCambiar);
    document.addEventListener('visibilitychange', intentar);
    document.addEventListener('pointerdown', intentar);

    return () => {
      clearTimeout(temporizadorAviso);
      contexto.removeEventListener?.('statechange', alCambiar);
      document.removeEventListener('visibilitychange', intentar);
      document.removeEventListener('pointerdown', intentar);
    };
  }

  async function liberar() {
    epoca += 1;
    cancelarEnvio();
    clearTimeout(colaAntieco);
    colaAntieco = null;
    normalPendiente = false;
    pausadoPorNavegador = false;
    segmentos = [];
    pendientes = [];
    previos = [];
    enEspera = [];
    pendientesAlSonar = null;
    interrumpido = false;
    respondiendo = false;
    control?.abort();
    control = null;
    callarEntrevistador();
    resolverEsperasSegmento('liberado');
    dejarDeVigilar?.();
    dejarDeVigilar = null;

    const vadViejo = vad;
    const streamViejo = stream;
    const ctxViejo = ctx;
    vad = null;
    stream = null;
    ctx = null;
    ganancia = null;
    ocupado = false;
    enSegmento = false;
    hablaConfirmada = false;
    sincronizarOcupado();

    await soltarInstancia(vadViejo);
    // destroy() NO detiene las pistas: como el hook le pasa su propio
    // AudioContext, la biblioteca solo suelta lo que ella misma creo. Sin esto el
    // navegador seguia grabando despues de "Pausar entrevista".
    streamViejo?.getTracks().forEach((pista) => pista.stop());
    if (ctxViejo && ctxViejo.state !== 'closed') {
      try {
        await ctxViejo.close();
      } catch {
        // ya estaba cerrado
      }
    }
  }

  /**
   * Debe llamarse DESDE UN CLIC del usuario: ese gesto dispara el permiso del
   * microfono y desbloquea la politica de autoplay a la vez. Devuelve true si el
   * microfono quedo escuchando.
   */
  async function iniciar() {
    if (vad) return true;
    setError(null);
    setAviso(null);

    // Fuera de https o localhost el navegador no expone el microfono: por IP de la
    // LAN navigator.mediaDevices ni siquiera existe.
    if (typeof window === 'undefined' || !window.isSecureContext || !navigator.mediaDevices?.getUserMedia) {
      setError('La entrevista por voz necesita abrir la aplicación desde https o desde localhost. En una dirección http por IP el navegador no permite usar el micrófono.');
      setEstado('error');
      return false;
    }

    epoca += 1;
    const miEpoca = epoca;
    setEstado('cargando');

    let contexto = null;
    let instancia = null;
    let capturado = null;

    try {
      // Un solo AudioContext para capturar y reproducir: comparten reloj de
      // muestra, que es lo que hace manejable el barge-in.
      contexto = new AudioContext();
      await contexto.resume();   // la biblioteca nunca lo llama por su cuenta

      instancia = await MicVAD.new({
        // 'v5' tiene el issue abierto #262: no recibe su ventana de contexto y se
        // degrada justo con voz baja. Un candidato nervioso habla bajo.
        model: 'legacy',
        startOnLoad: false,
        baseAssetPath: RUTA_ASSETS,
        onnxWASMBasePath: RUTA_ASSETS,
        audioContext: contexto,
        ortConfig: (ort) => {
          ort.env.wasm.numThreads = 1;
          ort.env.logLevel = 'error';
        },
        redemptionMs: opcion('silencioMs', SILENCIO_MS),
        preSpeechPadMs: 500,             // se antepone al segmento: no corta la primera silaba
        submitUserSpeechOnPause: false,  // apagar nunca debe disparar un turno
        ...NORMAL,
        getStream: async () => {
          capturado = await navigator.mediaDevices.getUserMedia({
            audio: {
              channelCount: 1,
              echoCancellation: true,
              noiseSuppression: true,
              autoGainControl: true,
            },
          });
          return capturado;
        },
        // Por omision pause() apaga el microfono; en modo conversacion no se pausa
        // nunca. Las pistas se detienen a mano en liberar().
        pauseStream: async () => {},
        resumeStream: async (s) => s,

        onFrameProcessed: (_probabilidades, tramo) => {
          if (miEpoca !== epoca) return;
          alTramoProcesado(tramo);
        },
        onSpeechStart: () => {
          if (miEpoca !== epoca) return;
          enSegmento = true;
          hablaConfirmada = false;
          enEspera = previos;
          previos = [];
          cancelarEnvio();   // retomo: sigue siendo el mismo turno
        },
        onSpeechRealStart: () => {
          if (miEpoca !== epoca) return;
          hablaConfirmada = true;
          soltarTramosEnEspera();
          // Voz confirmada mientras suena la respuesta, o en el hueco entre dos de sus
          // frases: el candidato quiere hablar.
          if (sonando || respondiendo) interrumpido = true;
          if (sonando) callarEntrevistador();
          aplicarNormalSiPendiente();
        },
        onSpeechEnd: (muestras) => {
          if (miEpoca !== epoca) return;
          enSegmento = false;
          hablaConfirmada = false;
          enEspera = [];
          aplicarNormalSiPendiente();
          alTerminarSegmento(muestras);
          resolverEsperasSegmento('voz');
        },
        onVADMisfire: () => {
          if (miEpoca !== epoca) return;
          enSegmento = false;
          hablaConfirmada = false;
          enEspera = [];   // no era voz: nunca salio al texto en vivo
          aplicarNormalSiPendiente();
          programarEnvio();   // era ruido: el envio pendiente vuelve a correr
          resolverEsperasSegmento('ruido');
        },
      });
      if (miEpoca !== epoca) throw new Cancelado();

      await instancia.start();
      if (miEpoca !== epoca) throw new Cancelado();

      // Las referencias se asignan SOLO cuando todo arranco bien. Antes vad quedaba
      // apuntando a una instancia en error y el reintento no hacia nada.
      ctx = contexto;
      vad = instancia;
      stream = capturado;
      enSegmento = false;
      hablaConfirmada = false;
      normalPendiente = false;
      dejarDeVigilar = vigilarContexto(contexto, miEpoca);
      setEstado('escuchando');
      return true;
    } catch (e) {
      await soltarInstancia(instancia);
      capturado?.getTracks().forEach((pista) => pista.stop());
      if (contexto && contexto.state !== 'closed') {
        try {
          await contexto.close();
        } catch {
          // ya estaba cerrado
        }
      }
      if (miEpoca === epoca && !(e instanceof Cancelado)) {
        setError(textoDeInicio(e));
        setEstado('error');
      }
      return false;
    }
  }

  function alCambiarBloqueo(valor) {
    bloqueado = valor;
    if (valor) {
      cancelarEnvio();
      return;
    }
    for (const listo of [...esperasDesbloqueo]) listo();
    if (vad && !ocupado && (segmentos.length > 0 || pendientes.length > 0)) {
      // Se dijo mientras salia un mensaje escrito y llegaba su respuesta: no responde
      // a la pregunta nueva. Mismo criterio que tras una respuesta hablada.
      segmentos = [];
      pendientes = [];
      setAviso('voz-descartada');
      avisarDescarteSiNoQuedaVoz();
    }
  }

  function montar() {
    desmontado = false;
  }

  async function desmontar() {
    desmontado = true;
    await liberar();
  }

  return { iniciar, liberar, decir, alCambiarBloqueo, montar, desmontar };
}

/**
 * @param {object} opciones
 * @param {(datos: {blob: Blob, signal: AbortSignal, onFase: (fase: string) => void,
 *   esperarDesbloqueo: () => Promise<void>}) => Promise<{audios: Array<(signal: AbortSignal) => Promise<ArrayBuffer>>, finalizada?: boolean}|null>} opciones.responder
 *   recibe el WAV de lo que dijo el candidato y devuelve la respuesta en frases, cada una con la funcion que pide su audio
 * @param {() => void} [opciones.onFinalizada] tras la despedida, con el microfono ya apagado
 * @param {(ocupado: boolean) => void} [opciones.onOcupadoChange] true mientras hay peticiones en vuelo o suena la despedida
 * @param {boolean} [opciones.bloqueado] retiene los turnos, por ejemplo mientras se envia texto
 * @param {(tramo: Float32Array) => void} [opciones.onAudioEnVivo] cada tramo de voz ya confirmada, para el texto en vivo
 * @param {() => void} [opciones.onFinDeTurno] el turno se cerro y va a transcribirse: lo que siga es otro turno
 * @param {() => void} [opciones.onDescarteDeVoz] lo dicho desde el ultimo corte se descarto y no se enviara
 * @param {number} [opciones.silencioMs] silencio que cierra cada segmento del detector
 * @param {number} [opciones.pausaFinTurnoMs] espera extra antes de dar el turno por terminado
 * @param {number} [opciones.margenSeguridadMs] margen para no colgarse si el audio no termina
 * @param {number} [opciones.colaAntiecoMs] cuanto se mantiene el anti-eco tras terminar de sonar
 * @param {number} [opciones.esperaReanudarMs] cuanto se espera a que el navegador reanude el audio
 */
export function useConversacionVoz(opciones) {
  const [estado, setEstado] = useState('inactivo');
  const [error, setError] = useState(null);
  const [aviso, setAviso] = useState(null);
  const propsRef = useRef(opciones);
  const motorRef = useRef(null);

  // El motor se crea bajo demanda y solo desde efectos o manejadores de eventos,
  // nunca durante el render: asi el ref de las props no se lee mientras React pinta.
  const obtenerMotor = useCallback(() => {
    if (motorRef.current === null) {
      motorRef.current = crearMotor({ propsRef, setEstado, setError, setAviso });
    }
    return motorRef.current;
  }, []);

  useEffect(() => {
    propsRef.current = opciones;
  });

  const bloqueado = Boolean(opciones?.bloqueado);
  useEffect(() => {
    obtenerMotor().alCambiarBloqueo(bloqueado);
  }, [obtenerMotor, bloqueado]);

  // Al desmontar (por ejemplo al navegar a resultados) se suelta todo. montar()
  // deshace el desmontaje simulado de React StrictMode en desarrollo.
  useEffect(() => {
    const motor = obtenerMotor();
    motor.montar();
    return () => {
      void motor.desmontar();
    };
  }, [obtenerMotor]);

  const iniciar = useCallback(() => obtenerMotor().iniciar(), [obtenerMotor]);

  const detener = useCallback(async () => {
    await obtenerMotor().liberar();
    setEstado('inactivo');
  }, [obtenerMotor]);

  // obtenerAudio(signal) devuelve el WAV a decir; ver decir() en el motor.
  const decir = useCallback((obtenerAudio) => obtenerMotor().decir(obtenerAudio), [obtenerMotor]);

  return { estado, error, aviso, iniciar, detener, decir };
}

export default useConversacionVoz;
