using Interview_Base.Models;

namespace Interview_Base.Models.Profiles;

// Junction N:M entre InterviewSession y Technology — usado por Fase 2
// para persistir las tecnologías elegidas por el candidato al configurar
// una entrevista multi-tech.
public class InterviewSessionTechnology
{
    public Guid InterviewSessionId { get; set; }
    public int TechnologyId { get; set; }

    public virtual InterviewSession Session { get; set; } = null!;
    public virtual Technology Technology { get; set; } = null!;
}
