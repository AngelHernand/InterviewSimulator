import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, act } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';

// Se monta la pagina REAL con el panel y el hook reales. Solo se reemplazan los
// servicios HTTP, el detector y el audio del navegador. La pausa de fin de turno
// es la real (1.2 s), por eso los tiempos de espera son holgados.
const vad = vi.hoisted(() => ({ opciones: null }));

vi.mock('@ricky0123/vad-web', () => ({
  MicVAD: {
    new: vi.fn(async (opciones) => {
      vad.opciones = opciones;
      const instancia = {
        initializationState: 'uninitialized',
        model: { release: vi.fn(async () => {}) },
        start: vi.fn(async () => {
          await opciones.getStream();
          instancia.initializationState = 'initialized';
        }),
        destroy: vi.fn(async () => {}),
        setOptions: vi.fn(),
      };
      return instancia;
    }),
  },
  utils: { encodeWAV: vi.fn((muestras) => new ArrayBuffer(44 + muestras.length * 2)) },
}));

const servicios = vi.hoisted(() => ({
  getSession: vi.fn(),
  sendMessage: vi.fn(),
  endInterview: vi.fn(),
  transcribir: vi.fn(),
  sintetizar: vi.fn(),
  ticketEnVivo: vi.fn(),
}));

vi.mock('../services/interviewService', () => ({
  default: {
    getSession: servicios.getSession,
    sendMessage: servicios.sendMessage,
    endInterview: servicios.endInterview,
  },
}));

vi.mock('../services/vozService', () => ({
  default: {
    transcribir: servicios.transcribir,
    sintetizar: servicios.sintetizar,
    ticketEnVivo: servicios.ticketEnVivo,
  },
}));

import InterviewChat from '../pages/InterviewChat';

const ESPERA = { timeout: 5000 };
const bitacora = [];
let microfono;
let finAutomatico = true;
let fuentes = [];

const ahora = () => new Date().toISOString();

const SESION = {
  estado: 'EnCurso',
  vozSid: 2,
  entrevistadorNombre: 'Daniela',
  entrevistadorGenero: 'Femenino',
  tipoEntrevista: 'mixta',
  nivel: 'Junior',
  fechaInicio: new Date().toISOString(),
  mensajes: [],
};

class ContextoFalso {
  constructor() {
    this.state = 'running';
    this.currentTime = 0;
    this.destination = {};
  }

  async resume() { this.state = 'running'; }

  async close() { this.state = 'closed'; }

  addEventListener() {}

  removeEventListener() {}

  async decodeAudioData() { return { duration: 0.02 }; }

  createGain() {
    return {
      gain: { value: 1, cancelScheduledValues() {}, setValueAtTime() {}, linearRampToValueAtTime() {} },
      connect: (destino) => destino,
    };
  }

  createBufferSource() {
    const fuente = {
      connect: (nodo) => nodo,
      disconnect: () => {},
      start: () => {
        bitacora.push('reproduce');
        if (finAutomatico) setTimeout(() => fuente.onended?.(), 5);
      },
      stop: () => {},
    };
    fuentes.push(fuente);
    return fuente;
  }
}

function diferido() {
  let resolver;
  const promesa = new Promise((r) => { resolver = r; });
  return { promesa, resolver };
}

const hablar = () => act(async () => { vad.opciones.onSpeechEnd(new Float32Array(16000)); });
const botonFinalizar = () => screen.getByRole('button', { name: /Finalizar/ });
const botonInicio = () => screen.getByRole('button', { name: /Comenzar entrevista|Reanudar entrevista/ });

async function renderizar(sesion = SESION) {
  servicios.getSession.mockResolvedValue({ success: true, data: sesion });
  render(
    <MemoryRouter initialEntries={['/interview/abc']}>
      <Routes>
        <Route path="/interview/:sessionId" element={<InterviewChat />} />
        <Route path="*" element={<div>RESULTADOS</div>} />
      </Routes>
    </MemoryRouter>,
  );
  await screen.findByRole('button', { name: /Comenzar entrevista|Reanudar entrevista/ });
}

async function montar(sesion = SESION) {
  await renderizar(sesion);
  await act(async () => { fireEvent.click(botonInicio()); });
  await waitFor(() => expect(screen.getByText(/Te escucho/)).toBeInTheDocument(), ESPERA);
}

beforeEach(() => {
  bitacora.length = 0;
  fuentes = [];
  finAutomatico = true;
  vad.opciones = null;
  for (const fn of Object.values(servicios)) fn.mockReset();

  globalThis.AudioContext = ContextoFalso;
  Element.prototype.scrollIntoView = () => {};
  const pista = { stop: vi.fn(() => bitacora.push('mic-apagado')) };
  microfono = { pista, stream: { getTracks: () => [pista] } };
  Object.defineProperty(window, 'isSecureContext', { configurable: true, value: true });
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: { getUserMedia: vi.fn(async () => microfono.stream) },
  });
});

describe('InterviewChat: la entrevista es solo por voz', () => {
  it('no hay cuadro de texto ni forma de escribir', async () => {
    await renderizar();

    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.queryByPlaceholderText(/Escribe/)).not.toBeInTheDocument();
    expect(botonInicio()).toHaveTextContent('Comenzar entrevista');
  });

  it('al comenzar, el entrevistador dice el saludo en voz alta y después escucha', async () => {
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const sesion = { ...SESION, mensajes: [{ rol: 'entrevistador', contenido: 'Hola, soy Daniela. Cuéntame de ti.', timestamp: ahora() }] };

    await montar(sesion);

    expect(servicios.sintetizar).toHaveBeenCalledWith(
      'Hola, soy Daniela. Cuéntame de ti.', 2, 'abc', expect.objectContaining({ signal: expect.any(AbortSignal) }),
    );
    expect(bitacora).toContain('reproduce');
    expect(screen.getByRole('button', { name: /Pausar entrevista/ })).toBeInTheDocument();
  });

  it('al reanudar una entrevista ya empezada, repite la pregunta pendiente', async () => {
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const sesion = {
      ...SESION,
      mensajes: [
        { rol: 'entrevistador', contenido: 'Hola, soy Daniela.', timestamp: ahora() },
        { rol: 'candidato', contenido: 'Hola, soy Roberto.', timestamp: ahora() },
        { rol: 'entrevistador', contenido: '¿Qué aprendiste de ese proyecto?', timestamp: ahora() },
      ],
    };

    await renderizar(sesion);
    expect(botonInicio()).toHaveTextContent('Reanudar entrevista');

    await act(async () => { fireEvent.click(botonInicio()); });
    await waitFor(() => expect(screen.getByText(/Te escucho/)).toBeInTheDocument(), ESPERA);

    expect(servicios.sintetizar).toHaveBeenCalledTimes(1);
    expect(servicios.sintetizar.mock.calls[0][0]).toBe('¿Qué aprendiste de ese proyecto?');
  });

  it('pausar y reanudar vuelve a decir la pregunta pendiente', async () => {
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const sesion = { ...SESION, mensajes: [{ rol: 'entrevistador', contenido: 'Hola, soy Daniela.', timestamp: ahora() }] };
    await montar(sesion);

    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /Pausar entrevista/ })); });
    expect(microfono.pista.stop).toHaveBeenCalled();

    await act(async () => { fireEvent.click(botonInicio()); });
    await waitFor(() => expect(servicios.sintetizar).toHaveBeenCalledTimes(2), ESPERA);
  });

  it('si se recargó a mitad de un turno, espera la respuesta del servidor, la dice y no manda lo dicho mientras', async () => {
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const enProceso = {
      ...SESION,
      mensajes: [
        { rol: 'entrevistador', contenido: 'Hola, soy Daniela.', timestamp: ahora() },
        { rol: 'candidato', contenido: 'Trabajé con React.', timestamp: ahora() },
      ],
    };
    const respondida = {
      ...enProceso,
      mensajes: [...enProceso.mensajes, { rol: 'entrevistador', contenido: '¿Qué fue lo más difícil?', timestamp: ahora() }],
    };
    await renderizar(enProceso);
    servicios.getSession
      .mockResolvedValueOnce({ success: true, data: enProceso })   // lectura al reanudar
      .mockResolvedValue({ success: true, data: respondida });     // la respuesta ya se guardó

    await act(async () => { fireEvent.click(botonInicio()); });
    await waitFor(() => expect(screen.getByText(/Esperando la respuesta de Daniela/)).toBeInTheDocument(), ESPERA);
    await hablar();   // habla mientras espera

    await waitFor(() => expect(servicios.sintetizar).toHaveBeenCalledWith('¿Qué fue lo más difícil?', 2, 'abc', expect.anything()), ESPERA);
    expect(screen.getByText('¿Qué fue lo más difícil?')).toBeInTheDocument();
    expect(servicios.transcribir).not.toHaveBeenCalled();
    expect(servicios.sendMessage).not.toHaveBeenCalled();
  });

  it('una sesión creada sin voz asignada usa una voz por omisión', async () => {
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const sesion = {
      ...SESION,
      vozSid: null,
      entrevistadorNombre: null,
      entrevistadorGenero: null,
      mensajes: [{ rol: 'entrevistador', contenido: 'Hola.', timestamp: ahora() }],
    };

    // Esas sesiones las conducía una entrevistadora: voz y textos en femenino
    await renderizar(sesion);
    expect(screen.getByText(/la entrevistadora te habla/)).toBeInTheDocument();
    await act(async () => { fireEvent.click(botonInicio()); });
    await waitFor(() => expect(servicios.sintetizar).toHaveBeenCalled(), ESPERA);

    expect(servicios.sintetizar.mock.calls[0][1]).toBe(0);
  });

  it('si no se puede sintetizar el saludo, lo avisa y sigue escuchando', async () => {
    servicios.sintetizar.mockRejectedValue(new Error('voz-api caído'));
    const sesion = { ...SESION, mensajes: [{ rol: 'entrevistador', contenido: 'Hola.', timestamp: ahora() }] };

    await montar(sesion);

    expect(screen.getByText('voz-api caído')).toBeInTheDocument();
  });
});

describe('InterviewChat: turnos hablados', () => {
  it('mientras un turno de voz esta en vuelo no se puede finalizar', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Trabajé con React', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    await montar();

    await hablar();
    await waitFor(() => expect(servicios.sendMessage).toHaveBeenCalled(), ESPERA);

    expect(botonFinalizar()).toBeDisabled();

    await act(async () => {
      llm.resolver({ success: true, data: { rol: 'entrevistador', contenido: 'Muy bien', entrevistaFinalizada: false } });
    });
    await waitFor(() => expect(botonFinalizar()).not.toBeDisabled(), ESPERA);
  });

  it('pausar con el LLM en vuelo mantiene bloqueado Finalizar hasta que responde', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'mi respuesta', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    await montar();

    await hablar();
    await waitFor(() => expect(servicios.sendMessage).toHaveBeenCalled(), ESPERA);

    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /Pausar entrevista/ })); });
    expect(botonFinalizar()).toBeDisabled();
    // Tampoco se puede reanudar hasta que llegue: si no, esa respuesta nunca se diría
    expect(botonInicio()).toBeDisabled();
    expect(screen.getByText(/Daniela está terminando de responder/)).toBeInTheDocument();

    await act(async () => {
      llm.resolver({ success: true, data: { rol: 'entrevistador', contenido: 'Bien', entrevistaFinalizada: false } });
    });
    await waitFor(() => expect(botonFinalizar()).not.toBeDisabled(), ESPERA);
    expect(botonInicio()).not.toBeDisabled();
  });

  it('lo que dice el candidato y lo que responde el entrevistador quedan como transcripción', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Trabajé con React', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({ success: true, data: { rol: 'entrevistador', contenido: 'Muy bien, sigamos.', entrevistaFinalizada: false } });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    await montar();

    await hablar();

    await waitFor(() => expect(screen.getByText('Muy bien, sigamos.')).toBeInTheDocument(), ESPERA);
    expect(screen.getByText('Trabajé con React')).toBeInTheDocument();
    expect(servicios.sintetizar).toHaveBeenCalledWith('Muy bien, sigamos.', 2, 'abc', expect.anything());
  });

  it('el entrevistador dice su respuesta frase por frase', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Trabajé con React', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({
      success: true,
      data: {
        rol: 'entrevistador',
        contenido: 'Muy bien, gracias por contarme eso con detalle. Ahora cuéntame cómo probaste ese servicio antes de liberarlo.',
        entrevistaFinalizada: false,
      },
    });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    await montar();

    await hablar();

    await waitFor(() => expect(bitacora.filter((x) => x === 'reproduce')).toHaveLength(2), ESPERA);
    expect(servicios.sintetizar.mock.calls.map((c) => c[0])).toEqual([
      'Muy bien, gracias por contarme eso con detalle.',
      'Ahora cuéntame cómo probaste ese servicio antes de liberarlo.',
    ]);
  });

  it('mientras transcribe muestra cuánto audio llegó y no deja a la vista la cadencia anterior', async () => {
    const transcripcion = diferido();
    servicios.transcribir
      .mockResolvedValueOnce({ success: true, data: { texto: 'Primera respuesta', cadencia: { palabras: 12, palabrasPorMinuto: 140, pausasLargas: 1 } } })
      .mockReturnValueOnce(transcripcion.promesa);
    servicios.sendMessage.mockResolvedValue({ success: true, data: { rol: 'entrevistador', contenido: 'Sigamos con la siguiente.', entrevistaFinalizada: false } });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    await montar();

    await hablar();
    await waitFor(() => expect(screen.getByText(/12 palabras a 140 por minuto, con 1 silencio de más de medio segundo/)).toBeInTheDocument(), ESPERA);
    await waitFor(() => expect(screen.getByText(/Te escucho/)).toBeInTheDocument(), ESPERA);

    await hablar();   // segundo turno, de 1 s de audio
    await waitFor(() => expect(screen.getByText(/Procesando lo que dijiste \(1 s de audio\)/)).toBeInTheDocument(), ESPERA);
    expect(screen.queryByText(/12 palabras a 140 por minuto/)).not.toBeInTheDocument();
  });

  it('si el servidor responde con error, la burbuja del candidato se retira y se muestra el motivo', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Mi respuesta perdida', cadencia: null } });
    servicios.sendMessage.mockRejectedValue(Object.assign(new Error('Request failed with status code 400'), {
      response: { status: 400, data: { success: false, message: 'El entrevistador tardó demasiado en responder. Por favor reenvía tu mensaje.' } },
    }));
    await montar();

    await hablar();

    await waitFor(() => expect(screen.getByText(/tardó demasiado en responder/)).toBeInTheDocument(), ESPERA);
    expect(screen.queryByText('Mi respuesta perdida')).not.toBeInTheDocument();
    expect(servicios.getSession).toHaveBeenCalledTimes(2);   // carga + lectura al comenzar
  });

  it('si se cae la red al pedir la respuesta, se relee el historial en vez de adivinar', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Una respuesta', cadencia: null } });
    servicios.sendMessage.mockRejectedValue(new Error('Network Error'));
    await montar();

    await hablar();

    await waitFor(() => expect(servicios.getSession).toHaveBeenCalledTimes(3), ESPERA);
  });

  it('si el proxy corta con 504, no retira la burbuja a ciegas: relee el historial', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Respuesta larga', cadencia: null } });
    servicios.sendMessage.mockRejectedValue(Object.assign(new Error('Request failed with status code 504'), {
      response: { status: 504, data: '<html>504 Gateway Time-out</html>' },
    }));
    await montar();

    await hablar();

    await waitFor(() => expect(servicios.getSession).toHaveBeenCalledTimes(3), ESPERA);
  });

  it('los textos del panel usan el nombre de quien entrevista', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'hola', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    await montar();

    await hablar();

    await waitFor(() => expect(screen.getByText('Daniela está pensando...')).toBeInTheDocument(), ESPERA);
  });
});

describe('InterviewChat: fin de la entrevista', () => {
  it('al despedirse por voz: suena la despedida, se apaga el microfono y luego se evalua', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Gracias por la entrevista', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({
      success: true,
      data: { rol: 'entrevistador', contenido: 'Gracias a ti, hasta luego', entrevistaFinalizada: true },
    });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    servicios.endInterview.mockImplementation(() => {
      bitacora.push('evaluar');
      return new Promise(() => {});
    });
    await montar();

    await hablar();
    await waitFor(() => expect(servicios.endInterview).toHaveBeenCalledTimes(1), ESPERA);

    expect(bitacora.indexOf('reproduce')).toBeGreaterThanOrEqual(0);
    expect(bitacora.indexOf('reproduce')).toBeLessThan(bitacora.indexOf('mic-apagado'));
    expect(bitacora.indexOf('mic-apagado')).toBeLessThan(bitacora.indexOf('evaluar'));

    // Un "gracias" durante la evaluacion ya no abre otro turno del LLM.
    await hablar();
    await act(async () => { await new Promise((r) => setTimeout(r, 1600)); });
    expect(servicios.sendMessage).toHaveBeenCalledTimes(1);
  });

  it('mientras suena la despedida no se puede finalizar encima', async () => {
    finAutomatico = false;
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Eso sería todo', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({
      success: true,
      data: { rol: 'entrevistador', contenido: 'Muchas gracias, hasta pronto', entrevistaFinalizada: true },
    });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    servicios.endInterview.mockImplementation(() => new Promise(() => {}));
    await montar();

    await hablar();
    await waitFor(() => expect(fuentes).toHaveLength(1), ESPERA);

    expect(botonFinalizar()).toBeDisabled();
    expect(servicios.endInterview).not.toHaveBeenCalled();

    await act(async () => { fuentes[0].onended(); });
    await waitFor(() => expect(servicios.endInterview).toHaveBeenCalledTimes(1), ESPERA);
  });

  it('si falla la voz de la despedida, la evaluacion arranca igual', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Eso es todo', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({
      success: true,
      data: { rol: 'entrevistador', contenido: 'Hasta luego', entrevistaFinalizada: true },
    });
    servicios.sintetizar.mockRejectedValue(new Error('Request failed with status code 400'));
    servicios.endInterview.mockImplementation(() => new Promise(() => {}));
    await montar();

    await hablar();

    await waitFor(() => expect(servicios.endInterview).toHaveBeenCalledTimes(1), ESPERA);
    expect(microfono.pista.stop).toHaveBeenCalled();
  });

  it('pulsar Finalizar con la entrevista en curso apaga el microfono', async () => {
    servicios.endInterview.mockImplementation(() => new Promise(() => {}));
    await montar();

    await act(async () => { fireEvent.click(botonFinalizar()); });

    await waitFor(() => expect(microfono.pista.stop).toHaveBeenCalled(), ESPERA);
    expect(servicios.endInterview).toHaveBeenCalledTimes(1);
  });
});

describe('InterviewChat: texto en vivo', () => {
  let sockets;

  class SocketFalso {
    static OPEN = 1;

    constructor(url) {
      this.url = url;
      this.readyState = 0;
      this.enviados = [];
      sockets.push(this);
    }

    send(datos) { this.enviados.push(datos); }

    close() { this.readyState = 3; }
  }

  const recibir = (socket, mensaje) => act(async () => { socket.onmessage({ data: JSON.stringify(mensaje) }); });

  beforeEach(() => {
    sockets = [];
    vi.stubGlobal('WebSocket', SocketFalso);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('muestra lo que dice mientras habla, lo congela al terminar y lo reemplaza la transcripción', async () => {
    servicios.ticketEnVivo.mockResolvedValue('tk');
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    const transcripcion = diferido();
    servicios.transcribir.mockReturnValue(transcripcion.promesa);
    servicios.sendMessage.mockResolvedValue({
      success: true,
      data: { rol: 'entrevistador', contenido: '¿Y qué fue lo más difícil?', timestamp: ahora() },
    });

    await montar();
    await waitFor(() => expect(sockets).toHaveLength(1), ESPERA);   // se conecta antes de que hable
    const socket = sockets[0];
    expect(socket.url).toMatch(/\/api\/voz\/vivo\?ticket=tk$/);
    await act(async () => {
      socket.readyState = SocketFalso.OPEN;
      socket.onopen();
    });

    await act(async () => {
      vad.opciones.onFrameProcessed({}, new Float32Array(1536));
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    expect(socket.enviados.length).toBeGreaterThan(0);

    await recibir(socket, { tipo: 'parcial', texto: 'Trabajé con  React' });
    expect(screen.getByTestId('texto-en-vivo-vivo')).toHaveTextContent('Trabajé con React');
    expect(screen.getByTestId('texto-en-vivo-vivo')).toHaveTextContent('Hablando...');

    // Termina de hablar: tras la pausa de fin de turno se transcribe y el texto se congela
    await hablar();
    await waitFor(() => expect(servicios.transcribir).toHaveBeenCalled(), ESPERA);
    expect(screen.getByTestId('texto-en-vivo-congelado')).toHaveTextContent('Trabajé con React');
    expect(screen.getByTestId('texto-en-vivo-congelado')).toHaveTextContent('Procesando...');
    expect(screen.queryByTestId('texto-en-vivo-vivo')).not.toBeInTheDocument();
    expect(socket.enviados.filter((d) => typeof d === 'string')).toEqual(['{"tipo":"reiniciar"}']);

    // Las últimas palabras que el servidor soltó al reiniciar completan el congelado
    await recibir(socket, { tipo: 'parcial', texto: 'Trabajé con React y Node' });
    expect(screen.getByTestId('texto-en-vivo-congelado')).toHaveTextContent('Trabajé con React y Node');

    await act(async () => {
      transcripcion.resolver({ success: true, data: { texto: 'Trabajé con React y Node.', cadencia: null } });
    });
    await waitFor(() => expect(screen.getByText('Trabajé con React y Node.')).toBeInTheDocument(), ESPERA);
    expect(screen.queryByTestId('texto-en-vivo-congelado')).not.toBeInTheDocument();

    // Pausar cierra la conexión
    await waitFor(() => expect(screen.getByText(/Te escucho/)).toBeInTheDocument(), ESPERA);
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /Pausar entrevista/ })); });
    expect(socket.readyState).toBe(3);
  });

  it('si la transcripción definitiva falla, la vista previa no se queda en "Procesando..."', async () => {
    servicios.ticketEnVivo.mockResolvedValue('tk');
    servicios.transcribir.mockRejectedValue(new Error('se cayó la red'));

    await montar();
    await waitFor(() => expect(sockets).toHaveLength(1), ESPERA);
    const socket = sockets[0];
    await act(async () => {
      socket.readyState = SocketFalso.OPEN;
      socket.onopen();
    });
    await act(async () => {
      vad.opciones.onFrameProcessed({}, new Float32Array(1536));
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    await recibir(socket, { tipo: 'parcial', texto: 'Trabajé con React' });
    await hablar();

    await waitFor(() => expect(screen.getByText('se cayó la red')).toBeInTheDocument(), ESPERA);
    expect(screen.queryByTestId('texto-en-vivo-congelado')).not.toBeInTheDocument();
    expect(servicios.sendMessage).not.toHaveBeenCalled();
  });

  it('si la transcripción en vivo no está disponible, la entrevista sigue igual', async () => {
    servicios.ticketEnVivo.mockRejectedValue(Object.assign(new Error('no'), { response: { status: 400 } }));
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Hola.', cadencia: null } });
    servicios.sendMessage.mockResolvedValue({ success: true, data: { rol: 'entrevistador', contenido: 'Hola, cuéntame.', timestamp: ahora() } });
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));

    await montar();
    await act(async () => {
      vad.opciones.onFrameProcessed({}, new Float32Array(1536));
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    await hablar();

    await waitFor(() => expect(screen.getByText('Hola, cuéntame.')).toBeInTheDocument(), ESPERA);
    expect(sockets).toHaveLength(0);
    expect(screen.queryByTestId(/texto-en-vivo/)).not.toBeInTheDocument();
  });
});
