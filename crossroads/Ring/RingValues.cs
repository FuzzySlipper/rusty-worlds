using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Player;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>Two ways in which somebody can turn while he fights. What the values are is Worlds', and how high they are is the ring's.</summary>
internal static class Turning
{
    /// <summary>For a game in which you mostly explore: it looks right, and you can walk round him.</summary>
    internal static readonly TurnValues Calm = new(60, .6f, 150, .25f);

    /// <summary>For a game in which fights are meant to be hard: he keeps up with you, and looks a bit goofy.</summary>
    internal static readonly TurnValues Sharp = new(300, 1, 540, .05f);
}

/// <summary>
/// How it is decided whether a blow meets you: by the curve, as the page has it, or for comparison in one of three other ways. He only comes
/// in, and the weapon meets you as it is drawn. The blow only reaches further, and he stays where he is. Or it is aimed at you as you
/// stand at the hit point, as in Dark Messiah.
/// </summary>
internal enum Counts { Curve, ComesIn, ReachesFurther, AimedAtYou }

/// <summary>What sort of body somebody has, which no slider changes.</summary>
/// <param name="Body">The room it takes.</param>
/// <param name="Weight">How hard it is to push, against a man.</param>
/// <param name="Bears">How many light blows bring it down. A hard one counts twice.</param>
/// <param name="Pace">How fast it walks, in metres a second.</param>
/// <param name="Leaps">How high its blow carries it, in metres.</param>
/// <param name="Form">How it moves.</param>
/// <param name="Holds">What it strikes and guards with.</param>
/// <param name="Blows">Which blows it has.</param>
internal sealed record Kind(string Name, string Says, BodySize Body, float Weight, int Bears, float Pace, float Leaps, Form Form, Held Holds, Blow[] Blows)
{
    /// <summary>Whether it hurts from afar, with something that flies.</summary>
    internal bool Shoots => Holds is Held.Bow or Held.Gun;

    /// <summary>Whether it casts, and has no blows.</summary>
    internal bool Casts => Holds == Held.Magic;

    /// <summary>Whether it casts spells at all (either a pure mage or a spellsword with a left-hand spell).</summary>
    internal bool HasSpells => Holds == Held.Magic || Name == RingValues.Spellsword;

    /// <summary>Whether it can show a guard, and so may have one.</summary>
    internal bool Guards => !Casts && (Form == Form.Man || Form == Form.Fists);

    internal static readonly IReadOnlyDictionary<string, Kind> All = new Kind[]
    {
        new(RingValues.Sword, "A man with a sword", new(.3f, 1.8f), 1, 6, 2.2f, 0, Form.Man, Held.Sword, [Blow.Above, Blow.FromRight, Blow.Thrust]),
        new(RingValues.Axe, "A man with an axe", new(.3f, 1.8f), 1.2f, 7, 2, 0, Form.Man, Held.Axe, [Blow.Above, Blow.FromRight]),
        new(RingValues.Fists, "A man with bare hands", new(.3f, 1.8f), 1, 6, 2.4f, 0, Form.Fists, Held.Nothing, [Blow.Thrust, Blow.FromRight, Blow.FromLeft]),
        new(RingValues.Rat, "A rat", new(.2f, .45f), .15f, 2, 3.2f, 1.1f, Form.Rat, Held.Teeth, [Blow.Bite]),
        new(RingValues.Giant, "A giant", new(.6f, 4.2f), 6, 20, 2, 0, Form.Giant, Held.Club, [Blow.Above, Blow.FromRight]),
        new(RingValues.Archer, "An archer", new(.3f, 1.8f), 1, 4, 2, 0, Form.Archer, Held.Bow, [Blow.Shot]),
        new(RingValues.Gunner, "A man with a gun", new(.3f, 1.8f), 1, 4, 1.8f, 0, Form.Gunner, Held.Gun, [Blow.Shot]),
        new(RingValues.Mage, "A mage", new(.3f, 1.8f), 1, 4, 1.8f, 0, Form.Fists, Held.Magic, []),
        new(RingValues.Spellsword, "A man with sword and spell", new(.3f, 1.8f), 1, 6, 2.2f, 0, Form.Man, Held.Sword, [Blow.Above, Blow.FromRight, Blow.Thrust]),
    }.ToDictionary(kind => kind.Name);
}

/// <summary>Everything about one enemy as his values are now. A blow keeps what they were when it began.</summary>
internal sealed record FoeValues
{
    internal required string Name { get; init; }
    internal Kind Kind => Kind.All[Name];
    internal Blow[] Blows => Kind.Blows;
    internal Counts Counts { get; init; }
    internal required IReadOnlyDictionary<Blow, BlowCurve> Curves { get; init; }

    /// <summary>From how far he threatens, how near his blow brings him, and how far he comes at most, in metres.</summary>
    internal float Threatens { get; init; }
    internal float ComesTo { get; init; }
    internal float ComesAtMost { get; init; }

    /// <summary>How long his arm goes back, stays there, comes down and recovers, in seconds. The hit point is at the end of the strike.</summary>
    internal float Warning { get; init; }
    internal float Hold { get; init; }
    internal float Strike { get; init; }
    internal float Recovery { get; init; }

    /// <summary>When in the strike it begins to reach further than the weapon is drawn, from 0 to 1.</summary>
    internal float GrowsFrom { get; init; }

    /// <summary>How long you have to get away at least, from the moment he commits himself until the smear begins to count.</summary>
    internal float Leaves { get; init; }

    /// <summary>How long he waits between two blows, and how much longer it can be by chance.</summary>
    internal float Waits { get; init; }
    internal float WaitsLonger { get; init; }

    /// <summary>How far ahead of you he aims, if you go on as you go: 0 is where you are and 1 where you would be at the hit point.</summary>
    internal float AimsAhead { get; init; }
    internal TurnValues Turning { get; init; }

    /// <summary>Whether a light hit in his blow has him flinch, which ends the blow. Else he goes on with it. A stagger always ends it.</summary>
    internal bool FlinchStops { get; init; }

    /// <summary>What it costs you to stop each of his blows with your guard, in breath.</summary>
    internal required IReadOnlyDictionary<Blow, float> Costs { get; init; }
    internal FoeGuard Guard { get; init; }

    /// <summary>What share of your health a hit of his takes. It is only there for the pause that you get after it.</summary>
    internal float Takes { get; init; }

    /// <summary>How fast his arrow or his ball goes, in metres a second, for one who shoots.</summary>
    internal float Flies { get; init; }

    /// <summary>For one who casts, how often he takes the long spell, from 0 to 1, and how firmly he stands, if not as his kind does.</summary>
    internal float LongOften { get; init; }

    /// <summary>How often he takes the beam, and how often he raises his shield when a spell of yours comes at him, from 0 to 1.</summary>
    internal float BeamOften { get; init; }
    internal float ShieldOften { get; init; }
    internal float BoltWaits { get; init; }
    internal float? Weight { get; init; }

    /// <summary>How he thinks when he answers to what you do.</summary>
    internal Thinks Thinks { get; init; }

    /// <summary>How much heart he has.</summary>
    internal HeartOf Heart { get; init; }

    /// <summary>
    /// The times of his blow. His arm stays back for longer than he would like where you would have too little time. What is aimed at you counts at the hit point
    /// alone, and everything else from when it begins to grow.
    /// </summary>
    internal BlowTimes Times => Turning.Times(new(Warning, Strike, Recovery) { Holds = Hold }, Leaves, Counts == Counts.AimedAtYou ? 1 : GrowsFrom);

    /// <summary>When he commits himself, counted from the start of the warning.</summary>
    internal float CommitsAt => Times.CommitsAt;
    internal float Holds => Times.Holds;
    internal float HitsAt => Times.HitsAt;

    /// <summary>His blow as Worlds has it.</summary>
    internal Lunge LungeOf(Blow blow) => new(Times, Kind.Form.PathOf(blow), Curves[blow], Turning) { ComesTo = ComesTo, ComesAtMost = ComesAtMost, AimsAhead = AimsAhead, Leaps = Kind.Leaps };
}

/// <summary>An enemy's guard. Whether he raises it is a chance. Once you see it up it holds, for as long as he has breath.</summary>
/// <param name="Often">In what share of his waits between two blows he raises it for a while, from 0 to 1.</param>
/// <param name="Against">What share of your blows he answers with it while he is free.</param>
/// <param name="Lasts">How long he keeps it up, in seconds.</param>
/// <param name="Rises">How long his arms take to come up, and down again.</param>
/// <param name="Covers">How far to either side of where he faces it covers him, in degrees.</param>
/// <param name="Breath">How much breath he has for it.</param>
/// <param name="Costs">What a light blow of yours costs him that he stops, once his guard is tired.</param>
/// <param name="CostsHard">And a hard one.</param>
/// <param name="Holds">What holding it costs him, in breath a second, once it is tired.</param>
/// <param name="Grace">How long it stays fresh, in seconds.</param>
/// <param name="Grows">How long it then takes to its whole cost.</param>
internal readonly record struct FoeGuard(float Often, float Against, float Lasts, float Rises, float Covers, float Breath, float Costs, float CostsHard, float Holds, float Grace, float Grows);

/// <summary>Everything about your own blow.</summary>
/// <param name="Reach">How far it goes from your eyes, in metres.</param>
/// <param name="Thick">How thick the line is that is tried when nobody is under the crosshair, in metres. 0 and there is none.</param>
/// <param name="Width">How wide the blow is, for a weapon that can hit several, in metres. 0 and it can't.</param>
/// <param name="Warning">How long it takes to the hit point, in seconds.</param>
/// <param name="Recovery">How long until you can strike again after that.</param>
/// <param name="Push">How far a light blow pushes him, in metres. A hard one pushes twice as far.</param>
/// <param name="Leans">How much a blow from above leans forward, from 0 to 1. At 0 it throws nobody back.</param>
/// <param name="Shows">Whether the crosshair shows that a blow now would strike him.</param>
/// <param name="Costs">What a light one costs you as it falls, in breath.</param>
/// <param name="CostsHard">And a hard one.</param>
internal readonly record struct YourValues(float Reach, float Thick, float Width, float Warning, float Recovery, float Push, float Leans, bool Shows, float Costs, float CostsHard);

/// <summary>One value of the ring, as the panel shows it.</summary>
/// <param name="Owner">Whose it is: an enemy's name, "you", or "ring".</param>
/// <param name="Name">What it is called in what is written down.</param>
/// <param name="Group">What it is shown with.</param>
/// <param name="Says">What it is, in words, with its unit.</param>
/// <param name="First">The first guess.</param>
internal sealed record Dial(string Owner, string Name, string Group, string Says, float First, float Least, float Most, float Step)
{
    internal string Id => $"{Owner}.{Name}";
    internal bool Switch => (Least, Most, Step) == (0, 1, 1);
}

/// <summary>
/// The numbers of the ring: what the sliders change, what is saved under a name, and what a game takes over once Patch has
/// settled on them. Each enemy has his own.
/// </summary>
internal sealed class RingValues
{
    internal const string Sword = "sword", Axe = "axe", Fists = "fists", Rat = "rat", Giant = "giant", Archer = "archer", Gunner = "gunner", Mage = "mage", Spellsword = "spellsword", Spells = "spells", You = "you", Ring = "ring";
    internal static readonly string[] Enemies = [Sword, Axe, Fists, Rat, Giant];

    /// <summary>With those who shoot or cast.</summary>
    internal static readonly string[] Everybody = [.. Enemies, Archer, Gunner, Mage, Spellsword];

    /// <summary>Where a second one of the same kind stands, or that there is none.</summary>
    internal const string Alone = "none", InFront = "in-front", Behind = "behind";
    internal static readonly string[] Seconds = [Alone, InFront, Behind];

    /// <summary>What the second one is, if not one of the enemies by name.</summary>
    internal const string Same = "the same";
    internal static readonly string[] Others = [Same, .. Everybody];

    /// <summary>What you have in your hands.</summary>
    internal const string WithSword = "sword", Empty = "empty";
    internal static readonly string[] InHand = [WithSword, Empty];
    internal static readonly IReadOnlyDictionary<string, Counts> Ways = new Dictionary<string, Counts> { ["as-the-page"] = Counts.Curve, ["only-comes-in"] = Counts.ComesIn, ["only-reaches"] = Counts.ReachesFurther, ["dark-messiah"] = Counts.AimedAtYou };

    internal static readonly Dial[] All = [.. Of(Sword, .5f, .25f, .12f, .55f, 1.2f), .. Of(Axe, .75f, .3f, .14f, .8f, 1.6f), .. Of(Fists, .4f, .2f, .1f, .45f, 1), .. Of(Rat, .4f, .2f, .16f, .7f, 1.2f), .. Of(Giant, 1, .35f, .2f, 1.2f, 1.8f), .. OfAShooter(Archer, .9f, .75f, 1.4f, 35, 10), .. OfAShooter(Gunner, 1.1f, 1, 5, 200, 30), .. OfAMage, .. Of(Spellsword, .5f, .25f, .12f, .55f, 1.2f), .. OfASpellsword, .. OfAMind(Sword, .3f, .45f), .. OfAMind(Axe, .35f, .45f), .. OfAMind(Fists, .3f, .5f), .. OfAMind(Rat, .2f, .6f), .. OfAMind(Giant, .5f, .35f), .. OfAMind(Mage, .35f, .45f), .. OfAMind(Spellsword, .3f, .45f), .. OfAHeart(Sword, 55, .8f), .. OfAHeart(Axe, 55, .6f), .. OfAHeart(Fists, 50, .9f), .. OfAHeart(Rat, 45, 0, 45), .. OfAHeart(Giant, 200, 0, 45), .. OfAHeart(Archer, 50, .9f, 50), .. OfAHeart(Gunner, 50, .9f, 50), .. OfAHeart(Mage, 50, .8f, 50), .. OfAHeart(Spellsword, 60, .5f), .. OfTheSpells, .. OfYou, .. OfYourGuard, .. OfDagger, .. OfTheRing];

    /// <summary>Whose guard you have: as the page has it, the same with the flat cost it had before, or as Dagger's is today in everything.</summary>
    internal const string AsThePage = "as-the-page", AsBefore = "as-before", AsDagger = "as-dagger-today";

    private static IEnumerable<Dial> Of(string who, float warning, float hold, float strike, float recovery, float waits)
    {
        const string Curve = "The curve", Distance = "Distances", Times = "Times", Turns = "How he turns", Rest = "The rest";
        // From how far they threaten, how near the blow brings them, and how far they come at most.
        (float threatens, float comesTo, float comes) = who switch { Rat => (2.4f, 1, 1.4f), Fists => (2, 1.2f, 1), Giant => (3.7f, 3.7f, .4f), _ => (2.4f, 1.8f, 1) };
        foreach (Blow blow in Kind.All[who].Blows)
        {
            (string name, string says) = Words.Of(blow);
            (float Drawn, float Climax, float ToSide, float Leads, float OutAt) first = who == Giant ? new(3.3f, 4.1f, .6f, 16, .6f) : who == Fists ? blow == Blow.Thrust ? new(.9f, 1.6f, .25f, 0, 1) : new(.85f, 1.4f, 0, 16, .6f) : blow switch { Blow.Bite => new(.4f, 1.4f, .3f, 0, 1), Blow.Above => new(1.4f, 2.2f, .35f, 0, 1), Blow.Thrust => new(1.5f, 2.4f, .25f, 0, 1), _ => new(1.4f, 2, 0, 16, .6f) };
            yield return new(who, $"{name}.drawn", Curve, $"{says}: drawn, m", first.Drawn, .2f, 4, .05f);
            yield return new(who, $"{name}.climax", Curve, $"{says}: counts at the climax, m", first.Climax, .2f, 5, .05f);
            if (Swing.SideOf(blow) != 0) yield return new(who, $"{name}.outAt", Curve, $"{says}: is all the way out at, share of the strike", first.OutAt, .2f, 1, .05f);
            yield return Swing.SideOf(blow) == 0 ? new(who, $"{name}.toSide", Curve, $"{says}: to either side, m", first.ToSide, .05f, 2.5f, .05f)
                : new(who, $"{name}.leads", Curve, $"{says}: runs ahead of the blade, degrees", first.Leads, 0, 60, 1);
        }
        foreach (Blow blow in Kind.All[who].Blows)
        {
            (string name, string says) = Words.Of(blow);
            float cost = (blow switch { Blow.Above => 15, Blow.Thrust => 6, Blow.Bite => 3, _ => 8 }) * (who switch { Axe => 1.5f, Giant => 3, Fists => .6f, _ => 1 });
            yield return new(who, $"{name}.costsGuard", "His blow at your guard", $"{says}: the whole cost of stopping it, breath", cost, 0, 60, 1);
        }
        yield return new(who, "growsFrom", Curve, "Begins to grow, share of the strike", .35f, 0, .95f, .05f);
        yield return new(who, "threatens", Distance, "He threatens from, m", threatens, 1.4f, 5, .05f);
        yield return new(who, "comesTo", Distance, "His blow brings him to, m", comesTo, .7f, 5, .05f);
        yield return new(who, "comesAtMost", Distance, "He comes in at most, m", comes, 0, 3, .05f);
        yield return new(who, "warning", Times, "Warning, s", warning, .1f, 2, .01f);
        yield return new(who, "hold", Times, "Arm stays back, s", hold, 0, 1, .01f);
        yield return new(who, "strike", Times, "Strike, s", strike, .04f, .5f, .01f);
        yield return new(who, "recovery", Times, "Recovery, s", recovery, .1f, 2, .05f);
        yield return new(who, "leaves", Times, "You have at least this long before it can count, s", LeastTime, LeastTime, 1, .01f);
        yield return new(who, "waits", Times, "Waits between blows, s", waits, 0, 5, .1f);
        yield return new(who, "waitsLonger", Times, "and by chance up to this much longer, s", .8f, 0, 5, .1f);
        yield return new(who, "turnsInWarning", Turns, "In the warning, degrees a second", Turning.Calm.InWarning, 0, 720, 10);
        yield return new(who, "turnsUntil", Turns, "Until when, share of the warning", Turning.Calm.Until, 0, 1.3f, .05f);
        yield return new(who, "turnsBetween", Turns, "Between blows, degrees a second", Turning.Calm.Between, 10, 900, 10);
        yield return new(who, "turnsSmoothly", Turns, "Until he turns that fast, s", Turning.Calm.Smooth, 0, .6f, .01f);
        if (Kind.All[who].Guards)
        {
            const string Guard = "His guard";
            yield return new(who, "guard.often", Guard, "Raises it between two blows, share of the times", .35f, 0, 1, .05f);
            yield return new(who, "guard.against", Guard, "Raises it against your blow, share of them", .35f, 0, 1, .05f);
            yield return new(who, "guard.lasts", Guard, "Keeps it up, s", 3, .2f, 6, .1f);
            yield return new(who, "guard.rises", Guard, "Comes up and down within, s", .15f, .05f, .6f, .01f);
            yield return new(who, "guard.covers", Guard, "Covers to either side, degrees", 60, 20, 180, 5);
            yield return new(who, "guard.breath", Guard, "His breath", 30, 5, 100, 1);
            yield return new(who, "guard.grace", Guard, "Costs him nothing for, s", .6f, 0, 3, .05f);
            yield return new(who, "guard.grows", Guard, "Then grows to its whole cost within, s", 1.4f, 0, 5, .1f);
            yield return new(who, "guard.holds", Guard, "The whole cost of holding it, breath a second", 5, 0, 30, .5f);
            yield return new(who, "guard.costs", Guard, "The whole cost of a light blow, breath", 8, 0, 60, 1);
            yield return new(who, "guard.costsHard", Guard, "The whole cost of a hard one, breath", 18, 0, 60, 1);
        }
        yield return new(who, "aimsAhead", Rest, "Aims ahead of you, share of the way", 0, 0, 1, .05f);
        yield return new(who, "takes", Rest, "A hit takes of your health, percent", who switch { Axe => 15, Fists => 4, Rat => 3, Giant => 30, _ => 10 }, 1, 100, 1);
        yield return new(who, "flinchStops", Rest, "A light hit has him flinch and lose his blow", 0, 0, 1, 1);
    }

    private static IEnumerable<Dial> OfAShooter(string who, float warning, float recovery, float waits, float flies, float takes)
    {
        const string Shot = "His shot", Times = "Times", Turns = "How he turns";
        yield return new(who, "threatens", Shot, "He shoots from, m", 8, 2, 14, .5f);
        yield return new(who, "flies", Shot, "It flies, m a second", flies, 5, 400, 5);
        yield return new(who, "aimsAhead", Shot, "Aims ahead of you, share of the way", 1, 0, 1, .05f);
        yield return new(who, "takes", Shot, "A hit takes of your health, percent", takes, 1, 100, 1);
        yield return new(who, "warning", Times, "Raises it and aims, s", warning, .1f, 4, .05f);
        yield return new(who, "hold", Times, "Holds it still, s", .05f, 0, 1, .01f);
        yield return new(who, "strike", Times, "Lets go, s", .04f, .04f, .5f, .01f);
        yield return new(who, "recovery", Times, "Lowers it again, s", recovery, .1f, 3, .05f);
        yield return new(who, "leaves", Times, "Settles where it goes at least this long before it leaves, s", .4f, .1f, 1, .01f);
        yield return new(who, "waits", Times, "Loads and waits, s", waits, 0, 20, .1f);
        yield return new(who, "waitsLonger", Times, "and by chance up to this much longer, s", .8f, 0, 5, .1f);
        yield return new(who, "turnsInWarning", Turns, "While he aims, degrees a second", 120, 0, 720, 10);
        yield return new(who, "turnsUntil", Turns, "Until when, share of that time", .6f, 0, 1, .05f);
        yield return new(who, "turnsBetween", Turns, "Between shots, degrees a second", Turning.Calm.Between, 10, 900, 10);
        yield return new(who, "turnsSmoothly", Turns, "Until he turns that fast, s", .15f, 0, .6f, .01f);
    }

    private static Dial[] OfAMage =>
    [
        new(Mage, "threatens", "The mage", "He casts from, m", 7, 3, 14, .5f),
        new(Mage, "longOften", "The mage", "Takes the fireball, share of the times", .5f, 0, 1, .05f),
        new(Mage, "beamOften", "The mage", "Takes the beam, share of the times", .2f, 0, 1, .05f),
        new(Mage, "shieldOften", "The mage", "Raises his shield against a spell of yours, share of the times", .5f, 0, 1, .05f),
        new(Mage, "waits", "The mage", "Waits between spells, s", 1.2f, 0, 10, .1f),
        new(Mage, "waitsLonger", "The mage", "and by chance up to this much longer, s", .8f, 0, 5, .1f),
        new(Mage, "weight", "The mage", "How firmly he stands: from 3 on no single blow has him stagger", 1, .2f, 4, .1f),
        new(Mage, "flinchStops", "The mage", "A light hit has him flinch and lose his spell", 0, 0, 1, 1),
        new(Mage, "turnsInWarning", "The mage", "While he casts, degrees a second", 120, 0, 720, 10),
        new(Mage, "turnsBetween", "The mage", "Between spells, degrees a second", Turning.Calm.Between, 10, 900, 10),
    ];

    private static Dial[] OfASpellsword =>
    [
        new(Spellsword, "boltWaits", "His left-hand spell", "Waits between bolts, s", 1.8f, 0, 10, .1f),
        new(Spellsword, "shieldOften", "His left-hand spell", "Raises his shield against a spell of yours, share of the times", .5f, 0, 1, .05f),
    ];

    /// <summary>The spells, which are the same for you and for a mage.</summary>
    private static Dial[] OfTheSpells => [.. OfASpell(Casting.Bolt, "The bolt", .5f, .4f, 18, 0, 8), .. OfASpell(Casting.Fireball, "The fireball", 1.5f, .7f, 12, 2, 25),
        .. OfAKept(Casting.Beam, "The beam", .6f, .6f, .25f, 3, 4), new(Spells, "beam.takes", "The beam", "Each beat takes of your health, percent", 2, 0, 20, .5f), new(Spells, "beam.reach", "The beam", "It goes as far as, m", 12, 3, 30, .5f),
        new(Spells, "beam.turns", "The beam", "It turns, degrees a second", 40, 0, 360, 5), .. OfAKept(Casting.Shield, "The shield", .3f, .3f, .5f, 10, 4)];

    private static Dial[] OfAKept(string spell, string group, float warning, float recovery, float every, float longest, float costs) =>
    [
        new(Spells, $"{spell}.warning", group, "Until it is there, s", warning, .1f, 4, .05f),
        new(Spells, $"{spell}.recovery", group, "And after it is over, s", recovery, .1f, 3, .05f),
        new(Spells, $"{spell}.every", group, "From one beat to the next, s", every, .05f, 2, .05f),
        new(Spells, $"{spell}.longest", group, "Can be kept up for, s", longest, .5f, 30, .5f),
        new(Spells, $"{spell}.costs", group, "Each beat costs you, breath", costs, 0, 40, .5f),
    ];

    private static Dial[] OfASpell(string spell, string group, float warning, float recovery, float flies, float bursts, float takes) =>
    [
        new(Spells, $"{spell}.warning", group, "Until it leaves the hand, s", warning, .1f, 4, .05f),
        new(Spells, $"{spell}.recovery", group, "And after that, s", recovery, .1f, 3, .05f),
        new(Spells, $"{spell}.flies", group, "It flies, m a second", flies, 4, 60, 1),
        new(Spells, $"{spell}.bursts", group, "It bursts where it ends, as far as, m", bursts, 0, 5, .1f),
        new(Spells, $"{spell}.takes", group, "A hit takes of your health, percent", takes, 1, 100, 1),
        new(Spells, $"{spell}.holds", group, "You can hold it ready for, s", 10, 0, 60, 1),
    ];

    /// <summary>The values of a spell. Whoever waits for his turn asks for them again and again, so they are kept until a slider changes.</summary>
    internal SpellValues SpellOf(string spell) => spell == Casting.Fireball ? fireballNow ??= ReadSpell(spell) : boltNow ??= ReadSpell(spell);
    private SpellValues? boltNow, fireballNow;
    private SpellValues ReadSpell(string spell) => new(this[Spells, $"{spell}.warning"], this[Spells, $"{spell}.recovery"], this[Spells, $"{spell}.flies"], this[Spells, $"{spell}.bursts"], this[Spells, $"{spell}.takes"] / 100, this[Spells, $"{spell}.holds"]);

    /// <summary>The values of the beam or of the shield, kept in the same way.</summary>
    internal KeptValues KeptOf(string spell) => spell == Casting.Beam ? beamNow ??= ReadKept(spell) : shieldNow ??= ReadKept(spell);
    private KeptValues? beamNow, shieldNow;
    private KeptValues ReadKept(string spell) => new(this[Spells, $"{spell}.warning"], this[Spells, $"{spell}.recovery"], this[Spells, $"{spell}.every"], this[Spells, $"{spell}.longest"], this[Spells, $"{spell}.costs"], this[Spells, "beam.takes"] / 100, this[Spells, "beam.reach"], this[Spells, "beam.turns"] * MathF.PI / 180);

    private static Dial[] OfYou =>
    [
        new(You, "reach", "Your blow", "Reach from your eyes, m", 2.3f, 1, 4, .05f),
        new(You, "reachEmpty", "Your blow", "The same with empty hands, m", 1.7f, 1, 4, .05f),
        new(You, "thick", "Your blow", "Thickness of the second line, m", .1f, 0, .6f, .01f),
        new(You, "width", "Your blow", "Width, for a weapon that can hit several, m", 0, 0, 2, .05f),
        new(You, "warning", "Your blow", "Until the hit point, s", .3f, .05f, 1, .01f),
        new(You, "recovery", "Your blow", "Until you can strike again, s", .55f, .05f, 2, .05f),
        new(You, "push", "Your blow", "A light blow pushes him, m", .25f, 0, 2, .05f),
        new(You, "leans", "Your blow", "A blow from above leans forward", .5f, 0, 1, .05f),
        new(You, "shows", "Your blow", "The crosshair shows that you can reach him", 1, 0, 1, 1),
        new(You, "costs", "Your blow", "A light one costs you, breath", 0, 0, 40, 1),
        new(You, "costsHard", "Your blow", "A heavy one costs you, breath", 0, 0, 40, 1),
    ];

    private static Dial[] OfYourGuard =>
    [
        new(You, "guard.rises", Mine, "Comes up within, s", .13f, .02f, .6f, .01f),
        new(You, "guard.falls", Mine, "Comes down within, s", .18f, .02f, .6f, .01f),
        new(You, "guard.countsFrom", Mine, "Stops a blow from so far up, share of the way", .8f, .05f, 1, .05f),
        new(You, "guard.least", Mine, "A tap keeps it up for, s", .3f, .05f, 1, .05f),
        new(You, "guard.covers", Mine, "Covers to either side, degrees", 60, 20, 180, 5),
        new(You, "guard.breaksOff", Mine, "Breaks off your swing before you commit yourself", 1, 0, 1, 1),
        new(You, "guard.commitsAt", Mine, "You commit yourself at, share of your swing", .55f, 0, 1, .05f),
        new(You, "guard.cutsRecovery", Mine, "Cuts the rest short once your blow is struck", 1, 0, 1, 1),
        new(You, "guard.callsOff", Mine, "Calls off a heavy blow you are drawing back for", 1, 0, 1, 1),
        new(You, "guard.grace", Tiring, "Costs nothing for, s", .6f, 0, 3, .05f),
        new(You, "guard.grows", Tiring, "Then grows to its whole cost within, s", 1.4f, 0, 5, .1f),
        new(You, "guard.bends", Tiring, "Most of that comes late: 1 is evenly", 2, 1, 5, .25f),
        new(You, "guard.rests", Tiring, "Fresh again, s for each second that it is down", 1, 0, 10, .1f),
        new(You, "guard.holds", Tiring, "The whole cost of holding it, breath a second", 5, 0, 30, .5f),
        new(You, "guard.flat", Tiring, "Costs the whole from the start, as before", 0, 0, 1, 1),
        new(You, "breath.most", Tiring, "Your breath", 60, 10, 200, 5),
        new(You, "breath.back", Tiring, "Comes back, breath a second", 8, 0, 60, 1),
        new(You, "breath.pause", Tiring, "Comes back only after, s", 1, 0, 4, .1f),
        new(You, "breath.again", Tiring, "Out of breath: your guard comes back at", 25, 5, 100, 1),
    ];

    private const string Mine = "Your guard", Tiring = "How your guard tires", Today = "Your guard, as in Dagger today";
    private static Dial[] OfDagger =>
    [
        new(You, "dagger.dice", Today, "Only a chance, from every side", 0, 0, 1, 1),
        new(You, "dagger.chance", Today, "That chance, percent", 36, 0, 100, 1),
        new(You, "dagger.falseCatch", Today, "A hit looks as if the guard had caught it", 0, 0, 1, 1),
        new(You, "dagger.swingHolds", Today, "Your own swing holds it back", 0, 0, 1, 1),
        new(You, "dagger.flickers", Today, "Out of breath it flickers, and a stopped blow costs nothing", 0, 0, 1, 1),
        new(You, "dagger.gap", Today, "Rule and picture part as it rises and falls", 0, 0, 1, 1),
    ];

    /// <summary>The five switches of the comparison. The chance is none of them.</summary>
    private static readonly string[] daggers = ["dagger.dice", "dagger.falseCatch", "dagger.swingHolds", "dagger.flickers", "dagger.gap"];

    private const string Much = "How much comes at you";
    private static Dial[] OfTheRing =>
    [
        new(Ring, "apart", "The ring", "Two hit points on you are at least this far apart, s", .3f, 0, 2, .05f),
        new(Ring, "pause", Much, "After a hit no shot may hit you for, s for each tenth of your health", 2, 0, 6, .1f),
        new(Ring, "atOnce", Much, "Blows under way at you at once", 2, 1, 4, 1),
        new(Ring, "knows", Much, "You know about somebody for, s", 5, 0, 30, .5f),
        new(Ring, "unknownLast", Much, "Whoever you don't know about goes last", 1, 0, 1, 1),
        new(Ring, "firstMisses", Much, "The first shot of each of them misses", 1, 0, 1, 1),
        new(Ring, "near", Much, "Nobody misses on purpose from nearer than, m", 5, 0, 14, .5f),
        new(Ring, "marks", Much, "A mark shows where somebody draws back whom you don't see", 1, 0, 1, 1),
        new(Ring, "fromBehind", "The ring", "A warning from behind takes so many times as long", 1.5f, 1, 3, .1f),
        new(Ring, "varies", "The ring", "Changes reach and width a little from blow to blow, without a word", 0, 0, 1, 1),
        new(Ring, "holds", "The ring", "Hold the world after each of his blows", 0, 0, 1, 1),
        new(Ring, "waits", "The ring", "The world waits while the mouse is with the sliders", 1, 0, 1, 1),
        new(Ring, "sounds", "The ring", "Sounds", 1, 0, 1, 1),
        new(Ring, "states", "The ring", "Show over his head what he is doing", 0, 0, 1, 1),
        new(Ring, "blends", "The ring", "What is drawn catches up with that within, s", .08f, 0, .3f, .01f),
        new(Ring, "twoHands", "The ring", "Two hands at once (off: one thing at a time)", 1, 0, 1, 1),
        // These three are chosen above the sliders, where whoever tries them sees them together.
        new(Ring, Answering, "The ring", "Each answers to what you do", 0, 0, 1, 1),
        new(Ring, OverHeads, "The ring", "Why he does it stands over his head", 0, 0, 1, 1),
        new(Ring, InATacticalWay, "The ring", "They see sooner, leave less to chance and wait for a good moment", 0, 0, 1, 1),
        new(Ring, WithHearts, "The ring", "They can lose heart, and nobody who is down gets up", 0, 0, 1, 1),
        new(Ring, OpenGate, "The ring", "The gate is open", 1, 0, 1, 1),
        new(Ring, "heart.wavers", Hearts, "Below this he wavers", 40, 0, 100, 1),
        new(Ring, "heart.breaks", Hearts, "Below this he breaks", 20, 0, 100, 1),
        new(Ring, "heart.waversFor", Hearts, "He wavers at least so long before he breaks, s", .8f, 0, 5, .1f),
        new(Ring, "heart.loses", Hearts, "One he saw fall or run takes", 10, 0, 60, 1),
        new(Ring, "heart.leads", Hearts, "Which of them leads: 0 nobody, 1 the first", 1, 0, 3, 1),
        new(Ring, "heart.leader", Hearts, "His leader's fall takes so much more", 25, 0, 60, 1),
        new(Ring, "heart.friend", Hearts, "Each friend near him gives", 5, 0, 30, 1),
        new(Ring, "heart.withLeader", Hearts, "His leader near him gives so much more", 10, 0, 30, 1),
        new(Ring, "heart.fears", Hearts, "What people have heard of you takes so much at most", 10, 0, 40, 1),
        new(Ring, "heart.tells", Hearts, "Each who got away or was let go adds so much to that", 5, 0, 20, 1),
        new(Ring, "heart.rests", Hearts, "Outside he rests so long at least before he comes back, s", 6, 0, 30, .5f),
        new(Ring, "heart.returns", Hearts, "So often he may come back", 1, 0, 1, 1),
        new(Ring, "heart.runsAt", Hearts, "How fast a man runs, m/s", 4, 2, 8, .1f),
    ];

    internal const string Answering = "minds", OverHeads = "reasons", InATacticalWay = "tactical", WithHearts = "courage", OpenGate = "gate";
    private const string Hearts = "Their hearts";

    /// <summary>Whether they answer to what you do, whether their reasons stand over their heads, and whether they fight in the tactical way and not in the adventurous one.</summary>
    internal bool Minds => now["ring.minds"] >= .5f;
    internal bool Reasons => now["ring.reasons"] >= .5f;
    internal bool Tactical => now["ring.tactical"] >= .5f;

    /// <summary>Whether they can lose heart (docs/minds.md, "Courage"), and whether the gate stands open for those who do.</summary>
    internal bool Courage => now["ring.courage"] >= .5f;
    internal bool GateIsOpen => now["ring.gate"] >= .5f;

    /// <summary>Where a heart wavers and breaks, and how it is found again. It is made once for each change of a slider.</summary>
    internal CourageValues Lines
    {
        get
        {
            if (lines is null || linesOf != Revision) (lines, linesOf) = (new()
            {
                Wavers = now["ring.heart.wavers"], Breaks = MathF.Min(now["ring.heart.breaks"], now["ring.heart.wavers"]), WaversFor = now["ring.heart.waversFor"], Rests = now["ring.heart.rests"], 
                // Once at most, whatever a file says (docs/minds.md, "What Patch has decided").
                Returns = (int)Math.Clamp(now["ring.heart.returns"], 0, 1),
            }, Revision);
            return lines;
        }
    }

    private CourageValues? lines;
    private int linesOf = -1;
    internal float LosesFor => now["ring.heart.loses"];
    /// <summary>The number of the one who leads the others, or 0.</summary>
    internal int Leads => (int)MathF.Round(now["ring.heart.leads"]);
    internal float LosesForLeader => now["ring.heart.leader"];
    internal float GainsFor => now["ring.heart.friend"];
    internal float GainsForLeader => now["ring.heart.withLeader"];
    internal float RunsAt => now["ring.heart.runsAt"];
    internal float FearsAtMost => now["ring.heart.fears"];
    internal float TellsFor => now["ring.heart.tells"];

    /// <summary>Whether that is somebody one can speak with. Only people yield, and only they tell others of you. No slider changes that.</summary>
    internal static bool IsPerson(string who) => who is not (Rat or Giant);

    private HeartOf HeartsOf(string who) => new(this[who, "heart.starts"], this[who, "heart.wounds"], IsPerson(who) ? this[who, "heart.yields"] : 0);

    private static IEnumerable<Dial> OfAHeart(string who, float starts, float yields, float wounds = 60)
    {
        const string His = "His heart";
        yield return new(who, "heart.starts", His, "What he begins with", starts, 0, 300, 1);
        yield return new(who, "heart.wounds", His, "What his wounds take, just before he falls", wounds, 0, 100, 1);
        if (IsPerson(who)) yield return new(who, "heart.yields", His, "How ready he is to yield with nowhere to go: 0 never", yields, 0, 1, .05f);
    }

    /// <summary>Whether it is one of those three, which are chosen above the sliders and are no sliders.</summary>
    internal static bool Chosen(Dial dial) => dial.Owner == Ring && dial.Name is (Answering or OverHeads or InATacticalWay or WithHearts or OpenGate);

    /// <summary>Switches one of those three on or off.</summary>
    internal void Switch(string name, bool on) => Set(All.First(dial => dial.Owner == Ring && dial.Name == name), on ? 1 : 0);

    /// <summary>
    /// How somebody thinks, by his sliders and by which of the two ways it is. In the adventurous one the sliders count as they are: a man then sees a hard blow of yours just in time for his guard,
    /// and a light one too late.
    /// </summary>
    private Thinks ThinksOf(string who) => new(this[who, "mind.sees"] * (Tactical ? .7f : 1), this[who, "mind.chance"] * (Tactical ? .7f : 1), this[who, "mind.much"] * (Tactical ? 1.15f : 1));

    private static IEnumerable<Dial> OfAMind(string who, float sees, float chance)
    {
        const string Mind = "How he answers to what you do";
        yield return new(who, "mind.sees", Mind, "Needs so long to see what you do, s", sees, 0, 1.5f, .01f);
        yield return new(who, "mind.chance", Mind, "Left to chance: 0 is always the best, 1 anything", chance, 0, 1, .05f);
        yield return new(who, "mind.much", Mind, "How much what you do counts", 1, 0, 3, .1f);
    }

    /// <summary>
    /// The least time there may be between his commitment and the first moment at which the smear can meet you: a quarter of a second to see
    /// it, and a tenth to step out at Dagger's pace. It is a rule, and no slider goes below it.
    /// </summary>
    internal const float LeastTime = .37f;

    private readonly Dictionary<string, float> now = All.ToDictionary(dial => dial.Id, dial => dial.First);

    // What is asked for at every piece of a step is read only when a value has changed.
    private YourValues? yoursNow;
    private GuardValues? guardNow;
    private BreathValues? breathNow;
    private AsInDagger? daggerNow;
    private GuardAndSwing? swingNow;
    private PressureValues? pressureNow;

    internal string Who { get; private set; } = Sword;
    internal string Second { get; private set; } = Alone;

    /// <summary>What the second one is: the name of an enemy, or the same as the first.</summary>
    internal string Other { get; private set; } = Same;

    /// <summary>The same of a third one.</summary>
    internal string Third { get; private set; } = Alone;
    internal string ThirdIs { get; private set; } = Same;
    internal string Hands { get; private set; } = WithSword;
    internal string Way { get; private set; } = Ways.First().Key;
    internal string Camera { get; private set; } = Cameras.First().Key;

    /// <summary>Changes with every value, so that nothing is worked out or written twice.</summary>
    internal int Revision { get; private set; }
    internal FoeValues Foe { get => field ??= Read(Who); private set; }
    private FoeValues Another { get => field ??= Read(Other); set; }
    private FoeValues Another3 { get => field ??= Read(ThirdIs); set; }

    /// <summary>The values of the first of them, the second or the third.</summary>
    internal FoeValues FoeOf(int number) => number == 2 && Other != Same ? Another : number == 3 && ThirdIs != Same ? Another3 : Foe;

    /// <summary>Where the second or the third stands, or that there is none.</summary>
    internal string PlaceOf(int number) => number == 2 ? Second : Third;

    internal PressureValues Pressure => pressureNow ??= new()
    {
        Pause = this[Ring, "pause"], AtOnce = (int)MathF.Round(this[Ring, "atOnce"]), Knows = this[Ring, "knows"], UnknownLast = Is("unknownLast", Ring), FirstMisses = Is("firstMisses", Ring),
        Near = this[Ring, "near"], Apart = this[Ring, "apart"], FromBehind = this[Ring, "fromBehind"],
    };
    internal bool Marks => Is("marks", Ring);

    /// <summary>The two sets of those that there are, by name, from loose to tight.</summary>
    internal static readonly IReadOnlyDictionary<string, PressureValues> Pressures = new Dictionary<string, PressureValues>
    {
        ["adventurous"] = new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true },
        ["tactical"] = new() { Pause = .5f, AtOnce = 4, Knows = 2 },
    };

    /// <summary>Which of the two it is. How far apart two hits are and how long a warning from behind takes belong to neither.</summary>
    internal string PressureLike => Pressures.FirstOrDefault(one => one.Value with { Apart = Pressure.Apart, FromBehind = Pressure.FromBehind } == Pressure).Key ?? "own";

    internal void Press(PressureValues like)
    {
        foreach ((string name, float value) in ((string, float)[])[("pause", like.Pause), ("atOnce", like.AtOnce), ("knows", like.Knows), ("unknownLast", like.UnknownLast ? 1 : 0), ("firstMisses", like.FirstMisses ? 1 : 0), ("near", like.Near)])
            now[$"{Ring}.{name}"] = value;
        Changed();
    }

    internal YourValues Yours => yoursNow ??= new(this[You, Hands == Empty ? "reachEmpty" : "reach"], this[You, "thick"], this[You, "width"], this[You, "warning"], this[You, "recovery"], this[You, "push"], this[You, "leans"], Is("shows", You), this[You, "costs"], this[You, "costsHard"]);

    /// <summary>Your guard. What there has to be for one to come back is never more than there is at all.</summary>
    internal GuardValues Guard => guardNow ??= new()
    {
        Rises = this[You, "guard.rises"], Falls = this[You, "guard.falls"], CountsFrom = this[You, "guard.countsFrom"], Least = this[You, "guard.least"], Covers = this[You, "guard.covers"],
        Holds = this[You, "guard.holds"], Grace = this[You, "guard.grace"], Grows = this[You, "guard.grows"], Bends = this[You, "guard.bends"], Rests = this[You, "guard.rests"],
        FromStart = Is("guard.flat", You) ? 1 : 0, Again = MathF.Min(this[You, "breath.again"], this[You, "breath.most"]),
    };
    internal GuardAndSwing ByHand => swingNow ??= new(Is("guard.breaksOff", You), this[You, "guard.commitsAt"], Is("guard.cutsRecovery", You), Is("guard.callsOff", You));
    internal BreathValues Breath => breathNow ??= new(this[You, "breath.most"], this[You, "breath.back"], this[You, "breath.pause"]);
    internal AsInDagger Dagger => daggerNow ??= new(Is("dagger.dice", You), this[You, "dagger.chance"] / 100, Is("dagger.falseCatch", You), Is("dagger.swingHolds", You), Is("dagger.flickers", You), Is("dagger.gap", You));

    /// <summary>Which of these guards you have, or "own" when only some of the switches are on.</summary>
    internal string GuardsLike => daggers.Count(one => Is(one, You)) switch { 0 => Is("guard.flat", You) ? AsBefore : AsThePage, int all when all == daggers.Length => AsDagger, _ => "own" };

    internal void Guards(string like)
    {
        foreach (string one in daggers) now[$"{You}.{one}"] = like == AsDagger ? 1 : 0;
        now[$"{You}.guard.flat"] = like == AsBefore ? 1 : 0;
        Changed();
    }

    internal bool Varies => Is("varies", Ring);
    internal bool Holds => Is("holds", Ring);
    internal bool WaitsForSliders => Is("waits", Ring);
    internal bool Sounds => Is("sounds", Ring);
    internal bool TwoHands => now["ring.twoHands"] >= .5f;

    /// <summary>Whether what each of them is doing is written over his head.</summary>
    internal bool States => Is("states", Ring);

    /// <summary>How long what is drawn may take to come over when somebody's state changes all at once, in seconds.</summary>
    internal float Blends => now[$"{Ring}.blends"];

    internal float this[string owner, string name] => now[$"{owner}.{name}"];
    internal float this[Dial dial] => now[dial.Id];
    private bool Is(string name, string owner) => this[owner, name] >= .5f;

    /// <summary>The two games' eyes and pace, and Crossroads' own.</summary>
    internal static readonly IReadOnlyDictionary<string, PlayerTuning> Cameras = new Dictionary<string, PlayerTuning>
    {
        ["dagger"] = new() { Height = 1.8f, EyeBelowTop = .15f, Radius = .25f, Speed = 3.5f, JumpSpeed = 7, FieldOfViewDegrees = 65 },
        ["wandering"] = new() { Height = 1.75f, CrouchedHeight = 1, EyeBelowTop = .2f, Radius = .3f, Speed = 7, JumpSpeed = 8.5f, Gravity = 24, FieldOfViewDegrees = 70 },
        ["crossroads"] = new(),
    };

    internal void Set(Dial dial, float value)
    {
        now[dial.Id] = Math.Clamp(value, dial.Least, dial.Most);
        Changed();
    }

    internal bool Choose(string who)
    {
        if (!Everybody.Contains(who)) return false;
        Who = who;
        Changed();
        return true;
    }

    internal bool Joined(string second)
    {
        if (!Seconds.Contains(second)) return false;
        Second = second;
        Changed();
        return true;
    }

    /// <summary>What the second one is.</summary>
    internal bool JoinedBy(string other)
    {
        if (!Others.Contains(other)) return false;
        Other = other;
        Changed();
        return true;
    }

    /// <summary>Where a third one stands, and what he is.</summary>
    internal bool Thirds(string place)
    {
        if (!Seconds.Contains(place)) return false;
        Third = place;
        Changed();
        return true;
    }

    internal bool ThirdBy(string other)
    {
        if (!Others.Contains(other)) return false;
        ThirdIs = other;
        Changed();
        return true;
    }

    /// <summary>What you have in your hands.</summary>
    internal bool Takes(string hands)
    {
        if (!InHand.Contains(hands)) return false;
        Hands = hands;
        Changed();
        return true;
    }

    internal bool Count(string way)
    {
        if (!Ways.ContainsKey(way)) return false;
        Way = way;
        Changed();
        return true;
    }

    internal bool Look(string camera)
    {
        if (!Cameras.ContainsKey(camera)) return false;
        Camera = camera;
        Changed();
        return true;
    }

    /// <summary>The two sets of turning that there are, by name.</summary>
    internal static readonly IReadOnlyDictionary<string, TurnValues> Turnings = new Dictionary<string, TurnValues> { ["calm"] = Turning.Calm, ["sharp"] = Turning.Sharp };

    /// <summary>Which of them the enemy has now, or "own" once a slider has changed it.</summary>
    internal string TurnsLike => Turnings.FirstOrDefault(one => one.Value == Foe.Turning).Key ?? "own";

    internal void Turn(TurnValues like)
    {
        foreach ((string name, float value) in ((string, float)[])[("turnsInWarning", like.InWarning), ("turnsUntil", like.Until), ("turnsBetween", like.Between), ("turnsSmoothly", like.Smooth)])
            now[$"{Who}.{name}"] = value;
        Changed();
    }

    /// <summary>Back to the first guesses. Whom you fight and with whose eyes stays.</summary>
    internal void Reset()
    {
        foreach (Dial dial in All) now[dial.Id] = dial.First;
        Changed();
    }

    private void Changed()
    {
        Revision++;
        (Foe, Another, Another3) = (null!, null!, null!);
        (yoursNow, guardNow, breathNow, daggerNow, swingNow, pressureNow) = (null, null, null, null, null, null);
        (boltNow, fireballNow, beamNow, shieldNow) = (null, null, null, null);
    }

    internal FoeValues Read(string who)
    {
        if (Kind.All[who].Shoots) return Shooter(who);
        if (Kind.All[who].Casts) return Caster(who);
        FoeValues his = Plain(who);
        float drawn = his.Curves.Values.Min(curve => curve.Drawn);
        return Ways[Way] switch
        {
            // As near as the weapon needs to be to meet the middle of you.
            Counts.ComesIn => his with { Counts = Counts.ComesIn, ComesTo = MathF.Max(.8f, drawn - .2f), ComesAtMost = 3, Curves = his.Curves.ToDictionary(one => one.Key, one => one.Value with { Climax = one.Value.Drawn, Leads = 0 }) },
            // As far as it needs to go to meet you where he threatens you from.
            Counts.ReachesFurther => his with { Counts = Counts.ReachesFurther, ComesTo = his.Threatens, ComesAtMost = 0, Curves = his.Curves.ToDictionary(one => one.Key, one => one.Value with { Climax = his.Threatens + .4f }) },
            Counts.AimedAtYou => his with { Counts = Counts.AimedAtYou },
            _ => his,
        };
    }

    private FoeValues Caster(string who) => new()
    {
        Name = who, Thinks = ThinksOf(who), Heart = HeartsOf(who), Curves = new Dictionary<Blow, BlowCurve>(), Costs = new Dictionary<Blow, float>(), Threatens = this[who, "threatens"], Waits = this[who, "waits"], WaitsLonger = this[who, "waitsLonger"],
        FlinchStops = Is("flinchStops", who), LongOften = this[who, "longOften"], BeamOften = this[who, "beamOften"], ShieldOften = this[who, "shieldOften"], Weight = this[who, "weight"], Turning = new(this[who, "turnsInWarning"], 1, this[who, "turnsBetween"], .15f),
    };

    // What the curve of a blow says there isn't in a shot, but how long the weapon is drawn.
    private FoeValues Shooter(string who) => new()
    {
        Name = who, Heart = HeartsOf(who), Curves = new Dictionary<Blow, BlowCurve> { [Blow.Shot] = new(who == Gunner ? 1.35f : 1, 0) { GrowsFrom = 1 } }, Costs = new Dictionary<Blow, float> { [Blow.Shot] = 0 },
        Threatens = this[who, "threatens"], Warning = this[who, "warning"], Hold = this[who, "hold"], Strike = this[who, "strike"], Recovery = this[who, "recovery"], GrowsFrom = 1, Leaves = this[who, "leaves"],
        Waits = this[who, "waits"], WaitsLonger = this[who, "waitsLonger"], AimsAhead = this[who, "aimsAhead"], FlinchStops = true, Flies = this[who, "flies"], Takes = this[who, "takes"] / 100,
        Turning = new(this[who, "turnsInWarning"], this[who, "turnsUntil"], this[who, "turnsBetween"], this[who, "turnsSmoothly"]),
    };

    private FoeValues Plain(string who) => new()
    {
        Name = who, Thinks = ThinksOf(who), Heart = HeartsOf(who),
        Curves = Kind.All[who].Blows.ToDictionary(blow => blow, blow => new BlowCurve(this[who, $"{Words.Of(blow).Name}.drawn"], this[who, $"{Words.Of(blow).Name}.climax"])
        {
            From = Swing.From(blow), GrowsFrom = this[who, "growsFrom"], ToSide = Swing.SideOf(blow) == 0 ? this[who, $"{Words.Of(blow).Name}.toSide"] : 0,
            Leads = Swing.SideOf(blow) == 0 ? 0 : this[who, $"{Words.Of(blow).Name}.leads"], OutAt = Swing.SideOf(blow) == 0 ? 1 : this[who, $"{Words.Of(blow).Name}.outAt"],
        }),
        Costs = Kind.All[who].Blows.ToDictionary(blow => blow, blow => this[who, $"{Words.Of(blow).Name}.costsGuard"]),
        Guard = !Kind.All[who].Guards ? default : new(this[who, "guard.often"], this[who, "guard.against"], this[who, "guard.lasts"], this[who, "guard.rises"], this[who, "guard.covers"], this[who, "guard.breath"], this[who, "guard.costs"], this[who, "guard.costsHard"], this[who, "guard.holds"], this[who, "guard.grace"], this[who, "guard.grows"]),
        Threatens = this[who, "threatens"], ComesTo = this[who, "comesTo"], ComesAtMost = this[who, "comesAtMost"],
        Warning = this[who, "warning"], Hold = this[who, "hold"], Strike = this[who, "strike"], Recovery = this[who, "recovery"],
        GrowsFrom = this[who, "growsFrom"], Leaves = this[who, "leaves"], Waits = this[who, "waits"], WaitsLonger = this[who, "waitsLonger"],
        AimsAhead = this[who, "aimsAhead"], FlinchStops = Is("flinchStops", who), Takes = this[who, "takes"] / 100,
        BoltWaits = who == Spellsword ? this[who, "boltWaits"] : 0,
        ShieldOften = who == Spellsword ? this[who, "shieldOften"] : 0,
        Turning = new(this[who, "turnsInWarning"], this[who, "turnsUntil"], this[who, "turnsBetween"], this[who, "turnsSmoothly"]),
    };

    /// <summary>All of them as text, with everything under its owner's name, for a file and for a game to take over.</summary>
    internal JsonObject Write()
    {
        JsonObject all = new() { ["enemy"] = Who, ["second"] = Second, ["other"] = Other, ["third"] = Third, ["thirdIs"] = ThirdIs, ["hands"] = Hands, ["counts"] = Way, ["camera"] = Camera };
        foreach (string owner in All.Select(dial => dial.Owner).Distinct()) all[owner] = WriteOf(owner);
        return all;
    }

    /// <summary>What belongs to one enemy, to you or to the ring.</summary>
    internal JsonObject WriteOf(string owner)
    {
        JsonObject its = [];
        foreach (Dial dial in All) if (dial.Owner == owner) its[dial.Name] = dial.Switch ? this[dial] >= .5f : Math.Round(this[dial], 3);
        return its;
    }

    /// <summary>Takes them from such a text. What it doesn't say, or says of something there is no more, stays as it is.</summary>
    internal void Take(JsonObject all)
    {
        foreach (Dial dial in All)
        {
            if (all[dial.Owner]?[dial.Name] is not JsonValue value) continue;
            if (value.GetValueKind() is JsonValueKind.True or JsonValueKind.False) now[dial.Id] = value.GetValue<bool>() ? 1 : 0;
            else if (value.GetValueKind() == JsonValueKind.Number) now[dial.Id] = Math.Clamp((float)value.GetValue<double>(), dial.Least, dial.Most);
        }
        if (all["enemy"]?.GetValue<string>() is string who && Everybody.Contains(who)) Who = who;
        if (all["second"]?.GetValue<string>() is string second && Seconds.Contains(second)) Second = second;
        if (all["other"]?.GetValue<string>() is string other && Others.Contains(other)) Other = other;
        if (all["third"]?.GetValue<string>() is string third && Seconds.Contains(third)) Third = third;
        if (all["thirdIs"]?.GetValue<string>() is string thirdIs && Others.Contains(thirdIs)) ThirdIs = thirdIs;
        if (all["hands"]?.GetValue<string>() is string hands && InHand.Contains(hands)) Hands = hands;
        if (all["counts"]?.GetValue<string>() is string way && Ways.ContainsKey(way)) Way = way;
        if (all["camera"]?.GetValue<string>() is string camera && Cameras.ContainsKey(camera)) Camera = camera;
        Changed();
    }
}
