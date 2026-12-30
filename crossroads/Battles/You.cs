using System.Numerics;

namespace Crossroads.Battles;

/// <summary>How much of what the player does counts. The counts turn one of them off to see what the other gives.</summary>
/// <param name="Heart">What share of the heart that those beside them would lose they keep, because somebody there doesn't run.</param>
/// <param name="Arm">How likely the player strikes somebody down in a round of close fighting.</param>
internal sealed record YourPart(float Heart = .7f, float Arm = .05f);

/// <summary>What the player can do beside walking and fighting along.</summary>
internal enum Deed
{
    /// <summary>Strike down whoever leads: the other side, on their hill, or the company that has come to blows where they stand.</summary>
    Officer,

    /// <summary>Put a gun out of action.</summary>
    Gun,

    /// <summary>Bring the powder to those who fight.</summary>
    Powder,

    /// <summary>Lie in wait where the others' runners pass.</summary>
    Runner,

    /// <summary>Tell whoever leads your side what you have seen.</summary>
    Tell,

    /// <summary>Bring the wall down, so that nobody gets through any more.</summary>
    Wall,

    /// <summary>Carry somebody out who is badly hurt.</summary>
    Wounded,
}

/// <summary>Something the player noticed, as they would say it.</summary>
internal readonly record struct Noticed(double At, string Says);

/// <summary>
/// The player in a battle. They are one of many. They strike down somebody now and then, and count most by not running, and at the few places where one person is enough.
/// They know what they see and hear where they stand, and nothing else.
/// </summary>
internal sealed class You(Battle battle, YourPart part)
{
    /// <summary>How fast they walk across the field, in metres a second.</summary>
    internal const double Walks = 2;

    /// <summary>So many hits, and they are down.</summary>
    internal const int Bears = 3;

    private readonly List<Noticed> noticed = [];
    private readonly Dictionary<string, double> heard = [];

    /// <summary>After so long a quiet far off they notice it anew, in seconds.</summary>
    private const double HearsAgain = 900;
    private readonly HashSet<string> beside = [];
    private readonly Dictionary<string, Report> seen = [];
    private Vector2 at;
    private (Vector2 To, double Left, double Arrives, string Place)? way;
    private (Deed Deed, double Done)? doing;

    /// <summary>Everything they noticed.</summary>
    internal IReadOnlyList<Noticed> Noticed => noticed;

    /// <summary>Where they are, or null while they are not in it: before they came, on their way, or after they left.</summary>
    internal string? Place { get; private set; }

    /// <summary>Whether they fight along with those where they stand, and don't only watch.</summary>
    internal bool Fights { get; private set; }
    internal int Hurt { get; private set; }
    internal double DownUntil { get; private set; }
    internal bool Left { get; private set; }
    internal bool IsDown => battle.Now < DownUntil;

    /// <summary>What they are at, and where they are going, or null.</summary>
    internal Deed? Doing => doing?.Deed;
    internal string? GoesTo => way?.Place;

    /// <summary>How many they struck down themselves, whom they brought out, and what else they did that counts.</summary>
    internal int Struck { get; private set; }
    internal int Brought { get; private set; }
    internal List<Deed> Done { get; } = [];
    internal double StopsRunnersUntil { get; private set; }

    /// <summary>The companies that fought beside them, and so would know them again.</summary>
    internal IReadOnlyCollection<string> Beside => beside;

    internal double Next => Math.Min(IsDown ? DownUntil : double.PositiveInfinity, Math.Min(way?.Arrives ?? double.PositiveInfinity, doing?.Done ?? double.PositiveInfinity));

    /// <summary>Everywhere they can go, with where that is.</summary>
    internal IEnumerable<(string Name, Vector2 At)> Places
    {
        get
        {
            BattleGround ground = battle.Ground;
            yield return ("the camp", ground.Sides[0].Camp);
            foreach (Stretch one in ground.Stretches) yield return (one.Name, battle.HolderOf(one.Name) == 0 ? one.Spot : one.From[0]);
            yield return ("your leader", ground.Sides[0].Lookout);
            yield return ("their hill", ground.Sides[1].Lookout);
            foreach (GunGround gun in ground.Guns) if (gun.Side == 1) yield return (gun.Name, gun.At);
            yield return ("their road", Vector2.Lerp(ground.Sides[1].Lookout, ground.Sides[1].Camp, .4f));
            if (ground.Cart is not null && !Done.Contains(Deed.Powder)) yield return ("the powder cart", ground.Cart.At);
        }
    }

    internal bool IsAmongThem(string place) => place is "their hill" or "their road" || battle.Ground.Guns.Any(gun => gun.Side == 1 && gun.Name == place);

    internal static string AreAt(string place) => place == "your leader" ? "You are with your leader." : $"You are {(place is "their hill" or "their road" ? "on" : "at")} {place}.";

    private void Notice(string says) => noticed.Add(new(battle.Now, says));

    /// <summary>They come, or come back.</summary>
    internal void Comes(string place = "the camp")
    {
        (Left, Place, at) = (false, place, Places.First(one => one.Name == place).At);
        Notice(AreAt(place));
        LooksRound();
    }

    /// <summary>They set out for somewhere. Whatever they were at is broken off.</summary>
    /// <returns>Null, or why they can't.</returns>
    internal string? Goes(string place)
    {
        if (Left) return "You have left.";
        if (IsDown) return "You are lying down, and can't.";
        (string Name, Vector2 At) to = Places.FirstOrDefault(one => one.Name == place);
        if (to.Name is null) return $"There is no {place} here.";
        if (place == Place) return "You are there already.";
        Vector2 from = Where;
        if (place == "their road") Warns();
        (Place, Fights, doing) = (null, false, null);
        // Nobody walks through the fight. Among the others one goes a long way round, by the reeds.
        double metres = Vector2.Distance(from, to.At) + (IsAmongThem(place) ? 420 : 0);
        at = from;
        way = (to.At, battle.Now, battle.Now + metres / Walks, place);
        Notice($"You set out for {place}{(IsAmongThem(place) ? ", a long way round, through the reeds" : "")}.");
        return null;
    }

    private bool warned;

    /// <summary>
    /// Where the others are far more, to stop their runners brings less than one more in the row does. Whoever stands beside them knows that and says so, once. If nobody was there to say it, they
    /// see it for themselves from the road.
    /// </summary>
    private void Warns()
    {
        if (warned || !battle.Ground.Outnumbered || Place is null) return;
        string? says = Place == "your leader" ? "\"They need you in the row more than out there,\" says your leader." : Place == "the camp" ? "\"They need you up front more than out there!\" somebody calls after you."
            : battle.Ground.Has(Place) && battle.Units.Any(unit => unit.Side == 0 && unit.At == Place && unit.Fights) ? "\"They need you here more than out there,\" says somebody beside you."
            : Place == "their road" ? "From here you see how many they are. One runner less won't turn them back, and your own have one fewer in the row." : null;
        if (says is null) return;
        warned = true;
        Notice(says);
    }

    private Vector2 Where => way is not { } on ? at : Vector2.Lerp(at, on.To, (float)Math.Clamp((battle.Now - on.Left) / Math.Max(1, on.Arrives - on.Left), 0, 1));

    /// <summary>They take a place in the row, or step out of it and watch.</summary>
    internal string? FightsAlong(bool fights)
    {
        if (Place is null || !battle.Ground.Has(Place)) return "There is no row here to stand in.";
        if (IsDown) return "You are lying down, and can't.";
        Fights = fights;
        Notice(fights ? "You take a place in the row." : "You step out of the row, and watch.");
        return null;
    }

    /// <summary>They leave, whenever they like.</summary>
    internal void Leaves()
    {
        Notice("You go. Behind you it goes on.");
        (Left, Place, Fights, way, doing) = (true, null, false, null, null);
    }

    /// <summary>Why this can't be done where they are, or null if it can.</summary>
    internal string? WhyNot(Deed deed)
    {
        if (Left || Place is null) return "Not on the way.";
        if (IsDown) return "You are lying down, and can't.";
        return deed switch
        {
            Deed.Officer => Place == "their hill" ? battle.Minds[1].Fell ? "Whoever led them has fallen already." : null
                : battle.Ground.Has(Place) && Fights && battle.Units.Any(unit => unit.Side == 1 && unit.At == Place && unit.Stage is Stage.Blows && unit.Company.Leader is not null) ? null : "Nobody who leads them is within reach.",
            Deed.Gun => battle.Guns.Any(gun => gun.Ground.Name == Place && !gun.Silent) ? null : "There is no gun of theirs here.",
            Deed.Powder => Place == "the powder cart" ? null : "There is no powder here.",
            Deed.Runner => Place == "their road" ? null : "No runner of theirs comes by here.",
            Deed.Tell => Place == "your leader" ? null : "Whoever leads your side isn't here.",
            Deed.Wall => Place == battle.Ground.Wall ? battle.Closed == Place ? "It is down already." : battle.HolderOf(Place) != 0 ? "They have it." : null : "There is no wall here that would fall.",
            _ => battle.LyingAt(Place) > 0 ? null : "Nobody lies here whom you could carry.",
        };
    }

    /// <summary>They begin with it. It takes its time, and going away breaks it off.</summary>
    internal string? Does(Deed deed)
    {
        if (WhyNot(deed) is string why) return why;
        double takes = deed switch { Deed.Officer => Place == "their hill" ? 60 : 6, Deed.Gun => 90, Deed.Powder => 200, Deed.Runner => 30, Deed.Tell => 20, Deed.Wall => 240, _ => 150 };
        doing = (deed, battle.Now + takes);
        Notice(deed switch
        {
            Deed.Officer => "You look for the one with the sash.",
            Deed.Gun => "You wait until they step back from it, and go to it.",
            Deed.Powder => "You take the reins of the cart.",
            Deed.Runner => "You lie down beside the road.",
            Deed.Tell => "You tell what you have seen.",
            Deed.Wall => "You put a beam under the wall, and pull.",
            _ => "You take somebody under the arms who can't walk.",
        });
        if (deed is Deed.Runner) Warns();
        return null;
    }

    internal void Act()
    {
        if (DownUntil > 0 && battle.Now >= DownUntil)
        {
            (DownUntil, Hurt) = (0, 1);
            Notice("You can stand again. Somebody has bound it up.");
        }
        if (way is { } on && battle.Now >= on.Arrives)
        {
            (at, Place, way) = (on.To, on.Place, null);
            Notice(AreAt(Place));
            LooksRound();
        }
        if (doing is not { } now || battle.Now < now.Done) return;
        doing = null;
        // It may have become impossible meanwhile.
        if (now.Deed != Deed.Powder && WhyNot(now.Deed) is string why) { Notice($"It comes to nothing. {why}"); return; }
        Done.Add(now.Deed);
        Notice(battle.Comes(now.Deed, Place!));
        if (now.Deed is Deed.Runner) StopsRunnersUntil = battle.Now + 1200 * battle.Ground.Pace;
        if (now.Deed is Deed.Wounded) Brought++;
        if (now.Deed is Deed.Powder) (Place, at) = (battle.Ground.Cart!.For, Places.First(one => one.Name == battle.Ground.Cart.For).At);
    }

    /// <summary>What they have seen with their own eyes, for whoever they tell.</summary>
    internal IEnumerable<Report> Seen => seen.Values;

    private void LooksRound()
    {
        if (Place is null) return;
        ForgetsShots();
        told = double.NegativeInfinity;
        if (!battle.Ground.Has(Place)) { if (Place == "their road") foreach (Stretch one in battle.Ground.Stretches) seen[one.Name] = battle.GoingTo(one.Name); return; }
        seen[Place] = battle.Looks(0, Place, null, "somebody has seen it and says so", exact: true);
    }

    /// <summary>Somebody beside them falls, and those who are left lose less heart by it, because one of them doesn't run.</summary>
    internal void StandsWith(Unit unit, float lost)
    {
        if (!Fights || unit.Side != 0 || unit.At != Place) return;
        beside.Add(unit.Name);
        if (lost > 0) unit.Company.Keeps(lost * part.Heart);
    }

    /// <summary>How little heart a company needs to stay, against what it needs elsewhere: somebody beside them doesn't run. Whoever has stood beside them once keeps half of that. It
    /// holds nobody to the last one: when more than half of them are down it counts for less and less, and for nothing with a quarter left.</summary>
    internal float Holds(Unit unit)
    {
        if (unit.Side != 0 || Left) return 1;
        float all = Fights && !IsDown && unit.At == Place ? 1 : beside.Contains(unit.Name) ? .5f : 0;
        return 1 - part.Heart * all * Math.Clamp(4f * unit.Company.Strength / unit.Company.Full - 1, 0, 1);
    }

    /// <summary>A round of close fighting goes by where they stand.</summary>
    internal void InTheRound(string where)
    {
        if (!Fights || Place != where || IsDown) return;
        if (battle.Chance() < part.Arm && battle.Units.FirstOrDefault(unit => unit.Side == 1 && unit.At == where && unit.Stage is Stage.Blows && unit.Company.Strength > 0) is Unit against) Strikes(against, Ways("you strike", "You strike one of them down.", "One of them goes down before you.", "You hit somebody, and he doesn't get up."));
        if (battle.Chance() < .008f) IsHit(Ways("blade", "Somebody's blade gets you.", "A butt catches you in the ribs.", "You feel the blade only when it is out again."));
    }

    /// <summary>A company fires where they stand.</summary>
    internal void InTheVolley(Unit by, Unit on)
    {
        if (!Fights || IsDown || by.At != Place) return;
        if (by.Side == 0) { if (part.Arm > 0 && battle.Chance() < .02f) Strikes(on, null); }
        else if (battle.Chance() < .012f) IsHit(Ways("shot at", "Something strikes you like a fist. You are bleeding.", "Your sleeve is torn, and then it is wet.", "It throws you round. You are hit."));
    }

    private void Strikes(Unit against, string? says)
    {
        if (!battle.OneFalls(against)) return;
        Struck++;
        if (says is not null) Notice(says);
    }

    private void IsHit(string says)
    {
        Notice(says);
        if (++Hurt < Bears) return;
        (DownUntil, Fights, doing, way) = (battle.Now + 900, false, null, null);
        (Place, at) = ("the camp", battle.Ground.Sides[0].Camp);
        Notice("Your legs give way. Somebody drags you off by the collar. When you know where you are again, it is the camp.");
    }

    private readonly Dictionary<string, int> ways = [];

    /// <summary>One way of saying something after another, so that what happens often doesn't always read the same.</summary>
    internal string Ways(string what, params string[] says)
    {
        int had = ways.GetValueOrDefault(what);
        ways[what] = had + 1;
        return says[had % says.Length];
    }

    /// <summary>How long they take in shots until they say again how it goes, and how many must fall at once for them to say so before that.</summary>
    private const double TakesIn = 170;
    private const int AtOnce = 3;

    private readonly List<(string Name, int Falls)> fell = [];
    private int fellThere, shots;
    private bool guns, muskets;
    private double told = double.NegativeInfinity;

    /// <summary>There is shooting where they are. The first shot they notice as such. What comes after it they take in, and say every few minutes how it goes on.</summary>
    private void TakesInShot(in Shot shot)
    {
        // After a long quiet it isn't more of the same.
        bool again = battle.Now - told < 900;
        if (!again) ForgetsShots();
        (guns, muskets, shots) = (guns || shot.By is null, muskets || shot.By is not null, shots + 1);
        if (shot.Falls > 0 && shot.Side == 0 && shot.Sees) fellThere += shot.Falls;
        if (shot.Falls > 0 && shot.Side == 1)
        {
            string on = shot.On;
            int known = fell.FindIndex(one => one.Name == on);
            if (known < 0) fell.Add((on, shot.Falls)); else fell[known] = (on, fell[known].Falls + shot.Falls);
        }
        if (battle.Now - told < TakesIn && (shot.Side == 0 || shot.Falls < AtOnce)) return;
        // Your own gun alone, with nothing to be seen of it, is nothing new.
        if (again && !muskets && fell.Count == 0 && fellThere == 0) return;
        Notice(shots == 1 ? OneShot(shot) : HowItGoes(again));
        ForgetsShots();
        told = battle.Now;
    }

    private void ForgetsShots()
    {
        (fellThere, shots, guns, muskets) = (0, 0, false, false);
        fell.Clear();
    }

    private string OneShot(in Shot shot)
    {
        string on = shot.On, falls = $"{Number(shot.Falls)} of {on} {(shot.Falls == 1 ? "goes" : "go")} down";
        if (shot.By is null && shot.Side == 0) return Ways("our gun", "Your gun fires.", "Your gun goes off, and you feel it in your teeth.");
        if (shot.By is null) return shot.Falls > 0 ? Ways("ball in", $"A ball goes through {on}.", $"A ball comes in low. {falls}.", $"You hear it come, and then {char.ToLowerInvariant(falls[0])}{falls[1..]}.") : Ways("ball by", "A ball strikes the ground and sings away.", "A ball goes over, high up.", "A ball throws dirt in your face.");
        if (shot.Side == 0) return $"{char.ToUpperInvariant(shot.By[0])}{shot.By[1..]} fire. {(!shot.Sees ? Ways("no sight", "You can't see whether anybody falls over there.", "What it does over there the smoke keeps to itself.") : shot.Falls == 0 ? Ways("ours by", "Nobody falls over there, as far as you can see.", "Over there nothing moves.", "It was too far.") : shot.Falls == 1 ? Ways("one of theirs", "Somebody goes down over there.", "One of them sits down, and doesn't get up.", "Over there one is missing now.") : Ways("some of theirs", "Some of them go down over there.", "There are gaps over there."))}";
        return $"{(shot.Sees ? "They fire." : "There are flashes in the smoke.")} {(shot.Falls == 0 ? Ways("theirs by", "It goes over your heads.", "Nobody is hit.", "It strikes the ground before you.") : $"{falls}.")}";
    }

    private string HowItGoes(bool again)
    {
        string on = guns && muskets ? Ways("both go on", "It goes on, guns and muskets.", "The shooting goes on, and the guns with it.", "Here it doesn't stop.") : guns ? Ways("guns go on", "The guns go on.", "One ball after another comes over.") : Ways("muskets go on", "The shooting goes on.", "They load and fire, here and over there.", "Here it goes on.");
        string there = fellThere == 0 ? "" : fellThere == 1 ? " Over there somebody goes down." : " Over there some go down too.";
        if (fell.Count == 0) return $"{on}{(there == "" ? Ways("nobody falls", " Nobody falls.", " It costs nobody anything.", "") : there.Replace(" too", "", StringComparison.Ordinal))}";
        string more = again ? " more" : "";
        string all = string.Join(" and ", fell.Select((one, i) => $"{(i == 0 ? $"{Number(one.Falls)}{more}" : Number(one.Falls).ToLowerInvariant())} of {one.Name}"));
        return $"{on} {all} {(fell.Count == 1 && fell[0].Falls == 1 ? "is" : "are")} down.{there}";
    }

    private static string Number(int of) => of switch { 1 => "One", 2 => "Two", 3 => "Three", 4 => "Four", 5 => "Five", 6 => "Six", 7 => "Seven", 8 => "Eight", 9 => "Nine", 10 => "Ten", _ => $"{of}" };

    internal void SeesTheEnd(string says)
    {
        if (!Left) Notice(says);
        (way, doing) = (null, null);
    }

    /// <summary>The night goes by, in the camp.</summary>
    internal void Sleeps(string says)
    {
        if (Left) return;
        (way, doing, Fights, Hurt, DownUntil) = (null, null, false, Math.Min(Hurt, 1), 0);
        (Place, at) = ("the camp", battle.Ground.Sides[0].Camp);
        Notice(says);
    }

    /// <summary>Something happened. They notice it if they could see or hear it from where they are.</summary>
    internal void Notices(in Line line)
    {
        if (Left || Place is null || line.Kind is "end") return;
        if (line.Where != "" && line.Where == Place)
        {
            if (line.Shot is Shot shot) TakesInShot(shot);
            else if (line.Kind is not "news" && line.Seen is not null && (noticed.Count == 0 || noticed[^1] != new Noticed(battle.Now, line.Seen))) Notice(line.Seen);
            seen[Place] = battle.Looks(0, Place, null, "somebody has seen it and says so", exact: true);
            return;
        }
        // Whoever leads speaks aloud, and whoever stands beside them hears it.
        if (Place == "your leader" && line.Side == 0 && line.Kind is "news" or "decides") { if (line.Side == 0 && !line.Says.Contains("never gets there", StringComparison.Ordinal)) Notice(line.Says); return; }
        if (Place == "the camp" && line.Seen is not null && line.Side == 0 && line.Kind is "order" || Place == "the camp" && line.Where == "" && line.Seen is not null) { Notice(line.Seen!); return; }
        if (line.Where == "" || line.Kind is not ("volley" or "fight") || line.Seen is null && line.Shot is null) return;
        // Far off they only hear that there is something, and from where.
        string what = line.Kind == "volley" ? "shooting" : "shouting";
        string from = $"{what} from {line.Where}";
        bool before = heard.TryGetValue(from, out double last);
        heard[from] = battle.Now;
        // As long as it goes on they don't say so again.
        if (!before || battle.Now - last > HearsAgain) Notice(!before ? $"There is {from}." : Ways("far off", $"There is {from} again.", $"You hear {from}."));
    }
}
