using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Flying;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>The pages of the developer menu that any game can have. Each is for commands that the game has registered already.</summary>
public static class EveryGamesPages
{
    /// <summary>The speeds to choose from.</summary>
    private static readonly double[] speeds = [0, .25, 1, 3, 10, 60];

    /// <summary>How many things with a name are listed at once. All the others are found by typing.</summary>
    private const int Near = 40;

    /// <summary>How many slow moments are listed.</summary>
    private const int Most = 20;

    /// <summary>What there is to begin: a list to click.</summary>
    /// <param name="all">Every scene or start, with what it is.</param>
    /// <param name="now">Which one is playing.</param>
    /// <param name="start">The command that begins one.</param>
    /// <param name="again">The command that begins the one now playing again.</param>
    /// <param name="first">What stands at the top of the page before the list, such as a panel of what holds right now.</param>
    public static DeveloperPage Starts(IEnumerable<(string Name, string Says)> all, Func<string> now, Func<string, string> start, string again, Action<PageLines>? first = null) => new("scenes", "Scenes", page =>
    {
        string plays = now();
        first?.Invoke(page);
        page.Button($"Start {plays} again", again);
        foreach ((string name, string says) in all) page.Row(name, says, name == plays, [("Start", start(name))]);
    });

    /// <summary>How fast the world goes (<see cref="PaceDebugModule"/>). The last one adds what the game has of its own about time, such as whether its world waits for the player.</summary>
    public static DeveloperPage Time(Pace pace, Func<PlayTime> play, Action<PageLines>? also = null) => new("time", "Time", page =>
    {
        page.Says(pace.Says(play()));
        page.Choice("Speed", Speed(pace.Speed), speeds.Select(speed => (Speed(speed), PageLines.Command("time.speed", speed))));
        page.Under("Stop, but for");
        page.Button("One step", "time.step 1");
        page.Button("A tenth of a second", "time.step 6");
        page.Button("A second", "time.step 60");
        also?.Invoke(page);
    });

    /// <summary>What can be drawn over the game (<see cref="OverlaysDebugModule"/>).</summary>
    public static DeveloperPage OverlaysOf(Overlays overlays) => new("overlays", "Overlays", page =>
    {
        if (overlays.Here.Count == 0) page.Says("There are no overlays here.");
        foreach (IOverlay one in overlays.Here) page.Switch(one.Name, overlays.On.Contains(one.Name), $"overlays.on {one.Name}", $"overlays.off {one.Name}", one.Shows);
        page.Button("None", $"overlays.off {Overlays.All}", "Switches all of them off.", overlays.On.Count == 0 ? "None is on." : null);
        // Of these only the Engine knows whether they are drawn.
        page.Under("What bodies collide with");
        page.Button("Draw within 12 m", "engine.inspect.overlay show collision 12", "The Engine draws the walls, floors and bodies it has for collision.");
        page.Button("Don't", "engine.inspect.overlay hide collision");
    });

    /// <summary>Everybody, with what they are doing (<see cref="InspectDebugModule"/>). They stand in the order of their names, so that a row doesn't move away from under the mouse when they do. In a game with <see cref="JumpDebugModule"/> one can go to them, and bring them.</summary>
    /// <param name="inspector">Who answers where the player is now.</param>
    /// <param name="jumps">Whether the game has <see cref="JumpDebugModule"/>.</param>
    /// <param name="views">Whether it has <see cref="FollowDebugModule"/>, and to follow somebody is to have the view stay behind them.</param>
    public static DeveloperPage People(Func<Inspector?> inspector, bool jumps = true, bool views = false) => new("people", "People", page =>
    {
        if (inspector() is not Inspector one)
        {
            page.Says("There is nobody here to ask about.");
            return;
        }
        ActorId player = one.Player;
        page.Button("Whoever is ahead", $"people.inspect {Inspector.Ahead}", "Tells everything about whoever you look at.");
        page.Button("Whoever is nearest", $"people.inspect {Inspector.Nearest}");
        if (views) page.Button("Follow nobody", "follow.let-go", "Looks with your own eyes again.");
        else page.Button("Follow nobody", "people.follow off", "Keeps nobody's decisions any more.");
        Inspected[] all = [.. one.Everybody.Select(one.Of).OrderBy(of => of.Name(of.Who), StringComparer.OrdinalIgnoreCase)];
        foreach (bool here in (bool[])[true, false])
        {
            Inspected[] some = [.. all.Where(of => of.Actor is not null == here)];
            if (some.Length == 0) continue;
            page.Under(here ? "Here" : "Away");
            foreach (Inspected of in some)
            {
                string name = of.Name(of.Who);
                bool isPlayer = of.Who == player;
                page.Row(name, string.Join("; ", of.Lines.Where(line => line.About is About.Where or About.Does).Select(line => line.Line)), isPlayer,
                [
                    ("Inspect", PageLines.Command("people.inspect", name)), .. views && (isPlayer || !here) ? ((string, string)[])[] : [("Follow", PageLines.Command(views ? "follow.behind" : "people.follow", name))],
                    .. jumps && !isPlayer ? ((string, string)[])[("Go to", PageLines.Command("jump.to", name)), ("Bring", PageLines.Command("jump.bring", name))] : [],
                ]);
            }
        }
    });

    /// <summary>Whom the view stays behind, what they decide, and everybody it could stay behind instead (<see cref="FollowDebugModule"/>).</summary>
    public static DeveloperPage Follow(Following following) => new("follow", "Follow", page =>
    {
        if (following.Here is not IFollowed all)
        {
            page.Says("There is nobody here to follow.");
            return;
        }
        page.Button("Whoever is ahead", $"follow.behind {Inspector.Ahead}", "Whoever you look at with your own eyes.");
        page.Button("Whoever is nearest", $"follow.behind {Inspector.Nearest}");
        page.Button("Let go", "follow.let-go", "Looks with your own eyes again.", following.IsOn ? null : "Nobody is followed.");
        if (following.IsOn)
        {
            page.Slider("How far off", $"follow.far {PageLines.Value}", Math.Round(following.View.Far, 1), 1.5, 40, .5, "m");
            page.Button("Turn left", "follow.turn 45", "Round them. In the game the mouse does it, and the wheel goes nearer and further off.");
            page.Button("Turn right", "follow.turn -45");
            page.Button("The other side", "follow.turn 180");
            page.Says(following.Everything);
        }
        page.Under("Everybody here");
        foreach ((_, string name) in all.Everybody.OrderBy(one => one.Name, StringComparer.OrdinalIgnoreCase))
            page.Row(name, "", name == following.Name, [("Follow", PageLines.Command("follow.behind", name))]);
    });

    /// <summary>Where one can jump (<see cref="JumpDebugModule"/>), and the view that flies without the player (<see cref="FlyingDebugModule"/>) in a game that has one.</summary>
    public static DeveloperPage JumpingAbout(Func<Jumps> jumps, FlyingView? view = null) => new("jump", "Jump", page =>
    {
        page.Says(jumps().Where());
        page.Ask("Go to", $"jump.to {PageLines.Value}", "The name of a person, a door or a thing.");
        page.Ask("Find", $"jump.find {PageLines.Value}", "A part of a name.");
        page.Ask("Stand at", $"jump.at {PageLines.Value}", "x, y and z, such as 4 0 -12.", numbers: true);
        page.Button("On by 2 m", "jump.on 2", "Through whatever is in between.");
        page.Button("On by 10 m", "jump.on 10", "Through whatever is in between.");
        page.Ask("Until the hour", $"jump.hour {PageLines.Value}", "From 0 to 24. The time passes by the game's own rules.", numbers: true);
        if (view is not null)
        {
            page.Switch("The view flies without you", view.IsUp, "fly.up", "fly.back", "Click into the game to steer it.");
            page.Button("Set me down under it", "fly.set-down", "", view.IsUp ? null : "It isn't flying.");
        }
        // Of several with one name a jump goes to the first, so they are listed once.
        (string Name, float Off)[] near = [.. jumps().Near(Near).DistinctBy(one => one.Name)];
        if (near.Length > 0) page.Under("Near you");
        foreach ((string name, float off) in near.OrderBy(one => one.Name, StringComparer.OrdinalIgnoreCase))
            page.Row(name, string.Create(CultureInfo.InvariantCulture, $"{off:0} m"), false, [("Go to", PageLines.Command("jump.to", name))]);
    });

    /// <summary>The weather where the player is (<see cref="JumpDebugModule.Weather"/>), for places that have any (<see cref="IJumpRules.Weathers"/>).</summary>
    /// <param name="jumps">What there is to choose from, and which it is now.</param>
    /// <param name="says">How the weather is and what comes, in the game's words.</param>
    public static DeveloperPage Weather(Func<Jumps> jumps, Func<string>? says = null) => new("weather", "Weather", page =>
    {
        Jumps here = jumps();
        if (here.Weathers.Count == 0)
        {
            page.Says("There is no weather here.");
            return;
        }
        if (says?.Invoke() is { Length: > 0 } so) page.Says(so);
        page.Choice("Have it be", here.WeatherNow, here.Weathers.Select(kind => (kind, PageLines.Command("jump.weather", kind))));
        page.Says("It counts at once, and the sky follows within a second or so. What would have come by itself in that time doesn't come any more, until you begin again.");
    });

    /// <summary>What made the game slow, and which part of it (<see cref="SlowDebugModule"/>). The last one adds what the game has of its own.</summary>
    public static DeveloperPage Slow(Timings timings, Action<PageLines>? also = null) => new("slow", "Slow moments", page =>
    {
        page.Switch("Time the parts of every update", timings.IsOn, "slow.on", "slow.off", $"It keeps the slowest moments of the last {Timings.Minutes} minutes. Drawing goes on beside the update, and is in the tab Drawing.");
        page.Says(SlowDebugModule.Says(timings));
        page.Button("Forget them all", "slow.forget", "Begins anew, to look at what comes next by itself.", timings.Updates == 0 ? "There is nothing yet." : null);
        also?.Invoke(page);
        IReadOnlyList<SlowMoment> slowest = timings.Slowest();
        if (slowest.Count > 0) page.Under("The slowest moments");
        foreach (SlowMoment one in slowest.Take(Most)) page.Row(SlowDebugModule.Title(one), SlowDebugModule.About(one), false, [("Open", PageLines.Command("slow.show", one.Number))]);
        IReadOnlyList<UsualPart> parts = timings.Parts();
        if (parts.Count > 0) page.Under("What each part takes");
        foreach (UsualPart part in parts) page.Row(SlowDebugModule.Path(part.Path), SlowDebugModule.About(part), false);
    });

    /// <summary>The last blows and shots, with why those missed that did (<see cref="BlowsDebugModule"/>).</summary>
    /// <param name="log">Where they are kept where the player is now, or null where nobody strikes.</param>
    public static DeveloperPage Blows(Func<StrikeLog?> log) => new("blows", "Blows", page =>
    {
        if (log() is not StrikeLog one)
        {
            page.Says("Nobody strikes here.");
            return;
        }
        page.Switch("Say why blows miss", one.IsOn, $"overlays.on {BlowsOverlay.Called}", $"overlays.off {BlowsOverlay.Called}", "Draws the last few that missed where it happened, and keeps the list below.");
        if (!one.IsOn) return;
        page.Under(one.Last.Count == 0 ? "Nobody has struck yet" : "The last ones");
        foreach (LoggedStrike blow in one.Last.Reverse()) page.Row($"{blow.Number}. {blow.Who}", $"{blow.Says} ({BlowsDebugModule.Ago(one, blow)})", false);
    });

    /// <summary>Who got stuck in a crowd and went on by themselves (<see cref="StuckDebugModule"/>).</summary>
    /// <param name="crowd">The crowd where the player is now, or null where nobody walks in one.</param>
    public static DeveloperPage Stuck(Func<WalkCrowd?> crowd) => new("stuck", "Stuck", page =>
    {
        if (crowd() is not WalkCrowd one)
        {
            page.Says("Nobody walks in a crowd here.");
            return;
        }
        page.Says(StuckDebugModule.Says(one));
        foreach (CrowdStuck time in one.LastStuck()) page.Row($"{time.Walker}", StuckDebugModule.About(time), false);
    });

    private static string Speed(double speed) => speed switch
    {
        0 => "Stands still", .25 => "A quarter", 1 => "Its own pace", _ => string.Create(CultureInfo.InvariantCulture, $"{speed:0.##} ×"),
    };
}
