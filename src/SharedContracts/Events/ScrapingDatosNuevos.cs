namespace SharedContracts.Events;

/// <summary>
/// Evento publicado por Scraping_module cuando una corrida del scraping worker
/// finaliza con contenido nuevo. Permite al RAG worker despertar on-demand
/// y/o notificar al interview-api para invalidar cachés de contexto.
/// </summary>
public record ScrapingDatosNuevos
{
    public string SourceName { get; init; } = string.Empty;
    public int QuestionsNew { get; init; }
    public int DocumentsNew { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
