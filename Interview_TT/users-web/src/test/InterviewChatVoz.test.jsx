import { describe, it, expect, vi, beforeEach } from 'vitest';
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
  },
}));

import InterviewChat from '../pages/InterviewChat';

const ESPERA = { timeout: 5000 };
const bitacora = [];
let microfono;
let finAutomatico = true;
let fuentes = [];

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
const cuadroDeTexto = () => screen.getByPlaceholderText('Escribe tu respuesta...');
const botonFinalizar = () => screen.getByRole('button', { name: /Finalizar/ });

async function renderizar() {
  render(
    <MemoryRouter initialEntries={['/interview/abc']}>
      <Routes>
        <Route path="/interview/:sessionId" element={<InterviewChat />} />
        <Route path="*" element={<div>RESULTADOS</div>} />
      </Routes>
    </MemoryRouter>,
  );
  await screen.findByText('Conversar por voz');
}

async function montar() {
  await renderizar();
  await act(async () => { fireEvent.click(screen.getByText('Conversar por voz')); });
  await waitFor(() => expect(screen.getByText(/Te escucho/)).toBeInTheDocument());
}

beforeEach(() => {
  bitacora.length = 0;
  fuentes = [];
  finAutomatico = true;
  vad.opciones = null;
  for (const fn of Object.values(servicios)) fn.mockReset();
  servicios.getSession.mockResolvedValue({ success: true, data: SESION });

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

describe('InterviewChat con modo voz', () => {
  it('mientras un turno de voz esta en vuelo no se puede escribir ni finalizar', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Trabajé con React', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    servicios.sintetizar.mockResolvedValue(new ArrayBuffer(8));
    await montar();

    await hablar();
    await waitFor(() => expect(servicios.sendMessage).toHaveBeenCalled(), ESPERA);

    expect(cuadroDeTexto()).toBeDisabled();
    expect(botonFinalizar()).toBeDisabled();

    await act(async () => {
      llm.resolver({ success: true, data: { rol: 'entrevistador', contenido: 'Muy bien', entrevistaFinalizada: false } });
    });
    await waitFor(() => expect(cuadroDeTexto()).not.toBeDisabled(), ESPERA);
    expect(botonFinalizar()).not.toBeDisabled();
  });

  it('apagar el microfono con el LLM en vuelo mantiene bloqueados el texto y Finalizar', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'mi respuesta', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    await montar();

    await hablar();
    await waitFor(() => expect(servicios.sendMessage).toHaveBeenCalled(), ESPERA);

    await act(async () => { fireEvent.click(screen.getByText('Apagar micrófono')); });
    expect(cuadroDeTexto()).toBeDisabled();
    expect(botonFinalizar()).toBeDisabled();

    await act(async () => {
      llm.resolver({ success: true, data: { rol: 'entrevistador', contenido: 'Bien', entrevistaFinalizada: false } });
    });
    await waitFor(() => expect(cuadroDeTexto()).not.toBeDisabled(), ESPERA);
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
    expect(servicios.getSession).toHaveBeenCalledTimes(1);
  });

  it('si se cae la red al pedir la respuesta, se relee el historial en vez de adivinar', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Una respuesta', cadencia: null } });
    servicios.sendMessage.mockRejectedValue(new Error('Network Error'));
    await montar();

    await hablar();

    await waitFor(() => expect(servicios.getSession).toHaveBeenCalledTimes(2), ESPERA);
  });

  it('si el proxy corta con 504, no retira la burbuja a ciegas: relee el historial', async () => {
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'Respuesta larga', cadencia: null } });
    servicios.sendMessage.mockRejectedValue(Object.assign(new Error('Request failed with status code 504'), {
      response: { status: 504, data: '<html>504 Gateway Time-out</html>' },
    }));
    await montar();

    await hablar();

    await waitFor(() => expect(servicios.getSession).toHaveBeenCalledTimes(2), ESPERA);
  });

  it('en el chat escrito, un mensaje que el servidor rechaza se retira de la pantalla', async () => {
    let rechazar;
    servicios.sendMessage.mockReturnValue(new Promise((_, r) => { rechazar = r; }));
    await renderizar();

    fireEvent.change(cuadroDeTexto(), { target: { value: 'mi mensaje escrito' } });
    await act(async () => { fireEvent.keyDown(cuadroDeTexto(), { key: 'Enter' }); });
    expect(screen.getByText('mi mensaje escrito')).toBeInTheDocument();

    await act(async () => {
      rechazar(Object.assign(new Error('Request failed with status code 400'), {
        response: { status: 400, data: { success: false, message: 'Se alcanzó el límite de mensajes' } },
      }));
    });

    await waitFor(() => expect(screen.queryByText('mi mensaje escrito')).not.toBeInTheDocument());
    expect(servicios.getSession).toHaveBeenCalledTimes(1);
  });

  it('los textos del panel usan el nombre de quien entrevista', async () => {
    const llm = diferido();
    servicios.transcribir.mockResolvedValue({ success: true, data: { texto: 'hola', cadencia: null } });
    servicios.sendMessage.mockReturnValue(llm.promesa);
    await montar();

    await hablar();

    await waitFor(() => expect(screen.getByText('Daniela está pensando...')).toBeInTheDocument(), ESPERA);
  });

  it('un mensaje escrito de más de 15000 caracteres no se corta ni se envía: avisa y el texto se queda', async () => {
    await renderizar();
    const largo = 'a'.repeat(15001);

    fireEvent.change(cuadroDeTexto(), { target: { value: largo } });
    expect(cuadroDeTexto()).not.toHaveAttribute('maxLength');
    expect(screen.getByText(/15,001 \/ 15,000 caracteres/)).toBeInTheDocument();

    await act(async () => { fireEvent.keyDown(cuadroDeTexto(), { key: 'Enter' }); });
    expect(servicios.sendMessage).not.toHaveBeenCalled();
    expect(cuadroDeTexto()).toHaveValue(largo);

    // Al resumirlo por debajo del tope el aviso desaparece
    fireEvent.change(cuadroDeTexto(), { target: { value: 'a'.repeat(15000) } });
    expect(screen.queryByText(/caracteres: resume tu respuesta/)).not.toBeInTheDocument();
  });

  it('el indicador de escritura tambien usa el nombre de quien entrevista', async () => {
    const llm = diferido();
    servicios.sendMessage.mockReturnValue(llm.promesa);
    await renderizar();

    fireEvent.change(cuadroDeTexto(), { target: { value: 'hola' } });
    await act(async () => { fireEvent.keyDown(cuadroDeTexto(), { key: 'Enter' }); });

    await waitFor(() => expect(screen.getByText('Daniela está escribiendo')).toBeInTheDocument());
  });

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

  it('mientras suena la despedida no se puede escribir ni finalizar encima', async () => {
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

    expect(cuadroDeTexto()).toBeDisabled();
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

  it('pulsar Finalizar con el modo voz encendido apaga el microfono', async () => {
    servicios.endInterview.mockImplementation(() => new Promise(() => {}));
    await montar();

    await act(async () => { fireEvent.click(botonFinalizar()); });

    await waitFor(() => expect(microfono.pista.stop).toHaveBeenCalled(), ESPERA);
    expect(servicios.endInterview).toHaveBeenCalledTimes(1);
  });
});
