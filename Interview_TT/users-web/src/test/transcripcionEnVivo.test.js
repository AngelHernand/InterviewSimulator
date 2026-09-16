import { describe, it, expect, vi, beforeEach } from 'vitest';
import { crearTranscripcionEnVivo } from '../services/transcripcionEnVivo';

// Doble del WebSocket del navegador: se abre, recibe y se cae a mano.
class SocketFalso {
  static CONNECTING = 0;
  static OPEN = 1;
  static CLOSING = 2;
  static CLOSED = 3;
  static creados = [];

  constructor(url) {
    this.url = url;
    this.readyState = SocketFalso.CONNECTING;
    this.enviados = [];
    SocketFalso.creados.push(this);
  }

  send(datos) { this.enviados.push(datos); }

  close(codigo) {
    this.readyState = SocketFalso.CLOSED;
    this.cerradoCon = codigo;
  }

  abrir() {
    this.readyState = SocketFalso.OPEN;
    this.onopen?.();
  }

  recibir(mensaje) { this.onmessage?.({ data: JSON.stringify(mensaje) }); }

  caer() {
    this.readyState = SocketFalso.CLOSED;
    this.onclose?.({ code: 1006 });
  }

  get controles() { return this.enviados.filter((d) => typeof d === 'string').map((d) => JSON.parse(d)); }

  get tramos() { return this.enviados.filter((d) => typeof d !== 'string'); }
}

const tramo = (valor = 0) => new Float32Array(1536).fill(valor);
const alDia = () => new Promise((r) => setTimeout(r, 0));

let reloj;
let textos;

function crear({ obtenerTicket = vi.fn(async () => 'tk') } = {}) {
  const conexion = crearTranscripcionEnVivo({
    obtenerTicket,
    onTexto: (t) => textos.push(t),
    WebSocketImpl: SocketFalso,
    ahora: () => reloj,
  });
  return { conexion, obtenerTicket };
}

async function conectada(opciones) {
  const creada = crear(opciones);
  creada.conexion.preparar();
  await alDia();
  const socket = SocketFalso.creados.at(-1);
  socket.abrir();
  return { ...creada, socket };
}

const ultimo = () => textos.at(-1);

beforeEach(() => {
  SocketFalso.creados.length = 0;
  reloj = 1000;
  textos = [];
});

describe('transcripcionEnVivo — conexión', () => {
  it('pide un ticket y lo gasta al abrir /api/voz/vivo; los tramos esperan a que abra', async () => {
    const { conexion, obtenerTicket } = crear({ obtenerTicket: vi.fn(async () => 'a+b/c') });

    conexion.enviar(tramo(1));
    conexion.enviar(tramo(2));
    await alDia();

    expect(obtenerTicket).toHaveBeenCalledTimes(1);
    const socket = SocketFalso.creados[0];
    expect(socket.url).toMatch(/^ws:\/\/[^/]+\/api\/voz\/vivo\?ticket=a%2Bb%2Fc$/);
    expect(socket.binaryType).toBe('arraybuffer');
    expect(socket.enviados).toHaveLength(0);

    socket.abrir();
    expect(socket.tramos.map((t) => t[0])).toEqual([1, 2]);

    conexion.enviar(tramo(3));
    expect(socket.tramos.map((t) => t[0])).toEqual([1, 2, 3]);
  });

  it('no abre dos conexiones aunque lleguen tramos mientras se pide el ticket', async () => {
    const { conexion, obtenerTicket } = crear();
    conexion.preparar();
    conexion.enviar(tramo());
    conexion.enviar(tramo());
    await alDia();

    expect(obtenerTicket).toHaveBeenCalledTimes(1);
    expect(SocketFalso.creados).toHaveLength(1);
  });

  it('si el servidor no tiene el modelo (400) deja de intentarlo', async () => {
    const obtenerTicket = vi.fn(async () => {
      throw Object.assign(new Error('no disponible'), { response: { status: 400 } });
    });
    const { conexion } = crear({ obtenerTicket });

    conexion.enviar(tramo());
    await alDia();
    reloj += 60000;
    conexion.enviar(tramo());
    await alDia();

    expect(obtenerTicket).toHaveBeenCalledTimes(1);
    expect(SocketFalso.creados).toHaveLength(0);
  });

  it('ante otro fallo al pedir el ticket reintenta, pero no antes de 5 s', async () => {
    const obtenerTicket = vi.fn()
      .mockRejectedValueOnce(new Error('red'))
      .mockResolvedValue('tk');
    const { conexion } = crear({ obtenerTicket });

    conexion.enviar(tramo());
    await alDia();
    reloj += 1000;
    conexion.enviar(tramo());
    await alDia();
    expect(obtenerTicket).toHaveBeenCalledTimes(1);

    reloj += 5000;
    conexion.enviar(tramo());
    await alDia();
    expect(obtenerTicket).toHaveBeenCalledTimes(2);
    expect(SocketFalso.creados).toHaveLength(1);
  });

  it('si tres conexiones seguidas no llegan a abrirse, espera cada vez más y luego se rinde', async () => {
    const { conexion, obtenerTicket } = crear();
    const intentar = async () => {
      conexion.enviar(tramo());
      await alDia();
    };

    await intentar();
    SocketFalso.creados.at(-1).caer();          // 503: el servicio está lleno
    reloj += 4999;
    await intentar();
    expect(obtenerTicket).toHaveBeenCalledTimes(1);
    reloj += 1;
    await intentar();
    expect(obtenerTicket).toHaveBeenCalledTimes(2);

    SocketFalso.creados.at(-1).caer();
    reloj += 5000;
    await intentar();
    expect(obtenerTicket).toHaveBeenCalledTimes(2);   // la segunda espera es de 10 s
    reloj += 5000;
    await intentar();
    expect(obtenerTicket).toHaveBeenCalledTimes(3);

    SocketFalso.creados.at(-1).caer();
    reloj += 600000;
    await intentar();
    expect(obtenerTicket).toHaveBeenCalledTimes(3);   // se rindió
  });

  it('una conexión que sí abrió reinicia la cuenta de fallos', async () => {
    const { conexion, obtenerTicket } = crear();
    const intentar = async () => {
      reloj += 60000;
      conexion.enviar(tramo());
      await alDia();
    };

    await intentar();
    SocketFalso.creados.at(-1).caer();
    await intentar();
    SocketFalso.creados.at(-1).caer();
    await intentar();
    SocketFalso.creados.at(-1).abrir();
    SocketFalso.creados.at(-1).caer();
    await intentar();
    SocketFalso.creados.at(-1).caer();
    await intentar();

    expect(obtenerTicket).toHaveBeenCalledTimes(5);
  });

  it('un ticket vacío cuenta como fallo y no se vuelve a pedir en cada tramo', async () => {
    const obtenerTicket = vi.fn(async () => undefined);
    const { conexion } = crear({ obtenerTicket });

    for (let i = 0; i < 10; i += 1) {
      conexion.enviar(tramo());
      await alDia();
    }

    expect(obtenerTicket).toHaveBeenCalledTimes(1);
    expect(SocketFalso.creados).toHaveLength(0);
  });

  it('si la conexión se cae, borra el texto vivo, conserva el congelado y reconecta pasado el respiro', async () => {
    const { conexion, socket, obtenerTicket } = await conectada();
    socket.recibir({ tipo: 'parcial', texto: 'Trabajé con React' });
    conexion.cortarTurno();
    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'y luego' });

    socket.caer();
    expect(ultimo()).toEqual({ vivo: '', congelado: 'Trabajé con React' });

    conexion.enviar(tramo());
    await alDia();
    expect(obtenerTicket).toHaveBeenCalledTimes(1);

    reloj += 5000;
    conexion.enviar(tramo());
    await alDia();
    expect(obtenerTicket).toHaveBeenCalledTimes(2);

    // La conexión nueva empieza su propia cuenta de reinicios
    const nuevo = SocketFalso.creados.at(-1);
    nuevo.abrir();
    nuevo.recibir({ tipo: 'parcial', texto: 'otra vez' });
    expect(ultimo()).toEqual({ vivo: 'otra vez', congelado: 'Trabajé con React' });
  });

  it('cerrar corta la conexión y ya no avisa ni manda nada', async () => {
    const { conexion, socket } = await conectada();
    conexion.cerrar();

    expect(socket.cerradoCon).toBe(1000);
    const avisos = textos.length;
    socket.recibir({ tipo: 'parcial', texto: 'tarde' });
    conexion.enviar(tramo());
    conexion.cortarTurno();
    expect(textos).toHaveLength(avisos);
    expect(socket.enviados).toHaveLength(0);
  });

  it('si se cierra mientras llega el ticket, no abre nada', async () => {
    let entregar;
    const obtenerTicket = vi.fn(() => new Promise((r) => { entregar = r; }));
    const { conexion } = crear({ obtenerTicket });

    conexion.preparar();
    conexion.cerrar();
    entregar('tk');
    await alDia();

    expect(SocketFalso.creados).toHaveLength(0);
  });
});

describe('transcripcionEnVivo — a qué turno pertenece cada texto', () => {
  it('muestra el parcial con los espacios normalizados y no repite avisos iguales', async () => {
    const { socket } = await conectada();

    socket.recibir({ tipo: 'parcial', texto: 'Gracias por  compartir.  Me ' });
    socket.recibir({ tipo: 'parcial', texto: 'Gracias por compartir. Me' });

    expect(textos).toEqual([{ vivo: 'Gracias por compartir. Me', congelado: '' }]);
  });

  it('al cortar el turno su texto se congela, y lo que aún venía en camino lo completa', async () => {
    const { conexion, socket } = await conectada();
    socket.recibir({ tipo: 'parcial', texto: 'Trabajé con' });

    conexion.cortarTurno();
    expect(socket.controles).toEqual([{ tipo: 'reiniciar' }]);
    expect(ultimo()).toEqual({ vivo: '', congelado: 'Trabajé con' });

    // Parciales del turno anterior que llegan después de pedir el reinicio
    socket.recibir({ tipo: 'parcial', texto: 'Trabajé con React' });
    expect(ultimo()).toEqual({ vivo: '', congelado: 'Trabajé con React' });

    // Llega la transcripción definitiva antes de que el servidor confirme el reinicio:
    // un parcial rezagado de ese turno ya no revive la burbuja
    conexion.soltarCongelado();
    expect(ultimo()).toEqual({ vivo: '', congelado: '' });
    textos.length = 0;
    socket.recibir({ tipo: 'parcial', texto: 'Trabajé con React y Node' });
    expect(textos).toHaveLength(0);

    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'Además' });
    expect(ultimo()).toEqual({ vivo: 'Además', congelado: '' });
  });

  it('el congelado sigue hasta la transcripción aunque ya empezó el turno siguiente', async () => {
    const { conexion, socket } = await conectada();
    socket.recibir({ tipo: 'parcial', texto: 'Trabajé con React' });
    conexion.cortarTurno();
    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'Además' });
    expect(ultimo()).toEqual({ vivo: 'Además', congelado: 'Trabajé con React' });

    conexion.soltarCongelado();
    expect(ultimo()).toEqual({ vivo: 'Además', congelado: '' });
  });

  it('lo descartado desaparece y sus parciales rezagados se ignoran', async () => {
    const { conexion, socket } = await conectada();
    socket.recibir({ tipo: 'parcial', texto: 'eco de la pregunta' });

    conexion.descartar();
    expect(ultimo()).toEqual({ vivo: '', congelado: '' });

    socket.recibir({ tipo: 'parcial', texto: 'eco de la pregunta completa' });
    expect(ultimo()).toEqual({ vivo: '', congelado: '' });

    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'Mi respuesta' });
    expect(ultimo()).toEqual({ vivo: 'Mi respuesta', congelado: '' });
  });

  it('con dos cortes sin confirmar, cada parcial va a su turno', async () => {
    const { conexion, socket } = await conectada();
    socket.recibir({ tipo: 'parcial', texto: 'uno' });
    conexion.cortarTurno();   // corte 1: el servidor aún no confirma
    conexion.cortarTurno();   // corte 2: ahora el congelado es el del segundo turno

    socket.recibir({ tipo: 'parcial', texto: 'uno completo' });   // del primer turno: se ignora
    expect(ultimo()).toEqual({ vivo: '', congelado: '' });

    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'dos completo' });   // del segundo turno: congelado
    expect(ultimo()).toEqual({ vivo: '', congelado: 'dos completo' });

    socket.recibir({ tipo: 'reiniciado' });
    socket.recibir({ tipo: 'parcial', texto: 'tres' });
    expect(ultimo()).toEqual({ vivo: 'tres', congelado: 'dos completo' });
  });

  it('sin conexión abierta, cortar tira los tramos en cola y no pide reiniciar', async () => {
    const { conexion } = crear();
    conexion.enviar(tramo(7));
    await alDia();

    conexion.cortarTurno();
    const socket = SocketFalso.creados[0];
    socket.abrir();

    expect(socket.enviados).toHaveLength(0);
    socket.recibir({ tipo: 'parcial', texto: 'nuevo' });
    expect(ultimo()).toEqual({ vivo: 'nuevo', congelado: '' });
  });

  it('ignora mensajes que no entiende', async () => {
    const { socket } = await conectada();
    socket.onmessage({ data: 'no es json' });
    socket.onmessage({ data: new ArrayBuffer(4) });
    socket.recibir({ tipo: 'otro' });
    socket.recibir({ tipo: 'reiniciado' });   // sin haberlo pedido: no desordena la cuenta
    socket.recibir({ tipo: 'parcial', texto: 'hola' });

    expect(textos).toEqual([{ vivo: 'hola', congelado: '' }]);
  });
});
