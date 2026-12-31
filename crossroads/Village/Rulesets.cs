using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace Crossroads.Village;

/// <summary>
/// A game's rules for health and harm. The village is played under two that share nothing, so that a story which works under
/// both owes nothing to either.
/// </summary>
internal interface IRuleset
{
    string Name { get; }

    /// <summary>The track that is health here.</summary>
    TrackId Health { get; }

    /// <summary>The numbers of someone of a kind to whom nothing has happened.</summary>
    StatsComponent Numbers(string kind);

    /// <summary>What a blow with a weapon does to one of a kind, or null when it goes wide.</summary>
    /// <param name="weapon">What it is struck with.</param>
    /// <param name="kind">Whom it meets.</param>
    /// <param name="by">Whose blow it is.</param>
    /// <param name="number">How many of theirs have met someone before it. Dice go by this, which is saved, and by nothing that isn't.</param>
    double? Hurts(string weapon, string kind, string by, int number);

    bool Protects(ActorOrigin origin);

    /// <summary>What it means for one of a kind to have no health left, when one of another kind took it, if anyone did.</summary>
    Fate WithoutHealth(string kind, string? by);

    /// <summary>How much health someone down lacks to get up again, or null when nobody does here.</summary>
    double? Lacks(Track health);

    /// <summary>How much health this long gives back, in seconds of the village's time.</summary>
    double Mends(Track health, double elapsed);

    /// <summary>How much everything costs a body, against what is usual. With nothing nobody hungers, freezes, tires or loses their breath.</summary>
    double Toil => 1;
}

/// <summary>
/// Everyone has vigour out of a hundred or so. Nobody of the village is killed by anything that happens, only laid low, and
/// everything alive mends with time.
/// </summary>
internal sealed class HomelyRules : IRuleset
{
    private static readonly StatId Full = StatId.Parse("vigour-at-best");
    private const double WholeAgain = 2 * VillageMap.Day;

    public string Name => "homely";
    public double Toil { get; init; } = 1;
    public TrackId Health { get; } = TrackId.Parse("vigour");

    public StatsComponent Numbers(string kind)
    {
        StatsComponent numbers = new();
        Stat full = new(kind switch { "guard" => 140, "raider" => 90, "robber" => 160, "outlaw" => 50, "trader" => 60, "wolf" => 60, "deer" => 45, _ => 100 });
        numbers.AddStat(Full, full);
        numbers.AddTrack(Health, new Track(full));
        return numbers;
    }

    public double? Hurts(string weapon, string kind, string by, int number) => weapon switch { "sword" => 26, "heavy sword" => 48, "hammer" => 22, "bow" => 30, "teeth" => 14, "cudgel" => 14, "knife" => 8, _ => 8 };
    public bool Protects(ActorOrigin origin) => origin.Place == VillageMap.Village && origin.Kind == OriginKind.Seeded;

    /// <summary>What a wolf brings down lies there and gets up again. People kill what they hunt.</summary>
    public Fate WithoutHealth(string kind, string? by) => kind is "wolf" or "raider" or "robber" or "outlaw" or "trader" || kind == "deer" && by != "wolf" ? Fate.Dead : Fate.Down;
    public double? Lacks(Track health) => Math.Max(0, health.MaximumValue / 4 - health.Current);
    public double Mends(Track health, double elapsed) => health.MaximumValue * elapsed / WholeAgain;
}

/// <summary>
/// Hit points are counted in ones and tens from toughness, a blow rolls to hit against armour and then for how much, a wound
/// stays until it is treated, and anyone can die.
/// </summary>
internal sealed class MortalRules(int seed) : IRuleset
{
    private static readonly StatId Toughness = StatId.Parse("toughness"), Most = StatId.Parse("most-hit-points");
    public string Name => "mortal";
    public TrackId Health { get; } = TrackId.Parse("hit-points");

    public StatsComponent Numbers(string kind)
    {
        int toughness = kind switch { "guard" => 16, "player" => 14, "raider" => 12, "wolf" => 9, "deer" => 6, _ => 10 };
        StatsComponent numbers = new();
        Stat most = new(4 + toughness * 1.5);
        numbers.AddStat(Toughness, new Stat(toughness));
        numbers.AddStat(Most, most);
        numbers.AddTrack(Health, new Track(most));
        return numbers;
    }

    public double? Hurts(string weapon, string kind, string by, int number)
    {
        int armour = kind switch { "guard" => 9, "player" => 7, "raider" => 6, _ => 3 };
        if (Roll("hits", 20) + 6 < armour) return null;
        (int count, int sides) = weapon switch { "sword" => (2, 6), "heavy sword" => (4, 6), "hammer" => (1, 8), "bow" => (1, 10), "teeth" => (1, 6), _ => (1, 2) };
        double sum = 0;
        for (int i = 1; i <= count; i++) sum += Roll($"harm {i}", sides);
        return sum;

        int Roll(string asked, int of) => Dice.Roll(seed, by, number, asked, of);
    }

    public bool Protects(ActorOrigin origin) => false;
    public Fate WithoutHealth(string kind, string? by) => Fate.Dead;
    public double? Lacks(Track health) => null;
    public double Mends(Track health, double elapsed) => 0;
}
