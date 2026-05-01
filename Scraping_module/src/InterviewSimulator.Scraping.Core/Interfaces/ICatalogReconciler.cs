namespace InterviewSimulator.Scraping.Core.Interfaces;

// Reconcilia el catálogo de tecnologías en UsersDB (del sistema de perfiles)
// contra el contenido scrapeado en InterviewSimulator.ScrapedQuestions.
// PARTE 4 del prompt IT Profiles — permite que el admin vea el estado al día
// en /api/technologies/scraping-status sin esperar al próximo arranque de la API.
public interface ICatalogReconciler
{
    // Marca IsScraped=true y LastScrapedAt=NOW para cada Technology.Name que
    // aparece en ScrapedQuestions. Retorna el número de filas actualizadas.
    Task<int> ReconcileScrapedTechnologiesAsync(CancellationToken ct = default);
}
