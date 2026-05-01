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

    public virtual Usuario Usuario { get; set; } = null!;

    public virtual ICollection<InterviewMessage> Mensajes { get; set; } = new List<InterviewMessage>();

    public virtual ITProfile? Profile { get; set; }

    public virtual ICollection<InterviewSessionTechnology> SelectedTechnologies { get; set; }
        = new List<InterviewSessionTechnology>();
}
