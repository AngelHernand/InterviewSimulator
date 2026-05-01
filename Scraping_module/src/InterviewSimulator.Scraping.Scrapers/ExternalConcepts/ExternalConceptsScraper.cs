using HtmlAgilityPack;
using InterviewSimulator.Scraping.Core.Configuration;
using InterviewSimulator.Scraping.Core.Models;
using InterviewSimulator.Scraping.Core.Models.Enums;
using InterviewSimulator.Scraping.Scrapers.Base;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InterviewSimulator.Scraping.Scrapers.ExternalConcepts;

// Scraper dedicado a fuentes canónicas de CONCEPTOS — diseño de sistemas,
// seguridad, metodologías y arquitectura cloud. PARTE 4 (opción 4) del
// sistema de perfiles de TI: cubre techs del catálogo que no salen en
// los scrapers site-driven (System Design, OWASP Top 10, Scrum, 12 Factor).
//
// Cada URL se mapea a una Technology específica del catálogo para que
// Qdrant pueda filtrarla por tag al configurar entrevistas.
public class ExternalConceptsScraper : BaseScraper
{
    public override string SourceName => "ExternalConcepts";
    public override SourceType SourceType => SourceType.EducationalPlatform;

    // (URL, Technology, ContentType, SelectorHint) — el selector es un XPath
    // opcional para cuando //article o //main no aciertan en el sitio.
    private static readonly (string Url, string Tech, ContentType CType, string? Selector)[] Sources =
    [
        // ── System Design Primer (Donne Martin) ──────────────────────────
        ("https://github.com/donnemartin/system-design-primer/blob/master/README.md",
         "System Design", ContentType.Guide, "//article[contains(@class,'markdown-body')]"),

        // ── OWASP Top 10 (2021) ──────────────────────────────────────────
        ("https://owasp.org/Top10/",                  "OWASP Top 10", ContentType.Guide, null),
        ("https://owasp.org/Top10/A01_2021-Broken_Access_Control/",              "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A02_2021-Cryptographic_Failures/",             "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A03_2021-Injection/",                          "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A04_2021-Insecure_Design/",                    "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A05_2021-Security_Misconfiguration/",          "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A06_2021-Vulnerable_and_Outdated_Components/", "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A07_2021-Identification_and_Authentication_Failures/", "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A08_2021-Software_and_Data_Integrity_Failures/", "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A09_2021-Security_Logging_and_Monitoring_Failures/", "OWASP Top 10", ContentType.Article, null),
        ("https://owasp.org/Top10/A10_2021-Server-Side_Request_Forgery_%28SSRF%29/", "OWASP Top 10", ContentType.Article, null),

        // ── Scrum Guide oficial ──────────────────────────────────────────
        ("https://scrumguides.org/scrum-guide.html", "Scrum", ContentType.Guide, null),

        // ── 12 Factor App (arquitectura cloud-native) ────────────────────
        ("https://12factor.net/",                    "Architecture Patterns", ContentType.Guide, null),
        ("https://12factor.net/codebase",            "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/dependencies",        "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/config",              "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/backing-services",    "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/build-release-run",   "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/processes",           "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/port-binding",        "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/concurrency",         "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/disposability",       "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/dev-prod-parity",     "Architecture Patterns", ContentType.Article, null),
        ("https://12factor.net/logs",                "Observability", ContentType.Article, null),
        ("https://12factor.net/admin-processes",     "Architecture Patterns", ContentType.Article, null),
    ];

    public ExternalConceptsScraper(
        ILogger<ExternalConceptsScraper> logger,
        IOptions<ScrapingSettings> settings,
        IHttpClientFactory httpClientFactory)
        : base(logger, settings, httpClientFactory)
    {
    }

    public override async Task<ScrapingResult> ScrapeAsync(CancellationToken cancellationToken = default)
    {
        var result = new ScrapingResult();
        Logger.LogInformation("[{Source}] Iniciando scraping de {Count} fuentes canónicas de conceptos",
            SourceName, Sources.Length);

        for (int i = 0; i < Sources.Length; i++)
        {
            if (cancellationToken.IsCancellationRequested) break;

            var (url, tech, ctype, selector) = Sources[i];

            Logger.LogInformation("[{Source}] ({N}/{Total}) [tech={Tech}] → {Url}",
                SourceName, i + 1, Sources.Length, tech, url);

            try
            {
                await ScrapePageAsync(url, tech, ctype, selector, result, cancellationToken);
                await ApplyRateLimitAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "[{Source}] Error en {Url}", SourceName, url);
                result.Errors.Add($"Error en {url}: {ex.Message}");
            }
        }

        result.TotalDocumentsFound = result.Documents.Count;
        result.TotalQuestionsFound = result.Questions.Count;
        Logger.LogInformation("[{Source}] Completado: {Docs} documentos de {Urls} URLs",
            SourceName, result.Documents.Count, Sources.Length);

        return result;
    }

    private async Task ScrapePageAsync(
        string url, string technology, ContentType contentType, string? customSelector,
        ScrapingResult result, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("User-Agent", GetRandomUserAgent());

        var response = await HttpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogDebug("[{Source}] HTTP {Status} en {Url}", SourceName, (int)response.StatusCode, url);
            return;
        }

        var html = await response.Content.ReadAsStringAsync(ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        // Selector: custom > article > main > content div
        HtmlNode? contentNode = null;
        if (!string.IsNullOrWhiteSpace(customSelector))
            contentNode = doc.DocumentNode.SelectSingleNode(customSelector);

        contentNode ??= doc.DocumentNode.SelectSingleNode("//article")
                     ?? doc.DocumentNode.SelectSingleNode("//main")
                     ?? doc.DocumentNode.SelectSingleNode("//div[contains(@class,'content')]")
                     ?? doc.DocumentNode.SelectSingleNode("//body");

        if (contentNode == null)
        {
            Logger.LogDebug("[{Source}] Sin nodo de contenido en {Url}", SourceName, url);
            return;
        }

        var pageTitle = doc.DocumentNode.SelectSingleNode("//h1")?.InnerText?.Trim()
                     ?? doc.DocumentNode.SelectSingleNode("//title")?.InnerText?.Trim()
                     ?? technology;

        var docs = ExtractDocumentsFromHtml(
            contentNode.InnerHtml, pageTitle, url, "ExternalConcepts",
            sourceId: 0, technology: technology, contentType: contentType);

        result.Documents.AddRange(docs);
        Logger.LogInformation("[{Source}]     → {Count} chunks extraídos (\"{Title}\")",
            SourceName, docs.Count, Truncate(pageTitle, 60));
    }

    private static string Truncate(string s, int max)
        => string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max] + "…");
}
