using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Catálogo de las 10 voces de Supertonic 3 y sorteo de la persona del
/// entrevistador.
///
/// EL MAPEO SE MIDIÓ, NO SE SUPUSO. El proveedor documenta diez estilos —M1 a M5
/// masculinos y F1 a F5 femeninos— pero NO publica a qué speaker id corresponde
/// cada uno, y el orden en que los lista NO es el orden de los ids.
///
/// Se generó la misma frase con las diez voces y se estimó su frecuencia
/// fundamental por autocorrelación. Resultado (mediana sobre ~1300 tramos
/// sonoros de 40 ms por voz):
///
///   sid 0: 186.1 Hz    sid 5: 132.4 Hz
///   sid 1: 204.2 Hz    sid 6:  91.3 Hz
///   sid 2: 169.6 Hz    sid 7:  98.9 Hz
///   sid 3: 197.8 Hz    sid 8: 120.5 Hz
///   sid 4: 163.9 Hz    sid 9:  90.0 Hz
///
/// Ordenados, el mayor salto de la serie (31.5 Hz) cae justo entre el sid 4 y
/// el sid 5; los demás saltos van de 1 a 22 Hz. El corte natural es ahí, y el
/// grupo agudo es el de los ids 0 a 4. Por eso 0-4 son FEMENINAS y 5-9
/// MASCULINAS, al revés del orden en que la documentación los lista.
///
/// Las descripciones sí son textuales de la documentación del proveedor, y por
/// eso quedan emparejadas F1-F5 con los ids 0-4 y M1-M5 con los ids 5-9.
/// </summary>
public class CatalogoVocesSupertonic : ICatalogoVoces
{
    private static readonly EstiloVoz[] TodasLasVoces =
    {
        // Femeninas (F0 medida entre 163.9 y 204.2 Hz)
        new() { Sid = 0, Estilo = "F1", Genero = GeneroVoz.Femenino,  Descripcion = "Calmada, tono ligeramente grave; estable" },
        new() { Sid = 1, Estilo = "F2", Genero = GeneroVoz.Femenino,  Descripcion = "Brillante y alegre; juvenil" },
        new() { Sid = 2, Estilo = "F3", Genero = GeneroVoz.Femenino,  Descripcion = "Clara, estilo locutora profesional" },
        new() { Sid = 3, Estilo = "F4", Genero = GeneroVoz.Femenino,  Descripcion = "Nítida y segura; expresiva" },
        new() { Sid = 4, Estilo = "F5", Genero = GeneroVoz.Femenino,  Descripcion = "Amable y gentil; reposada" },
        // Masculinas (F0 medida entre 90.0 y 132.4 Hz)
        new() { Sid = 5, Estilo = "M1", Genero = GeneroVoz.Masculino, Descripcion = "Enérgica y animada, con confianza" },
        new() { Sid = 6, Estilo = "M2", Genero = GeneroVoz.Masculino, Descripcion = "Grave y robusta; calmada y seria" },
        new() { Sid = 7, Estilo = "M3", Genero = GeneroVoz.Masculino, Descripcion = "Pulida y con autoridad; confiable" },
        new() { Sid = 8, Estilo = "M4", Genero = GeneroVoz.Masculino, Descripcion = "Suave y de tono neutro; cercana" },
        new() { Sid = 9, Estilo = "M5", Genero = GeneroVoz.Masculino, Descripcion = "Cálida y de habla suave; serena" }
    };

    // Nombres comunes en México. Se sortean junto con la voz para que el nombre
    // que el modelo de lenguaje usará al presentarse concuerde con el timbre.
    private static readonly string[] NombresMasculinos =
        { "Daniel", "Ricardo", "Alejandro", "Fernando", "Miguel", "Eduardo", "Sergio", "Andrés" };

    private static readonly string[] NombresFemeninos =
        { "Daniela", "Gabriela", "Mariana", "Alejandra", "Fernanda", "Carolina", "Patricia", "Andrea" };

    private readonly Random _azar;

    /// <param name="semilla">
    /// Fijar la semilla hace el sorteo reproducible. Se usa en las pruebas; en
    /// producción se deja nulo para que cada sesión salga distinta.
    /// </param>
    public CatalogoVocesSupertonic(int? semilla = null)
        => _azar = semilla is null ? Random.Shared : new Random(semilla.Value);

    public IReadOnlyList<EstiloVoz> Voces => TodasLasVoces;

    public IReadOnlyList<EstiloVoz> PorGenero(GeneroVoz genero)
        => TodasLasVoces.Where(v => v.Genero == genero).ToList();

    public PersonaEntrevistador SortearPersona()
        => SortearPersona(_azar.Next(2) == 0 ? GeneroVoz.Masculino : GeneroVoz.Femenino);

    public PersonaEntrevistador SortearPersona(GeneroVoz genero)
    {
        var candidatas = PorGenero(genero);
        if (candidatas.Count == 0)
            throw new InvalidOperationException($"El catálogo no tiene voces de género {genero}.");

        var voz = candidatas[_azar.Next(candidatas.Count)];
        var nombres = genero == GeneroVoz.Masculino ? NombresMasculinos : NombresFemeninos;

        return new PersonaEntrevistador
        {
            Nombre = nombres[_azar.Next(nombres.Length)],
            Genero = genero,
            VozSid = voz.Sid
        };
    }
}
