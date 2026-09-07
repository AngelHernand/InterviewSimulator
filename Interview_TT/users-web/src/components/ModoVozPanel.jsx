import { useCallback, useState } from 'react';
import { Mic, MicOff, Loader2, Volume2, AlertCircle } from 'lucide-react';
import toast from 'react-hot-toast';
import vozService from '../services/vozService';
import interviewService from '../services/interviewService';
import useConversacionVoz from '../hooks/useConversacionVoz';

/**
 * Conversacion hablada continua. No hay boton de grabar: el microfono queda
 * abierto y el sistema detecta solo cuando el candidato empieza y termina de
 * hablar.
 *
 * El panel no maneja el historial: se lo entrega al padre por onTurno, para
 * que la conversacion hablada y la escrita compartan la misma lista de
 * mensajes y el candidato pueda alternar entre las dos.
 */
export default function ModoVozPanel({ sessionId, vozSid, onTurno, onFinalizada, activo, onActivoChange }) {
  const [ultimaCadencia, setUltimaCadencia] = useState(null);

  /**
   * Un turno completo: lo que dijo el candidato entra como WAV y sale el
   * audio de la respuesta del entrevistador.
   */
  const responder = useCallback(async ({ blob }) => {
    // 1) audio del candidato -> texto
    const t = await vozService.transcribir(blob, sessionId);
    if (!t?.success) {
      toast.error(t?.message || 'No se pudo transcribir');
      return null;
    }

    const texto = (t.data?.texto || '').trim();
    if (!texto) return null;   // el VAD dejo pasar algo que no era habla

    setUltimaCadencia(t.data?.cadencia ?? null);
    onTurno?.({ rol: 'candidato', contenido: texto, timestamp: new Date().toISOString() },
               t.data?.cadencia ?? null);

    // 2) texto -> respuesta del entrevistador
    const r = await interviewService.sendMessage(sessionId, texto);
    if (!r?.success) {
      toast.error(r?.message || 'El entrevistador no respondio');
      return null;
    }

    const respuesta = r.data?.contenido || '';
    onTurno?.(r.data);

    if (r.data?.entrevistaFinalizada) {
      // Se deja oir la despedida antes de avisar que termino.
      const wav = respuesta ? await vozService.sintetizar(respuesta, vozSid, sessionId) : null;
      onFinalizada?.();
      return wav;
    }

    if (!respuesta) return null;

    // 3) respuesta -> audio con la voz de ESTA sesion
    return await vozService.sintetizar(respuesta, vozSid, sessionId);
  }, [sessionId, vozSid, onTurno, onFinalizada]);

  const { estado, error, iniciar, detener } = useConversacionVoz({ vozSid, responder });

  const encender = async () => {
    await iniciar();
    onActivoChange?.(true);
  };

  const apagar = async () => {
    await detener();
    onActivoChange?.(false);
  };

  const LEYENDA = {
    inactivo: 'Modo voz apagado',
    cargando: 'Preparando microfono...',
    escuchando: 'Te escucho — habla cuando quieras',
    transcribiendo: 'Procesando lo que dijiste...',
    pensando: 'El entrevistador esta pensando...',
    reproduciendo: 'Respondiendo...',
    hablando: 'Hablando (puedes interrumpir)',
    error: 'Hubo un problema',
  };

  const escuchando = estado === 'escuchando';
  const trabajando = ['transcribiendo', 'pensando', 'reproduciendo', 'cargando'].includes(estado);
  const hablando = estado === 'hablando';

  return (
    <div className="rounded-lg border border-gray-200 bg-white p-4">
      <div className="flex items-center gap-3">
        {!activo ? (
          <button
            type="button"
            onClick={encender}
            className="flex items-center gap-2 rounded-md bg-blue-600 px-4 py-2 text-white hover:bg-blue-700"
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
          Puedes interrumpir al entrevistador: en cuanto empieces a hablar, se calla.
        </p>
      )}
    </div>
  );
}
