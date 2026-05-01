using System.Collections.Generic;

namespace Interview_Base.DTOs.Profile;

public class ProfileStackDto
{
    public int ProfileId { get; set; }
    public string ProfileName { get; set; } = null!;
    public string Level { get; set; } = null!;
    public List<ProfileTechnologyDto> CoreTechnologies { get; set; } = new();
    public List<ProfileTechnologyDto> ComplementaryTechnologies { get; set; } = new();
}
