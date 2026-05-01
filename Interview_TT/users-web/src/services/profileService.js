import api from './api';

const profileService = {
  // Lista todas las áreas con conteo de perfiles
  async getAreas() {
    const response = await api.get('/profiles/areas');
    return response.data;
  },

  // Lista perfiles (opcional: filtros por área y/o nivel)
  async getProfiles({ areaId, level } = {}) {
    const params = new URLSearchParams();
    if (areaId != null) params.set('areaId', areaId);
    if (level) params.set('level', level);
    const qs = params.toString();
    const response = await api.get(`/profiles${qs ? `?${qs}` : ''}`);
    return response.data;
  },

  // Detalle de un perfil (todo su stack, certs, niveles)
  async getProfileById(id) {
    const response = await api.get(`/profiles/${id}`);
    return response.data;
  },

  // Stack del perfil filtrado por nivel (core vs complementario)
  async getProfileStack(id, level) {
    const response = await api.get(`/profiles/${id}/stack?level=${encodeURIComponent(level)}`);
    return response.data;
  },
};

export default profileService;
