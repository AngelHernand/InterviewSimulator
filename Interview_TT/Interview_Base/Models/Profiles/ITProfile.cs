using System.Collections.Generic;

namespace Interview_Base.Models.Profiles;

public class ITProfile
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Icon { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int ITAreaId { get; set; }

    public virtual ITArea Area { get; set; } = null!;
    public virtual ICollection<ProfileLevel> AvailableLevels { get; set; } = new List<ProfileLevel>();
    public virtual ICollection<ProfileTechnology> ProfileTechnologies { get; set; } = new List<ProfileTechnology>();
    public virtual ICollection<ProfileCertification> Certifications { get; set; } = new List<ProfileCertification>();
}
