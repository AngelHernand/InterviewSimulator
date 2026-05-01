using System;
using System.Collections.Generic;

namespace Interview_Base.Models.Profiles;

public class Technology
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Category { get; set; } = null!;
    public string? ScrapingKeywords { get; set; }
    public bool IsScraped { get; set; }
    public DateTime? LastScrapedAt { get; set; }

    public virtual ICollection<ProfileTechnology> ProfileTechnologies { get; set; } = new List<ProfileTechnology>();
}
