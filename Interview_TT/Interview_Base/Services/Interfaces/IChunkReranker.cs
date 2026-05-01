using Interview_Base.Models.Interview;

namespace Interview_Base.Services.Interfaces;

// Re-ranker de chunks recuperados de Qdrant. Se llama DESPUÉS de la búsqueda
// vectorial para re-ordenar los candidatos por relevancia real al query antes
// de inyectarlos en el system prompt del entrevistador.
public interface IChunkReranker
{
    // true si el re-ranker está habilitado. Las capas superiores consultan
    // esto para decidir si vale la pena pedir un pool mayor de candidatos.
    bool Enabled { get; }

    // Retorna los topK candidatos más relevantes al query, en orden.
    // Si el re-ranker falla o está deshabilitado, devuelve los primeros topK
    // del input sin cambios.
    Task<List<QdrantSearchResult>> RerankAsync(
        string query,
        List<QdrantSearchResult> candidates,
        int topK,
        CancellationToken ct = default);
}
