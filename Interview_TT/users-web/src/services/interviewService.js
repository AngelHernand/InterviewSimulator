import api from './api';

const interviewService = {
  // Iniciar una nueva entrevista simulada (legacy — una sola tecnología)
  async startInterview(data) {
    const response = await api.post('/interviews', data, { timeout: 120000 });
    return response.data;
  },

  // Configurar una entrevista desde un perfil (Fase 2 — multi-tech)
  // payload: { profileId, level, selectedTechnologyIds: [1,2,3], tipoEntrevista, duracionMinutos }
  async configureInterview(data) {
    const response = await api.post('/interviews/configure', data, { timeout: 120000 });
    return response.data;
  },

  // Enviar mensaje del candidato y recibir respuesta del entrevistador.
  // Timeout 290 s, justo bajo el corte de nginx (300 s). Con 120 s el navegador se
  // rendia mientras el servidor seguia reintentando, y la respuesta quedaba
  // guardada sin que la pantalla la mostrara.
  async sendMessage(sessionId, mensaje) {
    const response = await api.post(`/interviews/${sessionId}/messages`, { mensaje }, { timeout: 290000 });
    return response.data;
  },

  // Finalizar entrevista y obtener evaluacion
  // Timeout 300s: la evaluación corre el LLM con prompt grande (~5K tokens),
  // puede tardar 1-3 min según el modelo y carga de la GPU.
  async endInterview(sessionId) {
    const response = await api.post(`/interviews/${sessionId}/end`, null, { timeout: 300000 });
    return response.data;
  },

  // Obtener sesion con historial de mensajes
  async getSession(sessionId) {
    const response = await api.get(`/interviews/${sessionId}`);
    return response.data;
  },

  // Listar sesiones del usuario (paginado)
  async getUserSessions(page = 1, pageSize = 10) {
    const response = await api.get(`/interviews?page=${page}&pageSize=${pageSize}`);
    return response.data;
  },

  // Obtener tecnologias disponibles desde datos scrapeados
  async getTechnologies() {
    const response = await api.get('/interviews/technologies');
    return response.data;
  },
};

export default interviewService;
