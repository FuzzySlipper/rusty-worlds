using System.Diagnostics.CodeAnalysis;

namespace RustyWorlds.Lasting;

/// <summary>
/// Houses, gates, bridges and walls that things happen to, whether or not anybody is there. What goes on with a part is written down with the moment at which it goes on, and
/// the clock's list lets it. So a shot lands, masons finish and a fire takes the next room at their own moments, in ordinary play and while hours pass at once.
/// <para>What is finer near the player, such as a fire that burns cube by cube, is handed over when the site comes near, and back when it is left (<see cref="INearSites"/>).
/// Only that changes hands. A shot at the same house stays on the list.</para>
/// <para>At one moment things happen in this order: what was seen near the player, then the kinds in the order in which they were given, and of one kind what was begun first.
/// So a part that is finished at the moment a shot lands is finished first if mending is given before shots.</para>
/// </summary>
/// <example><code>
/// sites = new Sites(rules, [mends, shot, burns]);
/// sites.Add(house);
/// // On the clock's list:
/// new Due("sites", () => sites.NextAt, sites.SettleAt),
/// // A shot that is in the air for ten seconds:
/// sites.Begin(shot, house.Part("front"), clock.Now, clock.Now + 10);
/// </code></example>
public sealed class Sites
{
    private readonly ISiteRules rules;
    private readonly INearSites? near;
    private readonly OngoingKind[] kinds;
    private readonly List<Site> all = [];
    private readonly List<Ongoing> ongoing = [];
    private long numbers;
    private double? next;
    private bool reckoned = true;

    /// <param name="rules">What the game knows of its sites.</param>
    /// <param name="kinds">All that can go on, in the order in which it happens at one moment.</param>
    /// <param name="near">What goes on finer near the player, if anything does.</param>
    public Sites(ISiteRules rules, IReadOnlyList<OngoingKind> kinds, INearSites? near = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(kinds);
        (this.rules, this.near) = (rules, near);
        this.kinds = [new OngoingKind(OngoingKind.Seen, See), .. kinds];
        if (this.kinds.Select(kind => kind.Name).Distinct().Count() < this.kinds.Length) throw new ArgumentException("Two kinds have the same name.", nameof(kinds));
        if (near is null && Array.Find(this.kinds, kind => kind.FinerNear) is { } finer) throw new ArgumentException($"'{finer.Name}' is finer near the player, and nobody was given who sees to it.", nameof(near));
    }

    public IReadOnlyList<Site> All => all;

    /// <summary>Everything that goes on, in the order in which it was begun. Of a site that is near, what is finer there isn't among it.</summary>
    public IReadOnlyList<Ongoing> Ongoing => ongoing;

    /// <summary>The next moment at which something goes on, or null while nothing does.</summary>
    public double? NextAt
    {
        get
        {
            if (reckoned) return next;
            next = null;
            foreach (Ongoing one in ongoing)
                if (!(one.Next >= next)) next = one.Next;
            reckoned = true;
            return next;
        }
    }

    /// <summary>Adds a site as it was built, or as it was in a save.</summary>
    public Site Add(SitePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (TryGet(plan.Name, out _)) throw new ArgumentException($"There is a site '{plan.Name}' already.", nameof(plan));
        Site site = new(this, plan);
        all.Add(site);
        foreach (SitePart part in site.Parts) Remember(part);
        return site;
    }

    public bool TryGet(string name, [NotNullWhen(true)] out Site? site)
    {
        for (int i = 0; i < all.Count; i++)
            if (all[i].Name == name)
            {
                site = all[i];
                return true;
            }
        site = null;
        return false;
    }

    /// <summary>Something begins to go on with a part.</summary>
    /// <param name="kind">What.</param>
    /// <param name="part">With which.</param>
    /// <param name="moment">The moment now.</param>
    /// <param name="next">When it goes on: a shot lands, the masons are done. It may be this very moment.</param>
    /// <param name="much">The game's own number for how far it has come.</param>
    public Ongoing Begin(OngoingKind kind, SitePart part, double moment, double next, double much = 0)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(part);
        if (!(next >= moment)) throw new ArgumentOutOfRangeException(nameof(next), next, $"'{kind.Name}' can't go on before it begins, at {moment}.");
        if (kind.FinerNear && part.Site.IsNear) throw new InvalidOperationException($"{part.Site} is near. '{kind.Name}' begins there with whoever sees to it now, and not on the list.");
        return Put(new(++numbers, kind.Name, part.Name, part.Make, moment, next, much), part.Site);
    }

    /// <summary>What goes on with a part of this kind, or null.</summary>
    public Ongoing? Find(SitePart part, OngoingKind kind) => ongoing.Find(one => one.Part == part && one.Kind == kind);

    /// <summary>Something is over before its moment: the fire is put out, the masons have gone home.</summary>
    public void End(Ongoing one)
    {
        ArgumentNullException.ThrowIfNull(one);
        if (one.Over) return;
        one.Over = true;
        ongoing.Remove(one);
        Reckon();
    }

    /// <summary>
    /// Near the player something is seen to have changed a part: its last cubes have burnt. It counts at this moment of the clock like anything else, before all other things
    /// at that moment, and a save has it. Whoever says the same twice before it has counted has said it once.
    /// </summary>
    public void Saw(SitePart part, Left left, double moment)
    {
        ArgumentNullException.ThrowIfNull(part);
        foreach (Ongoing one in ongoing) if (one.Kind == kinds[0] && one.Part == part && (Left)(int)one.Much >= left) return;
        Put(new(++numbers, OngoingKind.Seen, part.Name, part.Make, moment, moment, (int)left), part.Site);
    }

    /// <summary>What was seen only ever takes away. The list may have taken more of the part by then, and what is near comes to know of that later.</summary>
    private void See(Ongoing one, double moment)
    {
        if ((Left)(int)one.Much is var left && left > one.Part.Left) Set(one.Part, left, moment);
    }

    /// <summary>
    /// A part is so from now on. If it is gone, so is what rests on it, and work begun on it is lost. If it was gone and something stands there again, that is another make of
    /// it. Say this only at a moment of the clock, such as when something goes on.
    /// </summary>
    /// <returns>Whether it is so. Nothing can be put where what would hold it is gone.</returns>
    public bool Set(SitePart part, Left left, double moment)
    {
        ArgumentNullException.ThrowIfNull(part);
        Left was = part.Left;
        if (left != Left.Gone && was == Left.Gone && !part.IsHeld) return false;
        if (left == Left.Gone || was == Left.Gone)
        {
            // Also what is only half built again is lost when it is hit.
            part.Make++;
            for (int i = ongoing.Count - 1; i >= 0; i--)
                if (ongoing[i] is { Kind.MeetsWhatIsThere: false } one && one.Part == part) End(one);
        }
        if (left != was)
        {
            part.Left = left;
            rules.Changed(part, was, moment);
        }
        // Also what is only half built again up there comes down, and work on it is lost.
        if (left == Left.Gone)
            foreach (SitePart other in part.Site.Parts)
                if (other.RestsOn.Contains(part)) Set(other, Left.Gone, moment);
        if (left == was) return true;
        for (int i = 0; i < part.Said.Length; i++)
        {
            bool now = rules.Is(part, part.Plan.Asked[i]);
            if (now == part.Said[i]) continue;
            part.Said[i] = now;
            rules.Answers(part, part.Plan.Asked[i], now, moment);
        }
        return true;
    }

    /// <summary>Everything that is due by this moment goes on, each at its own.</summary>
    public void SettleAt(double moment)
    {
        while (NextAt <= moment)
        {
            Ongoing first = ongoing[0];
            foreach (Ongoing one in ongoing)
                if ((one.Next, one.Order, one.Since, one.Number).CompareTo((first.Next, first.Order, first.Since, first.Number)) < 0) first = one;
            double at = first.Next;
            first.Kind.Happen(first, at);
            if (!first.Over && first.Next == at) End(first);
        }
    }

    /// <summary>The site has come near: from now on what is finer there decides about what goes on. Say it between two steps of play.</summary>
    public void Come(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (site.IsNear) return;
        Ongoing[] taken = [.. ongoing.Where(one => one.Kind.FinerNear && one.Part.Site == site)];
        foreach (Ongoing one in taken) End(one);
        site.Taken = taken;
        site.IsNear = true;
        near?.Takes(site, taken);
    }

    /// <summary>The site is near no more, or hours are about to pass at once. The list goes on from what has come of it.</summary>
    public void Leave(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (!site.IsNear) return;
        IReadOnlyList<NearState> states = near?.Reads(site) ?? [];
        site.IsNear = false;
        foreach (OngoingState state in Of(states, site, ref numbers)) Put(state, site);
        site.Taken = [];
        InOrder();
        near?.Leaves(site);
    }

    /// <summary>Everything worth saving, in one part with the clock. It changes nothing of what goes on, also near the player.</summary>
    public SitesState Read()
    {
        // First of all, because what is near may tell of something that isn't on the list yet.
        IReadOnlyList<NearState>[] near = [.. all.Select(site => site.IsNear ? this.near?.Reads(site) ?? [] : [])];
        long given = numbers;
        SiteState[] states = new SiteState[all.Count];
        for (int i = 0; i < states.Length; i++)
        {
            Site site = all[i];
            states[i] = new(site.Name,
                [.. site.Parts.Where(part => part.Left != Left.Whole || part.Make > 0).Select(part => new PartState(part.Name, part.Left, part.Make))],
                [.. ongoing.Where(one => one.Part.Site == site).Select(one => one.Read()), .. Of(near[i], site, ref given)]);
        }
        return new(given, states);
    }

    /// <summary>Goes on from a save. Every site in it has been added before, as it was built.</summary>
    public void Restore(SitesState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (numbers > 0) throw new InvalidOperationException("Something has gone on here already. Take up a save in new sites.");
        numbers = saved.Numbers;
        foreach (SiteState state in saved.All)
        {
            if (!TryGet(state.Name, out Site? site)) throw new ArgumentException($"There is no site '{state.Name}' to take up the save.", nameof(saved));
            foreach (PartState its in state.Parts)
            {
                SitePart part = site.Part(its.Name);
                (part.Left, part.Make) = (its.Left, its.Make);
                Remember(part);
            }
            foreach (OngoingState one in state.Ongoing) Put(one, site);
        }
        InOrder();
    }

    /// <summary>What was begun first is the first, whatever site it is at.</summary>
    private void InOrder() => ongoing.Sort((one, other) => (one.Since, one.Number).CompareTo((other.Since, other.Number)));

    internal void Reckon() => reckoned = false;

    /// <summary>What goes on near the player, as the list has it. What was on the list before the site came near and still goes on keeps its number, and whatever is new gets one.</summary>
    private static OngoingState[] Of(IReadOnlyList<NearState> states, Site site, ref long given)
    {
        OngoingState[] all = new OngoingState[states.Count];
        List<Ongoing> before = [.. site.Taken];
        for (int i = 0; i < all.Length; i++)
        {
            NearState state = states[i];
            int make = site.Part(state.Part).Make, same = before.FindIndex(one => one.Part.Name == state.Part && one.What == state.What && one.Make == make && one.Since == state.Since);
            all[i] = new(same < 0 ? ++given : before[same].Number, state.What, state.Part, make, state.Since, state.Next, state.Much, state.Times);
            if (same >= 0) before.RemoveAt(same);
        }
        return all;
    }

    private Ongoing Put(OngoingState state, Site site)
    {
        int order = Array.FindIndex(kinds, kind => kind.Name == state.What);
        if (order < 0) throw new ArgumentException($"'{state.What}' is not among the kinds of these sites.");
        Ongoing one = new(kinds[order], site.Part(state.Part), order, state);
        ongoing.Add(one);
        Reckon();
        return one;
    }

    private void Remember(SitePart part)
    {
        for (int i = 0; i < part.Said.Length; i++) part.Said[i] = rules.Is(part, part.Plan.Asked[i]);
    }
}
