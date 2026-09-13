import { describe, it, expect } from 'vitest';
import { mensajeDeError, servidorRechazoMensaje } from '../services/errores';

const bytes = (texto) => new TextEncoder().encode(texto).buffer;

describe('mensajeDeError', () => {
  it('lee el mensaje de un cuerpo JSON normal', () => {
    const error = { response: { data: { success: false, message: 'Sesión no encontrada' } } };
    expect(mensajeDeError(error)).toBe('Sesión no encontrada');
  });

  it('decodifica el cuerpo cuando llega como ArrayBuffer, como en la sintesis de voz', () => {
    const error = { response: { data: bytes(JSON.stringify({ success: false, message: 'No se pudo sintetizar el texto.' })) } };
    expect(mensajeDeError(error)).toBe('No se pudo sintetizar el texto.');
  });

  it('usa el texto por omision si no hay cuerpo o no es JSON', () => {
    expect(mensajeDeError({})).toBe('Error de conexión');
    expect(mensajeDeError({ response: { data: bytes('<html>413 Request Entity Too Large</html>') } })).toBe('Error de conexión');
  });
});

describe('servidorRechazoMensaje', () => {
  const conRespuesta = (status, data) => ({ response: { status, data } });

  it('reconoce el rechazo propio del servicio: 400 o 404 con success false', () => {
    expect(servidorRechazoMensaje(conRespuesta(400, { success: false, message: 'El entrevistador tardó demasiado' }))).toBe(true);
    expect(servidorRechazoMensaje(conRespuesta(404, { success: false, message: 'Sesión no encontrada' }))).toBe(true);
  });

  it('no lo da por rechazado cuando no se sabe si quedo guardado', () => {
    expect(servidorRechazoMensaje(conRespuesta(500, { success: false, message: 'Ha ocurrido un error interno del servidor.' }))).toBe(false);
    expect(servidorRechazoMensaje(conRespuesta(409, { success: false, message: 'conflicto' }))).toBe(false);
    expect(servidorRechazoMensaje(conRespuesta(504, '<html>504 Gateway Time-out</html>'))).toBe(false);
    expect(servidorRechazoMensaje(new Error('Network Error'))).toBe(false);
  });
});
