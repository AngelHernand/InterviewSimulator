import { useState, useEffect, useRef, useCallback } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import toast from 'react-hot-toast';
import interviewService from '../services/interviewService';
import Spinner from '../components/UI/Spinner';
import ModoVozPanel from '../components/ModoVozPanel';
import {
  StopCircle,
  Clock,
  BrainCircuit,
  User,
  Bot,
} from 'lucide-react';

// Voz para sesiones creadas antes de que se sorteara una por entrevista. Esas las
// conducía una entrevistadora (el prompt de entonces decía "Eres una entrevistadora"),
// así que sin género guardado se usa una voz femenina. En el catálogo de Supertonic
// los sid 0 a 4 son voces femeninas y del 5 al 9 masculinas.
const vozPorOmision = (genero) => (genero === 'Masculino' ? 5 : 0);

// Si al reanudar lo último guardado es un mensaje del candidato, el servidor todavía
// lo está procesando: se vuelve a leer la sesión cada 2 s durante hasta 90 s.
const ESPERA_ENTRE_LECTURAS_MS = 2000;
const LECTURAS_MAXIMAS = 45;

const SIN_TEXTO_EN_VIVO = { vivo: '', congelado: '' };

/**
 * La entrevista es solo por voz: no hay cuadro de texto. Los mensajes en pantalla
 * son la transcripción de lo que se dijo.
 */
export default function InterviewChat() {
  const { sessionId } = useParams();
  const navigate = useNavigate();
  const messagesEndRef = useRef(null);
  // Si el candidato subió a releer la conversación, el texto en vivo no lo baja de
  // golpe cada medio segundo.
  const seguirAbajoRef = useRef(true);

  const [messages, setMessages] = useState([]);
  const [ending, setEnding] = useState(false);
  const [sessionInfo, setSessionInfo] = useState(null);
  const [loading, setLoading] = useState(true);
  const [elapsed, setElapsed] = useState(0);
  const [modoVozActivo, setModoVozActivo] = useState(false);
  // true mientras un turno hablado tiene peticiones en vuelo (transcribir, LLM,
  // sintetizar) o suena la despedida. Mientras tanto no se puede finalizar: la
  // última respuesta quedaría fuera de la evaluación.
  const [vozOcupada, setVozOcupada] = useState(false);
  // Al reanudar, esperando la respuesta a un mensaje que el servidor aún procesa.
  const [esperandoRespuesta, setEsperandoRespuesta] = useState(false);
  // Vista previa de lo que el candidato dice: lo que dice ahora (vivo) y lo del turno
  // que ya se envió mientras llega su transcripción definitiva (congelado).
  const [textoEnVivo, setTextoEnVivo] = useState(SIN_TEXTO_EN_VIVO);

  const mensajesRef = useRef(messages);
  const montadoRef = useRef(true);
  useEffect(() => {
    mensajesRef.current = messages;
  });
  useEffect(() => {
    montadoRef.current = true;
    return () => {
      montadoRef.current = false;
    };
  }, []);

  // Copias sincronas del estado. Los useState se actualizan en el siguiente
  // render; en esa ventana un doble clic podia finalizar dos veces.
  const vozOcupadaRef = useRef(false);
  const endingRef = useRef(false);

  const alCambiarVozOcupada = useCallback((valor) => {
    vozOcupadaRef.current = valor;
    setVozOcupada(valor);
  }, []);

  const retirarMensaje = useCallback((idLocal) => {
    setMessages((prev) => prev.filter((m) => m.idLocal !== idLocal));
  }, []);

  // Si un envio se quedo sin respuesta (red caida o tiempo agotado) no se sabe
  // si el servidor lo guardo: se vuelve a leer el historial en vez de adivinar.
  const resincronizar = useCallback(async () => {
    try {
      const result = await interviewService.getSession(sessionId);
      if (result.success) setMessages(result.data.mensajes || []);
    } catch {
      // se reintentara en la siguiente carga de la pagina
    }
  }, [sessionId]);

  // Lo que el entrevistador dijo al último y el candidato aún no contesta: el saludo
  // al empezar, o la pregunta pendiente al reanudar. Se decide con la sesión recién
  // leída del servidor, porque si la página se recargó a mitad de un turno la
  // respuesta pudo guardarse después de cargarla.
  const obtenerPreguntaPendiente = useCallback(async () => {
    const leer = async () => {
      try {
        const result = await interviewService.getSession(sessionId);
        if (result.success && montadoRef.current) {
          const mensajes = result.data.mensajes || [];
          setMessages(mensajes);
          return mensajes;
        }
      } catch {
        // sin red se usa lo que ya está en pantalla
      }
      return null;
    };

    let mensajes = (await leer()) ?? mensajesRef.current;
    let ultimo = mensajes[mensajes.length - 1];

    if (ultimo?.rol === 'candidato') {
      // Su último mensaje está guardado y todavía sin respuesta. Mientras llega no se
      // abre otro turno (tomaría el mismo número de orden) y lo que diga se descarta.
      setEsperandoRespuesta(true);
      try {
        for (let i = 0; i < LECTURAS_MAXIMAS && ultimo?.rol === 'candidato' && montadoRef.current; i++) {
          await new Promise((r) => setTimeout(r, ESPERA_ENTRE_LECTURAS_MS));
          mensajes = (await leer()) ?? mensajes;
          ultimo = mensajes[mensajes.length - 1];
        }
      } finally {
        if (montadoRef.current) setEsperandoRespuesta(false);
      }
      if (ultimo?.rol === 'candidato') {
        if (montadoRef.current) toast.error('No llegó la respuesta a tu último mensaje. Repítelo, por favor.');
        return null;
      }
    }

    return ultimo?.rol === 'entrevistador' ? ultimo.contenido : null;
  }, [sessionId]);

  // Cargar sesion existente
  useEffect(() => {
    const loadSession = async () => {
      try {
        const result = await interviewService.getSession(sessionId);
        if (result.success) {
          setSessionInfo(result.data);
          setMessages(result.data.mensajes || []);

          if (result.data.estado !== 'EnCurso') {
            navigate(`/interview/${sessionId}/results`, { replace: true });
            return;
          }
        } else {
          toast.error('No se pudo cargar la entrevista');
          navigate('/interview', { replace: true });
        }
      } catch {
        toast.error('Error al cargar la entrevista');
        navigate('/interview', { replace: true });
      } finally {
        setLoading(false);
      }
    };

    loadSession();
  }, [sessionId, navigate]);

  // Temporizador
  useEffect(() => {
    if (!sessionInfo || sessionInfo.estado !== 'EnCurso') return;

    const startTime = new Date(sessionInfo.fechaInicio).getTime();
    const interval = setInterval(() => {
      setElapsed(Math.floor((Date.now() - startTime) / 1000));
    }, 1000);

    return () => clearInterval(interval);
  }, [sessionInfo]);

  // Auto-scroll: con cada mensaje siempre; con el texto en vivo solo si ya estaba abajo.
  useEffect(() => {
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [messages]);
  useEffect(() => {
    if (seguirAbajoRef.current) messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [textoEnVivo]);

  const alDesplazar = (e) => {
    const caja = e.currentTarget;
    seguirAbajoRef.current = caja.scrollHeight - caja.scrollTop - caja.clientHeight < 120;
  };

  const formatTime = (seconds) => {
    const m = Math.floor(seconds / 60);
    const s = seconds % 60;
    return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  };

  const handleEnd = async ({ desdeVoz = false } = {}) => {
    if (endingRef.current) return;
    // Un clic manual no finaliza con un turno en vuelo: su respuesta quedaria fuera
    // de la evaluacion. El cierre automatico por voz ya espero a la despedida.
    if (!desdeVoz && vozOcupadaRef.current) return;

    endingRef.current = true;
    setEnding(true);

    try {
      const result = await interviewService.endInterview(sessionId);
      if (result.success) {
        toast.success('Entrevista finalizada');
        navigate(`/interview/${sessionId}/results`, { state: { evaluation: result.data } });
      } else {
        toast.error(result.message || 'Error al finalizar');
        endingRef.current = false;
        setEnding(false);
      }
    } catch {
      toast.error('Error al finalizar la entrevista');
      endingRef.current = false;
      setEnding(false);
    }
  };

  if (loading) {
    return (
      <div className="flex items-center justify-center" style={{ minHeight: 'calc(100vh - 60px)' }}>
        <Spinner size="lg" />
      </div>
    );
  }

  const yaInicio = messages.some((m) => m.rol === 'candidato');

  return (
    <div className="flex flex-col" style={{ height: 'calc(100vh - 56px)' }}>
      {/* Header */}
      <div className="shrink-0 flex items-center justify-between px-5 py-3 border-b border-neutral-200 bg-white">
        <div className="flex items-center gap-3">
          <div className="flex items-center justify-center w-9 h-9 rounded-lg bg-primary-100">
            <BrainCircuit size={18} className="text-primary-600" />
          </div>
          <div>
            <p className="text-sm font-semibold text-neutral-900">
              Entrevista {sessionInfo?.tipoEntrevista}
              {sessionInfo?.tecnologia && ` - ${sessionInfo.tecnologia}`}
            </p>
            <p className="text-[11px] text-neutral-500">
              Nivel {sessionInfo?.nivel}
              {sessionInfo?.entrevistadorNombre && ` · te entrevista ${sessionInfo.entrevistadorNombre}`}
            </p>
          </div>
        </div>

        <div className="flex items-center gap-4">
          {/* Timer */}
          <div className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-sm font-mono font-medium bg-neutral-100 text-neutral-600">
            <Clock size={14} />
            {formatTime(elapsed)}
          </div>

          {/* End button */}
          <button
            onClick={() => handleEnd()}
            disabled={ending || vozOcupada}
            className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-sm font-medium bg-red-50 text-red-600 hover:bg-red-100 transition-colors disabled:opacity-50"
          >
            {ending ? <Spinner size="sm" /> : <StopCircle size={14} />}
            Finalizar
          </button>
        </div>
      </div>

      {/* Separator */}
      <div className="shrink-0 h-0.5 bg-neutral-100" />

      {/* Transcripción */}
      <div className="flex-1 overflow-y-auto px-5 py-4 space-y-4" onScroll={alDesplazar}>
        {messages.map((msg, idx) => (
          <div
            key={idx}
            className={`flex gap-3 ${msg.rol === 'candidato' ? 'flex-row-reverse' : ''}`}
          >
            {/* Avatar */}
            <div className={`shrink-0 flex items-center justify-center w-8 h-8 rounded-full ${
              msg.rol === 'candidato'
                ? 'bg-accent-100'
                : 'bg-primary-100'
            }`}>
              {msg.rol === 'candidato'
                ? <User size={14} className="text-accent-600" />
                : <Bot size={14} className="text-primary-600" />
              }
            </div>

            {/* Bubble */}
            <div className={`max-w-[75%] rounded-xl px-4 py-3 ${
              msg.rol === 'candidato'
                ? 'bg-accent-50 border border-accent-200'
                : 'bg-white border border-neutral-200 shadow-sm'
            }`}>
              <p className="text-sm text-neutral-800 whitespace-pre-wrap">{msg.contenido}</p>
              <p className="text-[10px] text-neutral-400 mt-1.5">
                {msg.timestamp && new Date(msg.timestamp).toLocaleTimeString('es', { hour: '2-digit', minute: '2-digit' })}
              </p>
            </div>
          </div>
        ))}

        {/* Lo que el candidato va diciendo. No es la transcripción que se guarda: esa
            llega al terminar el turno y reemplaza a esta vista previa. */}
        {[
          { clave: 'congelado', texto: textoEnVivo.congelado, etiqueta: 'Procesando...' },
          { clave: 'vivo', texto: textoEnVivo.vivo, etiqueta: 'Hablando...' },
        ].filter((b) => b.texto).map((b) => (
          <div key={`en-vivo-${b.clave}`} data-testid={`texto-en-vivo-${b.clave}`} className="flex gap-3 flex-row-reverse">
            <div className="shrink-0 flex items-center justify-center w-8 h-8 rounded-full bg-accent-100 opacity-60">
              <User size={14} className="text-accent-600" />
            </div>
            <div className="max-w-[75%] rounded-xl px-4 py-3 border border-dashed border-accent-200 bg-white">
              <p className="text-sm text-neutral-500 whitespace-pre-wrap">{b.texto}</p>
              <p className="text-[10px] text-neutral-400 mt-1.5">{b.etiqueta}</p>
            </div>
          </div>
        ))}

        <div ref={messagesEndRef} />
      </div>

      {/* Conversación por voz: continua, sin botón de grabar */}
      {sessionInfo?.estado === 'EnCurso' && (
        <div className="shrink-0 border-t border-neutral-200 bg-neutral-50 px-5 py-3">
          <ModoVozPanel
            sessionId={sessionId}
            vozSid={sessionInfo.vozSid ?? vozPorOmision(sessionInfo.entrevistadorGenero)}
            entrevistadorNombre={sessionInfo.entrevistadorNombre}
            yaInicio={yaInicio}
            obtenerPreguntaPendiente={obtenerPreguntaPendiente}
            ocupado={vozOcupada}
            esperandoRespuesta={esperandoRespuesta}
            bloqueado={esperandoRespuesta}
            activo={modoVozActivo}
            onActivoChange={setModoVozActivo}
            finalizando={ending}
            onOcupadoChange={alCambiarVozOcupada}
            onTurno={(mensaje) => setMessages((prev) => [...prev, mensaje])}
            onRetirarMensaje={retirarMensaje}
            onResincronizar={resincronizar}
            onFinalizada={() => handleEnd({ desdeVoz: true })}
            onTextoEnVivo={setTextoEnVivo}
          />
        </div>
      )}
    </div>
  );
}
