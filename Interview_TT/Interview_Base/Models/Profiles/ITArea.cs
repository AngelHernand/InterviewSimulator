using System.Collections.Generic;

namespace Interview_Base.Models.Profiles;

public class ITArea
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string ColorHex { get; set; } = null!;

    public virtual ICollection<ITProfile> Profiles { get; set; } = new List<ITProfile>();
}
