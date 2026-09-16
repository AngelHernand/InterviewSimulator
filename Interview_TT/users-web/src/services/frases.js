// Una frase de menos de esto se junta con la siguiente: cada corte agrega una pausa
// breve y una petición de síntesis, y "Muy bien." sola no vale ese costo.
const MINIMO_CARACTERES = 20;

// Corta DESPUÉS de . ! ? … (y de las comillas o paréntesis que los cierren) cuando
// les sigue un espacio y luego algo que abre oración: mayúscula, ¿, ¡, dígito,
// comilla o paréntesis. Así ".NET", "3.5", "vs. lo" o "etc. con" no se parten.
const FIN_DE_FRASE = /(?<=[.!?…]["»”')\]]*)\s+(?=[¿¡"«“'(\p{Lu}\d])/u;

// Abreviaturas que terminan en punto y pueden ir seguidas de mayúscula ("Dr. Pérez",
// "EE. UU."), además de cualquier palabra de una o dos letras con punto.
const ABREVIATURA = /(?:^|\s)(?:\p{L}{1,2}|sra|srta|dra|lic|ing|mtro|mtra|prof|etc|aprox|núm|pág)\.$/iu;

// Sin letras ni dígitos (solo emojis o símbolos) no hay nada que decir: el
// servidor lo dejaría vacío y respondería con error.
const PRONUNCIABLE = /[\p{L}\p{N}]/u;

/**
 * Parte lo que dice el entrevistador en frases para decirlas una por una. La
 * primera empieza a sonar en cuanto se sintetiza, sin esperar a que esté lista
 * toda la respuesta: antes se generaba completa antes de decir nada, y con
 * respuestas de ~26 s de audio eso eran 12 a 16 s de silencio.
 *
 * @param {string} texto
 * @returns {string[]}
 */
export function partirEnFrases(texto) {
  const limpio = (texto ?? '').trim();
  if (!limpio) return [];

  // Piezas por fin de oración, sin cortar después de una abreviatura
  const piezas = [];
  for (const pieza of limpio.split(FIN_DE_FRASE).map((p) => p.trim()).filter(Boolean)) {
    const previa = piezas[piezas.length - 1];
    if (previa !== undefined && ABREVIATURA.test(previa)) piezas[piezas.length - 1] = `${previa} ${pieza}`;
    else piezas.push(pieza);
  }

  // Frases de un largo razonable y con algo que decir
  const esFrase = (t) => t.length >= MINIMO_CARACTERES && PRONUNCIABLE.test(t);
  const frases = [];
  let actual = '';
  for (const pieza of piezas) {
    actual = actual ? `${actual} ${pieza}` : pieza;
    if (esFrase(actual)) {
      frases.push(actual);
      actual = '';
    }
  }

  if (actual) {
    // Lo corto que sobra al final se pega a la frase anterior
    if (frases.length > 0) frases[frases.length - 1] = `${frases[frases.length - 1]} ${actual}`;
    else frases.push(actual);
  }

  return frases;
}

export default partirEnFrases;
