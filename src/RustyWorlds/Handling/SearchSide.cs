namespace RustyWorlds.Handling;

/// <summary>
/// One of the two sides of what the player has open (<see cref="Search"/>). Its places are what one goes through: a list has one for
/// each line, and a pack in which things lie in places (<see cref="HoldsThings.Layout"/>) has the free ones as well.
/// </summary>
public sealed class SearchSide
{
    private readonly List<SearchLine> lines = [];
    private readonly List<SearchLine?> places = [];
    private readonly List<WornPlace> worn = [];
    private Gear? gear;

    internal SearchSide() { }

    /// <summary>What there is, each under a name of its own, as whoever types says it.</summary>
    public IReadOnlyList<SearchLine> Lines => lines;

    /// <summary>What is shown, row by row. Of what is the same, each pile lies in its own place, under one name. Null is a free place.</summary>
    public IReadOnlyList<SearchLine?> Places => places;

    /// <summary>
    /// What the player wears, place by place, beside their own pack in a game that has such places (<see cref="Search.Gear"/>). What is here isn't among
    /// <see cref="Places"/>. Anywhere else there are none.
    /// </summary>
    public IReadOnlyList<WornPlace> Worn => worn;

    /// <summary>How many stand in a row. In a list that is one.</summary>
    public int Columns => Its?.Layout?.Columns ?? 1;

    /// <summary>How many places at the front sorting leaves alone (<see cref="PackLayout.SortsFrom"/>).</summary>
    public int SortsFrom => Its?.Layout?.SortsFrom ?? 0;

    /// <summary>Whether things lie where they were put, and one can go to a free place.</summary>
    public bool HasPlaces => Its?.Layout is not null;

    /// <summary>What it shows, or null when there is no such side now.</summary>
    internal HoldsThings? Its { get; private set; }

    internal void Clear()
    {
        Its = null;
        lines.Clear();
        places.Clear();
        worn.Clear();
    }

    /// <summary>Has what is there now.</summary>
    internal void Read(HoldsThings? its, bool merged, IContentRules rules, Gear? gear = null)
    {
        if (its is null)
        {
            Clear();
            return;
        }
        if (gear is not null && !its.Container.WearsApart) throw new InvalidOperationException("Places for what is worn need a pack in which that lies apart (Container.WearsApart), or it would be in two places.");
        bool other = Its != its || this.gear != gear;
        (Its, this.gear) = (its, gear);
        if (Name(merged ? its.Lines : its.Lots, rules) || other || !IsLaid()) Lay();
    }

    /// <summary>Names every line. False when nothing has changed.</summary>
    private bool Name(IReadOnlyList<Lot> lots, IContentRules rules)
    {
        bool same = lots.Count == lines.Count;
        for (int i = 0; same && i < lots.Count; i++) same = lots[i] == lines[i].Lot;
        if (same) return false;
        // Two of one name are told apart by a number. What was there before keeps its name, also when the first of them has gone:
        // else a line said twice would do something to another the second time.
        SearchLine[] before = [.. lines];
        lines.Clear();
        foreach (Lot lot in lots) lines.Add(new(before.FirstOrDefault(line => line.Name is not null && line.Lot.Is(lot)).Name ?? "", lot));
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Name.Length > 0) continue;
            string called = rules.Call(lines[i].Lot), name = called;
            for (int number = 2; lines.Exists(line => line.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); number++) name = $"{called}-{number}";
            lines[i] = lines[i] with { Name = name };
        }
        return true;
    }

    private bool IsLaid()
    {
        for (int i = 0; i < worn.Count; i++) if (worn[i].Line?.Lot != gear!.In(Its!, i)) return false;
        if (!HasPlaces) return true;
        IReadOnlyList<Lot?> laid = Its!.Places;
        // What is worn lies behind all the others.
        int count = laid.Count;
        while (gear is not null && count > 0 && laid[count - 1] is Lot last && gear.IsWorn(last)) count--;
        if (count != places.Count) return false;
        for (int i = 0; i < count; i++) if (laid[i] != places[i]?.Lot) return false;
        return true;
    }

    private void Lay()
    {
        places.Clear();
        worn.Clear();
        for (int i = 0; i < (gear?.Places.Count ?? 0); i++) worn.Add(new(gear!.Places[i], gear.In(Its!, i) is Lot has ? Named(has) : null));
        if (!HasPlaces)
        {
            foreach (SearchLine line in lines) if (gear?.IsWorn(line.Lot) != true) places.Add(line);
        }
        else foreach (Lot? there in Its!.Places) if (there is not Lot lot) places.Add(null); else if (gear?.IsWorn(lot) != true) places.Add(Named(lot));

        SearchLine Named(Lot lot) => new(lines.Find(line => line.Lot.Is(lot)).Name, lot);
    }

    /// <summary>In which of the places for what is worn a lot is now, or -1.</summary>
    internal int FindWorn(in Lot lot)
    {
        for (int i = 0; i < worn.Count; i++) if (worn[i].Line is SearchLine line && line.Lot.Is(lot)) return i;
        return -1;
    }

    /// <summary>In which place a lot is now, or -1.</summary>
    internal int Find(in Lot lot)
    {
        for (int i = 0; i < places.Count; i++) if (places[i] is SearchLine line && line.Lot.Is(lot)) return i;
        return -1;
    }
}
