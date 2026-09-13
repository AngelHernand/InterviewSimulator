import { useCallback, useEffect, useState } from 'react';
import { Mic, MicOff, Loader2, Volume2, AlertCircle } from 'lucide-react';
import vozService from '../services/vozService';
import interviewService from '../services/interviewService';
import useConversacionVoz from '../hooks/useConversacionVoz';
import { servidorRechazoMensaje } from '../services/errores';

const nuevoIdLocal = () =>
  globalThis.crypto?.randomUUID?.() ?? `local-${Date.now()}-${Math.random().toString(36).slice(2)}`;

/**
 * Conversacion hablada continua. No hay boton de grabar: el microfono queda
 * abierto y el sistema detecta solo cuando el candidato empieza y termina de
 * hablar.
 *
 * El panel no guarda el historial: lo entrega al padre por onTurno, para que la
 * conversacion hablada y la escrita compartan la misma lista de mensajes y el
 * candidato pueda alternar entre las dos.
 */
export default function ModoVozPanel({
  sessionId,
  vozSid,
  entrevistadorNombre,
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

  // La persona se sorteo por sesion; los textos usan su nombre en vez de un
  // "el entrevistador" fijo que contradecia a una entrevistadora.
  const quien = entrevistadorNombre || 'El entrevistador';
  const quienEnFrase = entrevistadorNombre || 'el entrevistador';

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

    // Si en ese instante sale un mensaje escrito, se espera a que termine: dos
    // envios a la vez sobre la misma sesion toman el mismo numero de orden.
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

    // La respuesta ya existe en el servidor: se muestra aunque el modo voz se
    // haya apagado entre tanto, para que la pantalla coincida con el historial.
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

  const { estado, error, aviso, iniciar, detener } = useConversacionVoz({
    responder,
    bloqueado,
    onOcupadoChange,
    onFinalizada: alFinalizar,
  });

  const encender = async () => {
    const ok = await iniciar();
    onActivoChange?.(ok);
  };

  const apagar = useCallback(async () => {
    await detener();
    onActivoChange?.(false);
  }, [detener, onActivoChange]);

  // Al pulsar Finalizar se apaga el microfono: durante la evaluacion no debe
  // abrirse ningun turno nuevo.
  useEffect(() => {
    if (finalizando && activo) void apagar();
  }, [finalizando, activo, apagar]);

  const LEYENDA = {
    inactivo: 'Modo voz apagado',
    cargando: 'Preparando micrófono...',
    escuchando: 'Te escucho — habla cuando quieras',
    transcribiendo: 'Procesando lo que dijiste...',
    pensando: `${quien} está pensando...`,
    sintetizando: `${quien} va a responder...`,
    hablando: `${quien} está hablando — puedes interrumpir`,
    error: 'Hubo un problema',
  };

  const escuchando = estado === 'escuchando';
  const trabajando = ['cargando', 'transcribiendo', 'pensando', 'sintetizando'].includes(estado);
  const hablando = estado === 'hablando';

  return (
    <div className="rounded-lg border border-gray-200 bg-white p-4">
      <div className="flex items-center gap-3">
        {!activo ? (
          <button
            type="button"
            onClick={encender}
            disabled={estado === 'cargando' || finalizando}
            className="flex items-center gap-2 rounded-md bg-blue-600 px-4 py-2 text-white hover:bg-blue-700 disabled:opacity-50"
          >
            <Mic className="h-4 w-4" />
            Conversar por voz
          </button>
        ) : (
          <button
            type="button"
            onClick={apagar}
            className="flex items-center gap-2 rounded-md bg-gray-200 px-4 py-2 text-gray-700 hover:bg-gray-300"
          >
            <MicOff className="h-4 w-4" />
            Apagar micrófono
          </button>
        )}

        <div className="flex items-center gap-2 text-sm">
          {trabajando && <Loader2 className="h-4 w-4 animate-spin text-blue-600" />}
          {hablando && <Volume2 className="h-4 w-4 text-blue-600" />}
          {escuchando && (
            <span className="relative flex h-3 w-3">
              <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-green-400 opacity-75" />
              <span className="relative inline-flex h-3 w-3 rounded-full bg-green-500" />
            </span>
          )}
          <span className={escuchando ? 'text-green-700' : 'text-gray-600'}>
            {LEYENDA[estado] ?? estado}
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
          No envié lo que dijiste mientras {quienEnFrase} respondía. Si era importante, dilo de nuevo.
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
          mientras {quienEnFrase} responde, se calla para escucharte.
        </p>
      )}
    </div>
  );
}
