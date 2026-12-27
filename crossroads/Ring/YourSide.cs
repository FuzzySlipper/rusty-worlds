using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>What you are at. It is one thing at a time, and changes at once.</summary>
internal enum YourDoing { Ready, Warning, Recovery, Raising, Guarding, Lowering }

/// <summary>What became of a blow at your guard: it wasn't up, it doesn't cover that side, the dice went against it, it stopped
/// the blow, it did and broke, or it was there and let the blow through, all of it or a part.</summary>
internal enum Guarded { Down, Aside, Dice, Stopped, Broke, Through }

/// <summary>What your guard does to your own swing.</summary>
/// <param name="BreaksOff">Whether asking for it breaks off your own swing, as long as you haven't committed yourself.</param>
/// <param name="CommitsAt">When you commit yourself, as a share of the time until your hit point.</param>
/// <param name="CutsRecovery">Whether it comes up as soon as your blow has been struck, and cuts the rest short.</param>
/// <param name="CallsOff">Whether it calls off a heavy blow that you are drawing back for.</param>
internal readonly record struct GuardAndSwing(bool BreaksOff, float CommitsAt, bool CutsRecovery, bool CallsOff);

/// <summary>What a guard does in Dagger today, each for itself, to feel which of it is in the way (docs/fighting.md, "The ring").</summary>
/// <param name="Dice">A raised guard is only a chance, against a blow from any side.</param>
/// <param name="Chance">How good a chance, from 0 to 1.</param>
/// <param name="FalseCatch">A blow that gets through looks and sounds as if the guard had caught it.</param>
/// <param name="SwingHolds">Your own swing keeps it down until its blow is struck, and drawing back for a heavy one as well.</param>
/// <param name="Flickers">Out of breath it falls, and comes back as soon as there is a little more. A blow that it stops costs nothing.</param>
/// <param name="Gap">It holds from the first moment, while your arms take 0.3 seconds, and no longer as you let go, while they take 0.35.</param>
internal readonly record struct AsInDagger(bool Dice, float Chance, bool FalseCatch, bool SwingHolds, bool Flickers, bool Gap)
{
    /// <summary>At this much breath or less nobody guards there.</summary>
    internal const float Winded = 16;
    internal const float Rises = .3f, Falls = .35f;
}

/// <summary>
/// You in the fight: your blow, your breath and your guard, which is Worlds'. Of the blow and the guard only one is ever going on. A guard is
/// certain from the front. It goes by where the one who strikes stands, and not by which way his weapon comes.
/// </summary>
internal sealed class YourSide(RingFight fight, uint dice)
{
    /// <summary>What kept a guard down, as the sentence about a blow has it.</summary>
    internal const string OwnSwing = "your own swing was still going", DrawingBack = "you were drawing back for a heavy blow", NoBreath = "you were out of breath", TurnedAway = "your weapon had been turned aside";

    /// <summary>How long your arms are still driven in after they caught a blow, in seconds.</summary>
    internal const float Jolts = .18f;

    private float swung, lasts, blending, opens;
    private YourDoing swing;
    private RaisedGuard raised;
    private int revision = -1;
    private readonly Breath breath = new();
    private readonly Guard guard = new();
    private Swing.Arm raisedFrom = Form.Man.AtRest, was = Form.Man.AtRest;

    private RingValues Values => fight.Values;
    private GuardAndSwing ByHand => Values.ByHand;

    /// <summary>Your guard as the game has it, for what is in your hands. It is asked whenever you raise it, and when a slider has moved.</summary>
    private ref readonly RaisedGuard As
    {
        get
        {
            if (revision != Values.Revision) Raised();
            return ref raised;
        }
    }

    private void Raised()
    {
        (raised, revision) = (fight.Rules.Raised(0, Holding, Values.Guard), Values.Revision);
        // The dice go for a blow from any side, a guard there costs the same from the start, and it counts from the first moment.
        if (Dagger.Dice) raised.Values = raised.Values with { Covers = 180 };
        if (Dagger.Flickers) raised.Values = raised.Values with { FromStart = 1, BreaksAt = AsInDagger.Winded - 1e-4f, Again = MathF.BitIncrement(AsInDagger.Winded) };
        if (Dagger.Gap) raised.Values = raised.Values with { Rises = AsInDagger.Rises, Falls = AsInDagger.Falls, CountsFrom = 0 };
    }

    /// <summary>What you have in your hands.</summary>
    internal Held Holding => Values.Hands == RingValues.Empty ? Held.Nothing : Held.Sword;
    private Form Form => Holding == Held.Nothing ? Form.Fists : Form.Man;

    /// <summary>Whether your hands are up as they only are for the first moments of a guard.</summary>
    internal bool AtFirst => Height > 0 && guard.Up < As.AtFirstFor;
    private AsInDagger Dagger => Values.Dagger;

    internal YourDoing Does => swing != YourDoing.Ready ? swing : guard.Does switch { GuardIs.Rising => YourDoing.Raising, GuardIs.Up => YourDoing.Guarding, GuardIs.Falling => YourDoing.Lowering, _ => YourDoing.Ready };
    internal Blow Blow { get; private set; }
    internal bool Hard { get; private set; }

    /// <summary>How much breath you have, and whether you ran out of it and have yet to get enough back for a guard.</summary>
    internal float Breath => breath.Left(Values.Breath);
    internal bool Winded => guard.Out && Breath < As.Values.Again;

    /// <summary>How tired your guard is, from 0, fresh, to 1, where it has its whole cost. With the flat cost of before it doesn't tire, and this is null.</summary>
    internal float? Tired => Flat ? null : guard.Tired(As.Values);
    private bool Flat => As.Values.FromStart >= 1;

    /// <summary>Whether you are drawing back for a blow, which the key for it knows, and what drops that.</summary>
    internal Func<bool> Draws { get; set; } = static () => false;
    internal Action CallsOff { get; set; } = static () => { };

    /// <summary>Whether you want your guard up, or it is.</summary>
    internal bool WantsGuard => guard.Wanted;

    /// <summary>Whether you hold the guard, and don't only tap it.</summary>
    internal bool Holds => guard.Held;
    internal bool Strikes => swing != YourDoing.Ready;

    /// <summary>When you asked for it last and since when it has counted, by the clock of the fight, or null.</summary>
    internal double? AskedAt { get; private set; }
    internal double? CountsSince { get; private set; }

    /// <summary>What keeps your guard down although you want it, or null.</summary>
    internal string? HeldBack { get; private set; }

    /// <summary>What kept it down last, since you asked for it last, or null if nothing did.</summary>
    internal string? WasHeldBack { get; private set; }

    /// <summary>How long since your arms last caught a blow.</summary>
    internal float SinceCaught { get; private set; } = 100;

    /// <summary>How far up your arms are, from 0 to 1. This is what is drawn, and it is what counts.</summary>
    internal float Height => guard.Height;

    /// <summary>Whether it would stop a blow now.</summary>
    internal bool Counts => Dagger.Gap ? guard.IsUp : guard.Counts(As.Values);

    /// <summary>How long your blow takes to the hit point, and how long after it you can't strike. A hard one takes longer.</summary>
    internal float Warning => Values.Yours.Warning * (Hard ? 1.5f : 1);
    internal float Recovery => MathF.Max(opens, Values.Yours.Recovery * (Hard ? 1.4f : 1));

    /// <summary>When what you are at changes by itself, or your guard begins or ceases to count, in seconds. It is all worked out at exactly that moment.</summary>
    internal float Until
    {
        get
        {
            float left = MathF.Min(guard.Until(How()), swing switch { YourDoing.Warning => Warning - swung, YourDoing.Recovery => Recovery - swung, _ => float.PositiveInfinity });
            if (lasts > 0) left = MathF.Min(left, lasts);
            // In the comparison the arms don't show when it counts, and still that moment is worked out.
            float shows = !Dagger.Gap ? 0 : guard.Does switch
            {
                GuardIs.Rising => Values.Guard.CountsFrom * As.Values.Rises - guard.State.Into,
                GuardIs.Falling => (1 - Values.Guard.CountsFrom) * As.Values.Falls - guard.State.Into,
                _ => 0,
            };
            if (shows > 1e-5f) left = MathF.Min(left, shows);
            return MathF.Max(1e-6f, left);
        }
    }

    /// <summary>How soon your guard could count if you asked for it now, in seconds. While it is on its way that is when it will.</summary>
    internal float Soonest
    {
        get
        {
            if (Counts) return 0;
            if (As.Forbids is not null) return float.PositiveInfinity;
            float back = !Winded ? 0 : breath.Back(As.Values.Again, Values.Breath);
            float busy = swing switch
            {
                YourDoing.Warning when Dagger.SwingHolds || !ByHand.BreaksOff || swung > ByHand.CommitsAt * Warning + 1e-5f => Warning - swung + (Dagger.SwingHolds || ByHand.CutsRecovery ? 0 : Values.Yours.Recovery * (Hard ? 1.4f : 1)),
                YourDoing.Recovery when opens > 0 || !Dagger.SwingHolds && !ByHand.CutsRecovery => Recovery - swung,
                _ => 0,
            };
            // As long as your arms don't come down further meanwhile.
            return MathF.Max(back, busy) + MathF.Max(0, As.Values.CountsFrom - Height) * As.Values.Rises;
        }
    }

    /// <summary>What you are at in a word, and how much of it is over, from 0 to 1.</summary>
    internal (string Is, float Over) State => Does switch
    {
        YourDoing.Warning => ("strike", swung / Warning),
        YourDoing.Recovery => (opens > 0 ? "open" : "recovery", swung / Recovery),
        YourDoing.Raising => ("guard-rises", Height),
        YourDoing.Guarding => ("guard", 1),
        YourDoing.Lowering => ("guard-falls", 1 - Height),
        _ => (Winded ? "winded" : "free", 0),
    };

    /// <summary>Begins your own blow, also out of your guard. A hard one comes from above, and the light ones from either side in turn.</summary>
    internal bool Strike(bool hard)
    {
        if (Strikes) return false;
        if (Height > 0) Blends(ArmDrawn());
        Blow = hard ? Blow.Above : Blow == Blow.FromRight ? Blow.FromLeft : Blow.FromRight;
        // A guard that is still held comes up again after the blow, and doesn't break it off.
        Hard = hard;
        guard.Swings();
        Now(YourDoing.Warning);
        Turned();
        return true;
    }

    /// <summary>You ask for your guard, or let it go. A tap has it come up whole, for a short while.</summary>
    /// <param name="down">Whether the key is down now.</param>
    /// <param name="seconds">How long you hold it if that is settled already, or 0.</param>
    internal void Asks(bool down, float seconds = 0)
    {
        if (!down)
        {
            if (guard.Held) fight.Notes("let-go");
            guard.Release();
            lasts = 0;
            return;
        }
        guard.Press();
        lasts = seconds;
        AskedAt = fight.Clock;
        WasHeldBack = null;
        fight.Asked();
        if (Draws() && !Dagger.SwingHolds && ByHand.CallsOff)
        {
            CallsOff();
            fight.Notes("called-off");
        }
        Guards(0);
        Turned();
    }

    /// <summary>One piece of a step. Your blow falls at its hit point, and what it meets the fight says.</summary>
    internal void Step(float seconds, Vector3 eyes, Vector3 way)
    {
        SinceCaught += seconds;
        blending = MathF.Max(0, blending - seconds);
        bool rests = !guard.IsUp;
        Guards(seconds);
        if (rests) breath.Rests(seconds, Values.Breath);
        bool changes = lasts > 0 && (lasts -= seconds) <= 1e-5f;
        if (changes) Asks(false);
        YourDoing at = swing;
        swung += seconds;
        switch (swing)
        {
            case YourDoing.Warning when swung >= Warning - 1e-6f:
                Now(YourDoing.Recovery);
                // Out of breath a blow costs nothing more, and one that you broke off never does.
                if ((Hard ? Values.Yours.CostsHard : Values.Yours.Costs) is > 0 and float costs && !Winded)
                {
                    breath.Spend(costs, Values.Breath);
                    if (Breath <= As.Values.BreaksAt + 1e-4f) guard.RunsOut();
                }
                fight.YourBlowFalls(eyes, way);
                break;
            case YourDoing.Recovery when swung >= Recovery - 1e-6f:
                Now(YourDoing.Ready);
                break;
        }
        // With your swing, the key and your breath as they are now.
        if (changes || swing != at || guard.Out && !Winded) Guards(0);
        Turned();
    }

    /// <summary>What your guard goes by.</summary>
    /// <param name="hands">What your arms are at.</param>
    private GuardNow How(GuardHands hands = GuardHands.Free) => new() { Values = As.Values, Breath = Breath, Hands = hands, Forbidden = As.Forbids is not null };

    /// <summary>What your arms are at besides your guard, and why that keeps it down.</summary>
    private (GuardHands Hands, string? Why) Busy() =>
        // A guard that is up stays up while you draw back, but for the comparison.
        Draws() && (Dagger.SwingHolds || !ByHand.CallsOff) ? (guard.IsUp && !Dagger.SwingHolds ? GuardHands.Free : GuardHands.Taken, DrawingBack)
        : swing == YourDoing.Warning ? (Dagger.SwingHolds || !ByHand.BreaksOff || swung > ByHand.CommitsAt * Warning + 1e-5f ? GuardHands.Taken : GuardHands.GiveWay, OwnSwing)
        : swing == YourDoing.Recovery && opens > 0 ? (GuardHands.Taken, TurnedAway)
        : swing == YourDoing.Recovery && !Dagger.SwingHolds && !ByHand.CutsRecovery ? (GuardHands.Taken, OwnSwing)
        : (GuardHands.Free, null);

    /// <summary>Your guard goes on for so long, and you see and pay what comes of it.</summary>
    private void Guards(float seconds)
    {
        // Asked anew each time, so that it can go by whatever is so now.
        if (guard.Wanted && !guard.IsUp) Raised();
        (GuardHands hands, string? why) = Busy();
        bool was = guard.IsUp;
        float height = guard.Height;
        Swing.Arm drawn = ArmDrawn();
        GuardStep step = guard.Step(seconds, How(hands));
        if (step.Spends > 0 || was && Flat) breath.Spend(step.Spends, Values.Breath);
        // As long as it is fresh, breath goes on coming back.
        else if (was) breath.Rests(seconds, Values.Breath);
        HeldBack = Says(guard.KeptDown);
        WasHeldBack = Says(step.Kept) ?? WasHeldBack;
        if (step.Broke) Blends(drawn);
        // It comes down from where it was, and not from where it was raised.
        else if (was && guard.Does == GuardIs.Falling && guard.Height < 1) Blends(Drawn(Swing.Between(raisedFrom, As.Posed(guard.Up), guard.Height)));
        if (!step.Rose) return;
        if (swing == YourDoing.Warning) fight.YourBlowBreaksOff();
        // From wherever your arms are. Coming down already, they turn round where they are.
        raisedFrom = height > 0 ? Form.AtRest : drawn;
        Now(YourDoing.Ready);

        string? Says(KeptDown by) => by switch { KeptDown.Forbidden => As.Forbids, KeptDown.Breath => NoBreath, KeptDown.Hands => why, _ => null };
    }

    /// <summary>Whether your guard is up and covers the side from which somebody strikes. The rest is asked once, when the blow is settled.</summary>
    /// <param name="from">Where the one stands who strikes.</param>
    /// <param name="off">How far to your right he stands of where you look, in degrees, and below 0 to your left.</param>
    internal Guarded Covers(Vector3 from, out float off)
    {
        off = Guard.Off(fight.You, fight.Looks, from);
        if (!Counts) return Guarded.Down;
        if (!Dagger.Dice) return guard.Meets(How(), off, 0).Usual == GuardMet.Aside ? Guarded.Aside : Guarded.Stopped;
        dice = dice * 1664525 + 1013904223;
        return (dice >> 8) / (float)(1 << 24) >= Dagger.Chance ? Guarded.Dice : Guarded.Stopped;
    }

    /// <summary>What your guard does to a blow that meets it.</summary>
    /// <param name="usual">What <see cref="Covers"/> said, or that it lets this kind of blow through unless the game says otherwise.</param>
    /// <param name="off">And from which side.</param>
    /// <param name="costs">What it costs to stop it, in breath.</param>
    /// <param name="of">Who strikes, and with what.</param>
    /// <param name="blow">What it did.</param>
    internal Guarded Meets(Guarded usual, float off, float costs, ref Exchange of, out GuardedBlow blow)
    {
        GuardNow now = How();
        blow = guard.Meets(now, off, Dagger.Flickers ? 0 : costs);
        if (usual is Guarded.Dice or Guarded.Through) (blow.Stops, blow.Costs, blow.Breaks) = (0, 0, false);
        Swing.Arm drawn = ArmDrawn();
        Guarded guarded = fight.Rules.Settles(guard, now, ref blow, ref of, breath, Values.Breath);
        if (blow.Stops > 0) SinceCaught = 0;
        if (blow.Breaks)
        {
            Blends(drawn);
            Turned();
        }
        return usual == Guarded.Dice && blow.Stops <= 0 ? usual : guarded;
    }

    /// <summary>His guard has turned your weapon aside, and for so long you can neither strike nor guard.</summary>
    internal void TurnedAside(float seconds) => opens = MathF.Max(opens, seconds);

    /// <summary>For the comparison in which a blow that gets through looks as if it was caught.</summary>
    internal void SeemsCaught() => SinceCaught = 0;

    private void Now(YourDoing does) => (swing, swung, opens) = (does, 0, 0);

    // What began or ceased to count is told once, by whatever it came.
    private void Turned()
    {
        if (Counts == CountsSince.HasValue) return;
        CountsSince = Counts ? fight.Clock : null;
        fight.Turned(Counts);
    }

    private void Blends(in Swing.Arm from) => (was, blending) = (from, Values.Blends);

    /// <summary>Your arm as it is drawn. Out of a guard into a blow it comes over within a moment.</summary>
    internal Swing.Arm ArmDrawn() => Drawn(ArmNow());
    private Swing.Arm Drawn(in Swing.Arm now) => blending <= 0 ? now : Swing.Between(was, now, 1 - blending / MathF.Max(.001f, Values.Blends));

    private Swing.Arm ArmNow()
    {
        Form man = Form;
        float into = swung / MathF.Max(.01f, Does == YourDoing.Warning ? Warning : Recovery);
        return Does switch
        {
            // The arm goes back for the first half of the time until the hit point, and comes round in the second.
            YourDoing.Warning when into < .55f => Swing.Between(man.AtRest, man.Back(Blow), Swing.Eased(into / .55f)),
            YourDoing.Warning => man.Struck(Blow, (into - .55f) / .45f),
            // Turned aside, your arm is thrown out to the side and comes back late.
            YourDoing.Recovery when opens > 0 => Swing.Between(Swing.ThrownOut, man.AtRest, Swing.Eased((into - .5f) / .5f)),
            YourDoing.Recovery => man.Runs(Blow, into),
            YourDoing.Raising => Swing.Between(raisedFrom, As.Posed(guard.Up), Height),
            YourDoing.Guarding => As.Posed(guard.Up),
            YourDoing.Lowering => Swing.Between(man.AtRest, As.Posed(guard.Up), Height),
            _ => man.AtRest,
        };
    }

    internal string Everything => $"{swing} {swung:R} {Blow} {guard.State} {lasts:R} {opens:R} {breath.Everything} {dice}";
}
