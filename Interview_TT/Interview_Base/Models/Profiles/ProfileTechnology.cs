namespace Interview_Base.Models.Profiles;

public class ProfileTechnology
{
    public int ITProfileId { get; set; }
    public int TechnologyId { get; set; }
    public bool IsCore { get; set; }
    public SeniorityLevel MinLevel { get; set; }

    public virtual ITProfile Profile { get; set; } = null!;
    public virtual Technology Technology { get; set; } = null!;
}
