using System.Numerics;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>What you are at. It is one thing at a time, and changes at once.</summary>
internal enum YourDoing { Ready, Warning, Recovery, Raising, Guarding, Lowering }

/// <summary>What became of a blow at your guard: it wasn't up, it doesn't cover that side, the dice went against it, it stopped the blow, or it did and broke.</summary>
internal enum Guarded { Down, Aside, Dice, Stopped, Broke }

/// <summary>Your guard as the values have it.</summary>
/// <param name="Rises">How long your arms take to come up, in seconds.</param>
/// <param name="Falls">How long they take to come down.</param>
/// <param name="CountsFrom">From how far up it stops a blow, as a share of the way. It is the same on the way down, so that what you see and what holds agree.</param>
/// <param name="Least">How long a tap keeps it up at least, from the moment it begins to rise.</param>
/// <param name="Covers">How far to either side of where you look somebody may stand whose blow it stops, in degrees.</param>
/// <param name="Holds">What it costs while it is up, in breath a second.</param>
/// <param name="BreaksOff">Whether asking for it breaks off your own swing, as long as you haven't committed yourself.</param>
/// <param name="CommitsAt">When you commit yourself, as a share of the time until your hit point.</param>
/// <param name="CutsRecovery">Whether it comes up as soon as your blow has been struck, and cuts the rest short.</param>
/// <param name="CallsOff">Whether it calls off a heavy blow that you are drawing back for.</param>
internal readonly record struct GuardValues(float Rises, float Falls, float CountsFrom, float Least, float Covers, float Holds, bool BreaksOff, float CommitsAt, bool CutsRecovery, bool CallsOff);

/// <summary>Your breath, which a guard costs.</summary>
/// <param name="Most">How much there is.</param>
/// <param name="Back">How much comes back in a second.</param>
/// <param name="Pause">How long after the last of it was spent it begins to come back, in seconds.</param>
/// <param name="Again">How much there has to be before a guard comes up again, once you were out of it. It is well above nothing, or the guard would flicker.</param>
internal readonly record struct BreathValues(float Most, float Back, float Pause, float Again);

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
/// You in the fight: your blow and your guard, which are one state, and your breath. A guard is certain from the front. It goes by where
/// the one who strikes stands, and not by which way his weapon comes.
/// </summary>
internal sealed class YourSide(RingFight fight, uint dice)
{
    /// <summary>What kept a guard down, as the sentence about a blow has it.</summary>
    internal const string OwnSwing = "your own swing was still going", DrawingBack = "you were drawing back for a heavy blow", NoBreath = "you were out of breath";

    /// <summary>How long your arms are still driven in after they caught a blow, in seconds.</summary>
    internal const float Jolts = .18f;

    private bool held, asked, fresh;
    private float up, spared = 100, lasts, blending;
    private Swing.Arm raisedFrom = Form.Man.AtRest, was = Form.Man.AtRest;

    private RingValues Values => fight.Values;
    private GuardValues Guard => Values.Guard;
    private AsInDagger Dagger => Values.Dagger;

    internal YourDoing Does { get; private set; }
    internal float Into { get; private set; }
    internal Blow Blow { get; private set; }
    internal bool Hard { get; private set; }

    /// <summary>How much breath you have, and whether you ran out of it and have yet to get enough back for a guard.</summary>
    internal float Breath { get => MathF.Min(field, Values.Breath.Most); private set; } = float.PositiveInfinity;
    internal bool Winded { get; private set; }

    /// <summary>Whether you are drawing back for a blow, which the key for it knows, and what drops that.</summary>
    internal Func<bool> Draws { get; set; } = static () => false;
    internal Action CallsOff { get; set; } = static () => { };

    /// <summary>Whether you want your guard up, or it is.</summary>
    internal bool WantsGuard => held || asked || IsUp;

    /// <summary>Whether you hold the guard, and don't only tap it.</summary>
    internal bool Holds => held;
    internal bool Strikes => Does is YourDoing.Warning or YourDoing.Recovery;
    private bool IsUp => Does is YourDoing.Raising or YourDoing.Guarding;

    /// <summary>When you asked for it last and since when it has counted, by the clock of the fight, or null.</summary>
    internal double? AskedAt { get; private set; }
    internal double? CountsSince { get; private set; }

    /// <summary>What keeps your guard down although you want it, or null.</summary>
    internal string? HeldBack { get; private set; }

    /// <summary>What kept it down last, since you asked for it last, or null if nothing did.</summary>
    internal string? WasHeldBack { get; private set; }

    /// <summary>How long since your arms last caught a blow.</summary>
    internal float SinceCaught { get; private set; } = 100;

    private float Rises => Dagger.Gap ? AsInDagger.Rises : MathF.Max(.001f, Guard.Rises);
    private float Falls => Dagger.Gap ? AsInDagger.Falls : MathF.Max(.001f, Guard.Falls);

    /// <summary>How far up your arms are, from 0 to 1. This is what is drawn, and it is what counts.</summary>
    internal float Height => Does switch { YourDoing.Raising => Math.Clamp(Into / Rises, 0, 1), YourDoing.Guarding => 1, YourDoing.Lowering => 1 - Math.Clamp(Into / Falls, 0, 1), _ => 0 };

    /// <summary>Whether it would stop a blow now.</summary>
    internal bool Counts => Dagger.Gap ? IsUp : Does is YourDoing.Raising or YourDoing.Guarding or YourDoing.Lowering && Height > 0 && Height >= Guard.CountsFrom - 1e-4f;

    /// <summary>How long your blow takes to the hit point, and how long after it you can't strike. A hard one takes longer.</summary>
    internal float Warning => Values.Yours.Warning * (Hard ? 1.5f : 1);
    internal float Recovery => Values.Yours.Recovery * (Hard ? 1.4f : 1);

    /// <summary>When what you are at changes by itself, or your guard begins or ceases to count, in seconds. It is all worked out at exactly that moment.</summary>
    internal float Until
    {
        get
        {
            float left = Does switch
            {
                YourDoing.Warning => Warning - Into,
                YourDoing.Recovery => Recovery - Into,
                YourDoing.Raising => Next(Rises, Guard.CountsFrom * Rises),
                YourDoing.Lowering => Next(Falls, (1 - Guard.CountsFrom) * Falls),
                _ => float.PositiveInfinity,
            };
            if (IsUp && !held && up < Guard.Least) left = MathF.Min(left, Guard.Least - up);
            if (lasts > 0) left = MathF.Min(left, lasts);
            return MathF.Max(1e-6f, left);

            float Next(float end, float counts) => Into < counts - 1e-5f ? counts - Into : end - Into;
        }
    }

    /// <summary>How soon your guard could count if you asked for it now, in seconds. While it is on its way that is when it will.</summary>
    internal float Soonest
    {
        get
        {
            if (Counts) return 0;
            float breath = !Winded ? 0 : Dagger.Flickers ? Back(AsInDagger.Winded) : Back(Values.Breath.Again);
            float swing = Does switch
            {
                YourDoing.Warning when Dagger.SwingHolds || !Guard.BreaksOff || Into > Guard.CommitsAt * Warning + 1e-5f => Warning - Into + (Dagger.SwingHolds || Guard.CutsRecovery ? 0 : Recovery),
                YourDoing.Recovery when !Dagger.SwingHolds && !Guard.CutsRecovery => Recovery - Into,
                _ => 0,
            };
            // As long as your arms don't come down further meanwhile.
            return MathF.Max(breath, swing) + (Dagger.Gap ? 0 : MathF.Max(0, Guard.CountsFrom - Height) * Rises);

            float Back(float to) => MathF.Max(0, Values.Breath.Pause - spared) + MathF.Max(0, to - Breath) / MathF.Max(.001f, Values.Breath.Back);
        }
    }

    /// <summary>What you are at in a word, and how much of it is over, from 0 to 1.</summary>
    internal (string Is, float Over) State => Does switch
    {
        YourDoing.Warning => ("strike", Into / Warning),
        YourDoing.Recovery => ("recovery", Into / Recovery),
        YourDoing.Raising => ("guard-rises", Height),
        YourDoing.Guarding => ("guard", 1),
        YourDoing.Lowering => ("guard-falls", 1 - Height),
        _ => (Winded ? "winded" : "free", 0),
    };

    /// <summary>Begins your own blow, also out of your guard. A hard one comes from above, and the light ones from either side in turn.</summary>
    internal bool Strike(bool hard)
    {
        if (Strikes) return false;
        if (Height > 0) Blends();
        Blow = hard ? Blow.Above : Blow == Blow.FromRight ? Blow.FromLeft : Blow.FromRight;
        // A guard that is still held comes up again after the blow, and doesn't break it off.
        (Hard, asked, fresh) = (hard, false, false);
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
            if (held) fight.Notes("let-go");
            (held, lasts) = (false, 0);
            return;
        }
        (held, asked, fresh, lasts) = (true, true, true, seconds);
        AskedAt = fight.Clock;
        WasHeldBack = null;
        fight.Asked();
        if (Draws() && !Dagger.SwingHolds && Guard.CallsOff)
        {
            CallsOff();
            fight.Notes("called-off");
        }
        Raises();
        Turned();
    }

    /// <summary>One piece of a step. Your blow falls at its hit point, and what it meets the fight says.</summary>
    internal void Step(float seconds, Vector3 eyes, Vector3 way)
    {
        SinceCaught += seconds;
        blending = MathF.Max(0, blending - seconds);
        Breathes(seconds);
        Into += seconds;
        if (IsUp) up += seconds;
        if (lasts > 0 && (lasts -= seconds) <= 1e-5f) Asks(false);
        switch (Does)
        {
            case YourDoing.Warning when Into >= Warning - 1e-6f:
                Now(YourDoing.Recovery);
                fight.YourBlowFalls(eyes, way);
                break;
            case YourDoing.Recovery when Into >= Recovery - 1e-6f:
                Now(YourDoing.Ready);
                break;
            case YourDoing.Raising when Into >= Rises - 1e-6f:
                Now(YourDoing.Guarding);
                break;
            case YourDoing.Lowering when Into >= Falls - 1e-6f:
                Now(YourDoing.Ready);
                break;
        }
        if (IsUp && (!held && up >= Guard.Least - 1e-5f || Dagger.SwingHolds && Draws())) Lowers();
        Raises();
        Turned();
    }

    /// <summary>What becomes of a blow that meets you now.</summary>
    /// <param name="from">Where the one stands who strikes it.</param>
    /// <param name="costs">What it costs to stop it, in breath.</param>
    /// <param name="off">How far to your right he stands of where you look, in degrees, and below 0 to your left.</param>
    internal Guarded Meets(Vector3 from, float costs, out float off)
    {
        off = MathF.IEEERemainder(Facing.Yaw(from - fight.You) - Facing.Yaw(fight.Looks), MathF.Tau) * 180 / MathF.PI;
        if (!Counts) return Guarded.Down;
        if (Dagger.Dice)
        {
            dice = dice * 1664525 + 1013904223;
            if ((dice >> 8) / (float)(1 << 24) >= Dagger.Chance) return Guarded.Dice;
        }
        else if (MathF.Abs(off) > Guard.Covers) return Guarded.Aside;
        SinceCaught = 0;
        if (Dagger.Flickers) return Guarded.Stopped;
        Spends(costs);
        if (!Winded) return Guarded.Stopped;
        Drops();
        return Guarded.Broke;
    }

    /// <summary>For the comparison in which a blow that gets through looks as if it was caught.</summary>
    internal void SeemsCaught() => SinceCaught = 0;

    private void Raises()
    {
        HeldBack = null;
        if (!held && !asked || IsUp) return;
        HeldBack = Winded ? NoBreath
            : Draws() && (Dagger.SwingHolds || !Guard.CallsOff) ? DrawingBack
            : Does == YourDoing.Warning && (Dagger.SwingHolds || !Guard.BreaksOff || !fresh || Into > Guard.CommitsAt * Warning + 1e-5f) ? OwnSwing
            : Does == YourDoing.Recovery && !Dagger.SwingHolds && !Guard.CutsRecovery ? OwnSwing
            : null;
        WasHeldBack = HeldBack ?? WasHeldBack;
        // Whoever has no breath has to ask again, unless they go on holding it.
        if (HeldBack == NoBreath) asked = false;
        if (HeldBack is not null) return;
        if (Does == YourDoing.Warning) fight.Notes("broke-off");
        // From wherever your arms are. Coming down already, they turn round where they are.
        float height = Height;
        raisedFrom = height > 0 ? Form.Man.AtRest : ArmDrawn();
        (asked, up) = (false, height * Rises);
        Now(YourDoing.Raising);
        Into = height * Rises;
    }

    private void Lowers()
    {
        float height = Height;
        if (height < 1) Blends();
        Now(YourDoing.Lowering);
        Into = (1 - height) * Falls;
    }

    /// <summary>It is knocked down, or falls for want of breath. It stops nothing any more, and your arms come down.</summary>
    private void Drops()
    {
        // Down to where it counts no more at once, but for the comparison, where the arms come down behind the rule.
        float height = Dagger.Gap ? Height : MathF.Min(Height, MathF.Max(0, Guard.CountsFrom - .05f));
        Blends();
        Now(YourDoing.Lowering);
        Into = (1 - height) * Falls;
        Turned();
    }

    private void Breathes(float seconds)
    {
        if (IsUp) Spends(Guard.Holds * seconds);
        else if ((spared += seconds) >= Values.Breath.Pause) Breath += Values.Breath.Back * seconds;
        if (Dagger.Flickers) Winded = Breath <= AsInDagger.Winded;
        else if (Winded) Winded = Breath < Values.Breath.Again;
        if (Winded && IsUp) Drops();
    }

    private void Spends(float much)
    {
        Breath = MathF.Max(0, Breath - much);
        spared = 0;
        if (Breath <= 0) Winded = true;
    }

    private void Now(YourDoing does) => (Does, Into) = (does, 0);

    // What began or ceased to count is told once, by whatever it came.
    private void Turned()
    {
        if (Counts == CountsSince.HasValue) return;
        CountsSince = Counts ? fight.Clock : null;
        fight.Turned(Counts);
    }

    private void Blends() => (was, blending) = (ArmDrawn(), Values.Blends);

    /// <summary>Your arm as it is drawn. Out of a guard into a blow it comes over within a moment.</summary>
    internal Swing.Arm ArmDrawn() => blending <= 0 ? ArmNow() : Swing.Between(was, ArmNow(), 1 - blending / MathF.Max(.001f, Values.Blends));

    private Swing.Arm ArmNow()
    {
        Form man = Form.Man;
        float into = Into / MathF.Max(.01f, Does == YourDoing.Warning ? Warning : Recovery);
        return Does switch
        {
            // The arm goes back for the first half of the time until the hit point, and comes round in the second.
            YourDoing.Warning when into < .55f => Swing.Between(man.AtRest, man.Back(Blow), Swing.Eased(into / .55f)),
            YourDoing.Warning => man.Struck(Blow, (into - .55f) / .45f),
            YourDoing.Recovery => man.Runs(Blow, into),
            YourDoing.Raising => Swing.Between(raisedFrom, Form.OnGuard, Height),
            YourDoing.Guarding => Form.OnGuard,
            YourDoing.Lowering => Swing.Between(man.AtRest, Form.OnGuard, Height),
            _ => man.AtRest,
        };
    }

    internal string Everything => $"{Does} {Into:R} {Blow} {held} {asked} {fresh} {up:R} {lasts:R} {Breath:R} {MathF.Min(spared, 100):R} {Winded} {dice}";
}
