namespace Interview_Base.DTOs.Interview;

public class ConfigureInterviewRequestDto
{
    public int ProfileId { get; set; }
    public string Level { get; set; } = null!;              // "Junior" | "Mid" | "Senior"
    public List<int> SelectedTechnologyIds { get; set; } = new();
    public string TipoEntrevista { get; set; } = "mixta";   // "tecnica" | "behavioral" | "mixta"
    public int DuracionMinutos { get; set; } = 120;
}
