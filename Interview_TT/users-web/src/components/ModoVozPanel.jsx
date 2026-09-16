import { useCallback, useEffect, useState } from 'react';
import { Mic, MicOff, Loader2, Volume2, AlertCircle } from 'lucide-react';
import vozService from '../services/vozService';
import interviewService from '../services/interviewService';
import useConversacionVoz from '../hooks/useConversacionVoz';
import { servidorRechazoMensaje } from '../services/errores';

const nuevoIdLocal = () =>
  globalThis.crypto?.randomUUID?.() ?? `local-${Date.now()}-${Math.random().toString(36).slice(2)}`;

/**
 * La entrevista es solo por voz. No hay botón de grabar: el micrófono queda
 * abierto y el sistema detecta solo cuándo el candidato empieza y termina de
 * hablar.
 *
 * El navegador no deja abrir el micrófono ni reproducir audio sin un clic, así que
 * la entrevista arranca con el botón Comenzar. Con ese mismo gesto el entrevistador
 * dice en voz alta el saludo; al reanudar, repite la pregunta que quedó pendiente.
 *
 * El panel no guarda el historial: lo entrega al padre por onTurno, que lo muestra
 * como transcripción de la conversación.
 */
export default function ModoVozPanel({
  sessionId,
  vozSid,
  entrevistadorNombre,
  yaInicio = false,
  ocupado = false,
  esperandoRespuesta = false,
  obtenerPreguntaPendiente,
  activo,
  onActivoChange,
  bloqueado = false,
  finalizando = false,
  onOcupadoChange,
  onTurno,
  onRetirarMensaje,
  onResincronizar,
  onFinalizada,
}) {
  const [ultimaCadencia, setUltimaCadencia] = useState(null);

  // La persona se sorteo por sesion; los textos usan su nombre. Sin nombre solo
  // quedan las sesiones anteriores al sorteo, y el prompt de entonces era el de
  // una entrevistadora.
  const quien = entrevistadorNombre || 'La entrevistadora';
  const quienEnFrase = entrevistadorNombre || 'la entrevistadora';

  /**
   * Un turno completo: entra el WAV de lo que dijo el candidato y sale el audio
   * de la respuesta, y si con ella termino la entrevista.
   */
  const responder = useCallback(async ({ blob, signal, onFase, esperarDesbloqueo }) => {
    // 1) audio del candidato -> texto
    onFase('transcribiendo');
    const t = await vozService.transcribir(blob, sessionId, { signal });
    if (!t?.success) throw new Error(t?.message || 'No se pudo transcribir el audio.');

    const texto = (t.data?.texto || '').trim();
    if (!texto || signal.aborted) return null;   // el detector dejo pasar algo que no era habla

    setUltimaCadencia(t.data?.cadencia ?? null);
    const idLocal = nuevoIdLocal();
    onTurno?.({ rol: 'candidato', contenido: texto, timestamp: new Date().toISOString(), idLocal });

    // Si en ese instante el padre retiene los turnos, se espera a que los suelte:
    // dos envios a la vez sobre la misma sesion toman el mismo numero de orden.
    await esperarDesbloqueo?.();
    if (signal.aborted) {
      onRetirarMensaje?.(idLocal);
      return null;
    }

    // 2) texto -> respuesta del entrevistador
    onFase('pensando');
    let r;
    try {
      r = await interviewService.sendMessage(sessionId, texto);
    } catch (e) {
      if (servidorRechazoMensaje(e)) {
        // El servicio rechazo el mensaje: no lo guardo, o lo borro tras agotar sus
        // reintentos. Si la burbuja se quedara, la pantalla mostraria una respuesta
        // que el entrevistador no tiene.
        onRetirarMensaje?.(idLocal);
      } else {
        // Un 500, un 504 del proxy, la red o el tiempo agotado no dicen si el
        // servidor lo guardo: se relee el historial en vez de adivinar.
        onResincronizar?.();
      }
      throw e;
    }
    if (!r?.success) {
      onRetirarMensaje?.(idLocal);
      throw new Error(r?.message || `${quien} no pudo responder. Repite tu respuesta, por favor.`);
    }

    // La respuesta ya existe en el servidor: se muestra aunque la entrevista se
    // haya pausado entre tanto, para que la pantalla coincida con el historial.
    onTurno?.(r.data);

    const finalizada = Boolean(r.data?.entrevistaFinalizada);
    const respuesta = r.data?.contenido || '';
    if (signal.aborted || !respuesta) return { wav: null, finalizada };

    // 3) respuesta -> audio con la voz de ESTA sesion
    onFase('sintetizando');
    try {
      const wav = await vozService.sintetizar(respuesta, vozSid, sessionId, { signal });
      return { wav, finalizada };
    } catch (e) {
      // Si falla la voz de la despedida, la evaluacion tiene que arrancar igual.
      if (finalizada) return { wav: null, finalizada };
      throw e;
    }
  }, [sessionId, vozSid, quien, onTurno, onRetirarMensaje, onResincronizar]);

  const alFinalizar = useCallback(() => {
    onActivoChange?.(false);
    onFinalizada?.();
  }, [onActivoChange, onFinalizada]);

  const { estado, error, aviso, iniciar, detener, decir } = useConversacionVoz({
    responder,
    bloqueado,
    onOcupadoChange,
    onFinalizada: alFinalizar,
  });

  const comenzar = async () => {
    const ok = await iniciar();
    onActivoChange?.(ok);
    if (!ok) return;
    // Nada se lee en pantalla: el saludo, o la pregunta que quedó en el aire al
    // pausar o recargar, se dice en voz alta. Qué decir lo resuelve el padre con el
    // historial recién leído del servidor, no con el de cuando se pintó el botón:
    // si la página se recargó a mitad de un turno, la respuesta pudo llegar después.
    const pregunta = await obtenerPreguntaPendiente?.();
    if (pregunta) {
      await decir((signal) => vozService.sintetizar(pregunta, vozSid, sessionId, { signal }));
    }
  };

  const pausar = useCallback(async () => {
    await detener();
    onActivoChange?.(false);
  }, [detener, onActivoChange]);

  // Al pulsar Finalizar se apaga el microfono: durante la evaluacion no debe
  // abrirse ningun turno nuevo.
  useEffect(() => {
    if (finalizando && activo) void pausar();
  }, [finalizando, activo, pausar]);

  const LEYENDA = {
    inactivo: `La entrevista es por voz: ${quienEnFrase} te habla y tú respondes en voz alta. Si puedes, usa audífonos.`,
    cargando: 'Preparando micrófono...',
    escuchando: 'Te escucho — habla cuando quieras',
    transcribiendo: 'Procesando lo que dijiste...',
    pensando: `${quien} está pensando...`,
    sintetizando: `${quien} va a hablar...`,
    hablando: `${quien} está hablando — puedes interrumpir`,
    error: 'Hubo un problema',
  };

  // Pausada con una respuesta todavía en camino: no se deja reanudar hasta que
  // llegue, para que se diga en voz alta y no se conteste a ciegas.
  const terminandoDeResponder = !activo && ocupado;
  let leyenda = LEYENDA[estado] ?? estado;
  if (esperandoRespuesta) leyenda = `Esperando la respuesta de ${quienEnFrase} a tu último mensaje...`;
  else if (terminandoDeResponder) leyenda = `${quien} está terminando de responder; en un momento puedes reanudar.`;

  const escuchando = estado === 'escuchando' && !esperandoRespuesta;
  const trabajando = ['cargando', 'transcribiendo', 'pensando', 'sintetizando'].includes(estado)
    || esperandoRespuesta || terminandoDeResponder;
  const hablando = estado === 'hablando';

  return (
    <div className="rounded-lg border border-gray-200 bg-white p-4">
      <div className="flex flex-wrap items-center gap-3">
        {!activo ? (
          <button
            type="button"
            onClick={comenzar}
            disabled={estado === 'cargando' || finalizando || ocupado || esperandoRespuesta}
            className="flex items-center gap-2 rounded-md bg-blue-600 px-4 py-2 text-white hover:bg-blue-700 disabled:opacity-50"
          >
            <Mic className="h-4 w-4" />
            {yaInicio ? 'Reanudar entrevista' : 'Comenzar entrevista'}
          </button>
        ) : (
          <button
            type="button"
            onClick={pausar}
            className="flex items-center gap-2 rounded-md bg-gray-200 px-4 py-2 text-gray-700 hover:bg-gray-300"
          >
            <MicOff className="h-4 w-4" />
            Pausar entrevista
          </button>
        )}

        <div className="flex min-w-0 flex-1 items-center gap-2 text-sm">
          {trabajando && <Loader2 className="h-4 w-4 shrink-0 animate-spin text-blue-600" />}
          {hablando && <Volume2 className="h-4 w-4 shrink-0 text-blue-600" />}
          {escuchando && (
            <span className="relative flex h-3 w-3 shrink-0">
              <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-green-400 opacity-75" />
              <span className="relative inline-flex h-3 w-3 rounded-full bg-green-500" />
            </span>
          )}
          <span className={escuchando ? 'text-green-700' : 'text-gray-600'}>
            {leyenda}
          </span>
        </div>
      </div>

      {error && (
        <p className="mt-3 flex items-start gap-2 text-sm text-red-600">
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" />
          {error}
        </p>
      )}

      {aviso === 'voz-descartada' && (
        <p className="mt-2 text-xs text-amber-700">
          No envié lo que dijiste mientras {quienEnFrase} hablaba. Si era importante, dilo de nuevo.
        </p>
      )}

      {ultimaCadencia && (
        // Mediciones directas sobre los tiempos del habla, no inferencias
        // sobre el estado del candidato.
        <p className="mt-3 text-xs text-gray-500">
          Tu última intervención: {ultimaCadencia.palabras} palabras a{' '}
          {Math.round(ultimaCadencia.palabrasPorMinuto)} por minuto
          {ultimaCadencia.pausasLargas > 0 &&
            `, con ${ultimaCadencia.pausasLargas} pausa${ultimaCadencia.pausasLargas === 1 ? '' : 's'} larga${ultimaCadencia.pausasLargas === 1 ? '' : 's'}`}
        </p>
      )}

      {activo && (
        <p className="mt-2 text-xs text-gray-400">
          Cuando termines tu respuesta, haz una pausa de un par de segundos. Si empiezas a hablar
          mientras {quienEnFrase} habla, se calla para escucharte.
        </p>
      )}
    </div>
  );
}
