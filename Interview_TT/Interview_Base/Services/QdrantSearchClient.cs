using System.Text.Json;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

public class QdrantSearchClient : IQdrantSearchClient
{
    private readonly HttpClient _http;
    private readonly ILogger<QdrantSearchClient> _logger;
    private readonly string _collectionName;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public QdrantSearchClient(HttpClient http, IConfiguration config, ILogger<QdrantSearchClient> logger)
    {
        _http = http;
        _logger = logger;
        _collectionName = config["Qdrant:CollectionName"] ?? "interview_questions";
    }

    public async Task<List<QdrantSearchResult>> SearchAsync(QdrantSearchRequest request, CancellationToken ct = default)
    {
        var must = new List<QdrantCondition>();

        if (!string.IsNullOrWhiteSpace(request.Category))
            must.Add(new QdrantCondition { Key = "category", Match = new QdrantMatch { Value = request.Category } });

        if (!string.IsNullOrWhiteSpace(request.DifficultyLevel))
            must.Add(new QdrantCondition { Key = "difficulty_level", Match = new QdrantMatch { Value = request.DifficultyLevel } });

        // Filtro de tecnologías: si hay lista (Fase 2 multi-tech) usamos `should` (OR);
        // si sólo hay una (legacy), la ponemos en `must`. Si ambos están, ganan las Technologies.
        var should = new List<QdrantCondition>();
        var techsNorm = (request.Technologies ?? new List<string>())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (techsNorm.Count > 1)
        {
            foreach (var t in techsNorm)
                should.Add(new QdrantCondition { Key = "tags", Match = new QdrantMatch { Value = t } });
        }
        else if (techsNorm.Count == 1)
        {
            must.Add(new QdrantCondition { Key = "tags", Match = new QdrantMatch { Value = techsNorm[0] } });
        }
        else if (!string.IsNullOrWhiteSpace(request.Technology))
        {
            must.Add(new QdrantCondition { Key = "tags", Match = new QdrantMatch { Value = request.Technology } });
        }

        QdrantFilter? filter = null;
        if (must.Count > 0 || should.Count > 0)
        {
            filter = new QdrantFilter
            {
                Must = must.Count > 0 ? must : null,
                Should = should.Count > 0 ? should : null
            };
        }

        // Pedir más resultados para poder aleatorizar la selección
        var fetchLimit = Math.Min(request.Limit * 4, 100);

        var scrollRequest = new QdrantScrollRequest
        {
            Filter = filter,
            Limit = fetchLimit,
            WithPayload = true,
            WithVector = false
        };

        var url = $"/collections/{_collectionName}/points/scroll";

        var techsLabel = techsNorm.Count > 0
            ? string.Join(",", techsNorm)
            : (request.Technology ?? "-");

        _logger.LogInformation("Buscando en Qdrant: colección={Collection}, categoría={Category}, nivel={Level}, techs={Techs}, límite={Limit}",
            _collectionName, request.Category, request.DifficultyLevel, techsLabel, request.Limit);

        var json = JsonSerializer.Serialize(scrollRequest, JsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _http.PostAsync(url, content, ct);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync(ct);
        var scrollResponse = JsonSerializer.Deserialize<QdrantScrollResponse>(responseBody, JsonOptions);

        var points = scrollResponse?.Result?.Points;
        if (points is null || points.Count == 0)
        {
            _logger.LogInformation("Qdrant no devolvió resultados para los filtros aplicados");
            return new List<QdrantSearchResult>();
        }

        // Aleatorizar y tomar solo los que necesitamos
        var shuffled = points.OrderBy(_ => Random.Shared.Next()).Take(request.Limit).ToList();

        var results = new List<QdrantSearchResult>();

        foreach (var point in shuffled)
        {
            if (point.Payload is null) continue;

            results.Add(new QdrantSearchResult
            {
                Text = GetPayloadString(point.Payload, "text"),
                QuestionText = GetPayloadString(point.Payload, "question_text"),
                Category = GetPayloadString(point.Payload, "category"),
                DifficultyLevel = GetPayloadString(point.Payload, "difficulty_level"),
                SourceName = GetPayloadString(point.Payload, "source_name")
            });
        }

        _logger.LogInformation("Qdrant devolvió {Count} resultados (de {Total} disponibles)", results.Count, points.Count);
        return results;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync("/collections", ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qdrant no está disponible en {BaseAddress}", _http.BaseAddress);
            return false;
        }
    }

    private static string GetPayloadString(Dictionary<string, object> payload, string key)
    {
        if (!payload.TryGetValue(key, out var value))
            return string.Empty;

        // System.Text.Json deserializa los valores como JsonElement
        if (value is JsonElement element)
            return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.ToString();

        return value?.ToString() ?? string.Empty;
    }
}
