using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Crossroads.Cubes;
using Crossroads.Holding;
using Crossroads.Island;
using Crossroads.FieldOfWar;
using Crossroads.Player;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds;
using RustyWorlds.Conversing;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Handling;
using RustyWorlds.Maps;
using RustyWorlds.Moving;
using RustyWorlds.Reading;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace Crossroads;

/// <summary>
/// The reference game: named scenes to walk about in, and a notice naming the Rusty Worlds it runs on. The view turns, scenes
/// are chosen and the page is shown at every update, also while the world stands still.
/// </summary>
public sealed class CrossroadsProduct : IEngineProduct, IDebugCommandModuleSource
{
    private readonly IEngineContext engine;
    private readonly Stage stage;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher projection;
    private readonly UiValueBuilder values = new();
    private readonly PlayConsole console;
    private readonly TextLog textLog = new();
    private readonly List<Happening> newHappenings = [];
    private enum OpenPanel : byte { None, Pack, Talk, Commands, Filling, Map, Journal }

    private IScene? logScene;
    private long logHappened;
    private Refusal? lastRefused;
    private OpenPanel lastOpenPanel;
    private int lastPanelActed;
    private string? panelShout;
    private string? panelFailed;
    private bool panelFailedNewer;
    private string publishedTalkSaid = "", publishedPackSaid = "", publishedCommandsSaid = "", publishedFillingSaid = "", publishedMapSaid = "", publishedJournalSaid = "";
    private readonly Overlays overlays;
    private readonly Timings timings;
    private readonly Following following;
    private readonly ViewDebugModule viewDebug;
    private readonly FeelDebugModule feelDebug;
    private readonly UiControlsDebugModule uiControls = new();
    private readonly Pages pages;
    private static readonly Part keys = new("keys"), drawing = new("drawing"), showing = new("the page");
    private static readonly UiIntent QuitIntent = new("crossroads.quit", "crossroads.quit.v1");
    private readonly Func<bool> step;
    private float stepSeconds;
    // The scene whose overlays there are.
    private IScene? drawnOver;
    private bool running, disposed, typing, wasOverhead;
    // From the beginning of an update to its end, and for good once one has thrown.
    private bool broken;

    public CrossroadsProduct(ProductCreateContext context) : this(context.Engine) { }

    internal CrossroadsProduct(IEngineContext engine, Func<ResourcePreparationReadout>? drawn = null)
    {
        this.engine = engine;
        stage = new Stage(engine, new PlayerTuning(), SceneList.All[0].Name, OnDisk.Open(engine), drawn, new DrawnAs(Way.Meshes) { Shadows = true }) { Loading = new() };
        console = new PlayConsole(stage, Heading.Now, () => $"start {stage.Name}");
        stage.OpenLog = () =>
        {
            console.Open();
            console.AtTheLine = true;
        };
        stage.Warns = (says, stands) =>
        {
            Log(says);
            console.Warn(stands ? $"{says} \"go on\" goes on all the same." : says);
        };
        pages = new(new PackPage(new PackWords(stage)), new CommandsPage(), new HotbarPage(), new HotbarRow(), new CompassPage(), new MapPage(), new JournalPage(), new WordsPage(), new TalkPage(), new TravelPage());
        stage.ScrollLog = pages.Words.Scroll;
        overlays = new Overlays(engine.Graphics);
        timings = new Timings(() => $"{stage.Name}, after {(int)stage.Played / 60}:{(int)stage.Played % 60:00} of play");
        stage.Following = following = new Following(stage.View, () => stage.Scene.Followed, overlays);
        viewDebug = new ViewDebugModule(() => stage);
        feelDebug = new FeelDebugModule(() => stage);
        step = () => stage.Step(stepSeconds);
        stream = engine.Ui.OpenStream(new UiStreamRequest("crossroads", "crossroads.room.v1"));
        projection = new UiProjectionPublisher(engine.Ui, stream);
    }

    /// <summary>Where a line for whoever looks after the game goes: the log of the program that runs it.</summary>
    internal Action<string> Log { get; set; } = System.Console.Error.WriteLine;

    internal Stage Stage => stage;
    internal PlayConsole Console => console;
    internal TextLog TextLog => textLog;
    internal Overlays Overlays => overlays;
    internal Timings Timings => timings;
    internal ViewDebugModule ViewDebug => viewDebug;
    internal FeelDebugModule FeelDebug => feelDebug;
    internal UiControlsDebugModule UiControls => uiControls;

    /// <summary>All the words that the page was sent the last time, one after the other, for a test.</summary>
    internal string Sent => System.Text.Encoding.UTF8.GetString(values.Utf8);

    /// <summary>Exact status/callout string published to the named open panel on the last frame, for tests.</summary>
    internal string PublishedPanelSaid(string panel) => panel switch
    {
        "talk" => publishedTalkSaid,
        "pack" => publishedPackSaid,
        "commands" => publishedCommandsSaid,
        "filling" => publishedFillingSaid,
        "map" => publishedMapSaid,
        "journal" => publishedJournalSaid,
        _ => "",
    };

    public void Start()
    {
        running = true;
        engine.GameplayTime.SetRate(stage.Play.Rate);
        BeginTextLog();
        Publish(0, 0, 0);
    }

    private void BeginTextLog()
    {
        textLog.Clear();
        logScene = stage.Scene;
        logHappened = stage.Scene.Happened;
        lastRefused = null;
        ClearPanelMessage();
        string opening = KeyHelp.OpeningLine(stage.Controls);
        if (opening.Length > 0) textLog.Add(TextKind.Notice, opening);
    }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (!running || disposed) return ProductUpdateResult.None;
        if (TryHandleQuit(update.Input)) return ProductUpdateResult.None;
        broken = true;
        ProductUpdateFacts facts = update.Facts;
        using Timings.Update timed = timings.Begin(facts);
        // Intents for the lower-left text & command panel and overland travel work even while the console has the keys or a scene is loading,
        // and require no --live-debug.
        for (int i = 0; i < update.Input.Length; i++)
        {
            if (pages.Words.Do(textLog, console, update.Input[i])) console.Touched();
            if (pages.Travel.Do(update.Input[i], out TravelRequest? travelReq) && travelReq is not null)
            {
                stage.Scene.HandleTravel(travelReq);
                console.Touched();
            }
            uiControls.Hear(update.Input[i]);
        }
        // The console can open and close while something is loading.
        if (stage.Loading!.IsOpen && console.TakesKeys != typing) Types();
        // The way to another scene has the update to itself.
        bool loads = stage.Loads(update.Input, facts.HostElapsedSeconds), began = loads || Keys(update.Input, (float)facts.HostElapsedSeconds);
        // A scene chosen now starts on the next update, with no keys held.
        stepSeconds = (float)facts.FixedDeltaSeconds;
        // A script that is played has a speed of its own.
        uint steps = console.PlaysScript ? facts.AdmittedStepCount : stage.Pace.Steps(stage.Play, facts.AdmittedStepCount, facts.HostElapsedSeconds);
        if (!began) console.Go(steps, step);
        // What is loading comes on also in an update with no step in it, as while the world is held for it.
        if (!loads && facts.AdmittedStepCount == 0) stage.Meanwhile();
        // The Engine is told only when it changes, and updates us either way once it has been told anything.
        double rate = stage.Play.Rate;
        if (rate != facts.GameplayRate) engine.GameplayTime.SetRate(rate);
        stage.Saves.Shown(facts.HostElapsedSeconds);
        SyncTextLog();
        Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds, (int)steps, (float)facts.HostElapsedSeconds);
        broken = false;
        return ProductUpdateResult.None;
    }

    /// <summary>Feeds new scene happenings and refusals into the lower-left text log and any open panel status line without allocating when nothing changed.</summary>
    private void SyncTextLog()
    {
        if (stage.Scene != logScene)
        {
            textLog.Clear();
            logScene = stage.Scene;
            logHappened = stage.Scene.Happened;
            lastRefused = null;
            ClearPanelMessage();
            string opening = KeyHelp.OpeningLine(stage.Controls);
            textLog.Add(TextKind.Notice, opening.Length > 0 ? $"Now in {stage.Name}. {opening}" : $"Now in {stage.Name}.");
        }
        OpenPanel panelNow = CurrentPanel();
        if (panelNow == OpenPanel.None || panelNow != lastOpenPanel || stage.PanelActed != lastPanelActed)
        {
            panelShout = null;
            panelFailed = null;
            panelFailedNewer = false;
            lastOpenPanel = panelNow;
            lastPanelActed = stage.PanelActed;
        }
        if (stage.Refused is { Kind: not RefusalKind.NotReady } refused)
        {
            if (!ReferenceEquals(refused, lastRefused))
            {
                lastRefused = refused;
                panelFailed = null;
                panelFailedNewer = false;
                // While the radial is open showing its own hold-to-confirm hint, keep it in the ring rather than repeating it in the log.
                if (stage.Quick is not { Commands.IsOpen: true } q || refused.Why != q.Commands.HoldForIt)
                    textLog.Add(TextKind.Refusal, refused.Why);
            }
        }
        else
        {
            lastRefused = null;
        }
        if (stage.Scene.Happened != logHappened)
        {
            long now = stage.Scene.Happened;
            if (console.IsOpen)
            {
                // PlayConsole records happenings via Typist.Tells while open, so don't duplicate them.
                logHappened = now;
            }
            else
            {
                newHappenings.Clear();
                stage.Scene.HappenedSince(logHappened, newHappenings);
                logHappened = now;
                for (int i = 0; i < newHappenings.Count; i++)
                {
                    Happening h = newHappenings[i];
                    RecordHappening(h);
                    if (panelNow != OpenPanel.None) NoteForOpenPanel(panelNow, h);
                }
            }
        }
    }

    private void ClearPanelMessage()
    {
        panelShout = null;
        panelFailed = null;
        panelFailedNewer = false;
        lastOpenPanel = CurrentPanel();
        lastPanelActed = stage.PanelActed;
    }

    private OpenPanel CurrentPanel()
    {
        (Search? open, TalkView? talk, Quick? quick, MapView? map, JournalView? journal) = OnPage;
        if (journal is not null) return OpenPanel.Journal;
        if (map is not null) return OpenPanel.Map;
        if (quick is { Fills.IsOpen: true }) return OpenPanel.Filling;
        if (quick is { Commands.IsOpen: true }) return OpenPanel.Commands;
        if (talk is not null) return OpenPanel.Talk;
        if (open is not null) return OpenPanel.Pack;
        return OpenPanel.None;
    }

    private void NoteForOpenPanel(OpenPanel panelNow, in Happening h)
    {
        if (h.What is "missed" or StreetWords.Noticed) return;
        if (h.What is "said" or "foretells" || (h.What == "talk" && panelNow != OpenPanel.Talk))
        {
            string said = stage.Scene.Say(h);
            if (!string.IsNullOrWhiteSpace(said)) panelShout = said;
            return;
        }
        if (h.What == "travel-landing-failed" || h.By == "player" && h.What is "failed" or "broken off")
        {
            string reason = !string.IsNullOrWhiteSpace(h.Why) ? h.Why : stage.Scene.Say(h);
            if (!string.IsNullOrWhiteSpace(reason))
            {
                panelFailed = reason;
                panelFailedNewer = true;
            }
        }
    }

    private static string JoinSaid(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first)) return second ?? "";
        if (string.IsNullOrWhiteSpace(second)) return first;
        if (first.Contains(second, StringComparison.Ordinal)) return first;
        if (second.Contains(first, StringComparison.Ordinal)) return second;
        return $"{first} {second}";
    }

    private void RecordHappening(Happening h)
    {
        if (h.What is "missed" or StreetWords.Noticed) return;
        string said = stage.Scene.Say(h);
        if (string.IsNullOrWhiteSpace(said)) return;
        if (h.What is "talk" or "said" or "foretells")
        {
            string? speaker = h.What == "talk" && h.Who is { Length: > 0 } who && who != "notice" && !said.StartsWith(who, StringComparison.OrdinalIgnoreCase) ? Capitalize(who) : null;
            textLog.Add(TextKind.Speech, said, speaker: speaker);
            return;
        }
        if (h.What == "done" && h.With is "ask" or "read" && h.Why is { Length: > 0 } answer)
        {
            string? speaker = h.Who is { Length: > 0 } who ? Capitalize(who) : null;
            textLog.Add(TextKind.Speech, answer, speaker: speaker);
            return;
        }
        if (h.What == "followed")
        {
            textLog.Add(TextKind.Notice, said);
            return;
        }
        TextKind kind = h.By == "player" || h.What is "take" or "put" or "bandage" or "help" or "meal" or "raw" or "enter" or "leave" or "travel-set-out" or "travel-arrived" or "travel-stepped-down"
            ? TextKind.Deed
            : TextKind.Happened;
        textLog.Add(kind, said, wrong: h.Hurts || h.What is "failed" or "travel-landing-failed");
    }

    private static string Capitalize(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

    public void HandlePausedIntents(ReadOnlySpan<ProductInputEvent> intents)
    {
        if (disposed) return;
        TryHandleQuit(intents);
    }

    private bool TryHandleQuit(ReadOnlySpan<ProductInputEvent> input)
    {
        for (int i = 0; i < input.Length; i++)
        {
            if (!QuitIntent.TryRead(input[i], CrossroadsQuitJson.Default.CrossroadsQuitRequest, out _)) continue;
            if (!broken) stage.Saves.Quit();
            if (engine.Host.Read().ExitAvailable) engine.Host.RequestExit();
            return true;
        }
        return false;
    }

    public void Pause()
    {
        running = false;
        stage.Player.ReleaseInput();
        // The Engine's options menu pauses the game as well.
        stage.LoseKeys("the pause");
    }

    public void Resume()
    {
        running = true;
        stage.Player.ReleaseInput();
        stage.RegainKeys();
    }

    public void Restart()
    {
        stage.Reset();
        Start();
    }

    /// <summary>The game is closed while it runs. One that has broken down is never saved: it would take the place of a good save.</summary>
    public void Shutdown()
    {
        if (!disposed && !broken) stage.Saves.Quit();
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stage.Dispose();
        stream.Dispose();
    }

    public void RegisterDebugCommands(IDebugCommandModuleRegistrar registrar)
    {
        registrar.Register(new PlaytestDebugModule(Observe, Action, [.. tried.Keys, "jump", "crouch", .. Scenes.Keys.All.Select(action => action.Name)], LookBy));
        registrar.Register(new SceneDebugModule(() => stage, Observe));
        registrar.Register(new TimeDebugModule(() => stage, Observe));
        registrar.Register(new PointingDebugModule(() => stage));
        registrar.Register(new FlyingDebugModule(stage.View));
        registrar.Register(viewDebug);
        registrar.Register(feelDebug);
        registrar.Register(uiControls);
        registrar.Register(new FollowDebugModule(following));
        registrar.Register(new PlantsDebugModule(() => stage));
        registrar.Register(new IslandDebugModule(() => stage));
        registrar.Register(new TownDebugModule(() => stage));
        registrar.Register(new ConsoleDebugModule(console));
        registrar.Register(new OverlaysDebugModule(overlays));
        Jumps jumps = new(new Jumping(stage));
        registrar.Register(new JumpDebugModule(() => jumps, stage.Meddling));
        registrar.Register(new CubesDebugModule(stage.Drawn));
        registrar.Register(new PaceDebugModule(stage.Pace, () => stage.Play));
        registrar.Register(new SlowDebugModule(timings));
        registrar.Register(new InspectDebugModule(() => stage.Scene.Inspector, () => stage.Scene.Minds));
        registrar.Register(new HistoryDebugModule(() => stage.Scene.Contents?.Histories, at => stage.Scene.Said(at)));
        registrar.Register(new BlowsDebugModule(() => stage.Scene.Blows));
        registrar.Register(new QuestsDebugModule(() => stage.Scene.Wanted?.Quests, () => stage.Scene.Wanted!.Value.Clock, Village.VillageFacts.TimeOf, stage.Meddling));
        registrar.Register(new FieldOfWarDebugModule(() => stage));
        DeveloperPage[] menu =
        [
            EveryGamesPages.Starts(SceneList.All.Select(scene => (scene.Name, scene.Says)), () => stage.Name, name => $"words.do \"start {name}\"", "words.do restart", first: page =>
            {
                (string heading, string[] lines) = stage.HelpPanel();
                page.Panel(heading, lines);
            }),
            EveryGamesPages.Time(stage.Pace, () => stage.Play, page =>
            {
                page.Under("What the player has too");
                page.Switch("The world waits for you", stage.Play.Waits, "words.do \"world waits\"", "words.do \"world runs\"", "It goes on only while you do something.");
                page.Switch("Pause", stage.Paused, "words.do pause", "words.do pause");
            }),
            EveryGamesPages.OverlaysOf(overlays),
            EveryGamesPages.People(() => stage.Scene.Inspector, views: true),
            EveryGamesPages.Follow(following),
            EveryGamesPages.JumpingAbout(() => jumps, stage.View),
            ViewPage(),
            ControlsPage(),
            EveryGamesPages.Slow(timings, page => page.Button("Keep the world for 300 ms", "scene.dawdle 300", "Something in the next step takes that long, and is found.")),
        ];
        DeveloperPage[] blows = [EveryGamesPages.Blows(() => stage.Scene.Blows)];
        DeveloperPage[] weather = [EveryGamesPages.Weather(() => jumps, () => stage.Scene.WeatherSays)];
        registrar.Register(new MenuDebugModule(() => [menu[0], .. stage.Scene.Pages, .. stage.Scene.Blows is null ? [] : blows, .. jumps.Weathers.Count > 0 ? weather : [], .. menu[1..]]));
        RingDebugModule ring = new(() => stage);
        registrar.Register(ring);
        registrar.Register(new TunablesDebugModule(engine.ContentSource, ring.Sliders, ring.Choose));
    }

    /// <summary>
    /// Takes one step back on whatever is open on top: the typing line first, then whatever the scene or player has open.
    /// False when nothing is open.
    /// </summary>
    internal bool Back()
    {
        if (console.IsOpen)
        {
            console.Close();
            Types();
            return true;
        }
        if (uiControls.IsOpen)
        {
            uiControls.IsOpen = false;
            return true;
        }
        return stage.Back();
    }

    /// <summary>
    /// Turns the view, holds what is held and passes on everything the player did, in the order in which they did it. True when that
    /// began another scene. While the keys belong to the console the game reads none, and no key that was held then stays down for
    /// either.
    /// </summary>
    private bool Keys(ReadOnlySpan<ProductInputEvent> input, float hostSeconds)
    {
        using Timing timing = keys.Time();
        if (Types()) return false;
        stage.BeginInput(hostSeconds);
        (float yaw, float pitch) = (stage.Player.YawDegrees, stage.Player.PitchDegrees);
        IScene before = stage.Scene;
        for (int from = 0, to = 0; from <= input.Length; from = to)
        {
            // Up to the next key, button or notch of the wheel, for that can give the player other keys. What is left when there is none
            // more has the update's time.
            while (to < input.Length && !IsPress(input[to].Kind)) to++;
            bool isLast = to == input.Length;
            if (!isLast) pages.Row.Hear(input[to++]);
            if (!isLast && stage.Point(pages, input[to - 1]))
            {
                console.Touched();
                continue;
            }
            if (!isLast && input[to - 1] is { Kind: InputEventKind.Key, Keyboard: KeyboardControl.Escape, Edge: InputEdge.Pressed })
            {
                if (Back()) console.Touched();
                continue;
            }
            if (!isLast && stage.Opened is null && input[to - 1] is { Kind: InputEventKind.ControllerButton, ControllerButton: ControllerButton.Button1, Edge: InputEdge.Pressed } && Back())
            {
                console.Touched();
                continue;
            }
            FpsInputFrame frame = stage.Read(input[from..to], consumeInterval: isLast);
            if (frame.Movement != Vector2.Zero || yaw != stage.Player.YawDegrees || pitch != stage.Player.PitchDegrees) console.Touched();
            if (!isLast && input[to - 1] is { Kind: InputEventKind.Clear } lost)
            {
                if (lost.ClearReason is InputClearReason.PointerLockLoss or InputClearReason.ControlRevisionChange
                    && stage.Quick is { Commands.IsOpen: true } quick)
                {
                    // Entering the Ringed control set (ControlRevisionChange) or unlocking the cursor (PointerLockLoss)
                    // must not slam a held radial shut; keep it open for page keyup/let-go while dropping stale gameplay holds.
                    quick.KeepOpenForPointerUnlock();
                }
                else
                {
                    stage.LoseKeys(lost.ClearReason == InputClearReason.FocusLoss ? "another window" : "the window");
                    stage.RegainKeys();
                }
            }
            // Escape is the Engine's, which opens its menu with it.
            bool heard = isLast || input[to - 1] is not { Kind: not InputEventKind.Wheel, Edge: InputEdge.Pressed } || input[to - 1] is { Kind: InputEventKind.Key, Keyboard: KeyboardControl.Escape };
            foreach (ActionEvent one in stage.Controls.Happened)
            {
                heard |= one.Edge == ActionEdge.Pressed;
                if (one is { Edge: ActionEdge.Pressed } && one.Action == Scenes.Keys.Type && !isLast && input[to - 1].Kind != InputEventKind.Key)
                {
                    // This is for a button. Of a key the page hears itself, and opens and shuts the line with it. In a window it can hear of
                    // it later than the game does, and would shut again what the same press has opened here.
                    console.Open();
                    console.AtTheLine = true;
                }
                if (!stage.Press(one)) continue;
                console.Touched();
                if (stage.Scene != before || stage.Loading!.IsOpen) return true;
            }
            if (!heard) stage.Unheard();
            if (isLast) break;
            if (Types()) return false;
        }
        if (stage.Use(hostSeconds)) console.Touched();
        return false;
    }

    /// <summary>Gives the keys to the console or back to the game when that has changed. True while the console has them.</summary>
    private bool Types()
    {
        if (console.TakesKeys != typing)
        {
            typing = !typing;
            stage.Player.LetGoOfSticks();
            if (typing) stage.LoseKeys("the console");
            else stage.RegainKeys();
        }
        if (typing) stage.Hold(default);
        return typing;
    }

    private static bool IsPress(InputEventKind kind) => kind is InputEventKind.Key or InputEventKind.PointerButton or InputEventKind.ControllerButton or InputEventKind.Wheel or InputEventKind.Clear
        // What is asked for on a page comes in its order among the keys.
        or InputEventKind.DirectProductPayload or InputEventKind.MappedProductPayload;

    /// <summary>
    /// What the page has of what is open. Beneath the line in which one types it has none of it, nor beneath what is loading: there nothing takes
    /// a click or a key, and a drawing that the page asks for once isn't lost with everything else it says meanwhile. It asks when it is shown
    /// that again.
    /// </summary>
    internal (Search? Open, TalkView? Talk, Quick? Quick, MapView? Map, JournalView? Journal) OnPage => console.IsOpen || stage.Loading is { IsOpen: true } ? default
        : (stage.Hands is { Key.Showing: null, Search: { IsOpen: true } search } && stage.Talking is not { IsOpen: true } ? search : null,
           stage.Talking is { IsOpen: true } talking ? talking.View : null,
           stage.Quick, stage.Map is { IsOpen: true } map ? map : null, stage.Notebook is { IsOpen: true } book ? book.View : null);

    private void Publish(double worldSeconds, int steps, float hostSeconds)
    {
        following.Look(steps * stepSeconds, hostSeconds);
        // Where they point is worked out last, so that the key does what the words on the screen say.
        stage.Look();
        using (drawing.Time())
        {
            stage.Player.View.HandFovOverride = viewDebug.HandFovOverride ?? stage.Scene.HandFieldOfViewDegrees;
            stage.Player.View.WorldFovOverride = viewDebug.WorldFovOverride;
            stage.Player.VisualOffset = viewDebug.MotionDemo ? viewDebug.DemoOffset(stage.Played) : stage.Scene.ViewOffset;
            ViewClearance clearance = new(stage.Scene.Ground.Barriers, stage.Scene.WaterUnder(stage.Player.Eyes));
            if (stage.Scene.OverheadCamera is CameraPose overhead && !stage.View.IsUp)
            {
                wasOverhead = true;
                ViewLens lens = stage.Player.View.Lens(stage.Player.Input);
                stage.Scene.SetViewportInfo((float)lens.WorldFovDegrees, 16f / 9f);
                stage.Scene.SeenFrom(overhead.Position);
                stage.Player.PublishPose(worldSeconds, overhead, stage.Scene.DrawnTo);
            }
            else
            {
                if (wasOverhead)
                {
                    wasOverhead = false;
                    stage.Scene.SeenFrom(stage.View.IsUp ? stage.View.Eyes : null);
                    stage.Player.View.Cut();
                }
                stage.Player.Publish(worldSeconds, stage.View, in clearance, worldHeld: !stage.Play.Goes);
            }
            stage.Scene.Publish();
            DrawOver(steps);
        }
        using Timing timing = showing.Time();
        values.Clear();
        (Search? open, TalkView? talk, Quick? quick, MapView? map, JournalView? journal) = OnPage;
        // What is on top says what somebody called out and why nothing came of the last thing they did.
        string why = panelFailedNewer ? (panelFailed ?? stage.Refused?.Why ?? "") : (stage.Refused?.Why ?? panelFailed ?? "");
        string panelSaid = JoinSaid(panelShout, why);
        string packBase = JoinSaid(panelSaid, open?.Stayed);
        string packSaid = packBase.Length > 0 ? packBase : stage.Hands?.AtIt ?? "";
        bool rings = quick is { Commands.IsOpen: true }, fills = quick is { Fills.IsOpen: true };
        publishedTalkSaid = talk is null ? "" : panelSaid;
        publishedPackSaid = open is null || fills ? "" : packSaid;
        publishedCommandsSaid = !rings || fills ? "" : panelSaid;
        publishedFillingSaid = fills ? panelSaid : "";
        publishedMapSaid = map is null ? "" : panelSaid;
        publishedJournalSaid = journal is null ? "" : panelSaid;
        // The compass is put away with a screen open, which has its own lines up there.
        bool travelOpen = stage.Scene.TravelOpen;
        bool covered = travelOpen || uiControls.IsOpen || map is not null || journal is not null || rings || fills || talk is not null || stage.Hands is { IsOpen: true };
        projection.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("scene", values.String(stage.Name)),
            ("time", values.String(stage.TimeInWords)),
            ("notice", values.String(travelOpen ? "" : stage.Notice)),
            ("panel", values.String(travelOpen || stage.View.IsUp ? "" : stage.Scene.Panel)),
            ("saving", values.String(stage.Saves.Sign)),
            // The page draws what is open, and the short prompt under the crosshair is for the rest.
            ("use", values.String(travelOpen || stage.View.IsUp || uiControls.IsOpen || open is not null || talk is not null || rings || fills || map is not null || journal is not null ? "" : stage.PromptText)),
            ("talk", pages.Talk.Write(values, talk, n => n <= Scenes.Keys.Numbers.Length ? stage.Controls.Label(Scenes.Keys.Numbers[n - 1]) : "", publishedTalkSaid, talk is null ? "" : stage.Talking!.KeysHelp)),
            ("pack", pages.Pack.Write(values, open, publishedPackSaid, open is null ? "" : stage.Hands!.DoesWhat(open))),
            ("packInMenu", values.Boolean(stage.Scene.PackInMenu)),
            ("controlsPage", values.Boolean(uiControls.IsOpen)),
            ("commands", pages.Commands.Write(values, quick?.Commands, publishedCommandsSaid, rings ? quick!.KeysHelp : "", rings ? quick!.OpenButtons : null, n => n <= Scenes.Keys.Numbers.Length ? stage.Controls.Label(Scenes.Keys.Numbers[n - 1]) : "", types: !stage.Controls.OnController, openKeys: rings ? quick!.OpenKeys : null)),
            // Show the hotbar tray over the pack or once the player opens filling (B / "Fill the hotbar" / dragging), not cluttering Q over the text log.
            ("filling", pages.Hotbar.Write(values, quick?.Fills, open is not null, (row, place) => row == 0 ? stage.Controls.Label(Scenes.Keys.Numbers[place - 1]) : $"{place}", publishedFillingSaid, fills ? quick!.KeysHelp : "")),
            ("compass", pages.Compass.Write(values, stage.View.IsUp || covered ? null : stage.Compass)),
            ("map", pages.Map.Write(values, map, publishedMapSaid, map is null ? "" : stage.MapKeysHelp, types: !stage.Controls.OnController)),
            ("travel", pages.Travel.Write(values, console.IsOpen || stage.Loading is { IsOpen: true } ? null : stage.Scene.OverlandTravel)),
            ("journal", pages.Journal.Write(values, journal, publishedJournalSaid, journal is null ? "" : stage.Notebook!.KeysHelp, types: !stage.Controls.OnController)),
            ("loading", LoadingPage.Write(values, stage.Loading!, stage.GoesOnBy)),
            ("words", pages.Words.Write(values, textLog, console, hidden: stage.Loading is { IsOpen: true } && !console.IsOpen)),
            ("vitals", WriteVitals(values)),
            ("open", values.Boolean(covered)),
            // While its places are there to be filled, or the radial/conversation uses 1–8, this row isn't shown.
            ("hotbar", travelOpen || console.IsOpen || stage.View.IsUp || uiControls.IsOpen || rings || talk is not null || quick?.Fills is not null && (open is not null || fills) ? values.Null() : pages.Row.Write(values, stage)),
            ("typingKeys", values.Array(Array.ConvertAll(stage.KeysHelp.Typing, values.String))),
            ("menuKeys", values.Array(Array.ConvertAll(stage.KeysHelp.Menu, values.String))),
            // Somebody may have opened the console from outside, and the page shows it then.
            ("typing", values.Boolean(console.IsOpen))));
    }

    private uint WriteVitals(UiValueBuilder builder)
    {
        SceneVitals? sceneVitals = stage.Scene.Vitals;
        double health = sceneVitals?.Health ?? 100d;
        double maxHealth = sceneVitals?.MaxHealth ?? 100d;
        bool healthLow = maxHealth > 0d && (health / maxHealth) <= 0.25d;

        SprintStamina bodyStamina = stage.Player.Stamina;
        double staminaMax = bodyStamina.Maximum;
        double staminaShare = sceneVitals?.StaminaShare is double sceneShare
            ? Math.Min(bodyStamina.Share, Math.Clamp(sceneShare, 0d, 1d))
            : bodyStamina.Share;
        double staminaVal = Math.Round(staminaShare * staminaMax, 1);
        bool staminaExhausted = bodyStamina.Exhausted || (sceneVitals?.StaminaExhausted ?? false);
        bool staminaDraining = bodyStamina.IsDraining;
        bool staminaLow = staminaExhausted || staminaShare <= 0.25d;

        List<uint> gauges =
        [
            builder.Object(
                ("id", builder.String("health")),
                ("label", builder.String("Vitality")),
                ("value", builder.Number(Math.Round(health, 1))),
                ("max", builder.Number(Math.Round(maxHealth, 1))),
                ("text", builder.String($"{Math.Round(health)} / {Math.Round(maxHealth)}")),
                ("tone", builder.String("health")),
                ("low", builder.Boolean(healthLow)),
                ("tooltip", builder.String("Health — keep above zero to stay on your feet."))),
            builder.Object(
                ("id", builder.String("stamina")),
                ("label", builder.String("Stamina")),
                ("value", builder.Number(staminaVal)),
                ("max", builder.Number(Math.Round(staminaMax, 1))),
                ("text", builder.String($"{Math.Round(staminaVal)} / {Math.Round(staminaMax)}")),
                ("tone", builder.String("stamina")),
                ("low", builder.Boolean(staminaLow)),
                ("exhausted", builder.Boolean(staminaExhausted)),
                ("draining", builder.Boolean(staminaDraining)),
                ("tooltip", builder.String("Spent by sprinting (Shift) and heavy combat strikes."))),
        ];

        if (sceneVitals?.ExtraGauges is { Count: > 0 } extras)
        {
            for (int i = 0; i < extras.Count; i++)
            {
                SceneVital g = extras[i];
                gauges.Add(builder.Object(
                    ("id", builder.String(g.Id)),
                    ("label", builder.String(g.Label)),
                    ("value", builder.Number(g.Value)),
                    ("max", builder.Number(g.Max)),
                    ("text", builder.String(g.Text ?? $"{Math.Round(g.Value)} / {Math.Round(g.Max)}")),
                    ("tone", builder.String(g.Tone)),
                    ("low", builder.Boolean(g.Low)),
                    ("exhausted", builder.Boolean(g.Exhausted)),
                    ("draining", builder.Boolean(g.Draining)),
                    ("hidden", builder.Boolean(g.Hidden)),
                    ("tooltip", builder.String(g.Tooltip ?? ""))));
            }
        }

        List<uint> effects = [];
        if (stage.Player.LastStep.Sprinting)
        {
            effects.Add(builder.Object(
                ("id", builder.String("sprinting")),
                ("label", builder.String("Sprinting")),
                ("kind", builder.String("buff")),
                ("tooltip", builder.String("Running at full pace (Shift)."))));
        }
        if (bodyStamina.Exhausted)
        {
            effects.Add(builder.Object(
                ("id", builder.String("exhausted")),
                ("label", builder.String("Exhausted")),
                ("kind", builder.String("ailment")),
                ("tooltip", builder.String("Catch your breath until stamina recovers."))));
        }
        if (sceneVitals?.Effects is { Count: > 0 } sceneEffects)
        {
            for (int i = 0; i < sceneEffects.Count; i++)
            {
                SceneVitalEffect ef = sceneEffects[i];
                effects.Add(builder.Object(
                    ("id", builder.String(ef.Id)),
                    ("label", builder.String(ef.Label)),
                    ("kind", builder.String(ef.Kind)),
                    ("badge", builder.String(ef.Badge ?? "")),
                    ("tooltip", builder.String(ef.Tooltip ?? ""))));
            }
        }

        return builder.Object(
            ("portrait", builder.String("product-content/ui-art/portrait-wayfarer.png")),
            ("caption", builder.String("Wayfarer")),
            ("gauges", builder.Array(gauges.ToArray())),
            ("effects", builder.Array(effects.ToArray())));
    }

    private DeveloperPage ViewPage() => new("view", "View & lenses", page =>
    {
        PlayerBody player = stage.Player;
        FirstPersonView view = player.View;
        ViewLens lens = view.Lens(player.Input);
        ViewFraming framing = lens.Framing(0.55f, 16f / 9f);
        string handNow = viewDebug.HandFovOverride is null ? "Scene default"
            : viewDebug.HandFovOverride == 0f ? "Follow world (0°)"
            : $"{viewDebug.HandFovOverride:0.#}°";
        string worldNow = viewDebug.WorldFovOverride is null ? "Player option" : $"{viewDebug.WorldFovOverride:0.#}°";
        page.Under("World and held-item lenses");
        page.Choice("Hand lens", handNow,
        [
            ("Scene default", "view.hand-lens default"),
            ("Follow world (0°)", "view.hand-lens 0"),
            ("Chaos fixed (55.1°)", "view.hand-lens 55.1"),
        ]);
        page.Choice("World FOV", worldNow,
        [
            ("Player option", "view.world-fov default"),
            ("Narrow (55°)", "view.world-fov 55"),
            ("Chaos default (75°)", "view.world-fov 75"),
            ("Wide (100°)", "view.world-fov 100"),
        ]);
        page.Under("Purely visual eye motion");
        page.Switch("Visual eye motion demo", viewDebug.MotionDemo, "view.motion-demo on", "view.motion-demo off",
            "Bounded visual motion scaled by Engine Camera Motion; never alters Gaze.");
        page.Under("Controller stick");
        page.Switch("Stick aiming help", stage.Stick.Tuning.AssistEnabled, "view.stick-help on", "view.stick-help off",
            "Crossroads enables stick pointing help; mouse deltas never get stick curves or help.");
        page.Switch("Stick fine aim (45% turn)", stage.FineAim, "view.fine-aim on", "view.fine-aim off",
            "Slows stick turning without requiring aim assistance; leaves mouse unchanged.");
        page.Under("Live readout");
        Gaze gaze = player.Gaze;
        CameraPose drawn = view.LastDrawnPose;
        page.Says($"World FOV: {lens.WorldFovDegrees:0.#}° · Hand lens: {(lens.HandFovDegrees > 0 ? $"{lens.HandFovDegrees:0.#}° (fixed)" : $"{lens.EffectiveHandFovDegrees:0.#}° (follows world)")} · Engine Camera Motion: {player.Input.CameraMotion:0.##}");
        page.Says($"Hand frustum at 0.55 m (16:9): ±{framing.HalfWidth:0.000} m × ±{framing.HalfHeight:0.000} m (world: ±{framing.WorldHalfWidth:0.000} m × ±{framing.WorldHalfHeight:0.000} m)");
        page.Says($"Gaze eyes: ({gaze.Eyes.X:0.000}, {gaze.Eyes.Y:0.000}, {gaze.Eyes.Z:0.000}) · Drawn eyes: ({drawn.Position.X:0.000}, {drawn.Position.Y:0.000}, {drawn.Position.Z:0.000}) · Roll: {view.LastRollDegrees:0.00}°");
    });

    private DeveloperPage ControlsPage() => new("controls", "Page controls", page =>
    {
        page.Under("Shared page controls");
        page.Switch("Show controls showcase", uiControls.IsOpen, "ui.controls on", "ui.controls off",
            "Displays all six shared RustyWorlds page controls (range, cycler, stepper, select-list, scrollbar, tooltip) on one test page.");
    });

    /// <summary>Draws what a developer has switched on, about the player, or about the ground under the view while that flies.</summary>
    private void DrawOver(int steps)
    {
        IScene scene = stage.Scene;
        if (drawnOver != scene)
        {
            overlays.Are((drawnOver = scene).Overlays(engine));
            scene.Draws(overlays);
        }
        if (overlays.On.Count == 0) return;
        Vector3 eyes = stage.View.Eyes;
        overlays.Draw(scene.PlayersPlace, stage.View.IsUp ? eyes with { Y = scene.GroundUnder(eyes) ?? eyes.Y } : stage.Player.Feet, steps, fromWithin: !stage.View.IsUp);
    }

    /// <summary>What the page has of its own for the pointer.</summary>
    internal sealed record Pages(PackPage Pack, CommandsPage Commands, HotbarPage Hotbar, HotbarRow Row, CompassPage Compass, MapPage Map, JournalPage Journal, WordsPage Words, TalkPage Talk, TravelPage Travel);

    private DebugCommandResult Observe()
    {
        PlayerBody player = stage.Player;
        Vector3 feet = player.Feet;
        return DebugCommandResult.Success(new JsonObject
        {
            ["worlds"] = new JsonObject { ["version"] = WorldsBuild.Version, ["greeting"] = Sample.Greeting },
            ["scene"] = stage.Name,
            ["loading"] = stage.Loading?.InWords,
            ["world"] = stage.TimeFacts(),
            ["facts"] = stage.Scene.Observe(),
            ["feet"] = new JsonArray(feet.X, feet.Y, feet.Z),
            ["yawDegrees"] = player.YawDegrees,
            ["pitchDegrees"] = player.PitchDegrees,
            ["grounded"] = player.Grounded,
            ["view"] = FlyingDebugModule.Facts(stage.View),
        }.ToJsonString());
    }

    /// <summary>What a tool can do as the player would, by the action it presses and for how long. The others are pressed for a moment.</summary>
    private static readonly Dictionary<string, (string Presses, double Milliseconds)> tried = new()
    {
        ["forward"] = ("forward", 500), ["back"] = ("back", 500), ["left"] = ("left", 500), ["right"] = ("right", 500),
        ["reset"] = ("restart", 100), ["wait"] = ("world", 100), ["strike-hard"] = ("strike", 600), ["uses"] = ("use", 600), ["next-use"] = ("line-down", 100),
    };

    /// <summary>The key it has now, in the words in which a browser names keys. A tool presses that one.</summary>
    private PlaytestAction Action(string id)
    {
        (string presses, double milliseconds) = tried.GetValueOrDefault(id, (id, 100));
        return KeyHelp.Codes(stage.Controls, presses) is [string key, ..] ? new(id, key, milliseconds, milliseconds == 500) : new(id, "", 0, false, false, "There is no key for it.");
    }

    private DebugCommandResult LookBy(double yawDegrees, double pitchDegrees)
    {
        if (!double.IsFinite(yawDegrees) || !double.IsFinite(pitchDegrees) || Math.Abs(yawDegrees) > 360 || Math.Abs(pitchDegrees) > 180)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Look is in degrees: yaw within 360, pitch within 180.");
        stage.Player.LookBy(yawDegrees, pitchDegrees);
        return Observe();
    }
}

internal sealed record CrossroadsQuitRequest;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CrossroadsQuitRequest))]
internal sealed partial class CrossroadsQuitJson : JsonSerializerContext;
