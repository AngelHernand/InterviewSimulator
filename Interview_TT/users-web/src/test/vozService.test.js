import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import api from '../services/api';
import vozService from '../services/vozService';

// Se usa la instancia REAL de axios del proyecto con un adaptador que captura la
// peticion ya transformada. El defecto que se cubre vive justo en esa
// transformacion: con la cabecera JSON por omision de `api`, axios convertia el
// FormData en el texto '{"audio":{}}' y el servidor respondia 415.
describe('vozService.transcribir', () => {
  let capturada;
  let adaptadorOriginal;

  const wavDe = (segundos) => new Blob([new Uint8Array(44 + 32000 * segundos)], { type: 'audio/wav' });

  beforeEach(() => {
    capturada = null;
    adaptadorOriginal = api.defaults.adapter;
    api.defaults.adapter = async (config) => {
      capturada = config;
      return { data: { success: true, data: { texto: 'hola' } }, status: 200, statusText: 'OK', headers: {}, config };
    };
  });

  afterEach(() => {
    api.defaults.adapter = adaptadorOriginal;
  });

  it('manda el audio como FormData, no serializado a JSON', async () => {
    await vozService.transcribir(wavDe(1), 'sesion-1');

    expect(typeof capturada.data).not.toBe('string');
    expect(capturada.data).toBeInstanceOf(FormData);
    expect(capturada.data.get('audio')).toBeTruthy();
    expect(capturada.url).toBe('/voz/transcribir?sessionId=sesion-1');
  });

  it('espera hasta justo antes del corte de nginx, sin importar el largo del turno', async () => {
    // Con la laptop en bateria un turno de 39 s tardo mas de 120 s y se perdia.
    for (const segundos of [1, 5, 39, 200]) {
      await vozService.transcribir(wavDe(segundos), 'x');
      expect(capturada.timeout).toBe(290000);   // nginx corta a los 300 s
    }
  });

  it('propaga la señal de cancelacion a axios', async () => {
    const control = new AbortController();
    await vozService.transcribir(wavDe(1), 'x', { signal: control.signal });
    expect(capturada.signal).toBe(control.signal);
  });
});
