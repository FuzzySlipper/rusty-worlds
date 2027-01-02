using System.Numerics;
using Crossroads.Bodily;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

/// <summary>How far it has got: nothing yet, the one fetches it, both are on their way to each other, the other has it, or it is over.</summary>
internal enum Brings { Waits, Fetches, Brings, Goes, Over }

/// <summary>
/// At noon the baker takes a loaf from the counter and brings it to the smith, who comes to meet them and eats it on their seat. It is a reason to be somewhere like any other
/// (<see cref="Of"/>), and so it ends whenever something more urgent comes up. Then whoever has the loaf keeps it.
/// </summary>
internal sealed class Bringing
{
    internal Bringing(Present what, string givesReason = "brings the smith a loaf", string takesReason = "gets a loaf from the baker", string untilGiven = "the smith has it")
    {
        this.what = what;
        this.givesReason = givesReason;
        this.takesReason = takesReason;
        this.untilGiven = untilGiven;
    }

    private readonly Present what;
    private readonly string givesReason, takesReason, untilGiven;

    /// <summary>When they set out, and until when they still do, in hours of the day.</summary>
    internal const double From = TownDay.NoonFrom, Until = From + .2;

    /// <summary>For how long one eats, in seconds, and for how long both stand still before they reach out.</summary>
    internal const float Eats = 25, Stands = .5f;

    /// <summary>For how long they try to get to where they have to be before they leave it, in seconds. Whoever is spoken to on the way has as much longer.</summary>
    internal const float Tries = 45;

    internal Present What => what;
    internal Brings Stage { get; private set; }
    internal ActorId Giver { get; private set; }
    internal ActorId Taker { get; private set; }

    /// <summary>Where it lies at first, and where the two meet.</summary>
    internal Spot Lies { get; private set; }
    internal (Spot Giver, Spot Taker) Meet { get; private set; }

    /// <summary>Who has it in their hand, or null while it lies there or is eaten.</summary>
    internal ActorId? Has { get; private set; }
    internal Giving Two;

    /// <summary>Where it lies on the ground before whoever fell with it, or null.</summary>
    internal Spot? Fell { get; private set; }

    /// <summary>How far along the one is in taking it from where it lies, from 0 to 1.</summary>
    internal float Takes { get; private set; }

    // For how long each of them has stood where they have to, for how long it has been eaten, and for how long they have been on their way to where they have to be now.
    private float giver, taker, eaten, tried;

    /// <summary>They set out for it.</summary>
    internal void Begins(ActorId from, ActorId to, in Spot lies, (Spot, Spot) meet)
    {
        (Stage, Giver, Taker, Lies, Meet, Has, Two, Takes) = (Brings.Fetches, from, to, lies, meet, null, default, 0);
        (giver, taker, eaten, tried) = (0, 0, 0, 0);
    }

    /// <summary>A keeper behind a counter already has the parcel ready and meets a buyer standing across the counter.</summary>
    internal void BeginsOverCounter(ActorId from, ActorId to, in Spot fromSpot, in Spot toSpot)
    {
        (Stage, Giver, Taker, Lies, Meet, Has, Two, Takes) = (Brings.Brings, from, to, fromSpot, (fromSpot, toSpot), from, default, 0);
        (giver, taker, eaten, tried) = (0, 0, 0, 0);
    }

    /// <summary>Another day begins, and there is another loaf.</summary>
    internal void IsNew() => (Stage, Has, Two, Takes, Fell) = (Brings.Waits, null, default, 0, null);

    /// <summary>Whether somebody is about it now, and not at their usual day.</summary>
    internal bool Wants(ActorId who) => Stage == Brings.Fetches && who == Giver || Stage is Brings.Fetches or Brings.Brings && who == Taker || Stage == Brings.Brings && who == Giver;

    /// <summary>Whether they can neither walk nor turn away now, because a hand of theirs is out.</summary>
    internal bool IsBusy(ActorId who) => Stage == Brings.Fetches && who == Giver && Takes > 0 || Two.IsBusy && (who == Giver || who == Taker);

    /// <summary>The line of a day for it.</summary>
    internal Stay? Of(ActorId who, double at) => !Wants(who) ? null : who == Giver
        ? new(givesReason, Ends.When(untilGiven, TownDay.At(at).Until)) { Where = Whereabouts.At(Stage == Brings.Fetches ? Lies : Meet.Giver) }
        : new(takesReason, Ends.When("they have it", TownDay.At(at).Until)) { Where = Whereabouts.At(Meet.Taker) };

    /// <summary>What somebody does with it now, or null for whoever has nothing to do with it.</summary>
    internal Handles? By(ActorId who)
    {
        if (Stage == Brings.Fetches && who == Giver && Takes > 0) return new(Move.Takes, Takes, Has == who, FromCounter: true);
        // The thing goes over in the middle of the motions of both.
        if (Two.IsBusy && (who == Giver || who == Taker)) return new(who == Taker ? Move.Takes : Move.Gives, (Two.Stage == Gives.Reaches ? Two.Into : 1 + Two.Into) / 2, Has == who);
        return Has == who ? new(null, 0, true) : null;
    }

    /// <summary>One more step of it.</summary>
    /// <param name="one">Whether the one who gives it can go on with it, stands where they have to, and is kept from it by somebody who speaks to them.</param>
    /// <param name="other">The same for the one who gets it.</param>
    /// <param name="sits">Whether whoever has it sits.</param>
    /// <returns>Whether somebody has to go elsewhere from now on.</returns>
    internal bool Step((bool Can, bool IsThere, bool Kept) one, (bool Can, bool IsThere, bool Kept) other, bool sits, float seconds)
    {
        Brings was = Stage;
        (giver, taker) = (one.IsThere ? giver + seconds : 0, other.IsThere ? taker + seconds : 0);
        // Somebody may never get there, for another stands in their way. Then neither waits for ever.
        bool isOnTheWay = Stage == Brings.Fetches && Takes == 0 || Stage == Brings.Brings && !Two.IsBusy;
        if (!isOnTheWay) tried = 0;
        else if (!one.Kept && !other.Kept) tried += seconds;
        switch (Stage)
        {
            case Brings.Fetches when !one.Can || (!other.Can || tried >= Tries || taker >= what.Gift.Waits && !one.Kept) && Takes == 0:
                // What was not taken yet stays where it is.
                Stage = Brings.Over;
                break;
            case Brings.Fetches when Takes > 0 || giver >= Stands && !one.Kept:
                Takes += seconds / Present.TakesUp;
                if (Has is null && Takes >= Present.Holds) Has = Giver;
                if (Takes >= 1) (Stage, Takes, giver, tried) = (Brings.Brings, 0, 0, 0);
                break;
            case Brings.Brings:
                bool wants = one.Can && other.Can && tried < Tries;
                if (Two.Step(what.Gift, wants && Has == Giver, giver >= Stands, taker >= Stands, one.Kept || other.Kept, seconds)) Has = Taker;
                if (Two.GaveUp || !Two.Meets && (!wants || Has == Taker)) Stage = Brings.Goes;
                break;
            case Brings.Goes when sits:
                eaten += seconds;
                if (eaten >= Eats) (Stage, Has) = (Brings.Over, null);
                break;
        }
        return Stage != was;
    }

    /// <summary>Whoever has it lets go of it, and that is the end of it.</summary>
    /// <param name="stood">Where they stood.</param>
    internal void Falls(in Spot stood) => (Stage, Has, Two, Takes, Fell) = (Brings.Over, null, default, 0, stood with { Feet = stood.Feet + Facing.Forward(stood.Yaw) * .5f });

    /// <summary>Hours have passed at once. What was begun then is over.</summary>
    internal void Passes()
    {
        if (Stage != Brings.Waits) (Stage, Has, Two, Takes) = (Brings.Over, null, default, 0);
    }

    internal BringingSave Save(Func<ActorId, string> name) => new(Stage, name(Giver), name(Taker), Lies, Meet.Giver, Meet.Taker, Has is ActorId who ? name(who) : null, Takes, Two.Stage, Two.Into, eaten, Fell, Two.Waited, tried);

    internal void GoOn(BringingSave saved, Func<string, ActorId?> named)
    {
        IsNew();
        if (saved.Stage == Brings.Waits) return;
        if (named(saved.Giver) is not ActorId from || named(saved.Taker) is not ActorId to)
        {
            Stage = Brings.Over;
            return;
        }
        Begins(from, to, saved.Lies, (saved.From, saved.To));
        (Stage, Has, Takes, eaten, tried) = (saved.Stage, saved.Has is string who ? named(who) : null, saved.Takes, saved.Eaten, saved.Tried);
        Two.Put(saved.Gives, saved.Into, saved.Waited);
        // Whose hands were out had stood there long enough.
        if (Two.IsBusy) (giver, taker) = (Stands, Stands);
        Fell = saved.Fell;
    }
}

/// <summary>What a save has of it.</summary>
/// <param name="Stage">How far it has got.</param>
/// <param name="Giver">Who brings it,</param>
/// <param name="Taker">and to whom.</param>
/// <param name="Lies">Where one stands who takes it from where it lies.</param>
/// <param name="From">Where the one stands when they meet,</param>
/// <param name="To">and the other.</param>
/// <param name="Has">Who has it, or null.</param>
/// <param name="Takes">How far the one is in taking it up.</param>
/// <param name="Gives">What the two are at,</param>
/// <param name="Into">and how far along.</param>
/// <param name="Eaten">For how long it has been eaten, in seconds.</param>
/// <param name="Fell">Where it lies on the ground, or null.</param>
/// <param name="Waited">For how long one of them has waited for the other, in seconds.</param>
/// <param name="Tried">For how long they have been on their way to where they have to be, in seconds.</param>
internal sealed record BringingSave(Brings Stage, string Giver, string Taker, Spot Lies, Spot From, Spot To, string? Has, float Takes, Gives Gives, float Into, float Eaten, Spot? Fell = null, float Waited = 0, float Tried = 0);
