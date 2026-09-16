namespace InterviewSimulator.Voz.Core.Interfaces;

/// <summary>
/// Reconocimiento en streaming: va devolviendo el texto mientras el candidato
/// habla, para mostrárselo en pantalla. No sustituye a <see cref="IReconocedorVoz"/>:
/// la transcripción que se guarda y se manda al entrevistador sigue siendo la final.
/// </summary>
public interface ITranscriptorEnVivo
{
    /// <summary>false si el modelo no está instalado o la función está apagada.</summary>
    bool Disponible { get; }

    /// <param name="idioma">Locale del modelo; null usa el configurado.</param>
    ISesionEnVivo CrearSesion(string? idioma = null);
}

/// <summary>
/// Una transcripción en curso. No es segura entre hilos: la usa una sola conexión.
/// </summary>
public interface ISesionEnVivo : IDisposable
{
    /// <summary>Agrega audio PCM a 16 kHz y devuelve el texto reconocido hasta ahora.</summary>
    string Agregar(float[] muestras);

    /// <summary>Cierra la entrada y devuelve el texto final de lo recibido.</summary>
    string Terminar();

    /// <summary>Empieza de cero, por ejemplo al comenzar un turno nuevo.</summary>
    void Reiniciar();
}
