import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import axios from 'axios';
import api from '../services/api';

vi.mock('react-hot-toast', () => ({ default: { error: vi.fn() } }));

// El servidor revoca el refresh token al emitir uno nuevo. Con dos peticiones que
// vencen a la vez, un refresco por cada una mandaba al login a mitad de la entrevista.
describe('api: refresco del JWT', () => {
  let adaptadorOriginal;
  let postOriginal;

  beforeEach(() => {
    localStorage.clear();
    localStorage.setItem('token', 'vencido');
    localStorage.setItem('refreshToken', 'r1');
    adaptadorOriginal = api.defaults.adapter;
    postOriginal = axios.post;
  });

  afterEach(() => {
    api.defaults.adapter = adaptadorOriginal;
    axios.post = postOriginal;
  });

  // Responde 401 al JWT vencido y 200 al nuevo
  function servidor() {
    const vistos = [];
    api.defaults.adapter = async (config) => {
      const auth = config.headers.Authorization;
      vistos.push(`${config.url} ${auth}`);
      if (auth === 'Bearer vencido') {
        const error = new Error('401');
        error.config = config;
        error.response = { status: 401, data: {}, config };
        throw error;
      }
      return { data: { success: true, url: config.url }, status: 200, statusText: 'OK', headers: {}, config };
    };
    return vistos;
  }

  it('dos peticiones vencidas a la vez comparten un solo refresco y ambas se reintentan', async () => {
    servidor();
    let soltar;
    const refresco = vi.fn(() => new Promise((r) => { soltar = r; }));
    axios.post = refresco;

    const a = api.get('/interviews/abc');
    const b = api.post('/voz/vivo/ticket', null, { silencioso: true });
    await vi.waitFor(() => expect(refresco).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 20));   // la segunda ya recibió su 401
    soltar({ data: { success: true, data: { token: 'nuevo', refreshToken: 'r2' } } });

    const [ra, rb] = await Promise.all([a, b]);
    expect(refresco).toHaveBeenCalledTimes(1);
    expect(refresco).toHaveBeenCalledWith('/api/auth/refresh', { refreshToken: 'r1' });
    expect(ra.data.url).toBe('/interviews/abc');
    expect(rb.data.url).toBe('/voz/vivo/ticket');
    expect(localStorage.getItem('refreshToken')).toBe('r2');
  });

  it('un refresco posterior, ya terminado el anterior, vuelve a pedirse', async () => {
    servidor();
    const refresco = vi.fn()
      .mockResolvedValueOnce({ data: { success: true, data: { token: 'nuevo', refreshToken: 'r2' } } })
      .mockResolvedValueOnce({ data: { success: true, data: { token: 'otro', refreshToken: 'r3' } } });
    axios.post = refresco;

    await api.get('/interviews/abc');
    localStorage.setItem('token', 'vencido');
    await api.get('/interviews/abc');

    expect(refresco).toHaveBeenCalledTimes(2);
    expect(refresco.mock.calls[1][1]).toEqual({ refreshToken: 'r2' });
  });
});
