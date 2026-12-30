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
using RustyWorlds.Holding;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Walking;

namespace Crossroads.Holding;

/// <summary>
/// A small room with a target post to try switching hands and held items on the real <see cref="Doing"/> and <see cref="Strikes"/>
/// timeline (#13170): blade, rifle (support hand + two-stage reload), two-handed staff, empty hand, off-hand lantern, guard,
/// and left-hand spells, with save/restore and an optional hidden-view toggle.
/// </summary>
internal sealed class HoldingScene : IScene
{
    private const float HalfSize = 5f, WallHeight = 3.2f, Thickness = .5f;
    private const string Changing = "changing hands", Acting = "acting", Priming = "priming";

    private static readonly Color
        Floor = new(.34f, .30f, .26f, 1),
        Wall = new(.52f, .54f, .50f, 1),
        Post = new(.55f, .34f, .22f, 1);

    private static readonly Box[] RoomBoxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
    ];

    private readonly BoxWorld world;
    private readonly WalkGrid grid;
    private readonly HoldingGame game;
    private DeveloperPage[]? pages;

    internal HoldingScene(Making making, HoldingSave? saved = null)
    {
        world = making.World(RoomBoxes, new Vector3(0, WallHeight - .5f, 0));
        game = new HoldingGame(making.Engine.Spatial, Session, saved);
        Ground = new WalkGround(game.Barriers);
        grid = world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
        making.Play.Takes(Changing, () => game.Hands.IsChanging, canAct: true);
        making.Play.Takes(Acting, () => game.PlayerDoing.IsActing, canAct: true);
        making.Play.Takes(Priming, () => game.Hands.IsWorking, canAct: true);
        making.Play.Takes("your guard", () => game.PlayerGuard.WantsTime, canAct: true);
    }

    internal static Func<Making, IScene> From(string text)
    {
        HoldingSave saved = JsonSerializer.Deserialize<HoldingSave>(text, AsJson.Whole)
            ?? throw new JsonException("The hands save was empty.");
        return making => new HoldingScene(making, saved);
    }

    internal HoldingGame Game => game;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet => HoldingGame.PlayerStart;
    public float PlayerYawDegrees => 0;
    public string Place => Scenes.Keys.HandsPlace;
    public string PlayersPlace => HoldingGame.PlaceName;
    public string PlaceAt(Vector3 feet) => HoldingGame.PlaceName;
    public StrikeLog? Blows => game.Strikes.Log;

    public void Look(Vector3 forward) => game.Look(forward);
    public void Step(float seconds, Vector3 playerFeet) => game.Step(seconds, playerFeet);

    public IReadOnlyList<Key> Keys { get; } =
    [
        Key.Of(Scenes.Keys.Strike, new Asked("strike")),
        Key.Of(Scenes.Keys.Guard, PlayerKey.While(new Asked("guard", "up"), new Asked("guard", "down"))),
        Key.Of(Scenes.Keys.CastBolt, new Asked("bolt")),
        Key.Of(Scenes.Keys.ReadyWard, new Asked("ward")),
        Key.Of(Scenes.Keys.Prime, new Asked("prime")),
        Key.Of(Scenes.Keys.NextHeld, new Asked("next-item")),
        Key.Of(Scenes.Keys.OffHand, new Asked("lantern")),
    ];

    public void Offer(Actions actions)
    {
        actions.Add(new("strike", "Strike, fire or punch with what is ready in your right hand.", _ => game.BeginStrike())
        {
            Takes = Acting,
            Refuses = _ => game.CanStrike(),
        });
        actions.Add(new("guard", "Raise or lower your right-hand guard. 'guard' is a tap, 'guard up' holds it until 'guard down'.", asked =>
        {
            if (asked.To == "up") game.SetGuard(true);
            else if (asked.To == "down") game.SetGuard(false);
            else
            {
                game.SetGuard(true);
                game.SetGuard(false);
            }
        })
        {
            On = ActsOn.AChoice,
            Choices = static () => ["up", "down"],
            Takes = "your guard",
        });
        actions.Add(new("bolt", "Cast a left-hand bolt.", _ => game.BeginBolt())
        {
            Takes = Acting,
            Refuses = _ => game.CanBolt(),
        });
        actions.Add(new("ward", "Make a left-hand ward ready, or put it away.", _ => game.ToggleWard())
        {
            Takes = Acting,
            Refuses = _ => game.CanWard(),
        });
        actions.Add(new("prime", "Prime (reload) the rifle in two stages, or pause priming.", _ => game.TogglePrime())
        {
            Takes = Priming,
            Refuses = _ => game.CanPrime(),
        });
        actions.Add(new("next-item", "Switch to the next prop in your right hand (blade, rifle, staff, empty).", _ => game.CycleRight())
        {
            Takes = Changing,
        });
        actions.Add(new("lantern", "Hold or put away the off-hand lantern in your left hand.", _ => game.ToggleLantern())
        {
            Takes = Changing,
        });
        actions.Add(new("equip", "Select a specific prop in your right hand: blade, rifle, staff, or empty.", asked =>
            game.SelectRight(asked.To == "empty" ? null : asked.To))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = static () => [HoldingGame.Blade, HoldingGame.Rifle, HoldingGame.Staff, "empty"],
            Takes = Changing,
            Refuses = asked => asked.To is not (HoldingGame.Blade or HoldingGame.Rifle or HoldingGame.Staff or "empty")
                ? new(RefusalKind.AgainstTheRules, $"Unknown item '{asked.To}'.")
                : null,
        });
        actions.Add(new("sheathe", "Stow or draw your right hand.", _ => game.ToggleStow())
        {
            Takes = Changing,
        });
        actions.Add(new("hide-hands", "Hide or show the first-person viewmodel.", _ => game.HideView = !game.HideView));
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("hands", "Hands and held items", page =>
    {
        HeldSample right = game.Hands.Sample(RustyWorlds.Actors.Hands.Right, game.PlayerDoing);
        HeldSample left = game.Hands.Sample(RustyWorlds.Actors.Hands.Left, game.PlayerDoing);
        page.Under("Right hand");
        page.Choice("Held prop", right.Requested ?? "empty",
            new[] { HoldingGame.Blade, HoldingGame.Rifle, HoldingGame.Staff, "empty" }
                .Select(name => (name, PageLines.Command("words.do", $"equip {name}"))));
        page.Switch("Stowed", right.IsStowed, "words.do sheathe", "words.do sheathe");
        page.Switch("Hide first-person view", game.HideView, "words.do hide-hands", "words.do hide-hands");
        page.Says($"Shown: {right.Shown ?? "empty"} · Phase: {right.Phase} · Lowered: {right.Lowered:0.00} · Support: {right.Support} ({right.SupportShare:0.00})");
        page.Under("Left hand");
        page.Switch("Off-hand lantern", left.Requested == HoldingGame.Lantern, "words.do lantern", "words.do lantern");
        page.Says($"Shown: {left.Shown ?? "empty"} · Phase: {left.Phase} · Yielded: {left.IsYielded}");
        page.Under("Rifle prime (two-stage)");
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"Loaded: {game.RifleLoaded} · Reserve: {game.ReserveRounds} · Progress: {game.ReloadProgress * 100:0}% · Spends: {game.TotalSpends} · Hits: {game.TotalHits}"));
    })];

    public void Publish()
    {
        // Training target post.
        Vector3 post = game.Roster.StandingOf(game.Target).Feet;
        world.Draw(1, new Box(post + new Vector3(0, .85f, 0), new(.42f, 1.7f, .42f), Post), Quaternion.Identity);
        // Optional first-person viewmodel adapter (read-only).
        HoldingView.Draw(world, game.Hands, game.PlayerDoing, game.ReloadProgress, game.HideView);
        world.Publish();
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        HeldSample right = game.Hands.Sample(RustyWorlds.Actors.Hands.Right, game.PlayerDoing);
        HeldSample left = game.Hands.Sample(RustyWorlds.Actors.Hands.Left, game.PlayerDoing);
        string shown = right.Shown ?? "empty";
        string req = right.Requested ?? "empty";
        string prime = game.Hands.IsWorking ? $" · priming {game.ReloadProgress * 100:0}%"
            : game.ReloadPaused ? $" · prime paused {game.ReloadProgress * 100:0}%"
            : right.Shown == HoldingGame.Rifle ? (game.RifleLoaded ? " · loaded" : " · empty") : "";
        return $"Right: {shown}" + (shown != req ? $" -> {req}" : "") + $" ({right.Phase}{prime})"
            + (left.Shown is not null ? $" · Left: {left.Shown} ({left.Phase})" : "")
            + $"\n{key(Scenes.Keys.Strike, "use")} · {key(Scenes.Keys.NextHeld, "switch")} · {key(Scenes.Keys.Prime, "prime")} · {key(Scenes.Keys.CastBolt, "left bolt")} · {key(Scenes.Keys.ReadyWard, "left ward")} · {key(Scenes.Keys.OffHand, "lantern")}";
    }

    public JsonObject? Observe()
    {
        HeldSample right = game.Hands.Sample(RustyWorlds.Actors.Hands.Right, game.PlayerDoing);
        HeldSample left = game.Hands.Sample(RustyWorlds.Actors.Hands.Left, game.PlayerDoing);
        int spriteFrame = HeldTimeline.SpriteFrame(game.PlayerDoing, RustyWorlds.Actors.Hands.Right, frameCount: 5, contactFrame: 2);
        return new JsonObject
        {
            ["right"] = new JsonObject
            {
                ["requested"] = right.Requested ?? "empty",
                ["shown"] = right.Shown ?? "empty",
                ["ready"] = right.Ready ?? "none",
                ["phase"] = right.Phase.ToString(),
                ["lowered"] = Math.Round(right.Lowered, 4),
                ["regrip"] = Math.Round(right.Regrip, 4),
                ["visible"] = right.Visible,
                ["stowed"] = right.IsStowed,
                ["support"] = right.Support.ToString(),
                ["supportShare"] = Math.Round(right.SupportShare, 4),
                ["doing"] = game.PlayerDoing.Of(RustyWorlds.Actors.Hands.Right).Is.ToString(),
                ["spriteFrame"] = spriteFrame,
            },
            ["left"] = new JsonObject
            {
                ["requested"] = left.Requested ?? "empty",
                ["shown"] = left.Shown ?? "empty",
                ["ready"] = left.Ready ?? "none",
                ["phase"] = left.Phase.ToString(),
                ["lowered"] = Math.Round(left.Lowered, 4),
                ["yielded"] = left.IsYielded,
                ["doing"] = game.PlayerDoing.Of(RustyWorlds.Actors.Hands.Left).Is.ToString(),
                ["readySpell"] = game.PlayerDoing.Of(RustyWorlds.Actors.Hands.Left).Ready?.Name,
            },
            ["rifleLoaded"] = game.RifleLoaded,
            ["reserveRounds"] = game.ReserveRounds,
            ["reloadProgress"] = Math.Round(game.ReloadProgress, 4),
            ["reloadPaused"] = game.ReloadPaused,
            ["totalSpends"] = game.TotalSpends,
            ["totalHits"] = game.TotalHits,
            ["lastContactAt"] = Math.Round(game.LastContactAt, 4),
            ["swaps"] = game.Swaps,
            ["isChanging"] = game.Hands.IsChanging,
            ["hideView"] = game.HideView,
        };
    }

    public Func<Making, IScene> Kept() => From(Written()!);

    public string? Written() => JsonSerializer.Serialize(game.Save(), AsJson.Whole);

    public void About(List<Thing> things)
    {
        Vector3 post = game.Roster.StandingOf(game.Target).Feet;
        things.Add(new Thing("post", ThingKind.Someone, post, new(.3f, 1.75f)));
    }

    public void Dispose() => world.Dispose();
}
