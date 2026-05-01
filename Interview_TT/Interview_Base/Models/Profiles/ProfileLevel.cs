namespace Interview_Base.Models.Profiles;

public class ProfileLevel
{
    public int Id { get; set; }
    public int ITProfileId { get; set; }
    public SeniorityLevel Level { get; set; }

    public virtual ITProfile Profile { get; set; } = null!;
}
