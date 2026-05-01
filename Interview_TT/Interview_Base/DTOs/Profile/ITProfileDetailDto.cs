using System.Collections.Generic;

namespace Interview_Base.DTOs.Profile;

public class ITProfileDetailDto
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Icon { get; set; } = null!;
    public string Description { get; set; } = null!;
    public ITAreaDto Area { get; set; } = null!;
    public List<string> Levels { get; set; } = new();
    public List<ProfileTechnologyDto> Technologies { get; set; } = new();
    public List<string> Certifications { get; set; } = new();
}
