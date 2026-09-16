import { useState, useEffect, useRef, useCallback } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import toast from 'react-hot-toast';
import interviewService from '../services/interviewService';
import Spinner from '../components/UI/Spinner';
import ModoVozPanel from '../components/ModoVozPanel';
import { servidorRechazoMensaje } from '../services/errores';
import {
  Send,
  StopCircle,
  Clock,
  BrainCircuit,
  User,
  Bot,
} from 'lucide-react';

// Mismo tope que Interview:MaxCaracteresPorMensaje en el backend. No se usa
// maxLength en el cuadro de texto: el navegador cortaba en silencio un pegado
// largo y se enviaba la respuesta incompleta sin que el candidato lo notara.
const MAX_CARACTERES_MENSAJE = 15000;
const formatoNumero = (n) => n.toLocaleString('es-MX');

export default function InterviewChat() {
  const { sessionId } = useParams();
  const navigate = useNavigate();
  const messagesEndRef = useRef(null);
  const inputRef = useRef(null);

  const [messages, setMessages] = useState([]);
  const [input, setInput] = useState('');
  const [sending, setSending] = useState(false);
  const [ending, setEnding] = useState(false);
  const [sessionInfo, setSessionInfo] = useState(null);
  const [loading, setLoading] = useState(true);
  const [elapsed, setElapsed] = useState(0);
  const [modoVozActivo, setModoVozActivo] = useState(false);
  // true mientras un turno hablado tiene peticiones en vuelo (transcribir, LLM,
  // sintetizar). Mientras tanto no se puede escribir ni finalizar: dos envios a la
  // vez sobre la misma sesion toman el mismo numero de orden, y finalizar a mitad
  // deja la ultima respuesta fuera de la evaluacion.
  const [vozOcupada, setVozOcupada] = useState(false);

  // Copias sincronas del estado de envio. Los useState se actualizan en el
  // siguiente render; en esa ventana un Enter o un doble clic podian mandar dos
  // mensajes a la vez o finalizar dos veces.
  const sendingRef = useRef(false);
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

  // Auto-scroll
  useEffect(() => {
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [messages, sending]);

  const formatTime = (seconds) => {
    const m = Math.floor(seconds / 60);
    const s = seconds % 60;
    return `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  };

  const handleSend = async () => {
    const texto = input.trim();
    if (!texto || sendingRef.current || vozOcupadaRef.current || endingRef.current) return;
    if (texto.length > MAX_CARACTERES_MENSAJE) {
      // El texto se queda en el cuadro para que el candidato lo resuma
      toast.error(`Tu mensaje es demasiado largo: el máximo es de ${formatoNumero(MAX_CARACTERES_MENSAJE)} caracteres. Resúmelo y vuelve a enviarlo.`);
      return;
    }

    // Agregar mensaje del candidato inmediatamente
    const idLocal = `texto-${Date.now()}`;
    const msgCandidato = { rol: 'candidato', contenido: texto, timestamp: new Date().toISOString(), idLocal };
    setMessages((prev) => [...prev, msgCandidato]);
    setInput('');
    sendingRef.current = true;
    setSending(true);

    try {
      const result = await interviewService.sendMessage(sessionId, texto);
      if (result.success) {
        setMessages((prev) => [...prev, result.data]);

        // Si el modelo detectó despedida, auto-finalizar la entrevista
        if (result.data.entrevistaFinalizada) {
          sendingRef.current = false;
          setSending(false);
          await handleEnd();
          return;
        }
      } else {
        retirarMensaje(idLocal);
        toast.error(result.message || 'Error al enviar mensaje');
      }
    } catch (e) {
      // Si el servicio rechazo el mensaje, no quedo guardado; con cualquier otra
      // falla no se sabe si se guardo, y se relee el historial.
      if (servidorRechazoMensaje(e)) retirarMensaje(idLocal);
      else resincronizar();
      toast.error('Error de conexion');
    } finally {
      sendingRef.current = false;
      setSending(false);
      inputRef.current?.focus();
    }
  };

  const handleEnd = async ({ desdeVoz = false } = {}) => {
    if (endingRef.current) return;
    // Un clic manual no finaliza con un envio en vuelo: su respuesta quedaria fuera
    // de la evaluacion. El cierre automatico por voz ya espero a la despedida.
    if (!desdeVoz && (sendingRef.current || vozOcupadaRef.current)) return;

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

  const handleKeyDown = (e) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      handleSend();
    }
  };

  if (loading) {
    return (
      <div className="flex items-center justify-center" style={{ minHeight: 'calc(100vh - 60px)' }}>
        <Spinner size="lg" />
      </div>
    );
  }

  // Solo mostrar tiempo transcurrido, sin límite
  const mensajeExcedido = input.length > MAX_CARACTERES_MENSAJE;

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
            disabled={ending || sending || vozOcupada}
            className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-sm font-medium bg-red-50 text-red-600 hover:bg-red-100 transition-colors disabled:opacity-50"
          >
            {ending ? <Spinner size="sm" /> : <StopCircle size={14} />}
            Finalizar
          </button>
        </div>
      </div>

      {/* Separator */}
      <div className="shrink-0 h-0.5 bg-neutral-100" />

      {/* Messages */}
      <div className="flex-1 overflow-y-auto px-5 py-4 space-y-4">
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

        {/* Typing indicator */}
        {sending && (
          <div className="flex gap-3">
            <div className="shrink-0 flex items-center justify-center w-8 h-8 rounded-full bg-primary-100">
              <Bot size={14} className="text-primary-600" />
            </div>
            <div className="bg-white border border-neutral-200 rounded-xl px-4 py-3 shadow-sm">
              <div className="flex items-center gap-1.5">
                <span className="text-sm text-neutral-500">{sessionInfo?.entrevistadorNombre || 'El entrevistador'} está escribiendo</span>
                <span className="flex gap-0.5">
                  <span className="w-1.5 h-1.5 rounded-full bg-neutral-400 animate-bounce" style={{ animationDelay: '0ms' }} />
                  <span className="w-1.5 h-1.5 rounded-full bg-neutral-400 animate-bounce" style={{ animationDelay: '150ms' }} />
                  <span className="w-1.5 h-1.5 rounded-full bg-neutral-400 animate-bounce" style={{ animationDelay: '300ms' }} />
                </span>
              </div>
            </div>
          </div>
        )}

        <div ref={messagesEndRef} />
      </div>

      {/* Modo voz: conversacion continua, sin boton de grabar */}
      {sessionInfo?.vozSid != null && sessionInfo?.estado === 'EnCurso' && (
        <div className="shrink-0 border-t border-neutral-200 bg-neutral-50 px-5 py-3">
          <ModoVozPanel
            sessionId={sessionId}
            vozSid={sessionInfo.vozSid}
            entrevistadorNombre={sessionInfo.entrevistadorNombre}
            activo={modoVozActivo}
            onActivoChange={setModoVozActivo}
            bloqueado={sending}
            finalizando={ending}
            onOcupadoChange={alCambiarVozOcupada}
            onTurno={(mensaje) => setMessages((prev) => [...prev, mensaje])}
            onRetirarMensaje={retirarMensaje}
            onResincronizar={resincronizar}
            onFinalizada={() => handleEnd({ desdeVoz: true })}
          />
        </div>
      )}

      {/* Input */}
      <div className="shrink-0 border-t border-neutral-200 bg-white px-5 py-3">
        <div className="flex gap-3">
          <textarea
            ref={inputRef}
            value={input}
            onChange={(e) => setInput(e.target.value)}
            onKeyDown={handleKeyDown}
            placeholder="Escribe tu respuesta..."
            disabled={sending || ending || vozOcupada}
            rows={1}
            className="flex-1 resize-none rounded-lg border border-neutral-300 px-4 py-2.5 text-sm text-neutral-800 placeholder-neutral-400 focus:outline-none focus:ring-2 focus:ring-primary-500 focus:border-transparent disabled:opacity-50 disabled:bg-neutral-50"
            style={{ minHeight: 42, maxHeight: 120 }}
            onInput={(e) => {
              e.target.style.height = '42px';
              e.target.style.height = `${Math.min(e.target.scrollHeight, 120)}px`;
            }}
          />
          <button
            onClick={handleSend}
            disabled={!input.trim() || mensajeExcedido || sending || ending || vozOcupada}
            className="shrink-0 flex items-center justify-center w-10 h-10 rounded-lg bg-primary-600 text-white hover:bg-primary-700 transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
          >
            <Send size={16} />
          </button>
        </div>
        {mensajeExcedido && (
          <p className="mt-1.5 text-xs text-red-600">
            {formatoNumero(input.length)} / {formatoNumero(MAX_CARACTERES_MENSAJE)} caracteres: resume tu respuesta para poder enviarla.
          </p>
        )}
      </div>
    </div>
  );
}
