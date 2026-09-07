using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Core;

/// <summary>
/// Catálogo de las 10 voces de Supertonic 3 y sorteo de la persona del
/// entrevistador.
///
/// PENDIENTE DE CONFIRMAR DE OÍDO: el proveedor documenta diez estilos —M1 a M5
/// masculinos y F1 a F5 femeninos— pero NO publica a qué speaker id corresponde
/// cada uno. El mapeo de abajo asume que siguen el mismo orden en que aparecen
/// listados en su documentación (los cinco masculinos y luego los cinco
/// femeninos). Es una inferencia razonable, no un dato verificado: hay que
/// escuchar las diez voces y corregir la tabla si no coincide. Mientras eso no
/// se confirme, un entrevistador podría presentarse como "Daniela" con voz de
/// hombre.
///
/// Las descripciones sí son textuales de la documentación del proveedor.
/// </summary>
public class CatalogoVocesSupertonic : ICatalogoVoces
{
    private static readonly EstiloVoz[] TodasLasVoces =
    {
        new() { Sid = 0, Estilo = "M1", Genero = GeneroVoz.Masculino, Descripcion = "Enérgica y animada, con confianza" },
        new() { Sid = 1, Estilo = "M2", Genero = GeneroVoz.Masculino, Descripcion = "Grave y robusta; calmada y seria" },
        new() { Sid = 2, Estilo = "M3", Genero = GeneroVoz.Masculino, Descripcion = "Pulida y con autoridad; confiable" },
        new() { Sid = 3, Estilo = "M4", Genero = GeneroVoz.Masculino, Descripcion = "Suave y de tono neutro; cercana" },
        new() { Sid = 4, Estilo = "M5", Genero = GeneroVoz.Masculino, Descripcion = "Cálida y de habla suave; serena" },
        new() { Sid = 5, Estilo = "F1", Genero = GeneroVoz.Femenino,  Descripcion = "Calmada, tono ligeramente grave; estable" },
        new() { Sid = 6, Estilo = "F2", Genero = GeneroVoz.Femenino,  Descripcion = "Brillante y alegre; juvenil" },
        new() { Sid = 7, Estilo = "F3", Genero = GeneroVoz.Femenino,  Descripcion = "Clara, estilo locutora profesional" },
        new() { Sid = 8, Estilo = "F4", Genero = GeneroVoz.Femenino,  Descripcion = "Nítida y segura; expresiva" },
        new() { Sid = 9, Estilo = "F5", Genero = GeneroVoz.Femenino,  Descripcion = "Amable y gentil; reposada" }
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
