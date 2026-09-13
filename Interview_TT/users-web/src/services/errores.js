/**
 * Extrae el mensaje que el backend manda en su envoltorio { success, message }.
 *
 * Con responseType 'arraybuffer' (la sintesis de voz) el cuerpo de un error JSON
 * llega como bytes, y leer .message directo daba undefined: el usuario veia
 * "Error de conexión" en vez del motivo real.
 */
export function mensajeDeError(error, porOmision = 'Error de conexión') {
  let datos = error?.response?.data;

  const esBinario =
    Object.prototype.toString.call(datos) === '[object ArrayBuffer]' || ArrayBuffer.isView(datos);

  if (esBinario) {
    try {
      datos = JSON.parse(new TextDecoder().decode(datos));
    } catch {
      datos = null;   // no era JSON: por ejemplo la pagina HTML de un 413 de nginx
    }
  }

  return (datos && typeof datos === 'object' && datos.message) || porOmision;
}

/**
 * true cuando el servicio RECHAZO el mensaje con su propia respuesta (400 o 404
 * con success:false). En esos caminos el mensaje del candidato no se guardo, o el
 * servicio lo borro tras agotar sus reintentos. Cualquier otra falla (un 500 o 409
 * del middleware de excepciones, un 502/504 del proxy, la red caida o el tiempo
 * agotado) deja la duda de si quedo guardado.
 */
export function servidorRechazoMensaje(error) {
  const estado = error?.response?.status;
  return (estado === 400 || estado === 404) && error.response.data?.success === false;
}
