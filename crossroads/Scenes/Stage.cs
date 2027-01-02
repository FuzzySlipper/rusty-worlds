using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crossroads.Cubes;
using Crossroads.Player;
using Crossroads.Saving;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Conversing;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Loading;
using RustyWorlds.Maps;
using RustyWorlds.Moving;
using RustyWorlds.Reading;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Pressing;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>
/// The scene now playing, the player in it, and whether its world goes on. The window, a program without one and the tests all
/// start scenes and let their time pass here.
/// </summary>
internal sealed class Stage : ITypedGame, IFlownOver, IDisposable
{
    private static readonly Part loading = new("loading ground"), saving = new("saving"), walking = new("the player"), everyone = new("the scene"), dawdling = new("something slow on purpose");

    private readonly IEngineContext engine;
    private readonly PlayerTuning tuning;
    private readonly FpsInput input;
    // Crossroads opts into stick aiming help by default (PointingFor.Stick); Worlds' StickTuning default is off.
    private readonly StickControl stick = new(new StickTuning { AssistEnabled = true });
    private FpsInputFrame held;

    // A way the player was asked to hold, and for how much longer.
    private (Vector2 Way, double Left)? holding;

    // A walk they were asked to go on, made only once somebody asks for one, and whether they wait for something to happen.
    private Going? going;
    private WalkGrid? goingGrid;
    private bool listens;

    // What the use key couldn't do last, and what they pointed at then.
    private (Refusal Why, string? At)? refusedAt;

    // What was open when the keys were last handed over, by its name, and whether the view flew.
    private string? opened;
    private bool flew;

    // Whether something kept the player from acting at the last look, such as that they are down.
    private bool kept;

    // Which way they will look who are about to stand under the view.
    private LookState? comesDown;

    // Who has the keys beside what the player has open, such as the console.
    private string? keysOf;

    // What there is to say of what was asked for last, beside what happened.
    private string? outcome, asked;
    private IReadOnlyList<Offer>? offered;

    /// <param name="engine">The Engine.</param>
    /// <param name="tuning">How the player moves.</param>
    /// <param name="first">The scene to begin with.</param>
    /// <param name="saves">Where saved games are kept, or null for only as long as this lasts.</param>
    /// <param name="drawn">What the Engine says of how much it has drawn, or null for the Engine's own word.</param>
    /// <param name="looks">How things with a model of small cubes are drawn, or null for boxes, as where nothing is drawn at all.</param>
    internal Stage(IEngineContext engine, PlayerTuning tuning, string first, ISaveStore? saves = null, Func<ResourcePreparationReadout>? drawn = null, DrawnAs? looks = null)
    {
        this.engine = engine;
        Drawn = looks ?? new(Way.Boxes);
        picture = new(drawn ?? (() => engine.Graphics.ReadResourcePreparation()), stands => Warns?.Invoke(stands.InWords(Name), stands.Is == Standstill.Began))
        {
            Words = seconds => $"The picture has been standing still for {seconds} seconds. It can come back after some minutes, and then you are there. If it doesn't, start Crossroads again. If you go on now, you may see where you were before.",
        };
        this.tuning = tuning;
        // They are the player's and not a scene's, so they stay as they are from one to the next.
        input = new FpsInput(engine, PlayerBody.Reads(tuning, Scenes.Keys.Afoot), Scenes.Keys.All);
        View = new FlyingView(this);
        now = Make(first, MakerOf(first), waits: false);
        now.IsSeen(true);
        Belong();
        BeginView();
        Saves = new Saves(this, saves ?? new InMemory());
    }

    /// <summary>Opens the lower-left text log and command line, such as from the command ring on a controller.</summary>
    internal Action? OpenLog { get; set; }

    /// <summary>Scrolls the lower-left text log by so many lines (negative = older, positive = newer).</summary>
    internal Action<int>? ScrollLog { get; set; }

    /// <summary>The player's keys and buttons, and what they have done with them.</summary>
    internal PlayerControls Controls => input.Controls;
    internal StickControl Stick => stick;
    internal bool FineAim { get; set; }
    internal IEnumerable<(InputAction Action, Asked Asked)> WalkingKeys => Scenes.Keys.Ways(input);
    internal InputAction? SprintKey => input.Sprint;

    internal string Name => now.Name;
    internal IScene Scene => now.Scene;
    internal PlayerBody Player => now.Player;

    /// <summary>Whether time passes here now, and because of what. Whether the world waits stays chosen from scene to scene.</summary>
    internal PlayTime Play => now.Play;

    /// <summary>The line for a player who is walking, among what takes time.</summary>
    internal const string Walking = "walking";

    /// <summary>The saved games, and when it saves by itself.</summary>
    internal Saves Saves { get; }

    /// <summary>Whether a developer has changed this game in a way that play couldn't. It doesn't save itself then.</summary>
    internal Meddling Meddling { get; } = new();

    /// <summary>For how many milliseconds something is to keep the next step of the world, so that a developer can see how that is found (<see cref="Timings"/>).</summary>
    internal double Dawdles { get; set; }

    /// <summary>How things with a model of small cubes are drawn, in this scene and in every one after it.</summary>
    internal DrawnAs Drawn { get; }

    /// <summary>How fast a developer has the world go.</summary>
    internal Pace Pace => field ??= new(Meddling);

    /// <summary>What the player can see and hear. It looks only when something is asked for by name, or someone reads.</summary>
    internal Sight Sight => now.Sight;

    /// <summary>The view that flies about without the player, for looking a place over. While it does, the keys are its own, and the player stands still.</summary>
    internal FlyingView View { get; }

    /// <summary>Whoever a developer follows with it. The product gives it, for it draws the way they are on too.</summary>
    internal Following? Following { get; set; }

    /// <summary>Everything the player can do here, and the keys that ask for it.</summary>
    internal Actions Actions => now.Actions;
    internal Key[] Keys => now.Keys;

    /// <summary>What is held and what was pressed a moment too early, from a finger to the list.</summary>
    internal Presses Presses => now.Presses;

    /// <summary>What lies on the number keys, or null in a scene that has no hotbar.</summary>
    internal Hotbar? Hotbar => Quick?.Bar;

    /// <summary>The ring of commands, and what fills that and the hotbar, or null in a scene that has no hotbar.</summary>
    internal Quick? Quick => now.Quick;

    /// <summary>The map the player can open and the compass, or null in a scene that has neither.</summary>
    internal MapView? Map => now.Map;
    internal Compass? Compass => now.Compass;

    /// <summary>The map as time has it (<see cref="BehindMap"/>), and as the player is told what has the keys. The action opens it, or puts it away.</summary>
    internal const string TheMap = "your map", MapAction = "open-map";

    /// <summary>The journal in the player's hands, or null in a scene without one.</summary>
    internal Notebook? Notebook => now.Notebook;

    /// <summary>The open conversation screen, or null in a scene that has none.</summary>
    internal Talking? Talking => now.Talking;

    /// <summary>What the player has open that has all the keys, by its name, the one on top, or null.</summary>
    internal string? Opened => Notebook is { IsOpen: true } ? Notebook.TheJournal : Map is { IsOpen: true } ? TheMap : Quick?.Name ?? (Talking is { IsOpen: true } ? Talking.TheTalking : Hands is { IsOpen: true } ? Hands.Looking : null);

    /// <summary>
    /// Takes one step back on whatever is open on top, or closes it. True when something open handled it, and false when nothing is open
    /// so that Escape can open the Engine's options menu.
    /// </summary>
    internal bool Back()
    {
        if (Loading is { IsOpen: true }) return false;
        if (Notebook is { IsOpen: true } notebook) notebook.View.Back();
        else if (Map is { IsOpen: true } map) map.Back();
        else if (Quick is { Fills.IsOpen: true } fills) fills.Fills.Back();
        else if (Quick is { Commands.IsOpen: true } commands) commands.Commands.Back();
        else if (Talking is { IsOpen: true } talk) talk.View.Back();
        else if (Hands is { Key.Showing: not null }) Hands.Key.Close();
        else if (Hands is { Search.IsOpen: true }) Hands.Search.Back();
        else if (!Scene.Back()) return false;
        PanelActed++;
        (outcome, asked, Refused) = (null, null, null);
        HandOver();
        return true;
    }

    /// <summary>What the player uses things with, or null in a scene that has nothing to use.</summary>
    internal Hands? Hands => now.Hands;

    /// <summary>Why what was last asked for wasn't done, or null if it was.</summary>
    internal Refusal? Refused { get; private set; }

    /// <summary>Monotonic count of direct player inputs inside an open panel, so panel callouts/failures clear on the next panel action without clearing on housekeeping acks or automatic slot shifts.</summary>
    internal int PanelActed { get; private set; }

    /// <summary>How long the world has gone on since the scene began, in seconds of play.</summary>
    internal double Played { get; private set; }

    /// <summary>Whoever plays by typing, or null. Only for them does the player look about at every step.</summary>
    internal Typist? Typist { get; set; }

    /// <summary>Whether the player has paused. Time can still be let pass by hand.</summary>
    internal bool Paused { get; set; }

    /// <summary>How much the player is helped with pointing, or null for as much as the device they use gets.</summary>
    internal PointingTuning? Help { get; set; }

    /// <summary>Leaves the scene now playing and starts this one as it always starts.</summary>
    /// <param name="shows">Whether the loading screen comes first (<see cref="Loading"/>), or it is done when this comes back.</param>
    internal void Start(string name, bool shows = false) =>
        // Asked first, so a wrong name leaves the scene now playing alone.
        Go(name, MakerOf(name), name == Name ? $"The {name} begins again" : $"To the {name}", shows, () => Played = 0);

    /// <summary>Saves the scene and goes on from that save alone, as after leaving the game and coming back.</summary>
    internal void Reload(bool shows = false)
    {
        Func<Making, IScene> kept = Scene.Kept() ?? throw new InvalidOperationException($"The {Name} has no save.");
        SightState seen = Sight.Read();
        // Whatever goes on in this moment that the scene doesn't keep in its save is named for whoever goes on from it.
        List<string> lost = [.. Play.UnderWay];
        lost.RemoveAll(Scene.Keeps);
        Go(Name, kept, "Back to the save", shows, () =>
        {
            Sight.Restore(seen);
            outcome = $"You go on from the save. {(lost.Count == 0 ? "Nothing that you know of was under way" : $"This was under way, and is lost: {string.Join(", ", lost)}")}.";
        }, same: true);
    }

    /// <summary>Leaves the scene now playing and goes on from a saved game. One that can't be read leaves it alone.</summary>
    private void Load(string slot)
    {
        SavedGame game = Saves.In(slot)!;
        Func<Making, IScene> make;
        try
        {
            make = SceneList.From(game.Scene, game.Text);
        }
        catch (JsonException)
        {
            outcome = $"{slot} is damaged, or from another version of Crossroads. You stay where you are.";
            return;
        }
        Go(game.Scene, make, "Back to a saved game", shows: true, () =>
        {
            Sight.Restore(game.Seen);
            Played = game.Played;
            outcome = $"You go on from {game.InWords}.";
        });
    }

    /// <summary>
    /// What the player reads between two scenes. Null where nobody looks, as in a game in words alone, and then every scene is there as soon as
    /// it was asked for.
    /// </summary>
    internal LoadingScreen? Loading { get; init; }

    /// <summary>Whether it runs on a page in the browser (<c>rusty build --web</c>), where a person presses what is a tool's command elsewhere.</summary>
    internal bool OnAPage { get; init; } = OperatingSystem.IsBrowser();

    /// <summary>For trying it out: the step at which the next way into a scene fails, and whether every step takes long enough to read what it says.</summary>
    internal string? FailsAt { get; set; }
    internal bool LoadsSlowly { get; set; }
    internal const string FailsMaking = "fails-making", FailsOnGround = "fails-ground", FailsArriving = "fails-arriving";
    private const int SlowFor = 60;

    // The scene the player is in, and the one that is on its way in once it is made.
    private Set now;
    private Set? coming;

    // Until it is drawn. The page then keeps its cover up until the player sees that picture.
    private readonly FirstPicture picture;

    // How long the update is that the loading screen has to itself.
    private double passes;

    /// <summary>Told when the Engine has stopped getting on with the scene they come to, and with false when that is over. It is a fault, and nobody should miss it.</summary>
    internal Action<string, bool>? Warns { get; set; }

    /// <summary>Shows another scene, at once or by way of the loading screen. The one now playing is left only when the other stands, and not at all if that fails.</summary>
    /// <param name="then">What there is to say and to put back once the player is in it.</param>
    /// <param name="same">Whether the same game goes on in it, with whatever a developer has done to it.</param>
    private void Go(string name, Func<Making, IScene> make, string title, bool shows, Action then, bool same = false)
    {
        GiveUp();
        bool waits = Play.Waits;
        Scene.GoesOnIn();
        if (!shows || Loading is null)
        {
            Enter(Make(name, make, waits), then, same);
            return;
        }
        // Nothing that is held goes on, and no key does anything until they are there.
        CallOff();
        Hands?.LetGo();
        Talking?.LetGo();
        Talking?.View.Close();
        Quick?.LetGo();
        Map?.LetGo();
        Notebook?.LetGo();
        Loading.Open(title,
        [
            Step(FailsMaking, "It is made ready", () => coming = Make(name, make, waits)),
            Step(FailsOnGround, "The ground is loading", () => { }, () =>
            {
                coming!.Scene.Meanwhile();
                // An island loads only what somebody draws.
                coming.Scene.Publish();
                return coming.Scene.Loads;
            }),
            Step(null, "You arrive", () =>
            {
                Set next = coming!;
                coming = null;
                Enter(next, then, same);
            }),
            // Until then the picture is still that of the scene they came from.
            Step(null, "The first picture is drawn", picture.Begin, () => picture.Waits(passes), () => picture.Trouble),
        ], failure =>
        {
            GiveUp();
            // Nobody can do anything about most of it, but whoever reports it should have the words.
            Refused = new(RefusalKind.Changed, $"That came to nothing, and you are still in the {Name}. {failure.Why.Message}");
            (outcome, offered, asked) = (Refused.Why, null, null);
            Belong();
        });
        Belong();

        LoadingStep Step(string? fails, string says, Action does, Func<bool>? loads = null, Func<string?>? trouble = null)
        {
            int left = LoadsSlowly ? SlowFor : 0;
            return new(says, () =>
            {
                does();
                Fail(fails);
            }, () => loads?.Invoke() == true ? LoadingShare.Unknown with { Trouble = trouble?.Invoke() } : left-- > 0 ? LoadingShare.Of(1 - (double)left / SlowFor) : LoadingShare.Over);
        }
    }

    private void Fail(string? at)
    {
        if (at is null || at != FailsAt) return;
        // Once is enough, or nobody would come out of here again.
        FailsAt = null;
        throw new InvalidOperationException("It was made to fail, to try this out.");
    }

    /// <summary>Whatever was on its way in isn't wanted any more.</summary>
    private void GiveUp()
    {
        picture.Leave();
        Loading?.Close();
        coming?.Dispose();
        coming = null;
    }

    /// <summary>
    /// One update of the loading screen. True when it was one, and then the update has nothing else to do: no key means anything, nothing is
    /// saved and no time passes. What the player pressed meanwhile is over with it. Only when it says that it doesn't get on, the key for things and
    /// the page go on without it.
    /// </summary>
    /// <param name="meanwhile">What the player pressed.</param>
    /// <param name="seconds">How long it is since the last update by the clock on the wall.</param>
    internal bool Loads(ReadOnlySpan<ProductInputEvent> meanwhile, double seconds)
    {
        if (Loading is not { IsOpen: true }) return false;
        passes = seconds;
        bool stood = Loading.Facts!.Trouble is not null, loads = Loading.Update();
        if (loads)
        {
            input.Consume(meanwhile, 0);
            foreach (ActionEvent one in Controls.Happened) if (one is { Edge: ActionEdge.Pressed } && one.Action == Scenes.Keys.Use) GoOn();
            foreach (ref readonly ProductInputEvent one in meanwhile) if (LoadingPage.Asks(one)) GoOn();
        }
        if (!loads || stood != Loading.Facts?.Trouble is not null) Belong();
        return loads;
    }

    /// <summary>They go on without the picture, when the screen says that it doesn't come.</summary>
    private bool GoOn()
    {
        if (Loading?.GoOn() != true) return false;
        picture.Leave();
        return true;
    }

    /// <summary>Has the player in this scene from here on. If that fails, they are in the one before as if nothing had been.</summary>
    private void Enter(Set next, Action then, bool same)
    {
        Set was = now;
        (double played, bool paused, Autosave saves) = (Played, Paused, Saves.Autosave);
        try
        {
            Take(next);
            Paused = false;
            Saves.Begin();
            then();
            Fail(FailsArriving);
            if (!same)
            {
                Meddling.Begin();
                Pace.Begin();
            }
        }
        catch
        {
            Take(was);
            (Played, Paused) = (played, paused);
            Saves.GoBack(saves);
            next.Dispose();
            throw;
        }
        BeginView();
        was.Dispose();
    }

    private void Take(Set set)
    {
        now.IsSeen(false);
        Presses.Forget();
        (held, holding, going, goingGrid, listens, opened, kept) = (default, null, null, null, false, null, false);
        now = set;
        now.IsSeen(true);
        Belong();
    }

    /// <summary>A scene with everything that goes with it.</summary>
    private sealed record Set(string Name, IScene Scene, PlayerBody Player, PlayTime Play, Sight Sight, Actions Actions, Presses Presses, Hands? Hands, Talking? Talking, Quick? Quick, MapView? Map, Compass? Compass,
        Notebook? Notebook, Key[] Keys) : IDisposable
    {
        /// <summary>Whether the player looks at it, with the eyes they have there.</summary>
        internal void IsSeen(bool seen)
        {
            Player.IsSeen(seen);
            Scene.IsSeen(seen);
        }

        public void Dispose()
        {
            Player.Dispose();
            Scene.Dispose();
        }
    }

    /// <summary>Every scene begins with the player's own eyes. The further one sees in it, the faster the view flies at first.</summary>
    private void BeginView()
    {
        Following?.LetGo();
        View.Return();
        View.Choose(Scene.DrawnTo / 150);
        View.Level = false;
        comesDown = null;
    }

    /// <summary>Every scene begins with the map put away.</summary>
    private MapView? MapOf(IScene scene, PlayTime play, Actions actions)
    {
        if (scene.Maps is not MapBook book) return null;
        MapView map = new(book);
        play.Screen(TheMap, () => map.IsOpen, () => BehindMap);
        actions.Add(new(MapAction, "Shows your map, or puts it away. In words 'map' tells you what is on it, and 'compass' what lies which way.", _ =>
        {
            if (map.IsOpen) map.Close();
            else map.Open();
            outcome = map.IsOpen ? "You look at your map." : "You put your map away.";
        }) { Plain = true, WhileHeld = true, Refuses = _ => map.IsOpen || map.Book.Sheet(map.Book.Rules.Here.Map) is not null ? null : new(RefusalKind.AgainstTheRules, map.Book.Rules.WhyNone) });
        return map;
    }

    /// <summary>
    /// Every scene begins with the journal shut. A book or a notice that they read in the world opens too, for whoever plays with keys. In words
    /// it is told, and a page that nobody looks at would only keep the keys.
    /// </summary>
    private Notebook? JournalOf(IScene scene, PlayTime play, Actions actions)
    {
        if (scene.Journal is not Journal journal) return null;
        Notebook notebook = new(journal, Controls);
        JournalView view = notebook.View;
        play.Screen(Notebook.TheJournal, () => view.IsOpen, () => BehindJournal);
        actions.Add(new(Notebook.OpenAction, "Opens your journal, or puts it away. In words 'journal' tells you what is in it.", _ =>
        {
            if (view.IsOpen) view.Close();
            else view.Open();
            outcome = view.IsOpen ? "You open your journal." : "You put your journal away.";
        }) { Plain = true, WhileHeld = true });
        scene.Shows(id => !types && keysOf is null && Typist is not { UnderWay: true } && view.Open(id) is null);
        return notebook;
    }

    /// <summary>Every scene begins with no conversation open. Tapping use on someone upright opens their topics here for whoever plays with keys.</summary>
    private Talking? TalkingOf(IScene scene, PlayTime play)
    {
        if (scene.Talking is not ITalkViewRules rules) return null;
        Talking talking = new(rules, Controls, by => ScrollLog?.Invoke(by));
        play.Screen(Talking.TheTalking, () => talking.IsOpen, () => BehindTalking);
        scene.Talks(who => !types && keysOf is null && Typist is not { UnderWay: true } && talking.View.Open(who) is null);
        return talking;
    }

    /// <summary>Starts the scene now playing again.</summary>
    internal void Reset(bool shows = false) => Start(Name, shows);

    /// <summary>The one way for the player to do anything, whether a key, a typed word or a test asks.</summary>
    internal Refusal? Ask(Asked asked)
    {
        (outcome, offered, this.asked) = (null, null, asked.Do);
        return Refused = Actions.Ask(asked);
    }

    /// <summary>Begins a single host update so split event slices consume elapsed stick time at most once.</summary>
    internal void BeginInput(float hostSeconds) => stick.BeginUpdate(hostSeconds);

    /// <summary>
    /// Takes in what the player did, at every update and whether or not the world goes on. What goes down for one thing can open
    /// another, which has keys of its own. So an update is given in pieces, each of which ends with a key, a button or the wheel, and
    /// after each comes what they did with their actions (<see cref="PlayerControls.Happened"/>), through <see cref="Press"/>.
    /// <see cref="PlayerControls.OnEdge"/> doesn't do instead: when it tells of a key, all the update's sticks have been taken in,
    /// also those pushed after it, and it says neither which key it was nor of one that means nothing here.
    /// </summary>
    /// <param name="seconds">How long the update is, given with its last piece.</param>
    internal FpsInputFrame Read(ReadOnlySpan<ProductInputEvent> events, float seconds)
    {
        if (seconds > 0f) BeginInput(seconds);
        return Read(events, consumeInterval: seconds > 0f);
    }

    internal FpsInputFrame Read(ReadOnlySpan<ProductInputEvent> events, bool consumeInterval)
    {
        // Something may have opened since the last update, or in the piece before.
        HandOver();
        Hands?.SyncTuning(Help, stick.Tuning.AssistEnabled);
        StickFrame sf = stick.Consume(input, events, consumeInterval, fineAim: FineAim, worldHeld: !Play.Goes);
        if (sf.Focus == ControlFocus.ExternalView)
        {
            View.Fly(input, sf.ExternalFrame, sf.IntervalConsumed);
            Hold(default, Vector2.Zero);
            return default;
        }
        Player.ApplyLook(in sf, sf.IntervalConsumed);
        FpsInputFrame worldFrame = sf.WorldFrame;
        Hold(worldFrame, sf.ScreenStick);
        return worldFrame;
    }

    /// <summary>What the player holds down now, and where they look.</summary>
    internal void Hold(FpsInputFrame frame) => Hold(frame, frame.Movement);

    private bool mapStickHeld;

    private void Hold(FpsInputFrame frame, Vector2 screenStick)
    {
        var line = Line;
        Hands?.Push(screenStick, Quick is { IsOpen: true } || Talking is { IsOpen: true });
        Talking?.Push(screenStick);
        Quick?.Push(screenStick);
        Map?.Push(screenStick);
        Notebook?.Push(screenStick);
        bool mapStick = Opened == TheMap && Map is { IsOpen: true, IsWriting: false } && screenStick != Vector2.Zero;
        if (mapStick && !mapStickHeld)
        {
            PanelActed++;
            Refused = null;
        }
        mapStickHeld = mapStick;
        Moved(line);
        // Nobody walks with the keys of what they have open or while travelling overhead.
        if (opened is not null || Scene.TravelOpen) frame = default;
        held = frame;
        if (frame.Movement != Vector2.Zero) CallOff();
        Scene.Look(Player.Gaze, Player.Feet);
    }

    /// <summary>
    /// One of the player's actions began or ended, given in the order in which they did. It belongs to what they have open, or else
    /// to the game, and never to both. True when anybody takes it. A view that flies about touches nothing in the game, and only setting
    /// the player down does.
    /// </summary>
    internal bool Press(ActionEvent one)
    {
        bool open = Opened is not null, down = one.Edge == ActionEdge.Pressed;
        if (Notebook is not null && Notebook.Press(one, out Refusal? shut))
        {
            if (down) PanelActed++;
            (outcome, asked, Refused) = (null, null, shut);
            return true;
        }
        if (OnMap(one, down))
        {
            if (down) PanelActed++;
            return true;
        }
        if (Quick is not null && Quick.Press(one, out Refusal? no))
        {
            if (down) PanelActed++;
            if (down && no is null && (open || Quick.IsOpen)) Refused = null;
            if (no is not null) Used(no, open);
            return true;
        }
        if (Talking is not null && Talking.Press(one, out Refusal? quiet))
        {
            if (down) PanelActed++;
            if (down && quiet is null && (open || Talking.IsOpen)) Refused = null;
            if (quiet is not null) (outcome, asked, Refused) = (null, null, quiet);
            return true;
        }
        if (Hands is not null && Hands.Press(one, out Refusal? refused))
        {
            if (down && open) PanelActed++;
            // Whoever goes on to something else in what is open isn't told again why the last thing didn't work.
            if (down && open && refused is null) Refused = null;
            Used(refused, open);
            return true;
        }
        if (one.Action == Scenes.Keys.Fly)
        {
            if (!down) return false;
            if (View.IsUp) View.Return();
            else View.Lift();
            return false;
        }
        if (View.IsUp && down)
        {
            if (one.Action == Scenes.Keys.SetDown) return View.SetDown();
            if (one.Action == Scenes.Keys.FlyFaster) View.Faster(1);
            if (one.Action == Scenes.Keys.FlySlower) View.Faster(-1);
            if (one.Action == Scenes.Keys.FlyLevel) View.Level = !View.Level;
            // With these the view goes up and down for as long as they are held, and the player neither jumps nor crouches.
            if (one.Action == input.Jump || one.Action == input.Crouch) return false;
        }
        // While swimming, holding Jump rises and holding Crouch dives, so neither jumps nor toggles land crouch.
        if (Player.Swims && (one.Action == input.Jump || one.Action == input.Crouch)) return false;
        if (one.Action == Scenes.Keys.PreviousPlace || one.Action == Scenes.Keys.NextPlace)
        {
            if (Hotbar is null) return false;
            if (down) GoAlong(one.Action == Scenes.Keys.NextPlace ? 1 : -1);
            return true;
        }
        if (Array.Find(Keys, key => key.Action == one.Action) is not Key key) return false;
        if (key.OnHotbar is { } does)
        {
            if (!down) return true;
            (outcome, offered, asked) = (null, null, null);
            // What it asks for goes the way of every press, and only of an empty place there is something to say here.
            if (does() is Refusal nothing) Refused = nothing;
        }
        else if (key.Now(Controls) is PlayerKey stands) Presses.Take(stands, one.Edge);
        return true;
    }

    /// <summary>What the keys do with the map that is open. While they write on a mark, those to the side turn to other words, and the one that puts a mark is done with it.</summary>
    private bool OnMap(ActionEvent one, bool down)
    {
        if (Map is not MapView map) return false;
        if (Hands.WayOf(one.Action) is (int right, int below))
        {
            map.Press(right, below, down);
            if (!map.IsOpen || !down) return false;
            Refused = null;
            return true;
        }
        if (!map.IsOpen || !down) return false;
        Refusal? no = null;
        if (one.Action == Scenes.Keys.PickUp) no = map.Mark();
        else if (one.Action == Scenes.Keys.TakeOff) no = map.TakeOut();
        else if (one.Action == Scenes.Keys.OtherSide) no = map.Other(1);
        else if (one.Action == Scenes.Keys.More) map.Zoom(1);
        else if (one.Action == Scenes.Keys.Fewer) map.Zoom(-1);
        else if (one.Action == Scenes.Keys.Close) map.Back();
        else if (one.Action == Scenes.Keys.MapAway) map.Close();
        else return false;
        (outcome, asked, Refused) = (null, null, no);
        return true;
    }

    /// <summary>What the keys do with the map, by the names they have now.</summary>
    internal string MapKeysHelp
    {
        get
        {
            if (Map is not { IsOpen: true } map) return "";
            string way = Controls.OnController ? "The stick" : $"{Key(Scenes.Keys.ToLeft)}, {Key(Scenes.Keys.ToRight)}, {Key(Scenes.Keys.LineUp)}, {Key(Scenes.Keys.LineDown)}";
            // On a keyboard they type it on the page, and there those two keys are always the same.
            if (map.IsWriting && !Controls.OnController) return "Type what shall stand there, or take one of the words with Up and Down. Enter: write that. Esc: never mind.";
            if (map.IsWriting) return $"{Key(Scenes.Keys.ToLeft)}, {Key(Scenes.Keys.ToRight)}: other words. {Key(Scenes.Keys.PickUp)}: write that. {Key(Scenes.Keys.Close)}: never mind.";
            return $"{way}: move. {Key(Scenes.Keys.More)}, {Key(Scenes.Keys.Fewer)}: nearer, further off. {Key(Scenes.Keys.PickUp)}: {(map.Chosen?.Mark is null ? "put a mark" : "write something else on it")}. "
                + $"{(map.Chosen?.Mark is null ? "" : $"{Key(Scenes.Keys.TakeOff)}: take it out. ")}{(map.Book.Rules.Maps.Count > 1 ? $"{Key(Scenes.Keys.OtherSide)}: another map. " : "")}{Key(Scenes.Keys.Close)}: put it away.";

            string Key(InputAction action) => KeyHelp.Name(Controls, action) is { Length: > 0 } key ? key : "no key";
        }
    }

    /// <summary>A key or a button went down that means nothing here. While something is open they are told that it has the keys.</summary>
    internal void Unheard()
    {
        if (Presses.Unheard() is Refusal why) (outcome, offered, asked, Refused) = (null, null, null, why);
    }

    /// <summary>The key that goes on when the loading screen doesn't, or nothing while the console has the keys.</summary>
    internal string GoesOnBy => keysOf is null ? KeyHelp.Name(Controls, Scenes.Keys.Use) : "";

    /// <summary>What the player calls the key for something and then what it does, or nothing when they have taken every key from it.</summary>
    internal string Says(InputAction action, string does) => KeyHelp.Name(Controls, action) is { Length: > 0 } key ? key + does : "";

    /// <summary>Short prompt under the crosshair: an open question waiting on the radial (naming its key), or what the player points at.</summary>
    internal string PromptText => Scene.RadialPrompt is { } prompt
        ? $"{KeyHelp.Name(Controls, Scenes.Keys.Commands)}: {prompt.Text}"
        : Hands?.Shown ?? "";

    /// <summary>Persistent status of the scene now playing (or flight details while flying). Dialogue, happenings and refusals go to the lower-left text panel.</summary>
    internal string Notice => View.IsUp && (comesDown is not null || !Scene.Loads) ? Flight : Scene.Notice(Says);

    /// <summary>How this scene is played and what its own keys do, shown on the first page of the developer menu rather than over the picture.</summary>
    internal string SceneHelp => Scene.Help(Says).Trim();

    /// <summary>What stands in the extra help panel on the first page of the developer menu: only what holds just now.</summary>
    internal (string Heading, string[] Lines) HelpPanel()
    {
        string mode = View.Stays ? "following" : View.IsUp ? "flying" : "walking";
        string device = Controls.OnController ? "controller" : "keyboard & mouse";
        string heading = $"How to play now — {Name} ({device}, {mode})";
        List<string> lines = [];
        string about = SceneList.Says(Name);
        if (about.Length > 0) lines.Add(about);
        if (!View.IsUp && SceneHelp is { Length: > 0 } sceneHelp) lines.Add(sceneHelp);
        (string keys, string scenes, _, _) = KeysHelp;
        if (keys.Length > 0) lines.Add(keys);
        if (scenes.Length > 0) lines.Add(scenes);
        return (heading, [.. lines]);
    }

    /// <summary>What the window says of the keys, how to begin another scene, and which keys open the line in which one types and the developer menu, as a browser names them.</summary>
    internal (string Keys, string Scenes, string[] Typing, string[] Menu) KeysHelp
    {
        get
        {
            // The names are as of when the game last had the keys. So they are looked up again once it has them back.
            (ulong, bool, string, string?, bool, bool) now = (engine.PlayerOptions.Read().Revision, Controls.OnController, Name, keysOf, View.IsUp, View.Stays);
            if (helpFor == now) return help;
            helpFor = now;
            return help = (KeyHelp.Of(input, engine.PlayerOptions.ReadLook().SticksSwapped, Hotbar is not null, Scene.Place, View.IsUp, View.Stays), KeyHelp.OfScenes(Controls, Name), KeyHelp.Codes(Controls, Scenes.Keys.Type.Name), KeyHelp.Codes(Controls, Scenes.Keys.Developer.Name));
        }
    }

    private (ulong, bool, string, string?, bool, bool) helpFor;
    private (string, string, string[], string[]) help;

    /// <summary>
    /// The places of the hotbar as the page shows them: what each holds, why that can't be done now, and its picture. An empty one is there
    /// only while it is chosen.
    /// </summary>
    internal IEnumerable<(string Text, string WhyNot, bool Chosen, string? Picture)> OnHotbar() =>
        AllOnHotbar().Where(place => !place.Empty || place.Chosen).Select(place => (place.Text, place.WhyNot, place.Chosen, place.Picture));

    /// <summary>The same with every empty one.</summary>
    internal IEnumerable<(string Text, string WhyNot, bool Chosen, string? Picture, bool Empty)> AllOnHotbar()
    {
        if (Hotbar is null) yield break;
        HotbarPlace[] places = Actions.AtOneLook(() => Enumerable.Range(1, Hotbar.Count).Select(Hotbar.Look).ToArray());
        for (int i = 1; i <= places.Length; i++)
        {
            HotbarPlace place = places[i - 1];
            bool empty = Hotbar.IsEmpty(i);
            string text = Call(empty ? null : place.Asks, place.Lot);
            // The number is what the place is called, also for whoever has a controller in hand.
            yield return ($"{Controls.Label(Scenes.Keys.Numbers[i - 1])} {text}".Trim(), empty ? "" : place.WhyNot?.Why ?? "", place.Chosen, empty ? null : Pictures.Of(place.Asks, place.Lot), empty);
        }
    }

    /// <summary>What lies on a place of the hotbar as one would say it: a pile, or what is asked for there.</summary>
    private string Call(Asked? asked, Lot? lot) => lot is Lot pile ? Scene.Say(pile) : asked is { Do: PackPlaces.Name } asks ? $"place {asks.Much} of your pack" : asked is Asked other ? InWords(other) : "";

    /// <summary>A request as one would say it, and not as it is typed: "strike hard", "rest six hours".</summary>
    private string InWords(Asked asked)
    {
        string says = asked.Do.Replace('-', ' '), to = asked.To is string one ? $" {one}" : "";
        if (asked.Much is not double much) return says + to;
        string many = much == Math.Floor(much) && much >= 0 && much < Numbers.Length ? Numbers[(int)much] : $"{much:0.##}";
        // So many of a thing, or so many hours or metres.
        return Actions.Find(asked.Do) is not { Much.Unit: string unit, On: not ActsOn.WhatIsSeen } ? $"{says} {many}{to}" : $"{says}{to} {many} {(much == 1 ? unit.TrimEnd('s') : unit)}";
    }

    private static readonly string[] Numbers = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    private static readonly UiIntent BackIntent = new("crossroads.back", "crossroads.back.v1");

    /// <summary>What the player asks for on one of the pages, with the pointer. False when the input is something else.</summary>
    internal bool Point(CrossroadsProduct.Pages pages, in ProductInputEvent input)
    {
        if (BackIntent.TryRead(input, StageBackJson.Default.StageBackRequest, out _))
        {
            if (keysOf is null) Scene.Back();
            HandOver();
            return true;
        }
        bool open = Opened is not null, heard = keysOf is null;
        if (!pages.Pack.Do(heard ? Hands?.Search : null, input, out Refusal? refused)
            && !pages.Talk.Do(heard ? Talking?.View : null, input, out refused)
            && !pages.Commands.Do(heard ? Quick?.Commands : null, Quick?.Fills, input, out refused)
            && !pages.Hotbar.Do(heard ? Quick?.Fills : null, input, out refused) && !pages.Map.Do(heard ? Map : null, input, out refused)
            && !pages.Journal.Do(heard ? Notebook?.View : null, input, out refused)) return false;
        PanelActed++;
        if (refused is null) Refused = null;
        if (Hands is not null || Quick is not null) Used(refused, open);
        HandOver();
        return true;
    }

    /// <summary>Chooses another place on the hotbar, as the wheel does.</summary>
    internal void GoAlong(int by)
    {
        Hotbar?.Go(by);
        Refused = null;
    }

    /// <summary>Which line they are on in what is open, on each of the screens.</summary>
    private (string?, int?, double?, string?, int, int, int?, int?, bool?, int?, int?, string?, int) Line =>
        (Quick?.Commands.Title, Quick?.Commands.Pointed, Quick?.Commands.Picking?.Value, Quick?.Commands.Picking?.Typed, Quick?.Fills?.Row ?? 0, Quick?.Fills?.Place ?? 0, Hands?.Search?.Chosen, Hands?.Search?.ChosenWorn, Hands?.Search?.OnOwn, Hands?.Key.Chosen, Talking?.View.Chosen, Notebook?.View.Line?.Id, Notebook?.View.Page ?? 0);

    /// <summary>Whoever goes on to another line, with a stick or a key that is held, isn't told any more why the last one didn't work.</summary>
    private void Moved((string?, int?, double?, string?, int, int, int?, int?, bool?, int?, int?, string?, int) from)
    {
        if (opened is not null && Line != from)
        {
            PanelActed++;
            Refused = null;
        }
    }

    /// <summary>The key for using things may be held, which is given at every update. True while it is, or while something is open.</summary>
    internal bool Use(float seconds)
    {
        HandOver();
        var line = Line;
        (Vector2 Centre, Vector2 Cross)? mapAt = Opened == TheMap && Map is { IsOpen: true } map ? (map.Centre, map.Cross) : null;
        Map?.Step(seconds);
        if (mapAt is { } was && Map is { IsOpen: true } nowMap && (nowMap.Centre != was.Centre || nowMap.Cross != was.Cross))
        {
            PanelActed++;
            Refused = null;
        }
        Refusal? notebookRefused = Notebook?.Hold(seconds);
        if (notebookRefused is not null) (outcome, asked, Refused) = (null, null, notebookRefused);
        Talking?.Hold(seconds);
        bool open = Opened is not null;
        Refusal? quickRefused = Quick?.Hold(seconds);
        if (Hands is null)
        {
            if (notebookRefused is null) Moved(line);
            if (quickRefused is not null) Used(quickRefused, open);
            HandOver();
            return open || Talking is { IsOpen: true } || Quick is { IsOpen: true };
        }
        Refusal? refused = Hands.Hold(seconds);
        if (notebookRefused is null) Moved(line);
        Used(quickRefused ?? refused, open);
        // Why it couldn't be done is about what they pointed at, and goes when they turn away from that.
        if (refusedAt is var (why, at) && Refused == why && at != Hands.Pointing.At?.Id) (Refused, refusedAt) = (null, null);
        HandOver();
        return open || Hands.IsHeld || Quick is { IsOpen: true };
    }

    /// <summary>
    /// What the player has open has all the keys from the moment it opens, whichever way it did, until it closes. What was held for
    /// one isn't meant for the other: they stop walking, and walk on once they press the key anew.
    /// </summary>
    private void HandOver()
    {
        Hands?.SyncShowing();
        Quick?.Sync();
        if (Opened == opened && View.IsUp == flew)
        {
            Controls.Live(Place);
            return;
        }
        bool flightChanged = View.IsUp != flew;
        bool cutFromFlight = flew && !View.IsUp;
        if (Opened != opened) PanelActed++;
        (opened, flew) = (Opened, View.IsUp);
        if (cutFromFlight) Scene.ViewCut();
        held = default;
        mapStickHeld = false;
        // The pack beneath the ring hears no key any more, nor that one came up, whichever way the ring opened.
        if (Quick is { IsOpen: true })
        {
            Hands?.LetGo();
            Talking?.LetGo();
        }
        else if (Talking is { IsOpen: true }) Hands?.LetGo();
        Map?.LetGo();
        Notebook?.LetGo();
        Belong(flightChanged);
    }

    private ControlFocus CurrentFocus =>
        Loading is { IsOpen: true } || keysOf is not null ? ControlFocus.Suspended
        : opened is not null ? ControlFocus.Screen
        : flew ? ControlFocus.ExternalView
        : ControlFocus.World;

    private string? FocusOwner => Loading is { IsOpen: true } ? "another scene" : keysOf ?? opened;

    private void Belong(bool flightChanged = false)
    {
        stick.SetFocus(CurrentFocus, input, ownerName: FocusOwner ?? (flew ? "the flying view" : null));
        if (FocusOwner is string to) Presses.Lose(to);
        else
        {
            // Entering or leaving FlyingView drops buffered early world presses and held triggers immediately,
            // then regains Presses so Scenes.Keys.InFlight actions (such as restart/fast-forward/pause) stay live in flight.
            if (flightChanged) Presses.Lose("the flying view");
            Presses.Regain();
        }
        Controls.Live(Place);
    }

    /// <summary>Which of the player's actions mean something now (<see cref="Scenes.Keys"/>), or null when something else has the keys.</summary>
    private string? Place => keysOf is not null ? null : Loading is { IsOpen: true } ? Loading.Facts!.Trouble is null ? null : Scenes.Keys.Stands : Notebook?.Place ?? (Map is { IsOpen: true } ? Scenes.Keys.OnMap : null) ?? Quick?.Place ?? Talking?.Place ?? Hands?.Place ?? (View.IsUp ? Scenes.Keys.InFlight : Scene.Place);

    private void Used(Refusal? refused, bool wasOpen)
    {
        if (refused is not null) refusedAt = (refused, Hands?.Pointing.At?.Id);
        // The words under the mark go by where they point, and what was refused before is no longer worth saying once a list opens.
        if (refused is not null || (Hands?.Key.Showing is not null || Quick?.Commands.IsOpen == true) && !wasOpen) (outcome, asked, Refused) = (null, null, refused);
    }

    /// <summary>The keys belong to something else from now on. What was held ends, and what was only pressed too early is forgotten.</summary>
    /// <param name="to">What has them now, as it is said to the player.</param>
    internal void LoseKeys(string to)
    {
        Hands?.LetGo();
        Talking?.LetGo();
        Quick?.LetGo();
        Map?.LetGo();
        Notebook?.LetGo();
        keysOf = to;
        Belong();
    }

    /// <summary>They have the keys back, unless something is open that has them now.</summary>
    internal void RegainKeys()
    {
        keysOf = null;
        Belong();
    }

    /// <summary>What they point at and what they have open, as it is now. Given at every update after everything has moved, and before it is shown.</summary>
    internal void Look()
    {
        Scene.Look(Player.Gaze, Player.Feet);
        if (Scene.Held is not null && !kept)
        {
            Map?.Close();
            Notebook?.View.Close();
            Talking?.View.Close();
            Hands?.Search?.Close();
        }
        Map?.Look();
        Notebook?.View.Look();
        Compass?.Look();
        if (Talking?.View.Look() is Refusal lost) (outcome, asked, Refused) = (null, null, lost);
        if (Hands is null) return;
        Hands.SyncTuning(Help, stick.Tuning.AssistEnabled);
        Hands.Pointing.Look(Player.Gaze);
        // Whoever falls sees what became of them, and not a ring in front of it. They can open it again and look.
        if (Scene.Held is not null && !kept) Quick?.Close();
        kept = Scene.Held is not null;
        if (Quick?.Fills?.Update() is Refusal gone) (outcome, asked, Refused) = (null, null, gone);
        if (Quick?.Update() is Refusal back) (outcome, asked, Refused, refusedAt) = (null, null, back, (back, Hands.Pointing.At?.Id));
        if (Hands.Search?.Update() is Refusal closed) (outcome, asked, Refused, refusedAt) = (null, null, closed, (closed, Hands.Pointing.At?.Id));
    }

    /// <summary>An update in which the world makes no step. What is loading comes on all the same, and what waited for it can begin.</summary>
    internal void Meanwhile()
    {
        if (Loading is { IsOpen: true }) return;
        Load();
        Presses.Stepped(0);
    }

    private void Load()
    {
        using (loading.Time())
        {
            Scene.SeenFrom(View.IsUp ? View.Eyes : null);
            Scene.Meanwhile();
        }
        using Timing timing = saving.Time();
        if (Saves.Look() is string failed) outcome ??= failed;
    }

    /// <summary>One step of the player's body and then the rest of the scene, if the world goes on. Returns whether it did.</summary>
    internal bool Step(float seconds)
    {
        // A typed line may have asked for another scene just now.
        if (Loading is { IsOpen: true }) return false;
        Load();
        // What waited for the world may be able to begin now, and has it go on.
        if (!Play.Goes) Presses.Stepped(0);
        if (!Play.Goes) return false;
        if (going is not null && !ReferenceEquals(goingGrid, Scene.Grid))
        {
            going.Stop();
            (going, goingGrid) = (null, null);
        }
        if (StandsStill) CallOff();
        FpsInputFrame frame = StandsStill ? default : holding is { Way: Vector2 way } ? held with { Movement = way } : going is { UnderWay: true } ? held with { Movement = Steer(going, seconds) } : held;
        Scene.Look(Player.Gaze, Player.Feet);
        float pace = Scene.Pace;
        if (pace < 1) frame = frame with { Movement = frame.Movement * pace };
        Vector3 was = Player.Feet;
        BodySize size = Player.Size;
        float playerYaw = Player.YawDegrees * MathF.PI / 180f;
        Func<RustyWorlds.Actors.Spot, Vector3>? toScene = Scene.RecoverySpot(was, playerYaw) is not null
            ? s => Scene.RecoveryScene(s) ?? s.Feet
            : null;
        Func<Vector3, RustyWorlds.Actors.Spot>? toSpot = toScene is not null
            ? v => Scene.RecoverySpot(v, playerYaw) ?? new RustyWorlds.Actors.Spot(Scene.Place, v, playerYaw)
            : null;
        using (walking.Time()) Player.Step(frame, seconds, Scene.Obstacles, Scene.Water(was), shove: Scene.Pushes(), ground: Scene.Ground, place: Scene.Place,
            collidersPending: Scene.Loads, groundRevision: Scene.GroundRevision, waterFact: Scene.WaterAt(was), verticalIntent: Scene.SwimVertical,
            toScene: toScene, toSpot: toSpot, closedVolumes: Scene.ClosedVolumes);
        if (Player.Size != size) Scene.Reshape(Player.Size);
        Scene.SteppedWater(Player.LastSwim);
        if (Player.LastRecovery is { Moved: true }) Scene.ViewCut();
        Scene.SteppedBody(Player.LastStep, seconds);
        float went = Vector3.Distance(was, Player.Feet);
        using (everyone.Time())
        {
            Scene.Step(seconds, Player.Feet);
            if (Dawdles > 0) Dawdle();
        }
        Scene.Maps?.Look(Scene.Ground.Barriers, Player.Gaze, Player.Feet);
        Played += seconds;
        Saves.Autosave.Passed(seconds);
        if (holding is { } on)
        {
            holding = on.Left - seconds < seconds * .001 ? null : on with { Left = on.Left - seconds };
            // At the end of it they should be going at their pace.
            if (holding is null && on.Way != Vector2.Zero && went < Body.Speed * pace * seconds / 2) outcome = "Something is in the way there.";
        }
        if (Typist is not null || listens || going is { UnderWay: true }) Sight.Look(Player.Gaze, Played);
        // What they pressed a moment too early begins with the next step, so they aren't ready in between.
        Presses.Stepped(seconds);
        Play.Passed(seconds);
        listens &= Play.ByHand;
        Typist?.Stepped(seconds);
        return true;
    }

    private void Dawdle()
    {
        using Timing timing = dawdling.Time();
        Thread.Sleep(TimeSpan.FromMilliseconds(Dawdles));
        Dawdles = 0;
    }

    /// <summary>Holds the stick the way the walk goes, however the player faces, and turns the view that way as somebody would who walks.</summary>
    private Vector2 Steer(Going going, float seconds)
    {
        Vector3 way = going.Step(Player.Feet, Body.Speed, seconds);
        if (way == Vector3.Zero)
        {
            // Of somebody one looks at the face, and of a thing at its middle.
            if (going is { State: GoingState.There, To: string to } && Sight.Knows(to, out Sighting there) && there.Thing is { Kind: not ThingKind.Place } at)
                Player.LookAt(at.Kind == ThingKind.Someone ? at.Feet + Vector3.UnitY * (at.Body.Height * .9f) : at.Middle);
            return Vector2.Zero;
        }
        const float degrees = 180 / MathF.PI;
        double most = 480 * seconds, off = Math.IEEERemainder(Facing.Yaw(way) * degrees - Player.YawDegrees, 360);
        // The last little way may lead back or aside, and nobody turns round for that.
        if (going.Left > .75f) Player.LookBy(Math.Clamp(off, -most, most), Math.Clamp(-Player.PitchDegrees, -most, most));
        (float sin, float cos) = MathF.SinCos(Player.YawDegrees / degrees);
        return new Vector2(way.X * cos + way.Z * sin, way.X * sin - way.Z * cos);
    }

    /// <summary>Whether they stay where they are whatever they hold down: something keeps them, or what they have just done does.</summary>
    private bool StandsStill => Scene.Held is not null || Hands is { IsKept: true };

    private void CallOff()
    {
        holding = null;
        going?.Stop();
    }

    internal bool Step(FpsInputFrame frame, float seconds)
    {
        Hold(frame);
        return Step(seconds);
    }

    /// <summary>Lets time pass by hand until the player can begin something else, or until something has happened. False when something keeps it from passing.</summary>
    internal bool LetPassUntilReady(double atMost) => Play.LetPass(atMost, () => Play.BusyWith is null);
    internal bool LetPassUntilNews(double atMost)
    {
        // Until something the player notices, or they would be told of what happens behind a wall.
        Sight.Look(Player.Gaze, Played);
        long before = Sight.Noticed;
        return listens = Play.LetPass(atMost, () => Sight.Noticed != before);
    }

    /// <summary>The player's size and pace in the scene now playing.</summary>
    private PlayerTuning Body => Scene.Body(tuning);

    private Going Going
    {
        get
        {
            WalkGrid current = Scene.Grid ?? throw new InvalidOperationException("Nothing is loaded yet that the player could walk on.");
            if (going is null || !ReferenceEquals(goingGrid, current))
            {
                goingGrid = current;
                going = new Going(Sight, current, new BodySize(Body.Radius, Body.Height)) { Far = Scene.FarWay };
            }
            return going;
        }
    }

    string ITypedGame.Scene => Name;
    double ITypedGame.Played => Played;
    Typist? ITypedGame.Typist { get => Typist; set => Typist = value; }
    Sight ITypedGame.Sight => Sight;
    Actions ITypedGame.Actions => Actions;
    PlayerControls ITypedGame.Controls => Controls;
    IEnumerable<InputAction> ITypedGame.KeysFor(string action) =>
        Keys.Where(key => key.Actions.Contains(action)).Select(key => key.Action).Concat(WalkingKeys.Where(way => way.Asked.Do == action).Select(way => way.Action));
    PlayTime ITypedGame.Time => Play;
    Hotbar? ITypedGame.Hotbar => Hotbar;
    Hotbar? ITypedGame.OwnCommands => Quick?.Own;
    MapBook? ITypedGame.Maps => Scene.Maps;
    Journal? ITypedGame.Journal => Scene.Journal;
    Going? ITypedGame.Going => going;
    WalkGrid? ITypedGame.Grid => Scene.Grid;
    Vector3 ITypedGame.Feet => Player.Feet;
    Vector3 ITypedGame.Eyes => Player.Eyes;
    float ITypedGame.Yaw => Player.YawDegrees * MathF.PI / 180;
    Refusal? ITypedGame.Ask(Asked asked)
    {
        types = true;
        Refusal? no = Ask(asked);
        types = false;
        return no;
    }

    // Whether what is being done now was typed. Some of it is done at once, and what takes longer the typist knows of.
    private bool types;
    void ITypedGame.Stop()
    {
        CallOff();
        Play.Stop();
    }

    bool ITypedGame.Loads => Scene.Loads;
    string? ITypedGame.Loading => Loading is { Facts.Trouble: not null } ? $"{Loading.InWords} Type \"go on\" to do that." : Loading?.InWords;
    bool ITypedGame.GoOn() => GoOn();
    string? ITypedGame.Outcome => outcome ?? (IsOfHands ? Hands!.Words.Came : asked is string last ? Scene.CameOf(last) : null);
    IReadOnlyList<Offer>? ITypedGame.Offered => offered ?? (IsOfHands ? Hands!.Words.Offered : null);

    /// <summary>Whether what was asked for last is something they do with things, which has an answer of its own when it shows them something.</summary>
    private bool IsOfHands => Hands is not null && (asked == "deal" || Hands.Words.Names.Contains(asked));
    string ITypedGame.Everything() => $"{Name} {Played:R} {Paused} {Play.Waits}{Play.WaitsBehind} {Play.ByHand}{Play.PassesFor} {held.Movement} {holding} {going?.State} {Player.Everything} {Scene.Everything()}";

    /// <summary>Whether the world runs, waits or is held, and by what, in a few words.</summary>
    internal string TimeInWords => Play switch
    {
        { HeldBy: string by } => $"The world is held by {by}.",
        { ByHand: true } => "Time passes by hand.",
        { PassesFor: string by } => $"The world is paused, but for {by}.",
        { Waits: false, WaitsBehind: null } => "The world runs.",
        { TakenBy: string by } => $"The world waits, but for {by}.",
        _ => "The world waits for you.",
    };

    /// <summary>The same for a tool.</summary>
    internal JsonObject TimeFacts() => new()
    {
        ["says"] = TimeInWords,
        ["goes"] = Play.Goes,
        ["waits"] = Play.Waits,
        ["waitsBehind"] = Play.WaitsBehind,
        ["heldBy"] = Play.HeldBy,
        ["takenBy"] = Play.TakenBy,
        ["busyWith"] = Play.BusyWith,
        ["byHand"] = Play.ByHand,
        ["passesFor"] = Play.PassesFor,
    };

    /// <summary>What the world does while they look into their pack or a chest. This is the one place where Crossroads says so.</summary>
    internal Behind BehindLooking { get; set; } = Behind.GoesOn;

    /// <summary>The same for the map.</summary>
    internal Behind BehindMap { get; set; } = Behind.GoesOn;

    /// <summary>And for the journal and whatever they read.</summary>
    internal Behind BehindJournal { get; set; } = Behind.GoesOn;

    /// <summary>The same for the ring of commands and for filling the hotbar.</summary>
    internal Behind BehindCommands { get; set; } = Behind.GoesOn;

    /// <summary>And for an open conversation.</summary>
    internal Behind BehindTalking { get; set; } = Behind.GoesOn;

    public void Dispose()
    {
        GiveUp();
        now.IsSeen(false);
        now.Dispose();
        Saves.Dispose();
        input.Dispose();
    }

    private static Func<Making, IScene> MakerOf(string name) => SceneList.Maker(name) ?? throw Unknown(name);

    /// <summary>How long a press that came too early is kept, in seconds of play. One that is later still in coming nobody means any more.</summary>
    internal const double Early = .3;

    /// <summary>Makes a scene and all that goes with it, while the one now playing stays as it is. If that fails, nothing of it is left.</summary>
    private Set Make(string name, Func<Making, IScene> make, bool waits)
    {
        PlayTime play = new() { Waits = waits };
        using Making making = new(engine, play)
        {
            Drawn = Drawn,
            Switch = (nextMake, title) => Go(name, nextMake, title, shows: false, () => Played = 0),
        };
        IScene scene = make(making);
        making.Made();
        making.Own(scene);
        PlayerBody player = making.Own(new PlayerBody(engine, scene.Session, scene.Body(tuning), input, scene.DrawnTo));
        Set made = Make(name, scene, player, play);
        making.Made();
        return made;
    }

    private Set Make(string name, IScene scene, PlayerBody player, PlayTime play)
    {
        player.Place(scene.PlayerFeet, scene.PlayerYawDegrees, crouched: scene.PlayerCrouches);
        if (scene.SavedWater is WaterSaveState savedWater) player.RestoreWater(savedWater);
        if (scene.Inspector is { } inspector) inspector.Looks = () => player.Forward;
        play.Holds(PauseKey, () => Paused, alsoByHand: false);
        Pace.Governs(play);
        play.Holds("the way to another scene", () => Loading is { IsOpen: true });
        play.Takes(Walking, () => player.Moving || holding is not null || going is { UnderWay: true } || !StandsStill && held.Movement != Vector2.Zero, canAct: true);
        play.Takes("a jump or a fall", () => player.InTheAir, canAct: true);
        play.Takes("crouching or standing up", () => player.Bending, canAct: true);
        Sight sight = new(scene, scene.Ground);
        scene.Remembers(sight);
        scene.MovesPlayer(by =>
        {
            player.MoveOrigin(by);
            sight.MoveOrigin(by);
            if (Scene != scene) return;
            going?.MoveOrigin(by);
            Typist?.MoveOrigin(by);
            View.MoveOrigin(by);
        }, (feet, yaw) =>
        {
            if (Scene == scene)
            {
                SetDown(feet, yaw);
                scene.ViewCut();
            }
            // They are still on their way, and stand there when they arrive.
            else player.Place(feet, yaw * 180 / MathF.PI, onFloor: true);
            if (scene.LooksAt is Vector3 point) player.LookAt(point);
        });
        // Whoever types has looked already, after the last step.
        Actions actions = new(sight, player.LookAt, () => { if (Typist is null) sight.Look(player.Gaze, Played); })
        {
            Held = () => HeldFrom(scene, play) is string by ? $"The world is held by {by}." : null,
            Time = play,
        };
        scene.Offer(actions);
        foreach (PlayerAction action in Everywhere()) actions.Add(action);
        Presses presses = new(Ask, actions.WouldRefuse)
        {
            KeepsFor = (of, why) => why.Kind == RefusalKind.NotReady ? scene.KeepsFor(of) : 0,
            Told = (of, why) => (outcome, offered, asked, Refused) = (null, null, of.Do, why),
        };
        scene.Hears(presses);
        play.Takes(Presses.DrawingBack, () => presses.Drawing is not null, canAct: true);
        Talking? talking = TalkingOf(scene, play);
        if (scene.Usable is not { } usable)
        {
            actions.Add(new("deal", "Shows everything you can do with someone or something.", asked =>
            {
                sight.Knows(asked.To!, out Sighting one);
                PlayerAction[] can = [.. actions.For(one.Thing).Where(action => !action.Plain && action.On == ActsOn.WhatIsSeen)];
                offered = [.. can.Select(action => new Offer($"{action.Name} {asked.To}", action.Says) { Refused = actions.WouldRefuse(new(action.Name, asked.To))?.Why })];
                outcome = can.Length == 0 ? "There is nothing you can do with it." : $"{asked.To}: {string.Join(", ", can.Select(action => action.Name))}.";
            }) { Plain = true, On = ActsOn.WhatIsSeen, NeedsOne = true, WhileHeld = true });
            return Whole(null, Ringing(null, null), [.. Scenes.Keys.Everywhere(input), .. scene.Keys]);
        }
        Hands hands = new(usable.Uses, usable.Player, scene, actions, sight, play, Controls, Ask);
        play.Takes(Verb.AtIt, () => usable.Uses.Busy(usable.Player));
        play.Screen(Hands.Looking, () => hands.IsLooking, () => BehindLooking);
        player.Helped = (by, seconds, walks) => hands.Turn(player, Help, stick.Tuning.AssistEnabled, by, seconds, walks);
        Hotbar? hotbar = scene.Hotbar is HotbarState lies ? new(Scenes.Keys.Places, presses.Press, actions.WouldRefuse, lies) { Pack = hands.Places, OfThePack = scene.OfThePack } : null;
        Quick quick = Ringing(hotbar, hands);
        if (quick is { Fills: { } fills, Own: { } own })
        {
            play.Screen(Quick.Filling, () => fills.IsOpen, () => BehindCommands);
            actions.Add(new(Quick.FillAction, "Shows the hotbar and your own commands, to change what lies where. In words 'hotbar' and 'commands' do that at once.", _ =>
            {
                if (fills.IsOpen) fills.Close();
                else fills.Open();
                outcome = fills.IsOpen ? "You see your hotbar and your own commands." : "You are done with the hotbar.";
            }) { Plain = true, WhileHeld = true });
            scene.Opens(hotbar!, own);
        }
        return Whole(hands, quick, [.. Scenes.Keys.Everywhere(input), .. scene.Keys, Scenes.Keys.ForUse(hands, player, scene), .. hands.Search is null ? (Key[])[] : [Scenes.Keys.ForPack], .. hotbar is null ? [] : Scenes.Keys.ForHotbar(hotbar)]);

        Quick Ringing(Hotbar? hotbar, Hands? hands)
        {
            Quick quick = new(hotbar, scene.OwnCommands, scene.OnTheRing, actions, hands, press: chosen =>
            {
                // The ring has closed, and what it asks for is pressed as if it had never been there.
                HandOver();
                presses.Press(chosen);
            }, asked => play.Without(Quick.TheRing, () => actions.WouldRefuse(asked)), Call, Controls, () => scene.RadialPrompt, talking);
            play.Screen(Quick.TheRing, () => quick.Commands.IsOpen, () => BehindCommands);
            return quick;
        }

        Set Whole(Hands? hands, Quick? quick, Key[] keys)
        {
            MapView? map = MapOf(scene, play, actions);
            return new(name, scene, player, play, sight, actions, presses, hands, talking, quick, map, map is null ? null : new Compass(map.Book), JournalOf(scene, play, actions), keys);
        }
    }

    /// <summary>Sets the player down somewhere else, by where their feet are and which way they face, in radians.</summary>
    private void SetDown(Vector3 feet, float yaw)
    {
        // The walk they were on ends, and the next one goes by the ground they are on now.
        CallOff();
        (going, goingGrid) = (null, null);
        if (Player.AboutTo) outcome = "You were taken somewhere else before that was done.";
        Player.Place(feet, yaw * 180 / MathF.PI, onFloor: true);
        Typist?.SetDown();
        if (comesDown is not LookState look)
        {
            // They are at another place now, and a view that flew over the old one begins again from their eyes here.
            if (!View.IsUp) return;
            View.Return();
            View.Lift();
            return;
        }
        // They stand under the view now, and go on looking the way it did.
        Player.LookBy(0, look.PitchRadians * 180 / MathF.PI);
        View.Return();
        comesDown = null;
    }

    /// <summary>Has the player stand somewhere else at a developer's word. Null when they do, or will once the ground there is loaded, and otherwise why not.</summary>
    internal string? Jump(Vector3 feet, float yaw)
    {
        if (Scene.Held is string held) return held;
        if (Scene.Loads) return "The ground is still loading.";
        if (!Scene.Brings(feet, yaw)) SetDown(feet, yaw);
        return null;
    }

    /// <summary>How far down there is ground to look for, in metres.</summary>
    internal const float Deepest = 10_000;

    (Vector3 Eyes, LookState Look) IFlownOver.Player => (Player.Eyes, Player.Looks);
    float? IFlownOver.GroundUnder(Vector3 eyes) => Scene.GroundUnder(eyes);
    float IFlownOver.Clear(Vector3 from, Vector3 to) => Scene.Ground.Barriers.Clear(Reaching.Look, from, to);

    string? IFlownOver.SetDown(Vector3 eyes, LookState look)
    {
        if (Scene.Held is string held) return held;
        if (Scene.Loads) return "The ground is still loading.";
        Landing under = Scene.Under(eyes, Player.Size, Player.Steepest);
        if (under.Stop != LandingStop.None)
            return under.Stop switch
            {
                LandingStop.TooSteep => "It is too steep to stand under you.",
                LandingStop.NoRoom => "There is no room to stand under you.",
                LandingStop.TooDeep => "The water under you is too deep to stand in.",
                _ => "There is no ground under you.",
            };
        comesDown = look;
        if (!Scene.Brings(under.Feet, look.YawRadians)) SetDown(under.Feet, look.YawRadians);
        return null;
    }

    /// <summary>How the view flies, and why the player can't be set down, in a few words.</summary>
    private string Flight
    {
        get
        {
            string also = View.WhyNot is string why ? $"\n{why}" : comesDown is null ? "" : "\nThe ground is loading.";
            if (View.Stays && Following is { IsOn: true } following) return $"{following.Says}{also}";
            float? ground = Scene.GroundUnder(View.Eyes), water = Scene.WaterUnder(View.Eyes);
            string high = water is float level && !(level < ground) ? View.Eyes.Y < level ? $"{level - View.Eyes.Y:0} m under water" : $"{View.Eyes.Y - level:0} m above the water"
                : ground is float floor ? $"{View.Eyes.Y - floor:0} m above the ground" : "with no ground under you";
            return $"You fly {(View.Level ? "level " : "")}at {View.Speed:0} m a second, {high}.{also}";
        }
    }

    /// <summary>What the player can do in every scene.</summary>
    private IEnumerable<PlayerAction> Everywhere() =>
    [
        new("go", "Walks you to someone or something you have seen, or toward a wind for so many metres or until there is no going on. It finds the way round what stands in between.", Go)
        {
            Plain = true, On = ActsOn.WhatIsKnown, NeedsOne = true, Choices = () => Bearing.Winds, Much = new("metres", .5, FarthestWalk), Takes = "walking", Refuses = CantGo,
        },
        new("hold", "Walks that way for so long, as with the key held down.", asked => holding = (Ways[asked.To!], asked.Much!.Value))
        {
            Plain = true, On = ActsOn.AChoice, NeedsOne = true, Choices = () => Ways.Keys, Much = new("seconds", 0, Longest), NeedsMuch = true,
            Takes = "walking", Refuses = _ => CantMove,
        },
        new("jump", "Jumps.", _ =>
        {
            Player.Jump();
            outcome = "You jump, and land again.";
        })
        {
            Plain = true,
            Takes = "a jump or a fall",
            Refuses = _ => CantMove ?? (Scene.CantJump is string why ? new(RefusalKind.NotReady, why) : Player.Swims ? new(RefusalKind.AgainstTheRules, "You can't jump while you swim.") : !Player.InTheAir ? null : new(RefusalKind.NotReady, "You are in the air.")),
        },
        new("crouch", "Crouches, or stands up again. It can also be only the one or the other.", asked =>
        {
            bool down = asked.To is string to ? to == "down" : !Player.Crouched;
            outcome = down == Player.Crouched ? $"You {(down ? "are crouched" : "stand")} already." : down ? "You crouch." : "You stand up.";
            Player.Crouch(down);
        })
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["down", "up"],
            Takes = "crouching or standing up",
            Refuses = asked => CantMove ?? (asked.To != "down" && Player.Crouched && !Scene.Ground.Fits(Player.Upright, Player.Feet) ? new(RefusalKind.AgainstTheRules, "There is no room to stand up here.") : null),
        },
        new("turn", "Turns the view, to the right unless you say otherwise.", asked =>
        {
            double by = asked.Much!.Value;
            (double yaw, double pitch) = asked.To switch { "left" => (-by, 0), "up" => (0, by), "down" => (0, -by), _ => (by, 0d) };
            Player.LookBy(yaw, pitch);
            outcome = $"You look {Bearing.WindOf(Player.YawDegrees * MathF.PI / 180)}{(MathF.Abs(Player.PitchDegrees) < .5f ? "" : $", {MathF.Abs(Player.PitchDegrees):0} degrees {(Player.PitchDegrees > 0 ? "up" : "down")}")}.";
        }) { Plain = true, On = ActsOn.AChoice, Choices = () => ["left", "right", "up", "down"], Much = new("degrees", -360, 360), NeedsMuch = true, WhileHeld = true },
        new("wait", "Lets time pass: so many seconds, one step, which is a sixtieth of a second, until you are ready to act again, or until something happens.", Wait)
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["step", "ready", "news"], Much = new("seconds", 0, 600), Takes = "time by hand", WhileHeld = true,
            Refuses = asked => asked is { To: null, Much: null } ? new(RefusalKind.NoSuchCommand, "Say how many seconds, or until when.") { Meant = ["wait 0.5", "wait ready", "wait news", "wait step"] }
                : Play.HeldFast is string by ? new(RefusalKind.QuestionWaiting, $"The world is held by {by}.") : null,
        },
        new("world", "Has the world wait for you, or run by itself.", asked =>
        {
            Play.Waits = asked.To is string to ? to == "waits" : !Play.Waits;
            outcome = TimeInWords;
        })
        {
            Plain = true, On = ActsOn.AChoice, Choices = () => ["waits", "runs"], WhileHeld = true,
        },
        new("pause", "Pauses the world. Another 'pause' ends that. Until then you can use what you carry, which takes its time as ever, and let time pass with 'wait'.", _ =>
        {
            // While time passes in a pause, for whatever reason, this ends that, and the pause stays.
            bool passed = Play.Stop();
            Paused = !Paused || passed;
            outcome = Paused ? "The world is paused. Another 'pause' ends that." : $"The pause is over. {TimeInWords}";
        }) { Plain = true, WhileHeld = true },
        new("start", "Leaves this scene and begins another.", asked =>
        {
            Start(asked.To!, shows: true);
            outcome = Array.Find(SceneList.All, scene => scene.Name == asked.To).Says;
        })
        {
            Plain = true, On = ActsOn.AChoice, NeedsOne = true, Choices = () => SceneList.All.Select(scene => scene.Name), WhileHeld = true,
        },
        new("restart", "Begins this scene again.", _ => Reset(shows: true)) { Plain = true, WhileHeld = true },
        new("reload", "Saves the game and goes on from the save, as if you had left and come back. It says what was under way and is lost.", _ => Reload(shows: true))
        {
            Plain = true, WhileHeld = true, Refuses = _ => Scene.Kept() is null ? new(RefusalKind.AgainstTheRules, "This scene is never saved, so there is nothing to go on from.") : null,
        },
        new("save", "Saves the game by hand, in a slot of its own, over the last one made by hand.", _ => outcome = Saves.Save() ? $"Saved: {Saves.In(Saves.ByHand)!.InWords}." : "The game couldn't be saved. What was saved before is still there.")
        {
            Plain = true, WhileHeld = true, Refuses = _ => SceneList.IsSaved(Name) ? null : new(RefusalKind.AgainstTheRules, "This scene is never saved."),
        },
        new("saves", "Lists the saved games, the newest first, and what each was made for.", _ =>
            outcome = $"{(Saves.Lost is null ? "" : "The game wasn't saved when it was last closed. ")}{(Saves.Kept.Count == 0 ? "There are no saved games." : string.Join("; ", Saves.Kept.Reverse().Select(game => game.InWords)) + ".")}") { Plain = true, WhileHeld = true },
        new("load", "Goes on from a saved game, whichever scene it is of.", asked => Load(asked.To!))
        {
            Plain = true, On = ActsOn.AChoice, NeedsOne = true, Choices = () => Saves.Kept.Reverse().Select(game => game.Slot), WhileHeld = true,
        },
        new("autosave", "Has the game save itself, or not. To try it out, writing can be made to fail, and to work again.", asked =>
        {
            if (asked.To is "on" or "off") Saves.IsOn = asked.To == "on";
            if (asked.To is "fails" or "works") Saves.Fails = asked.To == "fails";
            outcome = $"The game {(Saves.IsOn ? "saves itself" : "doesn't save itself")}{(Saves.Fails ? ", and nothing can be written" : "")}.";
        }) { Plain = true, On = ActsOn.AChoice, Choices = () => ["on", "off", "fails", "works"], WhileHeld = true },
        new("loading", "To try out the way from one scene to the next, it can be slow enough to read, or the next one can be made to fail at each of its steps.", asked =>
        {
            if (asked.To is "slow" or "fast") LoadsSlowly = asked.To == "slow";
            else if (asked.To is not null) FailsAt = asked.To;
            outcome = $"Loading is {(LoadsSlowly ? "slow" : "as fast as it can be")}{(FailsAt is null ? "" : ", and comes to nothing the next time")}.";
        }) { Plain = true, On = ActsOn.AChoice, Choices = () => ["slow", "fast", FailsMaking, FailsOnGround, FailsArriving], WhileHeld = true },
        new("log", "Opens the lower-left text log and command line.", _ => OpenLog?.Invoke()) { Plain = true, WhileHeld = true },
    ];

    private static readonly Dictionary<string, Vector2> Ways = new()
    {
        ["forward"] = new(0, 1), ["back"] = new(0, -1), ["left"] = new(-1, 0), ["right"] = new(1, 0),
    };

    internal const string PauseKey = "the pause key";

    /// <summary>
    /// What holds the world so that nothing can be done in it, or null. The way to another place isn't that: whoever is on it can't
    /// act yet, and what they press a moment too early still counts.
    /// </summary>
    private string? HeldFrom(IScene scene, PlayTime play) => Paused && !play.ByHand ? PauseKey : scene.Loads ? null : play.HeldBy;

    /// <summary>How long anything asked for goes on at most when nobody has said how long.</summary>
    private const double Longest = 30;

    /// <summary>How far one walk toward a wind goes at most, in metres.</summary>
    private const double FarthestWalk = 100;

    /// <summary>Why they can't move now. What they asked for while the world is held would come once it goes on, whatever they did in the meantime.</summary>
    private Refusal? CantMove => Scene.Held is string why ? new(RefusalKind.AgainstTheRules, why)
        : Scene.Loads ? new(RefusalKind.NotReady, Scene.Grid is null ? "The ground here is still loading." : "You are on your way.")
        : Play.HeldBy is string by ? new(RefusalKind.QuestionWaiting, $"The world is held by {by}.")
        : Hands is { IsKept: true } ? new(RefusalKind.NotReady, "You are still at something else.") : null;

    private void Go(Asked asked)
    {
        holding = null;
        if (Bearing.Winds.Contains(asked.To)) Going.Begin(Bearing.Toward(asked.To!), Metres(asked), Player.Eyes, Player.Feet);
        else Going.Begin(asked.To!, Player.Feet);
    }

    private Refusal? CantGo(Asked asked) => CantMove
        ?? (!Bearing.Winds.Contains(asked.To) ? asked.Much is null ? null : new(RefusalKind.NoSuchCommand, "So many metres go with a wind, and you go to a thing all the way.") { Meant = [$"go {asked.To}", $"go north {asked.Much:0.##}"] }
            : Going.Along(Player.Eyes, Player.Feet, Bearing.Toward(asked.To!), Metres(asked)) is null ? new(RefusalKind.AgainstTheRules, $"Something stands right before you to the {asked.To}.") : null);

    /// <summary>How far a walk toward a wind goes at most.</summary>
    private static float Metres(Asked asked) => (float)(asked.Much ?? FarthestWalk);

    private void Wait(Asked asked)
    {
        double atMost = asked.Much ?? Longest;
        if (asked.To == "step") Play.LetPass(0);
        else if (asked.To == "ready")
        {
            if (Play.BusyWith is null) outcome = CantMove?.Why ?? "You are ready already, and no time has passed.";
            LetPassUntilReady(atMost);
        }
        else if (asked.To == "news") LetPassUntilNews(atMost);
        else Play.LetPass(atMost);
    }

    private static ArgumentException Unknown(string name) =>
        new($"There is no scene '{name}'. The scenes are {string.Join(", ", SceneList.All.Select(scene => scene.Name))}.", nameof(name));
}

internal sealed record StageBackRequest;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StageBackRequest))]
internal sealed partial class StageBackJson : JsonSerializerContext;
