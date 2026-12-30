using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>How an enemy thinks when he answers to what you do, as the sliders have it.</summary>
/// <param name="Sees">How long he needs to see what you do, in seconds.</param>
/// <param name="Chance">How much is left to the dice, from 0, the best always, to 1, anything that he can do.</param>
/// <param name="Much">How much what you do counts beside what he would do anyway. At 0 it doesn't.</param>
internal readonly record struct Thinks(float Sees, float Chance, float Much);

/// <summary>What an enemy does with his feet, or with his guard.</summary>
internal enum Does { None, Watch, Back, Round, Charge, Guard, Lower }

/// <summary>What an enemy goes by when he answers to what you do. What you do and where you are he knows only as he has seen it.</summary>
/// <param name="He">Who he is, with his values as the sliders have them.</param>
/// <param name="You">What he has seen of you.</param>
/// <param name="At">Where he has seen you to be.</param>
/// <param name="WhyNot">Why he can't begin a blow or a spell now, or null if he can.</param>
/// <param name="Late">For how long he has rested enough to begin one, in seconds, and below 0 how long he still has to.</param>
/// <param name="Fresh">Whether he has just been at something, and this is the first he decides since.</param>
/// <param name="Guarding">Whether his guard is up.</param>
/// <param name="NoGuard">Why he can't raise it, or null if he can.</param>
/// <param name="Fooled">How often he went back from an arm of yours since his last blow.</param>
/// <param name="Again">How much you strike one blow after the other, as he has seen it: from 0, once at most, to 1.</param>
/// <param name="Failed">How many of your blows got through his guard lately.</param>
/// <param name="Patient">Whether he waits for a good moment.</param>
/// <param name="FireballTurn">Whether a fireball that he began now would have the turn. The others alike.</param>
internal readonly record struct Faced(FoeValues He, YourBody You, YourPlace At, string? WhyNot, float Late, bool Fresh, bool Guarding, string? NoGuard, int Fooled, float Again, float Failed, bool Patient,
    bool BoltTurn, bool FireballTurn, bool BeamTurn)
{
    /// <summary>Whether his heart wavers.</summary>
    internal bool Wavers { get; init; }

    /// <summary>Whether you leave yourself open, as far as he has seen.</summary>
    internal bool Opening => You.Arm == YourArm.ComesBack || You.Away || You.Casts;

    /// <summary>Whether he has seen that of where you are.</summary>
    internal bool Is(YourPlace what) => (At & what) != 0;
}

/// <summary>One thing an enemy can do who answers to what you do.</summary>
/// <param name="Blow">Which blow it is, or null.</param>
/// <param name="Spell">Which spell it is, or null.</param>
/// <param name="Does">What he does with his feet or his guard, if it is neither.</param>
internal sealed record Act(string Name, Weighs<Faced> Weighs, Blow? Blow = null, string? Spell = null, Does Does = Does.None) : Choice<Faced>(Name, Weighs);

/// <summary>
/// What the enemies in the ring choose from when they answer to what you do (docs/minds.md). Each kind has a list of its own. The first share of each worth is what he would do anyway, and the
/// others are what he has seen of you.
/// </summary>
internal static class ByReasons
{
    internal const string Watch = "keep the distance", Guard = "guard", Lower = "lower the guard", Back = "step back", Round = "go round you", Charge = "charge", Dart = "dart back";

    /// <summary>For so long the big beast may run at you before it has rested, in seconds. By then it is there.</summary>
    private const float Runs = 1.2f;

    private const string Turn = "it is his turn";
    private static readonly Worth NotTheirTurn = Worth.Cannot("it is not his turn"), GuardIsUp = Worth.Cannot("his guard is up"), GuardIsDown = Worth.Cannot("his guard is down"), IsBeside = Worth.Cannot("he is at your side already"),
        TooFar = Worth.Cannot("you are too far away"), TooNear = Worth.Cannot("you are too near"), NoWayOut = Worth.Cannot("you couldn't get out of its line");

    private static readonly Dictionary<string, Act[]> all = Kind.All.Values.Where(static kind => !kind.Shoots).ToDictionary(static kind => kind.Name, static kind => kind.Name switch
    {
        RingValues.Rat => OfARat(),
        RingValues.Mage => OfAMage(),
        RingValues.Giant => OfABigBeast(),
        _ => OfAMan(kind),
    });

    /// <summary>What the left hand of one who has a spell in it can do.</summary>
    internal static readonly Act[] LeftHand =
    [
        new($"cast the {Casting.Bolt}", static (in Faced now) => Worth.Of(30, "it is ready").And(Seen(now, now.You.Feet == YourFeet.GoBack, 25), "you go back").And(Seen(now, now.You.Casts, 20), "you are at a spell")
            .And(now.Is(YourPlace.OutOfReach) ? 20 : 0, "you are out of his blade's reach"), Spell: Casting.Bolt),
        new(Watch, static (in Faced now) => Worth.Of(25, "his blade is nearer").And(Seen(now, now.You.Feet == YourFeet.ComeNearer, 20), "you come nearer"), Does: Does.Watch),
    ];

    /// <summary>What somebody of that kind can do, or null for one who shoots, who goes by the dice.</summary>
    internal static Act[]? For(Kind kind) => all.GetValueOrDefault(kind.Name);

    private static Act[] OfAMan(Kind kind) =>
    [
        .. kind.Blows.Select(static blow => Strikes(blow, blow switch
        {
            Blow.Above => static (in Faced now) => Struck(now).And(Seen(now, now.You.Guards, 8), "your guard is up, and this costs you most").And(Seen(now, now.You.Feet is YourFeet.GoRound or YourFeet.GoBack, -20), "you walk out from under it"),
            Blow.Thrust => static (in Faced now) => Struck(now).And(Seen(now, now.You.Feet == YourFeet.ComeNearer, 25), "you step into it").And(Seen(now, now.You.Feet == YourFeet.GoBack, 12), "it goes straight after you")
                .And(Seen(now, now.You.Feet == YourFeet.GoRound, -20), "you would be past it"),
            _ => static (in Faced now) => Struck(now).And(Seen(now, now.You.Feet == YourFeet.GoRound, 20), "you go round him, into it").And(Seen(now, now.You.Feet == YourFeet.GoBack, -20), "you go out of its reach"),
        })),
        new(Guard, static (in Faced now) => now.Guarding ? Worth.Of(30, "it is up").And(Shy(now, 25), "he wavers").And(Seen(now, Armed(now), 40), "your arm is back").And(Seen(now, true, 90 * now.Again * now.He.Guard.Against), "you strike again and again").And(NoHelp(now), "it hasn't helped him") : now.NoGuard is string why ? Worth.Cannot(why)
            // How often he does so between two blows, and against yours, stays with the sliders that he has had all along.
            : Worth.Of(now.Fresh ? MathF.Round((now.Patient ? 45 : 85) * now.He.Guard.Often) : 0, "he rests behind it").And(Shy(now, 15), "he wavers").And(Seen(now, Armed(now), 100 * now.He.Guard.Against), "your arm is back")
                .And(Seen(now, true, 160 * now.Again * now.He.Guard.Against), "you strike again and again").And(NoHelp(now), "it hasn't helped him"), Does: Does.Guard),
        new(Lower, static (in Faced now) => !now.Guarding ? GuardIsDown : Worth.Of(5, "it tires him").And(Seen(now, now.You.Arm == YourArm.ComesBack, 50), "your arm is still coming back").And(Seen(now, true, -40 * now.Again), "the next blow is coming"), Does: Does.Lower),
        new(Back, static (in Faced now) => now.Guarding ? GuardIsUp : Worth.Of(6, "he can always").And(Shy(now, now.You.Feet == YourFeet.ComeNearer ? 55 : 0), "he wavers, and you come nearer").And(Seen(now, now.You.Arm == YourArm.BackHard, 35), "your arm is back for a hard blow").And(Seen(now, now.You.Arm == YourArm.Back, 20), "your arm is back"),
            Does: Does.Back) { AtLeast = .5f },
        new(Round, static (in Faced now) => now.Guarding ? GuardIsUp : now.Is(YourPlace.LeavesYouBare) ? IsBeside : now.Is(YourPlace.FarOff) ? TooFar : Worth.Of(18, "nobody likes a blade at his side").And(Shy(now, -15), "he wavers").And(Seen(now, now.You.Guards, 22), "your guard covers only your front"),
            Does: Does.Round) { AtLeast = .8f },
        Watches(25),
    ];

    // It never guards. It bites, and is gone.
    private static Act[] OfARat() =>
    [
        Strikes(Blow.Bite, static (in Faced now) => Struck(now)),
        new(Dart, static (in Faced now) => Worth.Of(now.Fresh ? 70 : 2, now.Fresh ? "it has just bitten" : "it can always")
            // It is fooled once or twice, and then it comes anyway.
            .And(Seen(now, Armed(now), MathF.Max(0, 60 - 25 * now.Fooled)), now.Fooled == 0 ? "your arm is back" : "your arm is back, though it was fooled before"), Does: Does.Back) { AtLeast = .6f },
        new(Round, static (in Faced now) => now.Is(YourPlace.FarOff) ? TooFar : Worth.Of(25, "it looks for your heels"), Does: Does.Round) { AtLeast = .5f },
        Watches(18),
    ];

    private static Act[] OfAMage() =>
    [
        Casts(Casting.Bolt, static (in Faced now) => !now.BoltTurn ? NotTheirTurn : Struck(now).And(Seen(now, now.You.Feet == YourFeet.ComeNearer, 25), "you come nearer, and it is quick")),
        Casts(Casting.Fireball, static (in Faced now) => !now.FireballTurn ? NotTheirTurn : Struck(now, 70 * now.He.LongOften).And(Seen(now, now.You.Feet == YourFeet.Still, 15), "you stand still").And(now.Is(YourPlace.WellAway) ? 12 : 0, "you are far away")
            .And(now.Is(YourPlace.AtHand) ? -30 : 0, "you are too near for something so slow")),
        Casts(Casting.Beam, static (in Faced now) => !now.BeamTurn ? NotTheirTurn : !now.Is(YourPlace.WayOut) ? NoWayOut : Struck(now, 125 * now.He.BeamOften).And(Seen(now, now.You.Guards, 35), "your guard doesn't stop it")),
        new(Back, static (in Faced now) => now.Is(YourPlace.FarOff) ? TooFar : Worth.Of(8, "he can always").And(now.Is(YourPlace.TooNear) ? 22 : 0, "you are too near for him").And(Seen(now, now.You.Feet == YourFeet.ComeNearer, 15), "you come nearer")
            .And(Seen(now, Armed(now) && now.Is(YourPlace.AtHand), 30), "your arm is back").And(-15 * Math.Min(now.Fooled, 4), "it hasn't helped him so far"), Does: Does.Back) { AtLeast = .5f },
        new(Round, static (in Faced now) => Worth.Of(12, "he is hard to hit so").And(Seen(now, now.You.Casts, 40), "you are at a spell"), Does: Does.Round) { AtLeast = .6f },
        Watches(20),
    ];

    // The ring's giant stands in for an animal. Your arm means nothing to it.
    private static Act[] OfABigBeast() =>
    [
        Strikes(Blow.FromRight, static (in Faced now) => Struck(now).And(now.Is(YourPlace.AtHisSide) ? 40 : 0, "you are at its side").And(Seen(now, now.You.Feet == YourFeet.GoRound, 25), "you go round it"), "sweep"),
        Strikes(Blow.Above, static (in Faced now) => Struck(now).And(now.Is(YourPlace.AtHisSide) ? -15 : 6, now.Is(YourPlace.AtHisSide) ? "you aren't in front of it" : "you are right in front of it").And(Seen(now, now.You.Guards, 8), "your guard is up, and this costs you most"), "stamp"),
        new(Charge, static (in Faced now) => !now.Is(YourPlace.FarOff) ? TooNear : now.Late < -Runs ? Worth.Cannot("it is still resting") : Worth.Of(60, "you are far off"), Does: Does.Charge) { AtLeast = 1.5f },
        Watches(20),
    ];

    private static Act Strikes(Blow blow, Weighs<Faced> weighs, string? name = null) => new(name ?? blow switch { Blow.Bite => "bite", Blow.Thrust => "thrust", _ => $"strike {Words.Of(blow).Says.ToLowerInvariant()}" },
        (in Faced now) => now.WhyNot is string why ? Worth.Cannot(why) : weighs(in now), Blow: blow);

    private static Act Casts(string spell, Weighs<Faced> weighs) => new($"cast the {spell}", (in Faced now) => now.WhyNot is string why ? Worth.Cannot(why) : weighs(in now).And(Seen(now, Armed(now) && now.Is(YourPlace.AtHand), -20), "your blow would come first").And(12 * Math.Min(now.Fooled, 4), "going back hasn't helped him"), Spell: spell);

    // Whoever is patient waits for you to leave yourself open, but not for ever. It ends all at once: if it faded, whatever is best by a little would always come first, and he would be easy to read.
    private static Act Watches(float much) => new(Watch, (in Faced now) => now.Guarding ? GuardIsUp : Worth.Of(much, "he watches you")
        .And(now is { Patient: true, WhyNot: null, Opening: false, Late: < 1.2f } ? 35 : 0, "it is no good moment yet"), Does: Does.Watch);

    /// <summary>What a blow or a spell is worth before it matters which: he may, he has waited, and you leave yourself open.</summary>
    private static Worth Struck(in Faced now, float first = 35) => Worth.Of(first, Turn).And(MathF.Round(Math.Clamp(12 * now.Late, 0, 25)), "he has waited for it")
        .And(Seen(now, now.You.Arm == YourArm.ComesBack, 30), "your arm is still coming back").And(Seen(now, now.You.Away, 25), "you are turned away").And(Shy(now, -20), "he wavers");

    private static float NoHelp(in Faced now) => MathF.Round(-35 * now.Failed);

    private static float Shy(in Faced now, float much) => now.Wavers ? much : 0;

    private static bool Armed(in Faced now) => now.You.Arm is YourArm.Back or YourArm.BackHard;

    /// <summary>What something that you do counts for, by how much this kind goes by it.</summary>
    private static float Seen(in Faced now, bool so, float much) => so ? MathF.Round(much * now.He.Thinks.Much) : 0;
}
