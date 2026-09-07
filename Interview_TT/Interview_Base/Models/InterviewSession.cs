using System;
using System.Collections.Generic;
using Interview_Base.Models.Profiles;

namespace Interview_Base.Models;

public partial class InterviewSession
{
    public Guid Id { get; set; }

    public Guid UsuarioId { get; set; }

    public string TipoEntrevista { get; set; } = null!; // "tecnica", "behavioral", "mixta"

    // Legacy (Fase 1): snapshot de una sola tecnología. A partir de Fase 2 se
    // deja como etiqueta descriptiva (primera tech seleccionada o nombre del
    // perfil). Las tecnologías reales viven en SelectedTechnologies.
    public string? Tecnologia { get; set; }

    public string Nivel { get; set; } = null!; // "Junior", "Mid", "Senior"

    public string Estado { get; set; } = null!; // "EnCurso", "Finalizada", "Cancelada"

    public string SystemPrompt { get; set; } = null!;

    public string? ContextoRecuperado { get; set; }

    public DateTime FechaInicio { get; set; }

    public DateTime? FechaFin { get; set; }

    public string? EvaluacionJson { get; set; }

    public int DuracionMinutos { get; set; }

    // Perfil elegido (Fase 2). Nullable para sesiones legacy creadas antes
    // del sistema de perfiles.
    public int? ITProfileId { get; set; }

    // ── Persona del entrevistador (Prototipo IV, módulo de voz) ──
    // Se sortea UNA vez al configurar la sesión y se guarda. El nombre se le
    // impone al modelo en el prompt, así que la voz que se escucha y el nombre
    // con el que se presenta no pueden contradecirse: salen del mismo sorteo.
    // Guardar el sid permite además regenerar el audio idéntico de una sesión
    // meses después. Nullable para las sesiones creadas antes del módulo de voz.

    /// <summary>Nombre con el que el entrevistador se presenta.</summary>
    public string? EntrevistadorNombre { get; set; }

    /// <summary>"Masculino" | "Femenino".</summary>
    public string? EntrevistadorGenero { get; set; }

    /// <summary>Identificador de la voz en el sintetizador.</summary>
    public int? VozSid { get; set; }

    public virtual Usuario Usuario { get; set; } = null!;

    public virtual ICollection<InterviewMessage> Mensajes { get; set; } = new List<InterviewMessage>();

    public virtual ITProfile? Profile { get; set; }

    public virtual ICollection<InterviewSessionTechnology> SelectedTechnologies { get; set; }
        = new List<InterviewSessionTechnology>();
}
