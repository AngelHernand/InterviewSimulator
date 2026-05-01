namespace Interview_Base.Models.Profiles;

public class ProfileCertification
{
    public int Id { get; set; }
    public int ITProfileId { get; set; }
    public string Name { get; set; } = null!;

    public virtual ITProfile Profile { get; set; } = null!;
}
