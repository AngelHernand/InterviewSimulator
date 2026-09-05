using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Interview_Base.DTOs.Interview;

public class InterviewEvaluationDto
{
    public double PuntuacionGeneral { get; set; }

    // Compatibilidad: campo histórico. El prompt nuevo emite NivelEsperado +
    // NivelDemostrado por separado; este se conserva por evaluaciones legacy
    // y se sincroniza con NivelEsperado al serializar.
    public string NivelEvaluado { get; set; } = string.Empty;

    // Nuevos campos del prompt enriquecido (todos opcionales para compat).
    public string? NivelEsperado { get; set; }
    public string? NivelDemostrado { get; set; }
    public string? BrechaDeNivel { get; set; }

    public List<CompetenciaEvaluadaDto> Competencias { get; set; } = new();

    public CalidadStarDto? CalidadSTAR { get; set; }

    public string ResumenGeneral { get; set; } = string.Empty;
    public List<string> Fortalezas { get; set; } = new();

    // AreasDeMejora ahora son objetos con detalle + tipo de falla. El
    // JsonConverter permite leer también el formato legacy (lista de strings),
    // convirtiendo cada string en un AreaDeMejoraDto con solo el campo `Area`.
    [JsonConverter(typeof(AreasDeMejoraConverter))]
    public List<AreaDeMejoraDto> AreasDeMejora { get; set; } = new();

    public List<string>? RoadmapMejora { get; set; }

    public string Recomendacion { get; set; } = string.Empty; // "Apto", "Con reservas", "No apto"
}

public class CompetenciaEvaluadaDto
{
    public string Nombre { get; set; } = string.Empty;
    public int Puntuacion { get; set; } // 1-5

    // Nuevos campos opcionales del prompt enriquecido.
    public int? Peso { get; set; } // porcentaje del peso relativo (suman 100)
    public List<string>? TiposDeFalla { get; set; }

    public string Justificacion { get; set; } = string.Empty;
}

public class CalidadStarDto
{
    public bool UsaExperienciasReales { get; set; }
    public string EstructuraRespuestas { get; set; } = string.Empty;
    public string Observaciones { get; set; } = string.Empty;
}

public class AreaDeMejoraDto
{
    public string Area { get; set; } = string.Empty;
    public string? Detalle { get; set; }
    public string? TipoFalla { get; set; } // knowledge_gap, mala_articulacion, etc.
}

// Convierte una entrada JSON que puede venir como string (formato legacy)
// o como objeto (formato nuevo) hacia AreaDeMejoraDto. Esto permite que
// evaluaciones generadas con el prompt viejo sigan deserializándose.
public class AreasDeMejoraConverter : JsonConverter<List<AreaDeMejoraDto>>
{
    public override List<AreaDeMejoraDto> Read(
        ref Utf8JsonReader reader, System.Type typeToConvert, JsonSerializerOptions options)
    {
        var result = new List<AreaDeMejoraDto>();
        if (reader.TokenType != JsonTokenType.StartArray) return result;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                result.Add(new AreaDeMejoraDto { Area = reader.GetString() ?? string.Empty });
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                using var doc = JsonDocument.ParseValue(ref reader);
                var item = new AreaDeMejoraDto();
                var root = doc.RootElement;
                if (root.TryGetProperty("area", out var area))
                    item.Area = area.GetString() ?? string.Empty;
                if (root.TryGetProperty("detalle", out var detalle))
                    item.Detalle = detalle.GetString();
                if (root.TryGetProperty("tipoFalla", out var tipoFalla))
                    item.TipoFalla = tipoFalla.GetString();
                result.Add(item);
            }
        }
        return result;
    }

    public override void Write(
        Utf8JsonWriter writer, List<AreaDeMejoraDto> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
        {
            writer.WriteStartObject();
            writer.WriteString("area", item.Area);
            if (item.Detalle is not null) writer.WriteString("detalle", item.Detalle);
            if (item.TipoFalla is not null) writer.WriteString("tipoFalla", item.TipoFalla);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}
