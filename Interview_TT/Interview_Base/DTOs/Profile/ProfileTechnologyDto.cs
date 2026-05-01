namespace Interview_Base.DTOs.Profile;

public class ProfileTechnologyDto
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Category { get; set; } = null!;
    public bool IsCore { get; set; }
    public string MinLevel { get; set; } = null!;
    public bool IsScraped { get; set; }
}
