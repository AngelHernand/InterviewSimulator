using InterviewSimulator.Voz.Core.Interfaces;

namespace InterviewSimulator.Voz.Api;

/// <summary>
/// Carga los modelos en segundo plano en cuanto arranca el servicio, para que el
/// primer turno de la primera entrevista no pague la carga (12.6 s medidos con
/// Whisper small). No retrasa el arranque ni el health check: si alguien pide
/// antes de que termine, el motor espera la misma carga en lugar de repetirla.
/// </summary>
public sealed class PrecargaModelos(
    IReconocedorVoz reconocedor,
    ISintetizadorVoz sintetizador,
    ITranscriptorEnVivo enVivo,
    ILogger<PrecargaModelos> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        foreach (var motor in new object[] { sintetizador, reconocedor, enVivo })
        {
            if (motor is not IPrecargable precargable) continue;

            var nombre = motor.GetType().Name;
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // La carga de los modelos es síncrona por dentro: fuera del hilo de
                // arranque para no bloquear el inicio del servidor.
                await Task.Run(() => precargable.PrecargarAsync(ct), ct);
                log.LogInformation("Precarga de {Motor} lista en {Ms} ms", nombre, reloj.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Sin precarga el servicio sigue funcionando: carga en la primera petición.
                log.LogWarning(ex, "No se pudo precargar {Motor}; se cargará en la primera petición", nombre);
            }
        }
    }
}
