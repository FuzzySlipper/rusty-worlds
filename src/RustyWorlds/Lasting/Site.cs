namespace RustyWorlds.Lasting;

/// <summary>A house, a gate or a bridge, as it is now.</summary>
public sealed class Site
{
    internal Site(Sites of, SitePlan plan)
    {
        (Of, Plan) = (of, plan);
        SitePart[] parts = new SitePart[plan.Parts.Count];
        for (int i = 0; i < parts.Length; i++) parts[i] = new SitePart(this, plan.Parts[i]);
        Parts = parts;
        foreach (SitePart part in parts)
        {
            if (Array.Find(parts, other => other != part && other.Name == part.Name) is not null) throw new ArgumentException($"'{plan.Name}' has two parts '{part.Name}'.", nameof(plan));
            part.RestsOn = [.. part.Plan.RestsOn.Select(Part)];
            part.SpreadsTo = [.. part.Plan.SpreadsTo.Select(Part)];
            foreach (SitePart below in part.RestsOn)
                if (Array.IndexOf(parts, below) >= Array.IndexOf(parts, part)) throw new ArgumentException($"{part} rests on {below}, which has to come before it.", nameof(plan));
        }
    }

    internal Sites Of { get; }
    public SitePlan Plan { get; }
    public string Name => Plan.Name;
    public IReadOnlyList<SitePart> Parts { get; }

    /// <summary>Whether it is near the player, so that what is finer there decides about what goes on (<see cref="OngoingKind.FinerNear"/>).</summary>
    public bool IsNear { get; internal set; }

    /// <summary>What was handed over as it came near.</summary>
    internal IReadOnlyList<Ongoing> Taken { get; set; } = [];

    public SitePart Part(string name)
    {
        for (int i = 0; i < Parts.Count; i++)
            if (Parts[i].Name == name) return Parts[i];
        throw new ArgumentException($"'{Name}' has no part '{name}'.", nameof(name));
    }

    public override string ToString() => Name;
}

/// <summary>A part of a site, as it is now.</summary>
public sealed class SitePart
{
    internal SitePart(Site site, PartPlan plan)
    {
        (Site, Plan) = (site, plan);
        Said = new bool[plan.Asked.Count];
    }

    public Site Site { get; }
    public PartPlan Plan { get; }
    public string Name => Plan.Name;
    public IReadOnlyList<SitePart> RestsOn { get; internal set; } = [];
    public IReadOnlyList<SitePart> SpreadsTo { get; internal set; } = [];
    public Left Left { get; internal set; }

    /// <summary>
    /// Which make of it this is. It goes up when the part is gone and when it is made anew, so that work begun on what stood here before isn't taken for work on this.
    /// </summary>
    public int Make { get; internal set; }

    /// <summary>What was last answered to each of <see cref="PartPlan.Asked"/>.</summary>
    internal bool[] Said { get; }

    /// <summary>Whether everything that holds it up is there.</summary>
    public bool IsHeld
    {
        get
        {
            foreach (SitePart below in RestsOn)
                if (below.Left == Left.Gone) return false;
            return true;
        }
    }

    public override string ToString() => $"{Site.Name}'s {Name}";
}
