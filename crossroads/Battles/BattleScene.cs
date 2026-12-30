using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Battles;

/// <summary>Something the player did, and when.</summary>
internal sealed record Did(double At, string What, string? To = null);

/// <summary>
/// What a save has of a battle: which one it is, and what the player did when. The same number and the same deeds give the same battle, so it is
/// fought again up to that moment, which takes a few thousandths of a second.
/// </summary>
internal sealed record BattleSave(bool Field, BattleGround.Odds Odds, ulong Seed, double Now, IReadOnlyList<Did> Did, string? Chosen);

/// <summary>
/// A battle in words (#13234). Nobody is drawn. There is a table of ground a tenth of its size with a post for each place, and the page says what somebody standing at one of
/// them would see and hear. You go by names, and time passes as you play, or at once until something happens where you are.
/// </summary>
internal sealed class BattleScene : IScene
{
    /// <summary>How much smaller the ground is than the battle's, and how long "until something happens" waits at most, in seconds.</summary>
    private const float Scale = .1f;
    private const double PassesAtMost = 600;
    private const int LinesOnThePage = 7, LinesInAPart = 40;
    private const ulong HereId = 1;

    private static readonly Color Grass = new(.32f, .36f, .24f, 1), Post = new(.55f, .5f, .42f, 1), Here = new(.95f, .8f, .3f, 1);
    private static readonly Deed[] Deeds = Enum.GetValues<Deed>();

    private readonly BoxWorld world;
    private readonly WalkGrid grid;
    private readonly bool field;
    private readonly List<Did> did = [];
    private readonly Happenings happenings = new(400);
    private BattleGround.Odds odds;
    private ulong seed;
    private Battle battle;
    private int noticed;
    private string? chosen, came;

    /// <summary>What somebody has just said to the player, or that nothing happens. It stays on the page until there is something newer.</summary>
    private string? answer;
    private Action<Vector3, float>? moves;
    private DeveloperPage[]? pages;

    internal BattleScene(Making making, bool field, BattleSave? saved = null)
    {
        this.field = field;
        (odds, seed) = (saved?.Odds ?? BattleGround.Odds.Even, saved?.Seed ?? 1);
        battle = new(Lay(), seed);
        IEnumerable<Vector3> posts = battle.You.Places.Select(one => OnTable(one.At));
        world = making.World([new(new(0, -.3f, 0), new(110, .6f, 90), Grass), .. posts.Select(at => new Box(at + new Vector3(0, .6f, 0), new(.25f, 1.2f, .25f), Post))]);
        Ground = new WalkGround(new RustyWorlds.Between.Barriers(making.Engine.Spatial, world.Session));
        grid = world.WaysOf(1, 1f);
        grid.Derive(new(-55, -1, -45), new(55, 3, 45));
        if (saved is null) Do("comes", "the camp");
        else
        {
            foreach (Did one in saved.Did)
            {
                battle.RunTo(one.At);
                Carry(one);
                did.Add(one);
            }
            battle.RunTo(saved.Now);
            chosen = saved.Chosen;
            noticed = battle.You.Noticed.Count;
        }
        PlayerFeet = Stands;
        Tells();
    }

    internal static Func<Making, IScene> From(string text, bool field)
    {
        BattleSave saved = JsonSerializer.Deserialize<BattleSave>(text, AsJson.Whole) ?? throw new JsonException("There is no battle in it.");
        if (saved.Field != field) throw new JsonException("It is the other battle.");
        return making => new BattleScene(making, field, saved);
    }

    internal Battle Battle => battle;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees => 90;
    public string Place => Scenes.Keys.BattlePlace;
    public string PlayersPlace => battle.You.Place ?? "";

    private BattleGround Lay() => field ? BattleGround.Field(odds) : BattleGround.Bridge(odds);

    /// <summary>Where a point of the battle is on the table. The bridge lies far to one side of its ground, and the table's middle is where most happens.</summary>
    private Vector3 OnTable(Vector2 at) => new((at.X - (field ? 0 : 150)) * Scale, 0, at.Y * Scale * (field ? 1 : .8f));

    /// <summary>How far from its post somebody stands at a place, so that they can walk past it.</summary>
    private static readonly Vector3 Beside = new(-1.2f, 0, 1.4f);

    private Vector3 Stands => OnTable(battle.You.Places.FirstOrDefault(one => one.Name == battle.You.Place) is { Name: not null } there ? there.At : battle.Ground.Sides[0].Camp) + Beside;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => moves = to;

    public void Step(float seconds, Vector3 playerFeet)
    {
        if (battle.Won is null) Passes(battle.Now + seconds);
    }

    /// <summary>Time goes by, and whatever the player notices is told.</summary>
    private void Passes(double until)
    {
        string? was = battle.You.Place;
        battle.RunTo(until);
        Told(was);
    }

    private void Told(string? was)
    {
        IReadOnlyList<Noticed> all = battle.You.Noticed;
        if (noticed < all.Count) answer = null;
        for (; noticed < all.Count; noticed++) happenings.Add(new(0, all[noticed].At, "battle") { Who = "player", Why = all[noticed].Says });
        if (battle.You.Place is string place && place != was) moves?.Invoke(Stands, MathF.PI / 2);
    }

    /// <summary>The player does something, and it is kept for the save.</summary>
    private string? Do(string what, string? to = null)
    {
        string? was = battle.You.Place;
        Did one = new(battle.Now, what, to);
        if (Carry(one) is string why) return why;
        did.Add(one);
        Told(was);
        return null;
    }

    private string? Carry(Did one)
    {
        You you = battle.You;
        switch (one.What)
        {
            case "comes": you.Comes(one.To!); return null;
            case "walk": return you.Goes(one.To!);
            case "row": return you.FightsAlong(!you.Fights);
            case "deed": return you.Does(Enum.Parse<Deed>(one.To!));
            case "leave": you.Leaves(); return null;
            default: throw new JsonException($"Nobody can {one.What} in a battle.");
        }
    }

    private static string Word(string place) => place.Replace(' ', '-').Replace("the-", "", StringComparison.Ordinal);
    private static string Word(Deed deed) => deed.ToString().ToLowerInvariant();

    private string? Named(string? word) => word is null ? chosen : battle.You.Places.FirstOrDefault(one => Word(one.Name) == Word(word)).Name;

    private IEnumerable<string> PlacesToGo => battle.You.Places.Select(one => one.Name).Where(name => name != battle.You.Place);

    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.BattleChoose, new Asked("whither")), Key.Of(Scenes.Keys.BattleWalk, new Asked("walk")), Key.Of(Scenes.Keys.BattleRow, new Asked("row")),
        Key.Of(Scenes.Keys.BattleDeed, new Asked("deed")), Key.Of(Scenes.Keys.BattleAsk, new Asked("ask")), Key.Of(Scenes.Keys.BattlePass, new Asked("pass")),
    ];

    private Refusal? Over => battle.Won is not null ? new(RefusalKind.AgainstTheRules, "It is over.") : battle.You.Left ? new(RefusalKind.AgainstTheRules, "You have left.") : null;
    private static Refusal? No(string? why) => why is null ? null : new(RefusalKind.AgainstTheRules, why);

    public void Offer(Actions actions)
    {
        actions.Add(new("whither", "Choose where to walk next.", _ =>
        {
            List<string> all = [.. PlacesToGo];
            chosen = all[(all.IndexOf(chosen ?? "") + 1) % all.Count];
            came = $"You think of {chosen}.";
        }) { Refuses = _ => Over });
        actions.Add(new("walk", "Walk to a place of the battle, or to the one you have chosen.", asked => came = Do("walk", Named(asked.To)) ?? $"You set out for {battle.You.GoesTo}.")
        {
            On = ActsOn.AChoice,
            Choices = () => PlacesToGo.Select(Word),
            Refuses = asked => Over ?? (Named(asked.To) is not string to ? No("Choose where to first.") : to == battle.You.Place ? No("You are there already.") : battle.You.IsDown ? No("You are lying down, and can't.") : null),
        });
        actions.Add(new("row", "Take a place in the row where you are, or step out of it and watch.", _ => came = Do("row"))
        {
            Refuses = _ => Over ?? (battle.You.IsDown ? No("You are lying down, and can't.") : battle.You.Place is string at && battle.Ground.Has(at) ? null : No("There is no row here to stand in.")),
        });
        actions.Add(new("deed", "Do what one person can do where you are: strike down whoever leads, silence a gun, bring the powder, stop the runners, tell your leader what you saw, bring down the wall, carry out the wounded.",
            asked => came = Do("deed", Which(asked.To)!.Value.ToString()))
        {
            On = ActsOn.AChoice,
            Choices = () => Deeds.Select(Word),
            Refuses = asked => Over ?? (battle.You.Doing is not null ? new(RefusalKind.NotReady, "You are at something.") : Which(asked.To) is Deed deed ? No(battle.You.WhyNot(deed)) : No("There is nothing here that one person could turn.")),
        });
        actions.Add(new("ask", "Ask whoever stands beside you how it goes. They tell you what they believe.", _ => answer = came = battle.Asked()) { Refuses = _ => Over });
        actions.Add(new("pass", "Let time go by until you notice something, ten minutes at most, or so many minutes.", asked => Pass(asked.Much)) { Much = new("minutes", .1, 720), Refuses = _ => battle.Won is not null ? Over : null });
        actions.Add(new("battle", "Fight it again: even, weak or hopeless, with a number for how it falls out. Leave it. Or, when it is over, read what was so (story, with a number for which part).", Battles)
        {
            Plain = true,
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = static () => ["even", "weak", "hopeless", "leave", "story"],
            Much = new("number", 1, 1_000_000),
            Refuses = asked => asked.To switch
            {
                "leave" => Over,
                "story" when battle.Won is null => No("It isn't over. Nobody knows yet how it was."),
                _ => null,
            },
        });
    }

    public string? CameOf(string action) => action is "whither" or "walk" or "row" or "deed" or "ask" or "pass" or "battle" ? came : null;

    /// <summary>The deed that is meant, or the first that can be done here.</summary>
    private Deed? Which(string? word)
    {
        foreach (Deed deed in Deeds) if (word is null ? battle.You.WhyNot(deed) is null : Word(deed) == word) return deed;
        return null;
    }

    private void Pass(double? minutes)
    {
        double from = battle.Now;
        int had = battle.You.Noticed.Count;
        if (minutes is double much) Passes(from + much * 60);
        else
        {
            // Whatever comes at the same moment comes along.
            while (battle.NextAt is double next && next <= from + PassesAtMost && battle.You.Noticed.Count == had) Passes(next);
            if (battle.You.Noticed.Count == had) Passes(from + PassesAtMost);
        }
        answer = came = battle.You.Noticed.Count > had ? null : battle.You.Left ? "You hear it for a while yet." : $"{(battle.Now - from) / 60:0} minutes go by, and nothing happens near you.";
    }

    private void Battles(Asked asked)
    {
        switch (asked.To)
        {
            case "leave":
                Do("leave");
                came = null;
                break;
            case "story":
                string[] lines = battle.AsStory(volleys: false).Split('\n');
                int parts = (lines.Length + LinesInAPart - 1) / LinesInAPart, part = Math.Clamp((int)(asked.Much ?? 1), 1, parts);
                came = $"Part {part} of {parts}.\n{string.Join('\n', lines.Skip((part - 1) * LinesInAPart).Take(LinesInAPart))}";
                break;
            default:
                (odds, seed) = (Enum.Parse<BattleGround.Odds>(asked.To!, ignoreCase: true), (ulong)(asked.Much ?? seed + 1));
                battle = new(Lay(), seed);
                did.Clear();
                (noticed, chosen) = (0, null);
                Do("comes", "the camp");
                came = Tells();
                break;
        }
    }

    /// <summary>What somebody in the camp tells whoever comes, and what they guess of how it stands.</summary>
    private string Tells()
    {
        string many = odds switch { BattleGround.Odds.Even => "They say it could go either way.", BattleGround.Odds.Weak => "They are many more than we are, somebody says, and nobody answers.", _ => "Nobody here thinks that it can be won. They stay all the same." };
        return $"You come into the camp of {battle.Ground.Sides[0].Name}, early in the morning. {(field ? "Out there are a farm, a road and a mound, and nobody has them yet." : "In front is the bridge, and the Crown wants it. There is a ford further down, and thirty of the millers stand there.")} {many}";
    }

    public long Happened => happenings.Count;
    public void HappenedSince(long from, List<Happening> into) => happenings.Since(from, into);
    public string Say(Happening one) => $"{Crossroads.Battles.Battle.Hour(one.At)} {one.Why}";
    public string Said(double at) => Crossroads.Battles.Battle.Hour(at);

    public string Notice(Func<InputAction, string, string> key)
    {
        You you = battle.You;
        string where = you.Left ? "You have left" : you.IsDown ? "You lie in the camp" : you.Place is string at ? $"{You.AreAt(at)[..^1]}{(you.Fights ? ", in the row" : "")}" : $"On the way to {you.GoesTo}";
        string hurt = you.Hurt switch { 0 => "", 1 => ", hurt", _ => ", badly hurt" };
        string lines = string.Join('\n', you.Noticed.Skip(Math.Max(0, you.Noticed.Count - LinesOnThePage)).Select(one => $"{Hour(one.At)} {one.Says}"));
        string head = $"{(battle.Ground.Days > 1 ? $"Day {battle.Day}, " : "")}{Hour(battle.Now)}. {where}{hurt}.";
        if (you.Noticed.Count <= 1) lines = $"{Tells()}\n{lines}";
        if (battle.Won is int won) return $"{head}\n{lines}\n{Ends(won)}";
        if (you.Left) return $"{head}\n{lines}\n{key(Scenes.Keys.BattlePass, " lets time go by")}";
        if (answer is not null) lines += $"\n{answer}";
        string can = Which(null) is Deed deed && you.Doing is null ? key(Scenes.Keys.BattleDeed, $" {InWords(deed)}  ") : "";
        return $"{head}\n{lines}\n{key(Scenes.Keys.BattleChoose, " where to: ")}{(chosen == you.Place ? null : chosen) ?? "not chosen"}  {(chosen is null || chosen == you.Place ? "" : key(Scenes.Keys.BattleWalk, " walk there  "))}{(you.Place is string here && battle.Ground.Has(here) ? key(Scenes.Keys.BattleRow, you.Fights ? " step out of the row  " : " stand in the row  ") : "")}{can}{key(Scenes.Keys.BattleAsk, " ask  ")}{key(Scenes.Keys.BattlePass, " until something happens")}";
    }

    private static string InWords(Deed deed) => deed switch
    {
        Deed.Officer => "strike down whoever leads them", Deed.Gun => "spike the gun", Deed.Powder => "bring the powder", Deed.Runner => "wait for their runner", Deed.Tell => "tell what you saw",
        Deed.Wall => "bring the wall down", _ => "carry somebody out",
    };

    /// <summary>How it ended, and what else counts besides who has won.</summary>
    private string Ends(int won)
    {
        Left left = battle.After![0];
        You you = battle.You;
        int saw = battle.Units.Where(unit => you.Beside.Contains(unit.Name)).Sum(unit => unit.Company.Strength);
        return $"{(won == 0 ? "Your side has held." : won == 1 ? "Your side has lost it." : "Nobody has won.")} {left.Away} of {battle.BeganWith(0)} are left{(left.Taken > 0 ? $", and {left.Taken} were caught" : "")}. {left.Brought} of the badly hurt were brought in"
            + $"{(you.Brought > 0 ? $", {you.Brought} of them by you" : "")}. {(saw > 0 ? $"{saw} live who stood beside you." : "Nobody there would know you again.")} The developer menu tells what was so.";
    }

    public string Help(Func<InputAction, string, string> key) =>
        $"A battle in words. Nobody is drawn, and the page says what you see and hear where you are. {key(Scenes.Keys.BattleChoose, " chooses a place, ")}{key(Scenes.Keys.BattleWalk, " walks there, ")}{key(Scenes.Keys.BattleRow, " stands in the row or steps out, ")}{key(Scenes.Keys.BattleDeed, " does what one person can do there, ")}{key(Scenes.Keys.BattleAsk, " asks whoever is beside you, ")}{key(Scenes.Keys.BattlePass, " lets time go by until something happens.")}";

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("battle", "The battle", page =>
    {
        page.Says($"{Name(odds)}, number {seed}. {Hour(battle.Now)}.");
        page.Under("Fight it again");
        foreach (BattleGround.Odds one in Enum.GetValues<BattleGround.Odds>()) page.Button(Name(one), PageLines.Command("words.do", $"battle {one.ToString().ToLowerInvariant()}"), "It falls out differently each time.");
        page.Button("Leave it", PageLines.Command("words.do", "battle leave"), "It goes on without you.", battle.Won is not null ? "It is over." : battle.You.Left ? "You have left." : null);
        page.Under("What was so");
        if (battle.Won is null) page.Says("It isn't over. Nobody knows yet how it was.");
        else foreach (string line in battle.AsStory(volleys: false).Split('\n')) page.Says(line);
    })];

    private static string Name(BattleGround.Odds odds) => odds switch { BattleGround.Odds.Even => "Even sides", BattleGround.Odds.Weak => "Yours much weaker", _ => "Hopeless" };
    private static string Hour(double at) => Crossroads.Battles.Battle.Hour(at);

    public void Publish()
    {
        world.Draw(HereId, new Box(Stands - Beside + new Vector3(0, 1.35f, 0), new(.4f, .3f, .4f), Here) { Shines = true });
        world.Publish();
    }

    public void About(List<Thing> things)
    {
        foreach ((string name, Vector2 at) in battle.You.Places) things.Add(new(Word(name), ThingKind.Place, OnTable(at), new(.3f, 1.2f)));
    }

    public JsonObject? Observe() => new()
    {
        ["battle"] = field ? "field" : "bridge", ["odds"] = odds.ToString(), ["seed"] = seed, ["now"] = Math.Round(battle.Now, 3), ["place"] = battle.You.Place, ["inTheRow"] = battle.You.Fights, ["hurt"] = battle.You.Hurt,
        ["won"] = battle.Won, ["ours"] = battle.StrengthOf(0), ["theirs"] = battle.StrengthOf(1), ["noticed"] = battle.You.Noticed.Count, ["chosen"] = chosen, ["said"] = came,
    };

    public Func<Making, IScene> Kept() => From(Written(), field);
    public string Written() => JsonSerializer.Serialize(new BattleSave(field, odds, seed, battle.Now, did, chosen), AsJson.Whole);
    public string Everything() => $"{Observe()?.ToJsonString()} {Written()}";
    public void Dispose() => world.Dispose();
}
