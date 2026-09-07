using FluentAssertions;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Tests.Unit;

/// <summary>
/// Cubre el sorteo de la persona del entrevistador. Lo que se protege aquí es
/// la garantía central del diseño: el nombre y la voz salen del MISMO sorteo,
/// así que no pueden contradecirse. Una entrevistadora llamada "Daniela" con
/// voz de hombre rompería la ilusión en la primera frase.
/// </summary>
public class CatalogoVocesTests
{
    private static readonly string[] NombresFemeninos =
        { "Daniela", "Gabriela", "Mariana", "Alejandra", "Fernanda", "Carolina", "Patricia", "Andrea" };

    [Fact]
    public void El_catalogo_tiene_diez_voces_repartidas_en_partes_iguales()
    {
        var catalogo = new CatalogoVocesSupertonic();

        catalogo.Voces.Should().HaveCount(10);
        catalogo.PorGenero(GeneroVoz.Masculino).Should().HaveCount(5);
        catalogo.PorGenero(GeneroVoz.Femenino).Should().HaveCount(5);
    }

    [Fact]
    public void Los_identificadores_son_unicos_y_van_del_cero_al_nueve()
    {
        var sids = new CatalogoVocesSupertonic().Voces.Select(v => v.Sid).ToList();

        sids.Should().OnlyHaveUniqueItems();
        sids.Should().BeEquivalentTo(Enumerable.Range(0, 10));
    }

    [Theory]
    [InlineData(GeneroVoz.Masculino)]
    [InlineData(GeneroVoz.Femenino)]
    public void La_voz_sorteada_siempre_pertenece_al_genero_pedido(GeneroVoz genero)
    {
        var catalogo = new CatalogoVocesSupertonic();
        var permitidas = catalogo.PorGenero(genero).Select(v => v.Sid).ToHashSet();

        // Muchas repeticiones: es un sorteo, un solo intento no prueba nada.
        for (var i = 0; i < 200; i++)
        {
            var persona = catalogo.SortearPersona(genero);
            persona.Genero.Should().Be(genero);
            permitidas.Should().Contain(persona.VozSid);
        }
    }

    [Fact]
    public void El_nombre_concuerda_con_el_genero_de_la_voz()
    {
        // Esta es LA garantía del diseño: el nombre con el que la IA se
        // presentará y el timbre que se oye vienen del mismo sorteo.
        var catalogo = new CatalogoVocesSupertonic();

        for (var i = 0; i < 200; i++)
        {
            var persona = catalogo.SortearPersona();
            var esNombreFemenino = NombresFemeninos.Contains(persona.Nombre);

            if (persona.Genero == GeneroVoz.Femenino)
                esNombreFemenino.Should().BeTrue($"'{persona.Nombre}' se asignó a una voz femenina");
            else
                esNombreFemenino.Should().BeFalse($"'{persona.Nombre}' se asignó a una voz masculina");
        }
    }

    [Fact]
    public void Con_la_misma_semilla_el_sorteo_se_repite_identico()
    {
        // Reproducibilidad: permite regenerar el audio exacto de una sesión
        // meses después, que para el reporte del trabajo terminal importa.
        var a = new CatalogoVocesSupertonic(semilla: 1234).SortearPersona();
        var b = new CatalogoVocesSupertonic(semilla: 1234).SortearPersona();

        b.Should().BeEquivalentTo(a);
    }

    [Fact]
    public void Sin_semilla_el_sorteo_varia_entre_sesiones()
    {
        var catalogo = new CatalogoVocesSupertonic();
        var sorteos = Enumerable.Range(0, 60).Select(_ => catalogo.SortearPersona()).ToList();

        // Con 10 voces y 16 nombres, 60 sorteos idénticos serían imposibles.
        sorteos.Select(p => (p.Nombre, p.VozSid)).Distinct().Should().HaveCountGreaterThan(1);
    }

    [Fact]
    public void Cada_voz_trae_su_estilo_y_descripcion_documentados()
    {
        foreach (var voz in new CatalogoVocesSupertonic().Voces)
        {
            voz.Estilo.Should().NotBeNullOrWhiteSpace();
            voz.Descripcion.Should().NotBeNullOrWhiteSpace();
        }
    }
}
