namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Tope de conexiones en vivo abiertas a la vez. Todas decodifican bajo el mismo
/// cerrojo del modelo: sin tope, alguien abriendo muchas dejaría sin texto en vivo a
/// los demás y frenaría también la transcripción y la síntesis del servicio.
/// </summary>
public sealed class LimiteSesionesEnVivo
{
    private readonly int _maximo;
    private int _abiertas;

    public LimiteSesionesEnVivo(int maximo)
    {
        _maximo = Math.Max(1, maximo);
    }

    public int Abiertas => Volatile.Read(ref _abiertas);

    /// <summary>true si hay lugar; en ese caso hay que llamar a <see cref="Salir"/> al terminar.</summary>
    public bool IntentarEntrar()
    {
        while (true)
        {
            var actuales = Volatile.Read(ref _abiertas);
            if (actuales >= _maximo) return false;
            if (Interlocked.CompareExchange(ref _abiertas, actuales + 1, actuales) == actuales) return true;
        }
    }

    public void Salir()
    {
        while (true)
        {
            var actuales = Volatile.Read(ref _abiertas);
            if (actuales == 0) return;
            if (Interlocked.CompareExchange(ref _abiertas, actuales - 1, actuales) == actuales) return;
        }
    }
}
