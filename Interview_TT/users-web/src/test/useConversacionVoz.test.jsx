import { describe, it, expect, vi, beforeEach } from 'vitest';
import { renderHook, act, waitFor } from '@testing-library/react';

// Se reemplaza solo el detector (MicVAD) y el audio del navegador. La logica del
// hook corre real: es la que se esta probando. El doble del detector imita lo que
// importa de @ricky0123/vad-web 0.0.30: start() pide el microfono y deja el estado
// en 'errored' si falla, y destroy() solo tiene sentido tras un arranque completo.
const vad = vi.hoisted(() => ({ opciones: null, instancias: [] }));

vi.mock('@ricky0123/vad-web', () => ({
  MicVAD: {
    new: vi.fn(async (opciones) => {
      vad.opciones = opciones;
      const instancia = {
        initializationState: 'uninitialized',
        model: { release: vi.fn(async () => {}) },
        start: vi.fn(async () => {
          try {
            await opciones.getStream();
            instancia.initializationState = 'initialized';
          } catch (e) {
            instancia.initializationState = 'errored';
            throw e;
          }
        }),
        destroy: vi.fn(async () => {}),
        setOptions: vi.fn(),
      };
      vad.instancias.push(instancia);
      return instancia;
    }),
  },
  utils: { encodeWAV: vi.fn((muestras) => new ArrayBuffer(44 + muestras.length * 2)) },
}));

import { MicVAD, utils } from '@ricky0123/vad-web';
import useConversacionVoz from '../hooks/useConversacionVoz';

const bitacora = [];
let finAutomatico = true;
let microfono;

class ContextoFalso {
  constructor() {
    this.state = 'running';
    this.currentTime = 0;
    this.destination = {};
    this.escuchas = new Map();
    ContextoFalso.creados.push(this);
  }

  async resume() { this.cambiarEstado('running'); }

  async close() {
    this.cambiarEstado('closed');
    bitacora.push('ctx-cerrado');
  }

  addEventListener(tipo, fn) {
    if (!this.escuchas.has(tipo)) this.escuchas.set(tipo, new Set());
    this.escuchas.get(tipo).add(fn);
  }

  removeEventListener(tipo, fn) {
    this.escuchas.get(tipo)?.delete(fn);
  }

  cambiarEstado(nuevo) {
    if (this.state === nuevo) return;
    this.state = nuevo;
    for (const fn of [...(this.escuchas.get('statechange') ?? [])]) fn();
  }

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
      disconnect: vi.fn(),
      start: vi.fn(() => {
        bitacora.push('reproduce');
        if (finAutomatico) setTimeout(() => fuente.onended?.(), 5);
      }),
      stop: vi.fn(() => bitacora.push('stop')),
    };
    ContextoFalso.fuentes.push(fuente);
    return fuente;
  }
}
ContextoFalso.creados = [];
ContextoFalso.fuentes = [];

const segundos = (s) => new Float32Array(Math.round(16000 * s));
const esperar = (ms) => new Promise((r) => setTimeout(r, ms));
const ultimoMinSpeechMs = (instancia) => instancia.setOptions.mock.calls.at(-1)?.[0]?.minSpeechMs;

function diferido() {
  let resolver;
  const promesa = new Promise((r) => { resolver = r; });
  return { promesa, resolver };
}

const BASE = { pausaFinTurnoMs: 150, margenSeguridadMs: 50, colaAntiecoMs: 20 };

async function montar(props) {
  const hook = renderHook((p) => useConversacionVoz(p), { initialProps: { ...BASE, ...props } });
  let ok;
  await act(async () => { ok = await hook.result.current.iniciar(); });
  return { ...hook, ok };
}

beforeEach(() => {
  bitacora.length = 0;
  finAutomatico = true;
  vad.opciones = null;
  vad.instancias.length = 0;
  ContextoFalso.creados.length = 0;
  ContextoFalso.fuentes.length = 0;
  vi.clearAllMocks();

  globalThis.AudioContext = ContextoFalso;
  const pista = { stop: vi.fn(() => bitacora.push('mic-apagado')) };
  microfono = { pista, stream: { getTracks: () => [pista] } };
  Object.defineProperty(window, 'isSecureContext', { configurable: true, value: true });
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: { getUserMedia: vi.fn(async () => microfono.stream) },
  });
});

describe('useConversacionVoz — configuracion', () => {
  it('configura el detector como se decidio: legacy, frases cortas y sin envio al pausar', async () => {
    await montar({ responder: vi.fn() });
    expect(vad.opciones).toMatchObject({
      model: 'legacy',
      minSpeechMs: 250,
      submitUserSpeechOnPause: false,
      baseAssetPath: '/vad/',
      onnxWASMBasePath: '/vad/',
    });
  });
});

describe('useConversacionVoz — turnos', () => {
  it('une en un solo turno los tramos separados por una pausa corta para pensar', async () => {
    const responder = vi.fn(async () => null);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await act(async () => { vad.opciones.onSpeechStart(); });   // retoma antes de que venza la pausa
    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.5)); });

    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    expect(utils.encodeWAV.mock.calls[0][0].length).toBe(24000);
    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);
  });

  it('no tira la voz que termina mientras se resuelve el turno anterior', async () => {
    const pendiente = diferido();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));

    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.75)); });   // sigue hablando mientras el LLM piensa
    await act(async () => { pendiente.resolver(null); });

    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(12000);
  });

  it('no manda lo pendiente mientras el candidato sigue a media frase', async () => {
    const pendiente = diferido();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(3)); });        // A
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });        // B, con A en vuelo
    await act(async () => { vad.opciones.onSpeechStart(); });                 // empieza C, todavia en vuelo
    await act(async () => { pendiente.resolver(null); });                     // A se resuelve sin audio

    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);                               // B no sale sola

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });        // termina C
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(48000);              // B y C juntas
  });

  it('lo dicho antes de oir la pregunta nueva no se pega a la respuesta siguiente', async () => {
    const pendiente = diferido();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    const { result } = await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });        // respuesta 1
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.5)); });      // remate mientras el LLM piensa
    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });

    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));      // suena la pregunta 2
    await waitFor(() => expect(result.current.aviso).toBe('voz-descartada'));

    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });        // respuesta a la pregunta 2
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(32000);              // solo la respuesta nueva
    await waitFor(() => expect(result.current.aviso).toBeNull());
  });

  it('un falso disparo no cancela para siempre el envio pendiente', async () => {
    const responder = vi.fn(async () => null);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await act(async () => {
      vad.opciones.onSpeechStart();
      vad.opciones.onVADMisfire();
    });

    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
  });

  it('lo dicho mientras sale un mensaje escrito no se manda como respuesta a la pregunta nueva', async () => {
    const responder = vi.fn(async () => null);
    const { result, rerender } = await montar({ responder, bloqueado: true });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await esperar(300);
    expect(responder).not.toHaveBeenCalled();

    rerender({ ...BASE, responder, bloqueado: false });
    await waitFor(() => expect(result.current.aviso).toBe('voz-descartada'));
    await esperar(300);
    expect(responder).not.toHaveBeenCalled();

    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });   // responde a lo nuevo
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    expect(utils.encodeWAV.mock.calls[0][0].length).toBe(32000);
  });

  it('si empieza un envio escrito durante la transcripcion, espera a que termine antes de pedir el LLM', async () => {
    let soltar;
    const barrera = new Promise((r) => { soltar = r; });
    let llego = false;
    const responder = vi.fn(async ({ esperarDesbloqueo }) => {
      await barrera;
      await esperarDesbloqueo();
      llego = true;
      return null;
    });
    const { rerender } = await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    rerender({ ...BASE, responder, bloqueado: true });
    await act(async () => { soltar(); });
    await esperar(100);
    expect(llego).toBe(false);

    rerender({ ...BASE, responder, bloqueado: false });
    await waitFor(() => expect(llego).toBe(true));
  });

  it('un error pasajero no se queda en pantalla despues de un turno exitoso', async () => {
    const responder = vi.fn()
      .mockRejectedValueOnce(new Error('se cayó la red'))
      .mockResolvedValue(null);
    const { result } = await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.error).toBe('se cayó la red'));

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(result.current.error).toBeNull());
  });
});

describe('useConversacionVoz — ocupado', () => {
  it('avisa que hay un turno en vuelo y lo libera cuando empieza la respuesta hablada', async () => {
    const onOcupadoChange = vi.fn();
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    await montar({ responder, onOcupadoChange });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(onOcupadoChange).toHaveBeenLastCalledWith(true));

    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    expect(onOcupadoChange).toHaveBeenLastCalledWith(false);
  });

  it('apagar el microfono con el LLM en vuelo mantiene la pagina ocupada hasta que responde', async () => {
    const onOcupadoChange = vi.fn();
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    const { result } = await montar({ responder, onOcupadoChange });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(onOcupadoChange).toHaveBeenLastCalledWith(true));

    await act(async () => { await result.current.detener(); });
    expect(onOcupadoChange).toHaveBeenLastCalledWith(true);

    await act(async () => { pendiente.resolver(null); });
    await waitFor(() => expect(onOcupadoChange).toHaveBeenLastCalledWith(false));
  });

  it('si se reenciende el microfono con una respuesta aun en vuelo, no abre un segundo turno hasta que llegue', async () => {
    const pendiente = diferido();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    const { result } = await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));

    await act(async () => { await result.current.detener(); });
    await act(async () => { await result.current.iniciar(); });
    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });
    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);

    await act(async () => { pendiente.resolver(null); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(32000);
  });
});

describe('useConversacionVoz — reproduccion e interrupcion', () => {
  it('si el candidato interrumpe, el entrevistador se calla', async () => {
    finAutomatico = false;
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));

    await act(async () => { vad.opciones.onSpeechRealStart(); });
    expect(ContextoFalso.fuentes[0].stop).toHaveBeenCalled();
    await waitFor(() => expect(result.current.estado).toBe('escuchando'));
  });

  it('no reproduce la respuesta encima del candidato si este ya volvio a hablar, y une lo que siguio', async () => {
    const pendiente = diferido();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    await act(async () => {
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });
    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });
    await esperar(50);
    expect(ContextoFalso.fuentes).toHaveLength(0);

    // La respuesta no sono, asi que lo que siguio diciendo continua su respuesta.
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(32000);
  });

  it('un ruido cuando llega la respuesta solo la retrasa: al descartarse, la respuesta suena', async () => {
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    await act(async () => { vad.opciones.onSpeechStart(); });   // una tos
    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });
    await esperar(50);
    expect(ContextoFalso.fuentes).toHaveLength(0);

    await act(async () => { vad.opciones.onVADMisfire(); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
  });

  it('el eco al final de la respuesta no se manda como turno del candidato', async () => {
    finAutomatico = false;
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });
    const instancia = vad.instancias[0];

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));
    expect(ultimoMinSpeechMs(instancia)).toBe(700);

    // El eco abre un segmento justo antes de que la respuesta termine de sonar.
    await act(async () => { vad.opciones.onSpeechStart(); });
    await act(async () => { ContextoFalso.fuentes[0].onended(); });
    await esperar(100);   // pasa la cola anti-eco
    expect(ultimoMinSpeechMs(instancia)).toBe(700);   // no se bajo con el segmento abierto

    // El detector lo cierra como ruido bajo las reglas anti-eco; recien ahi se bajan.
    await act(async () => { vad.opciones.onVADMisfire(); });
    expect(ultimoMinSpeechMs(instancia)).toBe(250);
    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);
  });

  it('sin segmento abierto, al terminar la cola anti-eco vuelven los umbrales normales', async () => {
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: false }));
    await montar({ responder });
    const instancia = vad.instancias[0];

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ultimoMinSpeechMs(instancia)).toBe(250));
    expect(instancia.setOptions.mock.calls.some(([o]) => o.minSpeechMs === 700)).toBe(true);
  });

  it('si el candidato interrumpe, los umbrales normales vuelven aunque su frase siga abierta', async () => {
    finAutomatico = false;
    const responder = vi.fn()
      .mockResolvedValueOnce({ wav: new ArrayBuffer(8), finalizada: false })
      .mockResolvedValue(null);
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });
    const instancia = vad.instancias[0];

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));
    expect(ultimoMinSpeechMs(instancia)).toBe(700);

    // RealStart ya confirmo que es voz: su cierre sera SpeechEnd con cualquier umbral.
    await act(async () => {
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    await waitFor(() => expect(ultimoMinSpeechMs(instancia)).toBe(250));
  });

  it('si el audio nunca termina, el turno no queda colgado y el nodo se detiene', async () => {
    finAutomatico = false;
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 60 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await waitFor(() => expect(result.current.estado).toBe('escuchando'), { timeout: 2000 });
    // Si el contexto se reanudara despues, ese audio no debe sonar encima del siguiente turno.
    expect(ContextoFalso.fuentes[0].stop).toHaveBeenCalled();
    expect(ContextoFalso.fuentes[0].disconnect).toHaveBeenCalled();

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
  });

  it('si el navegador suspende el audio, intenta reanudarlo y avisa si no lo logra', async () => {
    const { result } = await montar({ responder: vi.fn(), esperaReanudarMs: 50 });
    const contexto = ContextoFalso.creados[0];
    contexto.resume = vi.fn(async () => {});   // el navegador no deja reanudar

    await act(async () => { contexto.cambiarEstado('suspended'); });
    expect(contexto.resume).toHaveBeenCalled();
    await waitFor(() => expect(result.current.error).toMatch(/pausó el audio/));

    await act(async () => { contexto.cambiarEstado('running'); });
    await waitFor(() => expect(result.current.error).toBeNull());
  });
});

describe('useConversacionVoz — ciclo de vida del microfono', () => {
  it('al apagar detiene las pistas del microfono y cierra el AudioContext', async () => {
    const { result } = await montar({ responder: vi.fn(async () => null) });

    await act(async () => { await result.current.detener(); });

    expect(microfono.pista.stop).toHaveBeenCalled();
    expect(ContextoFalso.creados[0].state).toBe('closed');
    expect(vad.instancias[0].destroy).toHaveBeenCalled();
    expect(result.current.estado).toBe('inactivo');
  });

  it('encender y apagar varias veces no deja contextos ni capturas vivas', async () => {
    const { result } = await montar({ responder: vi.fn(async () => null) });

    for (let i = 0; i < 3; i += 1) {
      await act(async () => { await result.current.detener(); });
      await act(async () => { await result.current.iniciar(); });
    }
    await act(async () => { await result.current.detener(); });

    expect(ContextoFalso.creados).toHaveLength(4);
    expect(ContextoFalso.creados.every((c) => c.state === 'closed')).toBe(true);
    expect(microfono.pista.stop).toHaveBeenCalledTimes(4);
  });

  it('apagar a mitad de un turno cancela las peticiones y no reproduce la respuesta tardia', async () => {
    const pendiente = diferido();
    let senal;
    const responder = vi.fn(({ signal }) => {
      senal = signal;
      return pendiente.promesa;
    });
    const { result } = await montar({ responder });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    await act(async () => { await result.current.detener(); });
    expect(senal.aborted).toBe(true);

    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });
    await esperar(50);
    expect(ContextoFalso.fuentes).toHaveLength(0);
    expect(result.current.estado).toBe('inactivo');
  });

  it('si se niega el permiso, lo explica, libera el modelo y permite volver a intentar', async () => {
    const negado = Object.assign(new Error('Permission denied'), { name: 'NotAllowedError' });
    navigator.mediaDevices.getUserMedia.mockRejectedValueOnce(negado);

    const { result, ok } = await montar({ responder: vi.fn(async () => null) });
    expect(ok).toBe(false);
    expect(result.current.estado).toBe('error');
    expect(result.current.error).toMatch(/permiso/i);
    expect(ContextoFalso.creados[0].state).toBe('closed');
    // destroy() de la biblioteca lanzaria antes de liberar el modelo: se libera directo.
    expect(vad.instancias[0].destroy).not.toHaveBeenCalled();
    expect(vad.instancias[0].model.release).toHaveBeenCalled();

    let otraVez;
    await act(async () => { otraVez = await result.current.iniciar(); });
    expect(otraVez).toBe(true);
    expect(MicVAD.new).toHaveBeenCalledTimes(2);
    expect(result.current.error).toBeNull();
  });

  it('sin contexto seguro no intenta abrir el microfono y explica por que', async () => {
    Object.defineProperty(window, 'isSecureContext', { configurable: true, value: false });

    const { result, ok } = await montar({ responder: vi.fn() });

    expect(ok).toBe(false);
    expect(navigator.mediaDevices.getUserMedia).not.toHaveBeenCalled();
    expect(MicVAD.new).not.toHaveBeenCalled();
    expect(result.current.error).toMatch(/https|localhost/i);
  });
});

describe('useConversacionVoz — el entrevistador habla primero', () => {
  it('dice el audio que se le pasa y después escucha', async () => {
    const obtener = vi.fn(async () => new ArrayBuffer(8));
    const { result } = await montar({ responder: vi.fn() });

    let sono;
    await act(async () => { sono = await result.current.decir(obtener); });

    expect(sono).toBe(true);
    expect(obtener).toHaveBeenCalledWith(expect.any(AbortSignal));
    expect(ContextoFalso.fuentes).toHaveLength(1);
    expect(result.current.estado).toBe('escuchando');
  });

  it('sin el micrófono encendido no hace nada', async () => {
    const obtener = vi.fn(async () => new ArrayBuffer(8));
    const { result } = renderHook((p) => useConversacionVoz(p), { initialProps: { ...BASE, responder: vi.fn() } });

    let sono;
    await act(async () => { sono = await result.current.decir(obtener); });

    expect(sono).toBe(false);
    expect(obtener).not.toHaveBeenCalled();
  });

  it('si el candidato interrumpe el saludo, se calla y lo escucha', async () => {
    finAutomatico = false;
    const { result } = await montar({ responder: vi.fn(), margenSeguridadMs: 5000 });

    let promesa;
    act(() => { promesa = result.current.decir(async () => new ArrayBuffer(8)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));

    await act(async () => { vad.opciones.onSpeechRealStart(); });
    expect(ContextoFalso.fuentes[0].stop).toHaveBeenCalled();

    await act(async () => { await promesa; });
    expect(result.current.estado).toBe('escuchando');
  });

  it('pausar mientras se prepara el saludo lo cancela y no suena tarde', async () => {
    const audio = diferido();
    let senal;
    const obtener = vi.fn((signal) => {
      senal = signal;
      return audio.promesa;
    });
    const { result } = await montar({ responder: vi.fn() });

    let promesa;
    act(() => { promesa = result.current.decir(obtener); });
    await waitFor(() => expect(obtener).toHaveBeenCalled());

    await act(async () => { await result.current.detener(); });
    expect(senal.aborted).toBe(true);

    await act(async () => {
      audio.resolver(new ArrayBuffer(8));
      await promesa;
    });
    expect(ContextoFalso.fuentes).toHaveLength(0);
    expect(result.current.estado).toBe('inactivo');
  });

  it('lo que el candidato termina de decir mientras se prepara el saludo no se manda como respuesta', async () => {
    const audio = diferido();
    const responder = vi.fn(async () => null);
    const { result } = await montar({ responder });

    let promesa;
    act(() => { promesa = result.current.decir(() => audio.promesa); });
    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await act(async () => {
      audio.resolver(new ArrayBuffer(8));
      await promesa;
    });

    expect(result.current.aviso).toBe('voz-descartada');
    await esperar(300);
    expect(responder).not.toHaveBeenCalled();
  });

  it('si el candidato está hablando cuando llega el saludo, espera a que calle y lo dice', async () => {
    const audio = diferido();
    const responder = vi.fn(async () => null);
    const { result } = await montar({ responder });

    let promesa;
    act(() => { promesa = result.current.decir(() => audio.promesa); });
    await act(async () => { vad.opciones.onSpeechStart(); });
    await act(async () => { audio.resolver(new ArrayBuffer(8)); });
    await esperar(50);
    expect(ContextoFalso.fuentes).toHaveLength(0);   // no se le encima

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await act(async () => { await promesa; });

    expect(ContextoFalso.fuentes).toHaveLength(1);   // y no se pierde
    expect(result.current.aviso).toBe('voz-descartada');
    await esperar(300);
    expect(responder).not.toHaveBeenCalled();
  });

  it('si falla la síntesis muestra el error y sigue escuchando', async () => {
    const { result } = await montar({ responder: vi.fn() });

    await act(async () => {
      await result.current.decir(async () => { throw new Error('voz-api caído'); });
    });

    expect(result.current.error).toBe('voz-api caído');
    expect(result.current.estado).toBe('escuchando');
  });
});

describe('useConversacionVoz — respuesta frase por frase', () => {
  it('dice las frases en orden y pide la siguiente sin esperar a que termine de sonar la anterior', async () => {
    finAutomatico = false;
    const pedidas = [];
    const frase = (n) => vi.fn(async () => {
      pedidas.push(n);
      return new ArrayBuffer(8);
    });
    const audios = [frase(1), frase(2), frase(3)];
    const responder = vi.fn(async () => ({ audios, finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await waitFor(() => expect(pedidas).toEqual([1, 2, 3]));   // ya pidió las demás
    expect(ContextoFalso.fuentes).toHaveLength(1);              // pero solo suena la primera

    for (let i = 0; i < 3; i += 1) {
      await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(i + 1));
      await act(async () => { ContextoFalso.fuentes[i].onended(); });
    }
    await waitFor(() => expect(result.current.estado).toBe('escuchando'));
  });

  it('si el candidato interrumpe, no dice las frases que faltan y cancela su síntesis', async () => {
    finAutomatico = false;
    let senal;
    const segunda = diferido();
    const audios = [
      vi.fn(async (signal) => {
        senal = signal;
        return new ArrayBuffer(8);
      }),
      vi.fn(() => segunda.promesa),
      vi.fn(async () => new ArrayBuffer(8)),
    ];
    const responder = vi.fn(async () => ({ audios, finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));
    await act(async () => {
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });
    await act(async () => { segunda.resolver(new ArrayBuffer(8)); });
    await esperar(50);

    expect(ContextoFalso.fuentes).toHaveLength(1);
    expect(senal.aborted).toBe(true);
    expect(audios[2]).not.toHaveBeenCalled();
    expect(result.current.estado).toBe('escuchando');
  });

  it('un "ajá" corto entre dos frases no corta la respuesta ni se manda como turno', async () => {
    finAutomatico = false;
    const segunda = diferido();
    const audios = [vi.fn(async () => new ArrayBuffer(8)), vi.fn(() => segunda.promesa)];
    const responder = vi.fn(async () => ({ audios, finalizada: false }));
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await act(async () => { ContextoFalso.fuentes[0].onended(); });   // termina la primera
    await act(async () => { vad.opciones.onSpeechStart(); });           // "ajá" en el hueco
    await act(async () => { segunda.resolver(new ArrayBuffer(8)); });
    await esperar(50);
    expect(ContextoFalso.fuentes).toHaveLength(1);                      // espera a que calle

    await act(async () => { vad.opciones.onVADMisfire(); });             // demasiado corto: no era un turno
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(2)); // y la pregunta sí se dice
    await act(async () => { ContextoFalso.fuentes[1].onended(); });
    await waitFor(() => expect(result.current.estado).toBe('escuchando'));
    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);
  });

  it('si el candidato de verdad empieza a hablar entre dos frases, ya no dice las demás y lo que dijo sí se manda', async () => {
    finAutomatico = false;
    const segunda = diferido();
    const audios = [vi.fn(async () => new ArrayBuffer(8)), vi.fn(() => segunda.promesa)];
    const responder = vi.fn()
      .mockResolvedValueOnce({ audios, finalizada: false })
      .mockResolvedValue(null);
    const { result } = await montar({ responder, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await act(async () => { ContextoFalso.fuentes[0].onended(); });   // termina la primera
    await act(async () => {
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();   // voz confirmada aun con umbrales anti-eco
    });
    await act(async () => { segunda.resolver(new ArrayBuffer(8)); });
    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });

    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(32000);
    expect(ContextoFalso.fuentes).toHaveLength(1);
    expect(result.current.aviso).not.toBe('voz-descartada');
  });

  it('en el hueco entre dos frases se mantienen los umbrales anti-eco', async () => {
    finAutomatico = false;
    const segunda = diferido();
    const audios = [vi.fn(async () => new ArrayBuffer(8)), vi.fn(() => segunda.promesa)];
    const responder = vi.fn(async () => ({ audios, finalizada: false }));
    await montar({ responder, margenSeguridadMs: 5000 });
    const instancia = vad.instancias[0];

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await act(async () => { ContextoFalso.fuentes[0].onended(); });
    await esperar(100);   // más que la cola anti-eco (20 ms en estas pruebas)
    expect(ultimoMinSpeechMs(instancia)).toBe(700);

    await act(async () => { segunda.resolver(new ArrayBuffer(8)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(2));
    await act(async () => { ContextoFalso.fuentes[1].onended(); });
    await waitFor(() => expect(ultimoMinSpeechMs(instancia)).toBe(250));
  });

  it('la despedida en varias frases: se evalúa después de decir la última', async () => {
    const onFinalizada = vi.fn(() => bitacora.push('finalizada'));
    const audios = [async () => new ArrayBuffer(8), async () => new ArrayBuffer(8)];
    const responder = vi.fn(async () => ({ audios, finalizada: true }));
    await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));

    expect(bitacora.filter((x) => x === 'reproduce')).toHaveLength(2);
    expect(bitacora.lastIndexOf('reproduce')).toBeLessThan(bitacora.indexOf('finalizada'));
  });

  it('si falla la síntesis de una frase de la despedida, la evaluación arranca igual', async () => {
    const onFinalizada = vi.fn();
    const audios = [async () => new ArrayBuffer(8), async () => { throw new Error('voz-api caído'); }];
    const responder = vi.fn(async () => ({ audios, finalizada: true }));
    await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });

    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));
    expect(microfono.pista.stop).toHaveBeenCalled();
  });
});

describe('useConversacionVoz — fin de la entrevista', () => {
  it('al despedirse: suena la despedida, se apaga el microfono y recien entonces avisa', async () => {
    const onFinalizada = vi.fn(() => bitacora.push('finalizada'));
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: true }));
    await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));

    expect(bitacora.indexOf('reproduce')).toBeGreaterThanOrEqual(0);
    expect(bitacora.indexOf('reproduce')).toBeLessThan(bitacora.indexOf('mic-apagado'));
    expect(bitacora.indexOf('mic-apagado')).toBeLessThan(bitacora.indexOf('finalizada'));

    // Un "gracias" del candidato durante la evaluacion ya no abre otro turno.
    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await esperar(300);
    expect(responder).toHaveBeenCalledTimes(1);
  });

  it('si no hubo audio de despedida, igual apaga el microfono y avisa', async () => {
    const onFinalizada = vi.fn();
    const responder = vi.fn(async () => ({ wav: null, finalizada: true }));
    await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });

    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));
    expect(microfono.pista.stop).toHaveBeenCalled();
  });

  it('durante la despedida la pagina sigue ocupada y se libera despues de avisar el fin', async () => {
    finAutomatico = false;
    const eventos = [];
    const onOcupadoChange = vi.fn((v) => eventos.push(`ocupado:${v}`));
    const onFinalizada = vi.fn(() => eventos.push('finalizada'));
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: true }));
    const { result } = await montar({ responder, onOcupadoChange, onFinalizada, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));
    expect(onOcupadoChange).toHaveBeenLastCalledWith(true);

    await act(async () => { ContextoFalso.fuentes[0].onended(); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));
    expect(eventos.lastIndexOf('finalizada')).toBeLessThan(eventos.lastIndexOf('ocupado:false'));
  });

  it('apagar el microfono durante la despedida igual pide la evaluacion', async () => {
    finAutomatico = false;
    const onFinalizada = vi.fn();
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: true }));
    const { result } = await montar({ responder, onFinalizada, margenSeguridadMs: 5000 });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(result.current.estado).toBe('hablando'));

    await act(async () => { await result.current.detener(); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));
  });

  it('si se apaga mientras piensa y la respuesta resulta ser la despedida, igual pide la evaluacion', async () => {
    const onFinalizada = vi.fn();
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    const { result } = await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    await act(async () => { await result.current.detener(); });
    await act(async () => { pendiente.resolver({ wav: null, finalizada: true }); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));
  });

  it('si la despedida llega con el microfono ya reencendido, lo apaga antes de pedir la evaluacion', async () => {
    const onFinalizada = vi.fn(() => bitacora.push('finalizada'));
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    const { result } = await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());
    await act(async () => { await result.current.detener(); });
    await act(async () => { await result.current.iniciar(); });
    bitacora.length = 0;

    await act(async () => { pendiente.resolver({ wav: null, finalizada: true }); });
    await waitFor(() => expect(onFinalizada).toHaveBeenCalledTimes(1));

    expect(ContextoFalso.creados[1].state).toBe('closed');
    expect(bitacora.indexOf('mic-apagado')).toBeGreaterThanOrEqual(0);
    expect(bitacora.indexOf('mic-apagado')).toBeLessThan(bitacora.indexOf('finalizada'));
    expect(result.current.estado).toBe('inactivo');
  });

  it('al salir de la pagina no se dispara la evaluacion por una respuesta tardia', async () => {
    const onFinalizada = vi.fn();
    const pendiente = diferido();
    const responder = vi.fn(() => pendiente.promesa);
    const { unmount } = await montar({ responder, onFinalizada });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalled());

    unmount();
    await act(async () => { pendiente.resolver({ wav: null, finalizada: true }); });
    await esperar(50);
    expect(onFinalizada).not.toHaveBeenCalled();
  });
});

describe('useConversacionVoz — texto en vivo', () => {
  const tramo = (n) => new Float32Array(1536).fill(n);
  // El detector avisa del tramo ANTES que del inicio o fin que ese tramo provoca
  const procesar = (n) => vad.opciones.onFrameProcessed({ isSpeech: 0.9, notSpeech: 0.1 }, tramo(n));
  const enviados = (fn) => fn.mock.calls.map(([t]) => t[0]);

  it('solo manda voz ya confirmada, con los tramos de justo antes para no cortar la primera sílaba', async () => {
    const onAudioEnVivo = vi.fn();
    await montar({ responder: vi.fn(async () => null), onAudioEnVivo });

    await act(async () => {
      for (let n = 1; n <= 7; n += 1) procesar(n);   // silencio previo: solo se guardan los últimos 5
      vad.opciones.onSpeechStart();
      procesar(8);
      procesar(9);
    });
    expect(onAudioEnVivo).not.toHaveBeenCalled();     // aún puede ser eco o una tos

    await act(async () => {
      procesar(10);
      vad.opciones.onSpeechRealStart();
    });
    expect(enviados(onAudioEnVivo)).toEqual([3, 4, 5, 6, 7, 8, 9, 10]);

    await act(async () => { procesar(11); });
    expect(enviados(onAudioEnVivo)).toEqual([3, 4, 5, 6, 7, 8, 9, 10, 11]);
  });

  it('un falso disparo (eco del entrevistador, una tos) nunca sale al texto en vivo', async () => {
    const onAudioEnVivo = vi.fn();
    await montar({ responder: vi.fn(async () => null), onAudioEnVivo });

    await act(async () => {
      procesar(1);
      vad.opciones.onSpeechStart();
      procesar(2);
      procesar(3);
      vad.opciones.onVADMisfire();
    });
    await act(async () => {
      vad.opciones.onSpeechStart();
      procesar(4);
      vad.opciones.onSpeechRealStart();
    });

    // Los tramos del falso disparo no quedan como "previos" de la voz siguiente
    expect(enviados(onAudioEnVivo)).toEqual([4]);
  });

  it('al cerrar el turno avisa el corte antes de transcribirlo', async () => {
    const orden = [];
    const onFinDeTurno = vi.fn(() => orden.push('corte'));
    const responder = vi.fn(async () => { orden.push('responder'); return null; });
    await montar({ responder, onFinDeTurno });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));

    expect(orden).toEqual(['corte', 'responder']);
  });

  it('avisa cuando lo dicho mientras se procesaba se descarta, y no cuando continúa la respuesta', async () => {
    const pendiente = diferido();
    const onDescarteDeVoz = vi.fn();
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    await montar({ responder, onDescarteDeVoz });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.5)); });   // antes de oír la pregunta nueva
    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });

    await waitFor(() => expect(onDescarteDeVoz).toHaveBeenCalledTimes(1));

    // Sin respuesta hablada de por medio lo dicho sigue siendo la misma respuesta
    const otra = diferido();
    responder.mockImplementationOnce(() => otra.promesa);
    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.5)); });
    await act(async () => { otra.resolver(null); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(3));
    expect(onDescarteDeVoz).toHaveBeenCalledTimes(1);
  });

  it('lo dicho antes de que suene se borra del texto en vivo en cuanto suena, y la interrupción se conserva', async () => {
    // Antes el aviso esperaba a que no quedara voz pendiente: si el candidato
    // interrumpía, lo descartado seguía en la vista previa y se pegaba a la respuesta.
    const pendiente = diferido();
    const orden = [];
    const onDescarteDeVoz = vi.fn(() => orden.push('descarte'));
    const onAudioEnVivo = vi.fn((t) => orden.push(`audio:${t[0]}`));
    const responder = vi.fn()
      .mockImplementationOnce(() => pendiente.promesa)
      .mockImplementation(async () => null);
    const { result } = await montar({ responder, onDescarteDeVoz, onAudioEnVivo });

    finAutomatico = false;
    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(responder).toHaveBeenCalledTimes(1));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(0.5)); });   // X: antes de oír la pregunta nueva
    await act(async () => { pendiente.resolver({ wav: new ArrayBuffer(8), finalizada: false }); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));

    expect(orden).toEqual(['descarte']);                                   // en cuanto empieza a sonar

    await act(async () => {                                                // Y: interrumpe
      vad.opciones.onSpeechStart();
      procesar(9);
      vad.opciones.onSpeechRealStart();
    });
    await waitFor(() => expect(result.current.aviso).toBe('voz-descartada'));
    await act(async () => { vad.opciones.onSpeechEnd(segundos(2)); });

    await waitFor(() => expect(responder).toHaveBeenCalledTimes(2));
    expect(orden).toEqual(['descarte', 'audio:9']);
    expect(utils.encodeWAV.mock.calls[1][0].length).toBe(32000);           // solo Y
    expect(onDescarteDeVoz).toHaveBeenCalledTimes(1);
  });

  it('sin nada pendiente, que suene el entrevistador no borra el texto en vivo', async () => {
    const onDescarteDeVoz = vi.fn();
    const responder = vi.fn(async () => ({ wav: new ArrayBuffer(8), finalizada: false }));
    await montar({ responder, onDescarteDeVoz });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    await waitFor(() => expect(ContextoFalso.fuentes).toHaveLength(1));
    await esperar(100);

    expect(onDescarteDeVoz).not.toHaveBeenCalled();
  });

  it('avisa el descarte de lo dicho mientras los turnos estaban retenidos', async () => {
    const onDescarteDeVoz = vi.fn();
    const responder = vi.fn(async () => null);
    const { rerender } = await montar({ responder, bloqueado: true, onDescarteDeVoz });

    await act(async () => { vad.opciones.onSpeechEnd(segundos(1)); });
    rerender({ ...BASE, responder, bloqueado: false, onDescarteDeVoz });

    await waitFor(() => expect(onDescarteDeVoz).toHaveBeenCalledTimes(1));
  });

  it('tras pausar, los tramos guardados de antes no se cuelan en la voz siguiente', async () => {
    const onAudioEnVivo = vi.fn();
    const responder = vi.fn(async () => null);
    const { result } = await montar({ responder, onAudioEnVivo });

    await act(async () => { procesar(1); procesar(2); });
    await act(async () => { await result.current.detener(); });
    await act(async () => { await result.current.iniciar(); });
    await act(async () => {
      procesar(3);
      vad.opciones.onSpeechStart();
      vad.opciones.onSpeechRealStart();
    });

    expect(enviados(onAudioEnVivo)).toEqual([3]);
  });
});
