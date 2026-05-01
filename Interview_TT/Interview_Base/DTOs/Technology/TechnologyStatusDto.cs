namespace Interview_Base.DTOs.Technology;

public class TechnologyStatusDto
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Category { get; set; } = null!;
    public bool IsScraped { get; set; }
    public DateTime? LastScrapedAt { get; set; }
    public int DocumentCount { get; set; }
}
