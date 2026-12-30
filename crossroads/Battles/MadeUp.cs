namespace Crossroads.Battles;

/// <summary>A made-up player, for fighting the same battle a hundred times (#13234). They go by what a real one could know too: where they are, and what they hear.</summary>
/// <param name="Name">What they do, in words.</param>
/// <param name="Fights">Whether they stand in the row, or only watch.</param>
/// <param name="Deeds">What else they do, one after another, and where: the first once they have been in it for a while.</param>
/// <param name="Leaves">Whether they walk away in the middle.</param>
/// <param name="Sets">When they set about their deed, in seconds after the beginning.</param>
internal sealed record MadeUp(string Name, bool Fights = true, (Deed Deed, string Where)[]? Deeds = null, bool Leaves = false, double Sets = 1080)
{
    /// <summary>When they walk away, in seconds after the beginning.</summary>
    internal const double Walks = 1500;

    internal static readonly MadeUp[] All =
    [
        new("stands about", Fights: false), new("fights along"), new("walks away in the middle", Leaves: true),
        new("their leader falls", Deeds: [(Deed.Officer, "their hill")]), new("both guns", Deeds: [(Deed.Gun, "the left gun"), (Deed.Gun, "the right gun")]),
        new("the powder", Deeds: [(Deed.Powder, "the powder cart")]), new("the runners", Deeds: [(Deed.Runner, "their road"), (Deed.Tell, "your leader")], Sets: 540),
        new("the wall", Deeds: [(Deed.Wall, "")]), new("the wounded", Deeds: [(Deed.Wounded, ""), (Deed.Wounded, ""), (Deed.Wounded, "")]),
    ];

    /// <summary>Plays a whole battle. They look round every half minute.</summary>
    internal void Play(Battle battle)
    {
        You you = battle.You;
        double begin = battle.Now;
        int done = 0;
        string main = battle.Ground.Main.Name;
        you.Comes(main);
        for (double at = begin + 30; battle.Won is null; at += 30)
        {
            battle.RunTo(at);
            if (battle.Won is not null || you.Left || you.IsDown || you.Doing is not null || you.GoesTo is not null) continue;
            if (Leaves && at >= begin + Walks) { you.Leaves(); continue; }
            if (Deeds is { } deeds && done < deeds.Length && at >= begin + Sets && (deeds[done].Deed != Deed.Wounded || you.WhyNot(Deed.Wounded) is null))
            {
                (Deed deed, string where) = deeds[done];
                if (deed == Deed.Wall) where = battle.Ground.Wall!;
                if (you.Place != where && deed != Deed.Wounded) { you.Goes(where); continue; }
                you.Does(deed);
                done++;
                continue;
            }
            // Where somebody goes at somebody it is louder than where they only shoot.
            string? there = Array.Find([.. battle.Ground.Stretches.OrderByDescending(one => battle.Units.Any(unit => unit.At == one.Name && unit.Fights && unit.Attacks)).ThenByDescending(one => one.Matters)], one => battle.Units.Any(unit => unit.Side == 0 && unit.At == one.Name && unit.Fights) && battle.Units.Any(unit => unit.Side == 1 && unit.At == one.Name && unit.Fights))?.Name;
            if (there is not null && there != you.Place) { you.Goes(there); continue; }
            if (Fights && !you.Fights && you.Place is not null && battle.Ground.Has(you.Place)) you.FightsAlong(true);
        }
    }
}
