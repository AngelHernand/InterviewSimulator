import axios from 'axios';
import toast from 'react-hot-toast';
import { mensajeDeError } from './errores';

// Crear instancia de axios con configuración base
const api = axios.create({
  baseURL: '/api',
  headers: {
    'Content-Type': 'application/json',
  },
});

// Interceptor de request: agregar token JWT
api.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem('token');
    if (token) {
      config.headers.Authorization = `Bearer ${token}`;
    }
    return config;
  },
  (error) => Promise.reject(error)
);

// Un solo refresco a la vez. El servidor invalida el refresh token al emitir el
// nuevo: si dos peticiones con el JWT vencido refrescaban por su cuenta, la segunda
// usaba un token ya revocado, fallaba y mandaba al candidato al login a mitad de la
// entrevista (pasaba al reanudar, cuando salen juntas la lectura de la sesión y el
// ticket de la transcripción en vivo). Devuelve el JWT nuevo, o null si el servidor
// respondió sin éxito; rechaza si la petición falló.
let refrescoEnCurso = null;

function refrescarToken(refreshToken) {
  if (!refrescoEnCurso) {
    refrescoEnCurso = axios
      .post('/api/auth/refresh', { refreshToken })
      .then((response) => {
        if (!response.data.success) return null;
        const { token, refreshToken: newRefreshToken } = response.data.data;
        localStorage.setItem('token', token);
        localStorage.setItem('refreshToken', newRefreshToken);
        return token;
      })
      .finally(() => {
        refrescoEnCurso = null;
      });
  }
  return refrescoEnCurso;
}

// Interceptor de response: manejar errores y refresh token
api.interceptors.response.use(
  (response) => response,
  async (error) => {
    // Una peticion cancelada a proposito (por ejemplo al apagar el modo voz a
    // mitad de un turno) no es un fallo que haya que anunciar.
    if (axios.isCancel(error)) {
      return Promise.reject(error);
    }

    const originalRequest = error.config;

    // Si es 401 y no es un retry, intentar refresh token
    if (error.response?.status === 401 && !originalRequest._retry) {
      originalRequest._retry = true;

      const refreshToken = localStorage.getItem('refreshToken');
      if (refreshToken) {
        try {
          const token = await refrescarToken(refreshToken);
          if (token) {
            originalRequest.headers.Authorization = `Bearer ${token}`;
            return api(originalRequest);
          }
        } catch (refreshError) {
          // Refresh falló, limpiar tokens y redirigir a login
          localStorage.removeItem('token');
          localStorage.removeItem('refreshToken');
          localStorage.removeItem('user');
          window.location.href = '/login';
          return Promise.reject(refreshError);
        }
      } else {
        // No hay refresh token, redirigir a login
        localStorage.removeItem('token');
        localStorage.removeItem('user');
        window.location.href = '/login';
      }
    }

    // Mostrar error toast para otros errores
    // mensajeDeError tambien lee el cuerpo cuando llega como ArrayBuffer (la
    // sintesis de voz); antes ese caso mostraba 'Error de conexión' por error.
    const message = mensajeDeError(error);
    // `silencioso`: quien llama atiende el fallo por su cuenta (la transcripcion en
    // vivo es opcional y no debe llenar la pantalla de avisos si no esta disponible).
    if (error.response?.status !== 401 && !originalRequest?.silencioso) {
      toast.error(message);
    }

    return Promise.reject(error);
  }
);

export default api;
