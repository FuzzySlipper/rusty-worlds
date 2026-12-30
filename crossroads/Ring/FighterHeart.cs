using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using HeartIs = RustyWorlds.Actors.Heart;

namespace Crossroads.Ring;

/// <summary>What an enemy with a heart is at in the fight as a whole.</summary>
internal enum Bout
{
    Fights,

    /// <summary>He runs, for the gate or just away from you.</summary>
    Runs,

    /// <summary>He is through the gate. He may come back.</summary>
    Out,

    /// <summary>He has yielded and kneels.</summary>
    Kneels,

    /// <summary>He has yielded, and walks to the gate.</summary>
    Leaves,

    /// <summary>He is through the gate, and doesn't come back.</summary>
    Gone,
}

/// <summary>How much heart a kind has, as the sliders have it.</summary>
/// <param name="Starts">What it begins with.</param>
/// <param name="Wounds">What all the wounds it bears take from that, once it is about to fall.</param>
/// <param name="Yields">How ready it is to yield when it has nowhere to go. At 0 it never does.</param>
internal readonly record struct HeartOf(float Starts, float Wounds, float Yields);

/// <summary>What somebody goes by who has lost heart.</summary>
/// <param name="He">His values.</param>
/// <param name="IsOpen">Whether the gate is open.</param>
/// <param name="IsBetween">Whether you stand between him and the gate.</param>
/// <param name="IsCornered">Whether he can't get any further from you.</param>
/// <param name="HasYielded">Whether he has yielded before and was struck all the same.</param>
internal readonly record struct Lost(FoeValues He, bool IsOpen, bool IsBetween, bool IsCornered, bool HasYielded);

/// <summary>
/// An enemy's heart, while the ring's switch for it is on (docs/minds.md, "Courage"). It wavers, and that is seen in his feet and his blade. It breaks, and then he runs, yields, or fights on because he has
/// nowhere to go. Whoever goes down stays down, and a new fight begins when nobody is left.
/// </summary>
internal sealed partial class Fighter
{
    /// <summary>So much further off he keeps while he wavers and may not strike yet, in metres, and so many times as long he waits between two blows.</summary>
    private const float ShiesBy = .9f, ShiesFor = 1.6f;

    /// <summary>How near a friend has to be to give him heart, in metres.</summary>
    private const float Beside = 8;

    /// <summary>He looks into himself so often, and where he runs, in seconds.</summary>
    private const float LooksEvery = .33f, SteersEvery = .1f;

    /// <summary>From how near you have him cornered, and how much room a way needs to be one, in metres. And for how long he runs about at most, in seconds.</summary>
    private const float Corners = 3, RoomFor = 1.4f, RunsFor = 8;

    /// <summary>How long he binds up one wound outside, how much longer than he needs for all that you may wait for him, and how long before he is there you hear him come, in seconds.</summary>
    private const float Binds = 2, WaitedFor = 2, HeardFor = 1.6f;

    /// <summary>From how far off you count as gone for whoever kneels, for how long, and how long he kneels at most, in metres and seconds.</summary>
    private const float GoneFrom = 5, GoneFor = 1.5f, KneelsFor = 15;

    /// <summary>After how long on his way out he slips past you if you stand in the gate, from how near that gets him through, and after how long he is out in any case, in seconds and metres.</summary>
    internal const float SlipsAfter = 12, SlipsFrom = 2.5f, IsOutAfter = 24;

    /// <summary>How long he takes to get down on his knees, and up again before he goes, in seconds.</summary>
    internal const float KneelsDown = .9f, RisesFor = .9f;

    /// <summary>Kneeling he is this much of his height.</summary>
    private const float Knelt = .74f;

    private Courage? heart;
    private Chooser<Lost>? lost;
    private float boutFor, heartIn, steersIn, binds, away, comesIn = -1;
    private Vector3 goes;
    private bool hasYielded, cornered;

    // What he had heard of you when he came.
    private float heard;

    // Of each of the others by number: whether he knows that they aren't with him any more, and in how long he will have seen it. Below 0 he hasn't seen anything.
    private readonly bool[] knows = new bool[4];
    private readonly float[] learnsIn = [-1, -1, -1, -1];

    /// <summary>Where he stood and which way he turned as he let go of what he held. It lies there until he takes it up again. Null while he has it.</summary>
    internal (Vector3 Feet, float Yaw)? Laid { get; private set; }

    /// <summary>What he is at in the fight as a whole.</summary>
    internal Bout Bout { get; private set; }

    /// <summary>For how long.</summary>
    internal float BoutFor => boutFor;

    /// <summary>Whether he has a heart, which is so while the switch for it is on.</summary>
    private bool Has => fight.Values.Courage;

    /// <summary>How his heart stands, or null while the switch is off.</summary>
    internal Courage? Heart => Has ? heart : null;
    internal bool Wavers => Has && heart?.Is == HeartIs.Wavering;

    // He comes no nearer than that until he may strike. Then he has to.
    private float Shies => Wavers && wait > 0 ? ShiesBy : 0;

    /// <summary>Whether he has yielded, and nobody has struck him since. A blow goes past him that isn't meant for him.</summary>
    internal bool HasYielded => Bout is Bout.Kneels or Bout.Leaves;

    /// <summary>How tall and wide he is now. Whoever kneels is lower, and you can look and strike over his head.</summary>
    internal BodySize Body => Bout == Bout.Kneels && boutFor > KneelsDown / 2 ? Kind.Body with { Height = Kind.Body.Height * Knelt } : Kind.Body;

    /// <summary>Whether he is outside the ring, where nobody sees him or can strike him.</summary>
    internal bool IsOut => Bout is Bout.Out or Bout.Gone;

    /// <summary>Whether he is still in this fight, or may be again.</summary>
    internal bool IsInIt => Is != DoingIs.Down && Bout != Bout.Gone;

    /// <summary>In how long he has to be asked again about all that.</summary>
    private float HeartAsks => !Has || heart is null || Is == DoingIs.Down || Bout == Bout.Gone ? float.PositiveInfinity
        : MathF.Max(1e-4f, MathF.Min(MathF.Min(heartIn, heart.Until), Bout switch
        {
            // Only what he can do something about. Else the fight would go on in the smallest of steps until he can.
            Bout.Runs when Is == DoingIs.Free => steersIn,
            Bout.Leaves when Is == DoingIs.Free => boutFor < RisesFor ? RisesFor - boutFor : steersIn,
            Bout.Out when comesIn >= 0 => comesIn,
            _ => float.PositiveInfinity,
        }));

    /// <summary>How he is lost to the others, or null while he fights beside them.</summary>
    private Loss? IsLostBy => Is == DoingIs.Down ? Loss.Fell : Bout != Bout.Fights ? Loss.Ran : null;

    /// <summary>
    /// One of the others has gone down, run or yielded. If he can see them he knows it in a moment, and each has a moment of his own. If not he goes on counting on them, until he can see where they are now.
    /// </summary>
    internal void SeesLost(Fighter whom)
    {
        int who = whom.Number;
        if (!Has || whom == this || heart is null || !Stands || knows[who] || learnsIn[who] >= 0 || whom.IsOut || whom.IsLostBy is not Loss loss || !fight.Free(Middle, whom.Middle)) return;
        float after = Mine.Thinks.Sees + .5f * Dice();
        learnsIn[who] = after;
        heart.Sees(loss, after);
        if (who == fight.Values.Leads) heart.Sees(Loss.Leader, after);
    }

    /// <summary>What he has seen of the others comes to him.</summary>
    private void Learns(float seconds)
    {
        for (int i = 0; i < learnsIn.Length; i++)
        {
            if (learnsIn[i] < 0 || (learnsIn[i] -= seconds) > 1e-5f) continue;
            (learnsIn[i], knows[i]) = (-1, true);
        }
    }

    /// <summary>
    /// He looks where the others are: one may lie there whom he didn't see fall, and one who ran may be back. Where one was who is outside by now he sees nobody. He saw no flight, so it frightens him no
    /// more than that, but he counts on that one no longer.
    /// </summary>
    private void LooksRound()
    {
        foreach (Fighter other in fight.Foes)
        {
            if (other == this) continue;
            int who = other.Number;
            if (other.IsOut) knows[who] |= learnsIn[who] < 0 && !knows[who] && fight.Free(Middle, other.Middle);
            else if (other.IsLostBy is not null) SeesLost(other);
            else if (knows[who] && fight.Free(Middle, other.Middle)) knows[who] = false;
        }
    }

    /// <summary>What gives him heart and what takes it. All of it is read from the fight as it is now, but for what he saw.</summary>
    private Worth HisHeart()
    {
        HeartOf his = Mine.Heart;
        RingValues all = fight.Values;
        int friends = 0;
        bool leader = false;
        foreach (Fighter other in fight.Foes)
        {
            // He counts on whoever he doesn't know to be lost.
            if (other == this || knows[other.Number] || Vector3.Distance(other.Feet, Feet) > Beside) continue;
            friends++;
            leader |= other.Number == all.Leads;
        }
        return Worth.Of(his.Starts, "what he has").And(-heard, "what he has heard of you").And(-MathF.Round(his.Wounds * Bore / Kind.Bears), "his wounds").And(-all.LosesFor * (heart!.Of(Loss.Fell) + heart.Of(Loss.Ran)), "whom he saw fall or run")
            .And(-all.LosesForLeader * heart.Of(Loss.Leader), "his leader is lost").And(MathF.Min(20, all.GainsFor * friends), "who is with him").And(leader ? all.GainsForLeader : 0, "his leader is with him");
    }

    /// <summary>His heart for one piece of a step, and all he does while he isn't fighting.</summary>
    /// <returns>Whether that was all of it, so that he does nothing else now.</returns>
    private bool Hearts(float seconds)
    {
        if (heart is null)
        {
            heart = new(fight.Values.Lines);
            // Only people speak with one another. What they fear from before doesn't change within a fight.
            heard = RingValues.IsPerson(Kind.Name) ? MathF.Round(MathF.Min(fight.Values.FearsAtMost, fight.Hearsay.FearAt(fight.Clock))) : 0;
        }
        heart.Values = fight.Values.Lines;
        if (Is == DoingIs.Down || Bout == Bout.Gone) return Bout == Bout.Gone;
        boutFor += seconds;
        heartIn -= seconds;
        lost?.Step(seconds);
        Learns(seconds);
        if (heart.Step(seconds, isSafe: Bout == Bout.Out) || heartIn <= 1e-6f) LooksIntoHimself();
        if (Bout == Bout.Fights)
        {
            if (heart.Is != HeartIs.Broken || Is is not (DoingIs.Free or DoingIs.Guard)) return false;
            OwnGuard.Release();
            Guards(0);
            Threat.LetsGo();
            LetsHisSpellGo();
            Decides();
            if (Bout == Bout.Fights) return false;
        }
        KeepsOut(seconds);
        return true;
    }

    private void LooksIntoHimself()
    {
        heartIn = LooksEvery;
        LooksRound();
        HeartIs was = heart!.Is;
        if (!heart.Look(HisHeart())) return;
        reasons?.Happens();
        if (Bout == Bout.Out)
        {
            // He has found his heart again. You hear him before he is there.
            comesIn = HeardFor;
            fight.Tell("calls that he comes back", this);
        }
        else if (Bout == Bout.Fights) fight.Tell(heart.Is switch { HeartIs.Wavering => "wavers", HeartIs.Broken => "loses heart", _ => was == HeartIs.Wavering ? "is steady again" : "comes back" }, this);
    }

    /// <summary>What somebody can do who has lost heart, with the same choosing as everything else, so that he can say why.</summary>
    private static readonly Choice<Lost>[] whenLost =
    [
        new("run for the gate", static (in Lost now) => !now.IsOpen ? Worth.Cannot("the gate is shut") : now.IsBetween ? Worth.Cannot("you stand before the gate") : now.IsCornered ? Worth.Cannot("he doesn't get there") : Worth.Of(100, "the gate is open")),
        new("run from you", static (in Lost now) => now.IsCornered ? Worth.Cannot("he can't get any further") : Worth.Of(60, "there is still room")),
        new("yield", static (in Lost now) => now.He.Heart.Yields <= 0 ? Worth.Cannot("his kind never does") : now.HasYielded ? Worth.Cannot("he has, and was struck") : !now.IsCornered ? Worth.Cannot("he can still run") : Worth.Of(MathF.Round(80 * now.He.Heart.Yields), "he can't get away")),
        new("fight on", static (in Lost now) => !now.IsCornered ? Worth.Cannot("he can still run") : Worth.Of(20, "he has nowhere to go")),
    ];

    private void Decides()
    {
        // What is worth less than a third of the best isn't thought of.
        lost ??= new(whenLost, new() { Nearly = .3f, Every = LooksEvery, Answers = Mine.Thinks.Sees }, dice);
        bool open = fight.Values.GateIsOpen;
        cornered = IsCornered();
        lost.Happens();
        lost.Look(new(Mine, open, StandsBetween(RingFight.Gate), cornered, hasYielded));
        whyHeActs = whyHeWaits = Explains || fight.Values.Reasons ? lost.Why() : null;
        overHead = lost.Chosen?.Name ?? "";
        switch (lost.Chosen?.Name)
        {
            case "yield": Becomes(Bout.Kneels, "yields"); break;
            case "fight on":
                heart!.Stands();
                fight.Tell("fights on", this);
                if (Bout != Bout.Fights) Becomes(Bout.Fights, null);
                break;
            default:
                if (Bout != Bout.Runs) Becomes(Bout.Runs, "runs");
                break;
        }
    }

    /// <summary>A spellsword's other hand may be at a spell when he loses heart. He doesn't end it, or it would come at you from somebody who kneels.</summary>
    private void LetsHisSpellGo()
    {
        if (!IsSpellsword) return;
        if (Casting.KeepsUp(SpellDoing) is not null) fight.Casting?.Ends(this);
        if (SpellDoing.IsActing) SpellDoing.Stops();
    }

    private void Becomes(Bout bout, string? told)
    {
        // Whoever runs or yields is lost to the others.
        bool isLost = Bout == Bout.Fights && bout is (Bout.Runs or Bout.Kneels);
        (Bout, boutFor, steersIn, away, binds) = (bout, 0, 0, 0, Binds);
        Threat.LetsGo();
        if (bout == Bout.Kneels) (hasYielded, Laid) = (true, Kind.Casts || Kind.Holds == Held.Nothing ? null : (Feet, Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw)));
        else if (bout != Bout.Leaves) Laid = null;
        if (bout == Bout.Fights) (wait, thought) = (.4f, false);
        if (told is not null) fight.Tell(told, this);
        if (isLost) fight.IsLost(this);
    }

    /// <summary>He is struck. Whoever kneels gets up and fights or runs, and everybody looks into himself.</summary>
    private void FeelsIt(bool fell)
    {
        if (!Has) return;
        heartIn = 0;
        if (fell)
        {
            // Whoever has run or yielded was lost to them already.
            if (Bout == Bout.Fights) fight.IsLost(this);
            return;
        }
        if (HasYielded) Becomes(Bout.Runs, "gets up again");
    }

    /// <summary>All he does while he isn't fighting. A blow has him flinch, stagger and fall as ever.</summary>
    private void KeepsOut(float seconds)
    {
        DoingIs at = Is;
        if (!Kind.Casts) doing.Step(seconds);
        Move(doing.Goes());
        if (at is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Recovery) doing.Next();
        // One that was up when he lost heart comes down first.
        if (Kind.Guards && !OwnGuard.IsUp) breath.Rests(seconds, HisBreath);
        Guards(seconds);
        if (now is null) doing.Lunging.ComesDown(seconds);
        if (at != DoingIs.Free) return;
        switch (Bout)
        {
            case Bout.Runs:
                steersIn -= seconds;
                if (steersIn <= 1e-6f)
                {
                    steersIn = SteersEvery;
                    cornered = IsCornered();
                    if (cornered || lost!.IsDue) Decides();
                    if (Bout != Bout.Runs) return;
                    goes = Steers(lost!.Chosen?.Name == "run for the gate" ? RingFight.Gate : null);
                }
                Goes(seconds, fight.Values.RunsAt * Kind.Pace / 2.2f);
                if (fight.Values.GateIsOpen && IsAtTheGate) Leaves(Bout.Out, "gets away");
                break;
            case Bout.Out:
                binds -= seconds;
                if (binds <= 1e-6f && Bore > 1) (binds, Bore) = (Bore == 2 ? WaitedFor : Binds, Bore - 1);
                if (comesIn >= 0)
                {
                    comesIn -= seconds;
                    if (comesIn > 1e-6f) break;
                    comesIn = -1;
                    Stand(RingFight.Gate, Facing.Yaw((fight.You - RingFight.Gate) with { Y = 0 }, 0));
                    Becomes(Bout.Fights, "comes back");
                }
                // Once is enough, and nobody waits for him for ever.
                else if (heart!.Broke > fight.Values.Lines.Returns || Bore <= 1 && binds <= 1e-6f && boutFor > fight.Values.Lines.Rests + WaitedFor) Leaves(Bout.Gone, null);
                break;
            case Bout.Kneels:
                // He turns to you as he goes down.
                if (boutFor < KneelsDown) Turns((fight.You - Feet) with { Y = 0 }, 7 * seconds);
                away = Vector3.Distance(fight.You, Feet) > GoneFrom ? away + seconds : 0;
                if (away >= GoneFor || boutFor > KneelsFor) Becomes(Bout.Leaves, "gets up and goes");
                break;
            case Bout.Leaves:
                if (boutFor < RisesFor) break;
                steersIn -= seconds;
                if (steersIn <= 1e-6f) (steersIn, goes) = (SteersEvery, Steers(RingFight.Gate));
                Goes(seconds, Kind.Pace * .8f);
                // Shut or not, nobody keeps him, and you can't stop him by standing in it.
                if (IsAtTheGate || boutFor > SlipsAfter && ToTheGate < SlipsFrom || boutFor > IsOutAfter) Leaves(Bout.Gone, "is gone");
                break;
        }
    }

    private float ToTheGate => ((RingFight.Gate - Feet) with { Y = 0 }).Length();
    private bool IsAtTheGate => ToTheGate < .8f;

    private void Leaves(Bout bout, string? told)
    {
        // Whoever comes home from you tells of it.
        if (bout == Bout.Gone && RingValues.IsPerson(Kind.Name)) fight.Hearsay.Tells(hasYielded ? "you let one go who had yielded" : "one only just got away from you", fight.Values.TellsFor, fight.Clock);
        (Bout, boutFor, binds) = (bout, 0, Binds);
        if (told is not null) fight.Tell(told, this);
    }

    /// <summary>He goes the way he has chosen, and turns into it.</summary>
    private void Goes(float seconds, float pace)
    {
        if (goes == default) return;
        float off = Turns(goes, 9 * seconds);
        // Nobody runs sideways. While he still turns he is slower.
        Move(goes * (pace * seconds * (MathF.Abs(off) > 1.2f ? .4f : 1)));
        // Along a wall or in a corner he keeps as far from it as he is wide.
        for (int i = 0; i < 8; i++)
        {
            Vector3 way = Facing.Forward(i * MathF.Tau / 8);
            float room = fight.Clear(Middle, way, Kind.Body.Radius);
            if (room < Kind.Body.Radius) Feet -= way * (Kind.Body.Radius - room);
        }
    }

    /// <summary>Turns that way as far as he gets, and returns how far it was.</summary>
    private float Turns(Vector3 way, float most)
    {
        float off = MathF.IEEERemainder(Facing.Yaw(way, Yaw) - Yaw, MathF.Tau);
        Yaw += Math.Clamp(off, -most, most);
        return off;
    }

    /// <summary>The way that is best of sixteen: towards where he wants to, or from you, with room before him, and not past you.</summary>
    private Vector3 Steers(Vector3? to)
    {
        Vector3 from = (Feet - fight.You) with { Y = 0 }, wants = to is Vector3 there ? (there - Feet) with { Y = 0 } : from;
        float far = wants.Length(), near = from.Length();
        if (far < .01f) wants = Ahead;
        float yaw = Facing.Yaw(wants), best = float.NegativeInfinity;
        Vector3 way = default;
        for (int i = 0; i < 16; i++)
        {
            Vector3 one = Facing.Forward(yaw + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * MathF.Tau / 16);
            float room = MathF.Min(fight.Clear(Middle, one, 2.5f + Kind.Body.Radius) - Kind.Body.Radius, 2.5f);
            // So near this way comes to you within the next steps.
            float passes = (from + one * Math.Clamp(-Vector3.Dot(from, one), 0, 2.5f)).Length();
            float worth = Vector3.Dot(one, Vector3.Normalize(wants)) + .8f * MathF.Min(room, MathF.Min(far, 2.5f)) / 2.5f - 2 * MathF.Max(0, MathF.Min(near, 1.8f) - passes);
            if (worth > best + 1e-4f) (best, way) = (worth, one);
        }
        return way;
    }

    private bool StandsBetween(Vector3 there)
    {
        Vector3 to = (there - Feet) with { Y = 0 }, you = (fight.You - Feet) with { Y = 0 };
        float far = to.Length();
        if (far < .8f) return false;
        float along = Vector3.Dot(you, to) / far;
        return along > 0 && along < far + .5f && (you - to / far * along).Length() < 1.5f;
    }

    /// <summary>Whether you are near, and no way from you has any room, or he has run about for long enough.</summary>
    private bool IsCornered()
    {
        Vector3 from = (Feet - fight.You) with { Y = 0 };
        // To an open gate as well: somebody may be in his way.
        if (Bout == Bout.Runs && boutFor > RunsFor) return true;
        if (fight.Values.GateIsOpen && !StandsBetween(RingFight.Gate)) return false;
        if (from.Length() > Corners) return false;
        float yaw = Facing.Yaw(from, Yaw);
        for (int i = -3; i <= 3; i++) if (fight.Clear(Middle, Facing.Forward(yaw + i * MathF.PI / 8), RoomFor + Kind.Body.Radius) >= RoomFor + Kind.Body.Radius - .01f) return false;
        return true;
    }

    /// <summary>All there is to it, to the last digit.</summary>
    private string HeartsEverything => !Has || heart is null ? "" : $" {Bout} {boutFor:R} {heart.Is} {heart.For:R} {heart.Sum.Number:R} {heart.Broke} {heart.FightsOn} {heartIn:R} {steersIn:R} {goes} {binds:R} {away:R} {comesIn:R} {hasYielded} {heard:R} {string.Join(' ', knows)} {string.Join(' ', learnsIn)}";

    private HeartSave? Hearted => heart is null ? null : new(heart.State, lost?.State, Bout, boutFor, heartIn, steersIn, binds, away, comesIn, goes, hasYielded, cornered, Laid?.Feet, Laid?.Yaw ?? 0, heard, [.. knows], [.. learnsIn]);

    private void Restore(HeartSave saved)
    {
        heart = new(fight.Values.Lines) { State = saved.Heart };
        if (saved.Lost is not null) lost = new(whenLost, new() { Nearly = .3f, Every = LooksEvery, Answers = Mine.Thinks.Sees }, dice) { State = saved.Lost };
        (Bout, boutFor, heartIn, steersIn, binds, away, comesIn, goes, hasYielded, cornered) = (saved.Bout, saved.BoutFor, saved.HeartIn, saved.SteersIn, saved.Binds, saved.Away, saved.ComesIn, saved.Goes, saved.HasYielded, saved.Cornered);
        Laid = saved.Laid is Vector3 there ? (there, saved.LaidYaw) : null;
        heard = saved.Heard;
        for (int i = 0; i < knows.Length && i < saved.Knows.Length && i < saved.LearnsIn.Length; i++) (knows[i], learnsIn[i]) = (saved.Knows[i], saved.LearnsIn[i]);
    }
}

/// <summary>What a save keeps of an enemy's heart, and of what he does while he isn't fighting.</summary>
internal sealed record HeartSave(CourageState Heart, ChoosingState? Lost, Bout Bout, float BoutFor, float HeartIn, float SteersIn, float Binds, float Away, float ComesIn, Vector3 Goes, bool HasYielded, bool Cornered, Vector3? Laid, float LaidYaw, float Heard, bool[] Knows, float[] LearnsIn);
