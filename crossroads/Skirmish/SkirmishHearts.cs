using System.Numerics;
using Crossroads.Battles;
using Crossroads.Ring;
using RustyWorlds.Actors;

namespace Crossroads.Skirmish;

/// <summary>
/// The soldiers' hearts. Each has one (<see cref="Courage"/>), with the numbers of the ring's man with a sword. Only what a loss takes is a company's: the ring's is for three, and by
/// that ten would run as soon as one lies there. They lose it one by one: it is over for a side when nobody of
/// it fights any more, and nothing says beforehand when that is. A heart is asked twice a second, of a person and of a number by the same rule, so it doesn't matter to it where
/// the player is. Nobody yields here, because in the open there is always somewhere to run.
/// </summary>
internal sealed partial class Skirmish
{
    /// <summary>How often each looks into themselves, in seconds.</summary>
    private const double Asked = .5;

    // How near a friend has to be to give heart, how far they see one of theirs fall or run, how near an enemy may be to whoever rests, and how far behind they gather, in metres.
    private const float Beside = 5, Sees = 25, Alone = 15, Gathers = 34;

    // What it gives somebody that they have got away and nobody is after them.
    private const float Rested = 25;

    // How long it takes for each metre until they have seen it. So a row gives way from one end, and not everywhere at once.
    private const float Passes = .15f;

    private int asked;

    // How much of their own each has more or less than others, from -1 to 1. It follows from who they are.
    private readonly float[] nerve;

    /// <summary>Whether they can lose heart. Without it they fight to the last.</summary>
    internal bool Hearts
    {
        get;
        set
        {
            // What was before it was on is not asked for again.
            if (value && !field) asked = (int)Math.Floor(Clock.Now / Asked);
            field = value;
            foreach (One one in all) one.HasHeart = value;
        }
    }

    /// <summary>What kind of soldiers they are, on both sides.</summary>
    internal SoldiersHeart Soldiers
    {
        get;
        set
        {
            field = value;
            CourageValues lines = all[0].Heart.Values with { WaversFor = value.Wavers };
            foreach (One one in all) one.Heart.Values = lines;
        }
    }

    /// <summary>How many have run, and how many of them came back.</summary>
    internal Lost Lost { get; private set; }

    private double? NextAsked() => Hearts && Winner is null ? (asked + 1) * Asked : null;

    private void AskHearts()
    {
        asked++;
        foreach (One one in all)
        {
            if (!one.IsHere) continue;
            bool rests = one.Fled is not null && Vector2.Distance(FeetOf(one), Gathering(one)) < 1.5f;
            bool safe = rests && !IsNearAnEnemy(one);
            one.Heart.Step((float)Asked, safe);
            one.Heart.Look(HeartOf(one, safe));
            if (one.Fled is null)
            {
                // A blow that has begun is ended first.
                if (one.Heart.Is == Heart.Broken && Fights(one) && (!one.IsNear || People.IsFree(one))) Runs(one);
            }
            else if (one.Heart.Is != Heart.Broken && one.Of.March is null) ComesBack(one);
            else if (!one.IsNear && !rests) Flees(one);
        }
        Judges();
    }

    /// <summary>What gives somebody heart and what takes it. All of it is read from the battle as it is now, but for what they saw.</summary>
    private Worth HeartOf(One one, bool safe)
    {
        SoldiersHeart his = Soldiers;
        int friends = 0;
        bool leader = false;
        Vector2 feet = FeetOf(one);
        foreach (One other in all)
        {
            // Whoever is running gives nobody heart, and whoever has gathered with them does.
            if (other == one || !other.IsHere || other.Of.Side != one.Of.Side || other.Heart.Is == Heart.Broken && one.Fled is null) continue;
            if (Vector2.DistanceSquared(FeetOf(other), feet) > Beside * Beside) continue;
            friends++;
            leader |= other.Of == one.Of && one.Of.Leader == other.Number;
        }
        float beside = Math.Min(friends, SoldiersHeart.Enough), wounds = his.Wounds * People.BorneBy(one) / People.Bears * (1 - his.Shares * beside / SoldiersHeart.Enough);
        int lost = one.Heart.Of(Loss.Fell) + one.Heart.Of(Loss.Ran);
        return Worth.Of(his.Starts + MathF.Round(his.Own * nerve[one.Index]), "what they have").And(-MathF.Round(wounds), "their wounds").And(-MathF.Round(100 * his.Loses / one.Of.Full * lost), "whom they saw fall or run")
            .And(-his.Leader * one.Heart.Of(Loss.Leader), "their leader is lost").And(his.Beside * beside, "who is beside them").And(leader ? his.WithLeader : 0, "their leader is with them").And(safe ? Rested : 0, "nobody is after them");
    }

    /// <summary>One of them has fallen or run. The others of that company who are near enough see it in a moment, and each has a moment of their own.</summary>
    private void SeeLost(One whom, Loss loss, Vector2 at, bool led)
    {
        if (!Hearts) return;
        foreach (One one in all)
        {
            if (one == whom || one.Of != whom.Of || !one.Stands || Vector2.DistanceSquared(FeetOf(one), at) > Sees * Sees) continue;
            float after = .3f + .5f * ((Wear.Mix(rules.Seed ^ Wear.Mix(Wear.Of(one.Name)) ^ (ulong)whom.Index) >> 40) / (float)(1 << 24));
            after += Passes * Vector2.Distance(FeetOf(one), at);
            one.Heart.Sees(loss, after);
            if (led) one.Heart.Sees(Loss.Leader, after);
        }
    }

    private void Runs(One one)
    {
        Vector2 from = FeetOf(one);
        bool led = one.Of.Leader == one.Number;
        if (!one.Of.Falls(one.Number, Gone.Ran, Clock.Now)) throw new InvalidOperationException($"{one.Name} has gone twice.");
        (one.Fled, one.At) = (from, -1);
        Lost = Lost with { Ran = Lost.Ran + 1 };
        SeeLost(one, Loss.Ran, from, led);
    }

    private void ComesBack(One one)
    {
        Vector2 from = FeetOf(one);
        if (!one.Of.Returns(one.Number)) throw new InvalidOperationException($"{one.Name} can't come back.");
        one.Fled = null;
        Stand(one, from, one.Yaw);
        Lost = Lost with { Back = Lost.Back + 1 };
    }

    /// <summary>A number runs on for as long as it is between two looks.</summary>
    private void Flees(One one)
    {
        Vector2 way = Gathering(one) - FeetOf(one);
        float far = way.Length();
        if (far > .01f) Stand(one, FeetOf(one) + way / far * MathF.Min(far, People.Ring.RunsAt * (float)Asked), MathF.Atan2(way.X, -way.Y));
    }

    /// <summary>Where those gather who have run: behind their own row, and out of the way of whoever marches in.</summary>
    private Vector2 Gathering(One one) => new(-10 + SlotOf(one).X * .7f, one.Of.Side == "blue" ? Gathers : -Gathers);

    private bool IsNearAnEnemy(One one)
    {
        Vector2 feet = FeetOf(one);
        if (one.Of.Side != "blue" && rules.SeesYou && People.YouAreUp && Vector2.DistanceSquared(People.You, feet) < Alone * Alone) return true;
        foreach (One other in all) if (other.Stands && other.Of.Side != one.Of.Side && Vector2.DistanceSquared(FeetOf(other), feet) < Alone * Alone) return true;
        return false;
    }
}
