using System.Collections.Generic;

namespace Interview_Base.DTOs.Profile;

public class ITProfileListDto
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Icon { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int AreaId { get; set; }
    public string AreaName { get; set; } = null!;
    public string AreaColorHex { get; set; } = null!;
    public List<string> Levels { get; set; } = new();
    public int TechnologyCount { get; set; }
}
