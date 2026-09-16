import { describe, it, expect } from 'vitest';
import { partirEnFrases } from '../services/frases';

describe('partirEnFrases', () => {
  it('corta en frases y conserva la puntuación', () => {
    expect(partirEnFrases(
      'Gracias por compartir tu experiencia. Me llamó la atención tu proyecto de pagos. ¿Cómo manejaste los errores?',
    )).toEqual([
      'Gracias por compartir tu experiencia.',
      'Me llamó la atención tu proyecto de pagos.',
      '¿Cómo manejaste los errores?',
    ]);
  });

  it('no parte .NET, Node.js ni números con punto', () => {
    const texto = 'Usaste .NET 8 y Node.js en la versión 3.5 del sistema, ¿verdad?';
    expect(partirEnFrases(texto)).toEqual([texto]);
  });

  it('junta las frases muy cortas con la siguiente', () => {
    expect(partirEnFrases('Muy bien. Entiendo. Ahora cuéntame cómo probaste ese servicio.'))
      .toEqual(['Muy bien. Entiendo. Ahora cuéntame cómo probaste ese servicio.']);
  });

  it('una frase corta al final se pega a la anterior', () => {
    expect(partirEnFrases('Háblame de tu último proyecto con React. ¿Te parece?'))
      .toEqual(['Háblame de tu último proyecto con React. ¿Te parece?']);
  });

  it('corta también tras signos de exclamación, comillas o paréntesis de cierre', () => {
    expect(partirEnFrases('¡Excelente respuesta! (Eso me gusta mucho.) Sigamos con otro tema distinto.'))
      .toEqual(['¡Excelente respuesta!', '(Eso me gusta mucho.)', 'Sigamos con otro tema distinto.']);
  });

  it('no corta después de abreviaturas ni siglas', () => {
    const casos = [
      'Si comparas REST vs. lo que hiciste con gRPC, ¿qué elegirías hoy?',
      'Mencionaste pruebas unitarias, de integración, etc. con qué herramientas las corrías?',
      'Trabajaste con clientes de EE. UU. y de México en el mismo proyecto, ¿verdad?',
      'Dame un ejemplo, p. ej. un servicio que hayas diseñado desde cero.',
      'Aplicaste los principios S.O.L.I.D. en ese proyecto de pagos, ¿cierto?',
      'Me lo comentó el Dr. Pérez cuando revisamos tu currículum en la mañana.',
    ];
    for (const texto of casos) expect(partirEnFrases(texto)).toEqual([texto]);
  });

  it('un final de solo emojis o símbolos no queda como frase aparte', () => {
    expect(partirEnFrases('¿Estás listo para la siguiente pregunta? «👍👍👍👍👍👍👍👍👍👍»'))
      .toEqual(['¿Estás listo para la siguiente pregunta? «👍👍👍👍👍👍👍👍👍👍»']);
  });

  it('respeta los saltos de línea entre frases', () => {
    expect(partirEnFrases('Primera frase bastante larga aquí.\n\nSegunda frase también larga aquí.'))
      .toEqual(['Primera frase bastante larga aquí.', 'Segunda frase también larga aquí.']);
  });

  it('sin texto no hay frases', () => {
    expect(partirEnFrases('')).toEqual([]);
    expect(partirEnFrases('   ')).toEqual([]);
    expect(partirEnFrases(null)).toEqual([]);
  });
});
