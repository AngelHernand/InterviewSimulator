namespace InterviewSimulator.Voz.Api;

/// <summary>Ticket de un solo uso para abrir el WebSocket de transcripción en vivo.</summary>
public record TicketEnVivoResponse
{
    public string Ticket { get; init; } = string.Empty;
}

/// <summary>Petición de síntesis. El sid viene de la sesión: aquí no se elige.</summary>
public record SintetizarRequest
{
    public string Texto { get; init; } = string.Empty;

    /// <summary>Voz de la persona del entrevistador de esa sesión.</summary>
    public int VozSid { get; init; }

    /// <summary>Opcional, solo para trazabilidad en los logs.</summary>
    public Guid? SessionId { get; init; }
}

/// <summary>
/// Envoltorio de respuesta. Se replica la forma de ApiResponseDto de
/// Interview_Base para que el frontend consuma los dos servicios igual.
/// </summary>
public record RespuestaVoz<T>
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public T? Data { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static RespuestaVoz<T> Ok(T datos, string mensaje = "OK")
        => new() { Success = true, Message = mensaje, Data = datos };

    public static RespuestaVoz<T> Fail(string mensaje, params string[] errores)
        => new() { Success = false, Message = mensaje, Errors = errores };
}

/// <summary>Lo que devuelve una transcripción, ya listo para el frontend.</summary>
public record TranscripcionResponse
{
    public string Texto { get; init; } = string.Empty;
    public double DuracionAudio { get; init; }
    public long MilisegundosProceso { get; init; }
    public double FactorTiempoReal { get; init; }
    public int TokensConMarca { get; init; }
    public string Motor { get; init; } = string.Empty;

    /// <summary>
    /// Métricas de ritmo derivadas de las marcas de tiempo. Vienen en null si
    /// el motor no entregó marcas por token.
    /// </summary>
    public CadenciaResponse? Cadencia { get; init; }
}

/// <summary>
/// Medidas objetivas del habla del candidato. Son mediciones directas sobre
/// los tiempos, no inferencias sobre su estado emocional: "habló a 180 palabras
/// por minuto con 3 pausas largas" es un hecho verificable.
/// </summary>
public record CadenciaResponse
{
    public double PalabrasPorMinuto { get; init; }
    public int Palabras { get; init; }
    public int PausasLargas { get; init; }
    public double PausaMasLarga { get; init; }
    public double SegundosHablando { get; init; }
}

/// <summary>Una voz del catálogo, para que el frontend pueda mostrarlas.</summary>
public record VozResponse
{
    public int Sid { get; init; }
    public string Estilo { get; init; } = string.Empty;
    public string Genero { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
}
