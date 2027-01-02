using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Rusty.Engine.Input;
using RustyWorlds.Hotbars;
using RustyWorlds.Maps;
using RustyWorlds.Reading;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>What a game gives so that it can be played by typing: its hands, its eyes and its time. A new scene gives new ones.</summary>
public interface ITypedGame
{
    /// <summary>What the place the player is in is called.</summary>
    string Scene { get; }

    /// <summary>For how long it has been played, in seconds of play.</summary>
    double Played { get; }

    Sight Sight { get; }
    Actions Actions { get; }
    PlayTime Time { get; }

    /// <summary>The walk the player is on or was on last. Null when there has been none, or not since they were set down elsewhere.</summary>
    Going? Going { get; }

    /// <summary>
    /// The grid the player walks by where they are, or null while their ground loads. When it is another one they are on other
    /// ground, and their map begins anew.
    /// </summary>
    WalkGrid? Grid { get; }

    Vector3 Feet { get; }
    Vector3 Eyes { get; }

    /// <summary>Which way the player faces, in radians (<see cref="Facing"/>).</summary>
    float Yaw { get; }

    /// <summary>The one way to ask for anything, whoever asks.</summary>
    Refusal? Ask(Asked asked);

    /// <summary>Calls off whatever goes on by itself because the player asked for it: a walk, or time let pass by hand.</summary>
    void Stop();

    /// <summary>Everything there is to the world as it stands, to the last digit, for its mark. Whatever decides what comes next belongs in it, such as a pause or how long until the next blow.</summary>
    string Everything();

    /// <summary>What there is to say of what was asked for last, beside what happened, or null.</summary>
    string? Outcome => null;

    /// <summary>The lines that can be typed next, when what was asked for last was a list of what can be done with something, or null.</summary>
    IReadOnlyList<Offer>? Offered => null;

    /// <summary>The player's keys, which can be read and changed by typing "keys", or null in a game that has none.</summary>
    PlayerControls? Controls => null;

    /// <summary>What of the player's keys asks for one of the <see cref="Actions"/>, by its name, so that "help" can say it.</summary>
    IEnumerable<InputAction> KeysFor(string action) => [];

    /// <summary>
    /// Whoever reads what the player notices, or null. The game has <see cref="Sight"/> look after every step and then tells them of
    /// it. While there is nobody it does neither.
    /// </summary>
    Typist? Typist { get; set; }

    /// <summary>Whether something is loading that the world waits for. What was asked for goes on afterwards, as if no time had passed.</summary>
    bool Loads => false;

    /// <summary>
    /// What the screen between two scenes says while it is there, or null. Lines that are typed then wait until it has gone, also those that only
    /// read, for there is nothing yet that they could tell of.
    /// </summary>
    string? Loading => null;

    /// <summary>Goes on without what that screen waits for, when it says that it doesn't come. False when it says no such thing.</summary>
    bool GoOn() => false;

    /// <summary>What the player has laid ready, in a game that has a hotbar, and the ring of commands of their own. Whoever types can read and fill both.</summary>
    Hotbar? Hotbar => null;
    Hotbar? OwnCommands => null;

    /// <summary>The player's maps, or null in a game without. Whoever types can read them, and put marks on them.</summary>
    MapBook? Maps => null;

    /// <summary>What the player has read and written, or null in a game without. Whoever types reads it there, and writes notes.</summary>
    Journal? Journal => null;

    /// <summary>
    /// Current screen and input focus for blind observation, or null to derive it from <see cref="Loads"/>, <see cref="Loading"/>,
    /// and <see cref="Time"/>. Games with open panels (pack, journal, map, conversation) can return <see cref="FocusState.OnScreen"/>.
    /// </summary>
    FocusState? Focus => null;

    /// <summary>
    /// Player-known secondhand reports, tracks, or sightings with age and source (never live ground truth of hidden targets).
    /// </summary>
    IReadOnlyList<Reported> Reports => [];
}

/// <summary>
/// Plays a game by typed lines: it has the game do what a line asks, watches while that takes its time, stops it when
/// something new happens, and says what came of it and how things are now.
/// <para>The game steps itself as it always does and tells it of every step, once <see cref="Sight"/> has looked. So a small
/// program that steps as fast as it can and a window that keeps time both play the same game.</para>
/// </summary>
public sealed class Typist
{
    /// <summary>No command goes on for longer than this without being asked again, in seconds of play, unless it was told how long.</summary>
    public const double LongEnough = 30;

    /// <summary>How near someone is within reach, and for how long something has to have been over to be new again.</summary>
    private const float Reach = 1.5f;
    private const double Again = 5;

    /// <summary>After so many commands the script has the world's mark, even when nobody has asked for marks.</summary>
    private const int MarkAfter = 10;

    private readonly ITypedGame game;
    private readonly List<Fact> facts = [];
    private readonly List<string> script = [], said = [];
    private readonly List<Told> happened = [];
    private readonly List<Alert> news = [];

    // Who was hostile and in view, who within reach, and when last. Who was at an attack on the player, and where everyone stood.
    private readonly Dictionary<string, double> hostile = new(StringComparer.Ordinal), near = new(StringComparer.Ordinal);
    private readonly HashSet<string> attacking = new(StringComparer.Ordinal);
    private Dictionary<string, Vector3> stood = new(StringComparer.Ordinal), stands = new(StringComparer.Ordinal);
    private Sight sight;
    // What they have seen of the ground they are on, or null while it loads.
    private SeenGround? ground;
    private Vector3 feet, began, origin;
    private Answer answer;
    private string came = "";
    private double took, atMost, step;
    private long told;
    // What was asked for last and how it was typed, and for how long it may go on if that was said.
    private Asked asked;
    private string typed = "";
    // Which line of the script it is.
    private int at;
    private double? limit;
    private int marks, unmarked;
    // Whether the last line had the game do something, whether they have only just come into a scene, where nothing is new, and
    // whether something cut the command short.
    private bool acted, arriving, cut;

    // Whether they were set down elsewhere before the last line was done, and whether nobody has looked about since they came here.
    private bool carried, unseen;

    // Whether something else was typed meanwhile, whether the scene was left in the middle of it, and whether it began one.
    private bool ending, gone, afresh;

    // Whether another scene is being made that this line has asked for.
    private bool comes;

    /// <param name="game">What is played.</param>
    /// <param name="heading">What the script begins with, as comments, such as the versions it is played on.</param>
    public Typist(ITypedGame game, params string[] heading)
    {
        this.game = game;
        script.AddRange(heading);
        sight = game.Sight;
        Arrive();
        answer = new Answer("", Stand());
    }

    /// <summary>Whether what was asked for still goes on.</summary>
    public bool UnderWay { get; private set; }

    /// <summary>What was typed for what goes on now, or null.</summary>
    public string? Doing => UnderWay ? answer.Asked : null;

    /// <summary>Told of everything the player notices as it happens, also while a command goes on.</summary>
    internal Action<Told>? Tells { get; set; }

    /// <summary>Multicast notice hook for blind observation sessions, independent of <see cref="Tells"/>.</summary>
    internal event Action<Told>? Noticed;

    /// <summary>Current alerts buffered for the command in flight or last completed.</summary>
    internal IReadOnlyList<Alert> CurrentAlerts => news;

    /// <summary>Player-blind explored ground map for the current walk grid, or null while loading.</summary>
    internal SeenGround? Ground => ground;

    /// <summary>Where the player stood when the current scene began (shifted with <see cref="MoveOrigin"/>).</summary>
    internal Vector3 Origin => origin;

    /// <summary>Reads how things stand right now without spending game time, mutating the script, or clearing unread events.</summary>
    internal Now PeekNow()
    {
        Elsewhere();
        TakeMap();
        if (!Loads && game.Grid is WalkGrid grid)
        {
            if (ground?.Grid != grid) ground = new SeenGround(sight, grid);
            ground.Look(game.Feet);
        }
        return Stand();
    }

    /// <summary>
    /// Whether each answer gives the world's mark, and the script has them all. Otherwise it has one every ten commands, so that
    /// a game which later goes another way is always found out.
    /// </summary>
    public bool Marks { get; set; }

    /// <summary>The game as a script: each command so far, with notes, marks and expectations. Playing them again gives the same game.</summary>
    public IReadOnlyList<string> Script => script;

    /// <summary>
    /// What can be typed besides the game's actions. None of it takes time or changes anything. In a game with
    /// <see cref="ITypedGame.Controls"/> there is "keys" as well, in one with a hotbar "hotbar" and "commands", and in
    /// one with <see cref="ITypedGame.Maps"/> "compass" and more to "map".
    /// </summary>
    public static IReadOnlyList<Command> Asides { get; } =
    [
        new("look [who or what]", "Tells you everything you see, or more about one thing."),
        new("map", "Draws the ground you have seen, from above."),
        new("help [word]", "Lists everything you can type, or says more about one of them."),
        new("note <words>", "Writes something down for whoever reads this game later."),
        new("mark [words]", "Marks this moment, to be looked at later."),
        new("within <seconds> <command>", "Does that for no longer than so many seconds of play, but ends no blow in the middle."),
        new("expect [not] <what is so>", "Says whether something is so, for a script that checks itself: 'expect NAME' that you see it, 'expect NAME dead' what shows of it, 'expect health over 0.5' something about yourself, 'expect told WORDS' something you were told in this scene, 'expect came WORDS' what the last answer said, and 'expect not NAME' the opposite."),
    ];

    // The first words of them, which no action may have.
    private static readonly HashSet<string> asides = new(Asides.Select(aside => aside.Form.Split(' ')[0]), StringComparer.Ordinal);
    internal static bool IsAside(string name) => name == KeyWords.Name || HotbarWords.Has(name) || name is MapWords.Compass or JournalWords.Journal || asides.Contains(name);

    internal static IReadOnlyList<Command> AsidesOf(ITypedGame game) => [.. Asides, .. game.Controls is null ? (Command[])[] : [KeyWords.Command], .. HotbarWords.For(game), .. MapWords.For(game), .. JournalWords.For(game)];

    /// <summary>Does what a line asks, with as many steps as that takes.</summary>
    /// <param name="line">What was typed.</param>
    /// <param name="step">One step of the game. False when it didn't go on. While the game loads, this is what waits for it.</param>
    public Answer Do(string line, Func<bool> step)
    {
        Begin(line);
        while (UnderWay) Go(1, step);
        return Answer();
    }

    /// <summary>
    /// Goes on with what a line began (<see cref="Begin"/>), for up to so many steps. For a game that has to go back to the Engine in
    /// between, such as one whose ground is loaded as they walk and becomes solid only once the Engine has been called again.
    /// </summary>
    /// <param name="steps">How many steps it may take now. It takes fewer when what was asked for is over, and when the game stands still for something that loads.</param>
    /// <param name="step">One step of the game. False when it didn't go on.</param>
    public void Go(int steps, Func<bool> step)
    {
        for (; steps > 0 && UnderWay; steps--)
        {
            if (step()) continue;
            Stood();
            return;
        }
    }

    /// <summary>The game didn't go on although something is under way. Unless it is loading, that is the end of it.</summary>
    internal void Stood()
    {
        if (Elsewhere()) return;
        if (UnderWay) Go();
        if (!Loads) End();
    }

    /// <summary>
    /// Ends what goes on because something else was typed, as soon as the player can begin anything. The script then says for how
    /// long it went on, so that it ends there again. False while they can't yet.
    /// </summary>
    internal bool Cut()
    {
        if (!UnderWay || Elsewhere()) return true;
        ending = true;
        Go();
        return !UnderWay;
    }

    /// <summary>Ends what goes on at once, also in the middle of a blow, because nobody types any more.</summary>
    internal void Leave()
    {
        if (Cut()) return;
        script[at] = Number($"within {took:0.###} {typed}");
        game.Stop();
        End();
    }

    /// <summary>Marks can come onto the map and go from it while no time passes, by typing or by hand, and then nothing has looked since.</summary>
    internal void TakeMap()
    {
        if (Loads || game.Sight != sight || game.Maps is not MapBook book || (book, book.Revision) == map) return;
        map = (book, book.Revision);
        sight.TakeMap();
    }

    private (MapBook? Book, long Revision) map;

    /// <summary>Answers a line that only reads, also while something goes on: look, map and help. Null for any other.</summary>
    internal Answer? Read(string line)
    {
        TakeMap();
        string[] words = Words(line);
        return words.Length > 0 && words[0].ToLowerInvariant() is "look" or MapWords.Map or MapWords.Compass or JournalWords.Journal or "help" && !MapWords.Changes(words) && !JournalWords.Changes(words) ? Aside(new Answer(line.Trim(), Stand()), words) : null;
    }

    /// <summary>
    /// Goes on reading after a while in which nobody did. Everything in view is there already, and what happened meanwhile isn't
    /// told: whether the player noticed it was never asked.
    /// </summary>
    internal void Resume()
    {
        long before = told;
        Arrive();
        happened.Clear();
        told = before;
    }

    /// <summary>
    /// Takes in that the player is in another scene by nothing that was typed, but by a key or a tool. What was under way is over
    /// then. True when there was anything.
    /// </summary>
    internal bool Elsewhere()
    {
        if (game.Sight == sight)
        {
            if (!unseen || Loads) return false;
            // No step has been made since they came here.
            LookAbout();
            if (arriving) news.Clear();
            return false;
        }
        if (UnderWay && comes)
        {
            // This is where the line itself wanted them to go, and it took a while.
            comes = false;
            Arrive();
            (arriving, afresh) = (true, game.Played == 0);
            return false;
        }
        bool was = gone = UnderWay;
        End();
        Arrive();
        return was;
    }

    private bool Loads => game.Loads || game.Loading is not null;

    /// <summary>Whether the last command ended because the scene it was given in was left by hand.</summary>
    internal bool Gone => gone;

    /// <summary>Writes a line into the script that nobody typed.</summary>
    internal void Write(string line) => script.Add(line);

    /// <summary>Begins what a line asks. While it is <see cref="UnderWay"/> the game goes on, and then there is an answer.</summary>
    public void Begin(string line)
    {
        line = line.Trim();
        Elsewhere();
        TakeMap();
        (answer, took, step, cut, acted, began, limit, ending, gone, afresh, carried) = (new Answer(line, answer.Now), 0, 0, false, false, game.Feet, null, false, false, false, false);
        news.Clear();
        string[] words = Words(line);
        if (words.Length == 0 || line[0] == '#') return;
        typed = line;
        if (words[0].Equals("within", StringComparison.OrdinalIgnoreCase))
        {
            if (words.Length < 3 || !double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double most) || !(most >= 0))
            {
                answer = Misput(answer, "within");
                script.Add($"# {line}: {answer.Refused!.Why}");
                return;
            }
            (limit, words) = (most, words[2..]);
            typed = string.Join(' ', words);
        }
        if (Aside(answer, words) is Answer aside)
        {
            answer = aside;
            TakeMap();
            // This one changes something, though not in the world, and a script may want to know that it did.
            string first = words[0].ToLowerInvariant();
            if (first == KeyWords.Name || HotbarWords.Has(first) || MapWords.Changes(words) || JournalWords.Changes(words)) came = aside.Came ?? aside.Refused?.Why ?? "";
            // To look changes nothing, and the world's marks are written afresh as this game goes.
            // What lies on the hotbar goes into a save, and a pile of the pack may have moved for it. So do marks on a map, notes, and how far they have read.
            if (first is "note" or "mark" or "expect" or "!" || HotbarWords.Has(first) && words.Length > 2 || MapWords.Changes(words) || JournalWords.Changes(words)) script.Add(answer.Refused is null ? line : $"# {line}: {answer.Refused.Why}");
            return;
        }
        asked = game.Actions.Read(typed)!.Value;
        if (game.Ask(asked) is Refusal refused)
        {
            if (refused.Kind == RefusalKind.NoSuchCommand && game.Actions.Find(asked.Do) is null)
                refused = refused with { Meant = [.. refused.Meant, .. AsidesOf(game).Select(one => one.Form.Split(' ')[0]).Distinct()] };
            answer = answer with { Refused = refused };
            // Kept only as a comment, since it changed nothing.
            script.Add($"# {line}: {refused.Why}");
            return;
        }
        at = script.Count;
        script.Add(line);
        PlayerAction action = game.Actions.Find(asked.Do) ?? throw new InvalidOperationException($"'{asked.Do}' was done, and is no action.");
        atMost = action.Much?.Unit == "seconds" && asked.Much is double much ? Math.Max(much + 1, LongEnough) : LongEnough;
        if (game.Sight != sight)
        {
            Arrive();
            (arriving, afresh) = (true, game.Played == 0);
        }
        else
        {
            // Some of it happens at once.
            LookAbout();
        }
        UnderWay = acted = true;
        comes = game.Loading is not null;
        Go();
    }

    /// <summary>The game has gone on by a step, and <see cref="Sight"/> has looked. Told of every step, also between commands.</summary>
    public void Stepped(double seconds)
    {
        unseen = false;
        if (Elsewhere()) return;
        (took, step) = (took + seconds, seconds);
        Notice();
        if (arriving) news.Clear();
        if (UnderWay) Go();
    }

    /// <summary>What came of the last command, and how things are now.</summary>
    public Answer Answer()
    {
        if (UnderWay) throw new InvalidOperationException("It still goes on.");
        Answer whole = answer with
        {
            Now = Stand(), Took = Math.Round(took, 3), Happened = [.. happened], New = [.. news], CutShort = cut, Afresh = afresh ? true : null,
        };
        if (acted)
        {
            whole = whole with { Came = Came(whole), Offers = gone ? null : game.Offered };
            came = string.Join(' ', [whole.Came, .. whole.New.Select(one => one.Said)]);
        }
        if (Marks && whole is { Refused: null, Asked: not "" } && whole.Asked[0] is not ('#' or '=' or '!'))
        {
            whole = whole with { Print = Print() };
            if (whole is { Holds: null, Map: null, About: null, Commands: null }) Seal(whole.Print);
        }
        else if (acted && ++unmarked >= MarkAfter) Seal(Print());
        happened.Clear();
        return whole;
    }

    /// <summary>Whether anything was done since the script last had a mark of the world.</summary>
    internal bool Unsealed => unmarked > 0;

    /// <summary>Ends the script with the world's mark as it is now, unless it has it already. For when the game is left.</summary>
    public void Seal()
    {
        if (!UnderWay && unmarked > 0) Seal(Print());
    }

    private void Seal(string print)
    {
        script.Add($"= {print}");
        unmarked = 0;
    }

    /// <summary>Whether what was asked for goes on, and whether something new ends it.</summary>
    private void Go()
    {
        if (Loads) return;
        PlayTime time = game.Time;
        bool goes = time.ByHand || time.TakenBy is not null;
        if (goes && time.HeldBy is string by)
        {
            news.Add(new Alert(AlertKind.Held, null, $"The world is held by {by}."));
            // It doesn't begin by itself when the world goes on.
            game.Stop();
            (goes, cut) = (false, true);
        }
        else if (goes && news.Count == 0 && limit is null && took >= atMost - 1e-6) news.Add(new Alert(AlertKind.LongEnough, null, "That is half a minute. Ask again to go on."));
        // In the middle of a blow there is nothing else they could do.
        if (goes && (news.Count > 0 || ending || took >= limit - step / 2) && time.BusyWith is null)
        {
            game.Stop();
            (goes, cut) = (false, true);
            // Nothing in the game ended it, so the script has to say when it did.
            if (ending && news.Count == 0) script[at] = Number($"within {took:0.###} {typed}");
        }
        if (!goes) End();
    }

    private void End() => UnderWay = arriving = comes = false;

    /// <summary>A new scene: everything in view is there already, and nothing of the old one is known.</summary>
    private void Arrive()
    {
        if (game.Sight != sight) (sight, ground) = (game.Sight, null);
        hostile.Clear();
        near.Clear();
        attacking.Clear();
        stood.Clear();
        said.Clear();
        feet = began = origin = game.Feet;
        // Where nothing is loaded yet there is nothing to see.
        if (!(unseen = Loads)) LookAbout();
        news.Clear();
    }

    private void LookAbout()
    {
        unseen = false;
        sight.Look(new Gaze(game.Eyes, Facing.Forward(game.Yaw)), game.Played);
        Notice();
    }

    /// <summary>
    /// The player has been set down somewhere else in the scene without walking there. The game says it once they stand there, and
    /// its <see cref="Sight"/> looks at the next step. A walk they were on is over, and nobody there has come up to them.
    /// </summary>
    public void SetDown()
    {
        (feet, carried, unseen) = (game.Feet, true, true);
        stood.Clear();
    }

    /// <summary>The scene's origin has moved, so everything they go by lies this much further on. Their <see cref="Sight"/> is told apart from this.</summary>
    public void MoveOrigin(Vector3 by)
    {
        ground?.MoveOrigin(by);
        (feet, began, origin) = (feet + by, began + by, origin + by);
        stands.Clear();
        foreach ((string name, Vector3 at) in stood) stands[name] = at + by;
        (stood, stands) = (stands, stood);
    }

    /// <summary>Takes in what has happened and who is about, and says what of that is new.</summary>
    private void Notice()
    {
        if (game.Grid is WalkGrid grid)
        {
            if (ground?.Grid != grid) ground = new SeenGround(sight, grid);
            ground.Look(game.Feet);
        }
        bool hurt = false;
        foreach (Noticed one in sight.News)
        {
            Happening what = one.Happening;
            happened.Add(new Told(++told, what.At, what.What, one.Said)
            {
                After = Math.Round(took, 2), Who = what.Who, By = what.By, With = what.With, Why = what.Why, Much = what.Much, Of = what.Of, Heard = one.Heard is Vector3 from ? Bearing.Of(from, game.Yaw) : null,
            });
            Tells?.Invoke(happened[^1]);
            Noticed?.Invoke(happened[^1]);
            said.Add(one.Said);
            hurt |= what.Hurts && what.Who == sight.Rules.Self;
        }
        if (hurt && !news.Exists(one => one.Kind == AlertKind.Hurt)) news.Add(new Alert(AlertKind.Hurt, null, "You are hurt."));
        double now = game.Played;
        Vector3 was = feet;
        feet = game.Feet;
        stands.Clear();
        foreach (ref readonly Thing thing in sight.InView)
        {
            if (thing.Kind != ThingKind.Someone) continue;
            string name = thing.Name;
            stands[name] = thing.Feet;
            if (thing.Hostile)
            {
                if (!hostile.TryGetValue(name, out double last) || now - last > Again)
                    news.Add(new Alert(AlertKind.Hostile, name, stood.ContainsKey(name) ? $"{name} turns against you." : $"{name} comes into view and is hostile."));
                hostile[name] = now;
            }
            if (!thing.Attacks) attacking.Remove(name);
            else if (attacking.Add(name)) news.Add(new Alert(AlertKind.Attack, name, $"{name} begins an attack on you."));
            if (Off(thing.Feet, feet) - thing.Body.Radius > Reach) continue;
            // Someone they walk past, or up to, doesn't come to them.
            if (!thing.InCompany && name != game.Going?.To && (!near.TryGetValue(name, out double beside) || now - beside > Again)
                && stood.TryGetValue(name, out Vector3 before) && Off(thing.Feet, was) < Off(before, was) - .001f)
                news.Add(new Alert(AlertKind.WithinReach, name, $"{name} comes within reach of you."));
            near[name] = now;
        }
        attacking.RemoveWhere(name => !stands.ContainsKey(name));
        (stood, stands) = (stands, stood);
    }

    private static float Off(Vector3 one, Vector3 other) => new Vector2(one.X - other.X, one.Z - other.Z).Length();

    private Now Stand()
    {
        facts.Clear();
        // Where something is loading there is nothing to see yet, and the scene they came from may be gone.
        bool there = !Loads;
        if (there) sight.Rules.Here(facts);
        double played = game.Played;
        List<Shown> sees = [], knows = [];
        if (there) foreach (Sighting one in sight.Known)
        {
            if (one.InView) sees.Add(Of(one, played));
            else if (!sight.Missing(one)) knows.Add(Of(one, played));
        }
        IEnumerable<string> can = game.Actions.All.Where(action => !action.Plain && action.On is ActsOn.Nothing or ActsOn.AChoice && !action.Plain
            && (action.On == ActsOn.AChoice ? action.Choices?.Invoke().Any() == true : !action.NeedsMuch && game.Actions.WouldRefuse(new Asked(action.Name)) is null))
            .Select(action => action.Form);
        return new Now(game.Scene, Math.Round(played, 2), Bearing.WindOf(game.Yaw), [.. facts], [.. sees.OrderBy(one => one.At.Far)], [.. knows.OrderBy(one => one.At.Far)], [.. can])
        {
            Busy = game.Time.BusyWith, HeldBy = game.Time.HeldBy,
        };
    }

    private Shown Of(in Sighting one, double played)
    {
        Thing thing = one.Thing;
        List<Fact> shows = [];
        if (one.InView) sight.Rules.Describe(thing.Id, shows);
        string[] can = one.InView ? [.. game.Actions.For(thing).Where(action => action.On == ActsOn.WhatIsSeen && !action.Plain && game.Actions.WouldRefuse(new Asked(action.Name, thing.Name)) is null).Select(action => action.Name)] : [];
        return new Shown(thing.Name, thing.Kind, Bearing.Of(thing.Feet - game.Feet, game.Yaw, thing.Body.Radius), shows, can)
        {
            Hostile = thing.Hostile, Ago = one.InView || thing.OnMap ? null : Math.Round(played - one.SeenAt, 1), OnMap = thing.OnMap && !one.InView,
        };
    }

    /// <summary>What there is to say of a walk, or of something done that nothing told of.</summary>
    private string? Came(Answer whole)
    {
        if (gone) return "Another scene began before that was done.";
        string what = asked.Do;
        if (carried && what is ("go" or "hold")) return "You were taken somewhere else before that was done.";
        float moved = Off(game.Feet, began);
        if (what == "hold") return moved < .2f ? "You get nowhere: something is in the way." : Number($"You walk {moved:0.0} m.") + (game.Outcome is string end ? $" {end}" : "");
        if (what != "go")
        {
            if (game.Outcome is string outcome) return outcome;
            string on = string.Join(", ", game.Time.UnderWay);
            return on.Length > 0 ? $"Still under way: {on}." : whole.Happened.Count == 0 && game.Actions.Find(what) is { Plain: false } ? "Done." : null;
        }
        if (game.Going is not Going going) return null;
        string to = going.To ?? "the end of it", left = Number($"{going.Left:0.0}");
        return Number($"You walk {going.Walked:0.0} m. ") + going.State switch
        {
            GoingState.There when going.To is null => going.Onward switch
            {
                Onward.NoWay => "You see no way further in that direction.",
                Onward.Unknown => "What lies further on in that direction isn't known from here.",
                _ => asked.Much is null ? "The way goes on from here." : "That is as far as you meant to go.",
            },
            GoingState.There => $"You are {(sight.Knows(to, out Sighting there) && there.Thing.Kind != ThingKind.Place ? "beside" : "at")} {to}.",
            GoingState.Stuck => $"You are stuck: you got less than 20 cm further in a second, with {left} m to go. {StuckBlocker()} That is worth a note.",
            GoingState.NoWay => $"There is no way on that walking knows, with {left} m to go. You can steer by hand: hold forward 1.",
            GoingState.Gone => $"{to} isn't here any more.",
            _ => $"You are still {left} m from {(going.To is null ? "where you meant to go" : to)}.",
        };
    }

    /// <summary>What is only asked or written down, and takes no time. Null when it is no such thing.</summary>
    /// <param name="answer">The answer so far, which has only the line itself.</param>
    /// <param name="words">The words of the line.</param>
    private Answer? Aside(Answer answer, string[] words)
    {
        string what = words[0].ToLowerInvariant(), rest = string.Join(' ', words.Skip(1));
        switch (what)
        {
            case "look" when rest.Length == 0:
                return answer;
            case "look":
                return Meant(string.Join('-', Asked.Named(words)), out string name) is Refusal unknown ? answer with { Refused = unknown } : answer with { About = About(name) };
            case MapWords.Map or MapWords.Compass when game.Maps is not null:
                return MapWords.Do(answer, game, words, ground?.Draw(game.Feet));
            case JournalWords.Journal when game.Journal is Journal journal:
                return JournalWords.Do(answer, journal, words);
            case MapWords.Map when rest.Length == 0:
                return answer with { Map = ground?.Draw(game.Feet) };
            case "help":
                Command[] all = [.. game.Actions.All.Select(Of), .. AsidesOf(game)], meant = rest.Length == 0 ? all : Array.FindAll(all, one => one.Form.Split(' ')[0].Equals(words[1], StringComparison.OrdinalIgnoreCase));
                if (meant.Length > 0) return answer with { Commands = meant };
                return answer with
                {
                    Refused = Meant(string.Join('-', words.Skip(1)), out string there) is null ? new Refusal(RefusalKind.NoSuchCommand, $"{there} is something you know of, and not a command.") { Meant = [$"look {there}"] }
                        : new Refusal(RefusalKind.NoSuchCommand, $"There is no command '{rest}' here.") { Meant = [.. all.Select(one => one.Form.Split(' ')[0])] },
                };
            case KeyWords.Name when game.Controls is PlayerControls controls:
                return KeyWords.Do(answer, controls, words);
            case HotbarWords.Hotbar or HotbarWords.Commands when HotbarWords.Of(game, what) is not null:
                return HotbarWords.Do(answer, game, what, words);
            case "note" when rest.Length > 0:
                return answer with { Came = "Written down." };
            case "mark":
                return answer with { Came = $"Marked as {++marks}." };
            case "expect" when rest.Length > 0:
                (bool so, string found) = Expect(words[1..]);
                return answer with { Holds = so, Came = so ? $"As expected: {rest}." : $"Not as expected: {rest}. {found}" };
            case "=" when words.Length == 2:
                string print = Print();
                return answer with { Holds = print == words[1], Came = print == words[1] ? "The world is as it was." : $"The world is another one now: its mark was {words[1]}, and it is {print}." };
            case "!" when rest.Length > 0:
                return answer with { ByHand = true, Came = rest.StartsWith(ByHand, StringComparison.Ordinal) ? Hand(words[3..]) : $"This is no longer a player's game: a developer's command was given here{(words.Length > 2 ? $", '{string.Join(' ', words[2..])}'" : "")}." };
            case "map" or "note" or "expect" or "=" or "!":
                return Misput(answer, what);
            default:
                return null;
        }
    }

    private Command Of(PlayerAction action) =>
        new(action.Form, action.Says) { Keys = game.Controls is PlayerControls controls && KeyWords.Of(controls, game.KeysFor(action.Name)) is { Count: > 0 } keys ? keys : null };

    /// <summary>
    /// What a script has after "!" where someone played with the keys, before the seconds of it. If they left the world waiting or
    /// running where the script had it otherwise, that comes last, and it is the one thing of it that can be done again: a scene
    /// that begins afterwards keeps it.
    /// </summary>
    internal const string ByHand = "by hand", NowWaits = "waits", NowRuns = "runs";

    private string Hand(string[] words)
    {
        if (words is [.., NowWaits or NowRuns]) game.Time.Waits = words[^1] == NowWaits;
        return words is ["0", ..] or [] ? "Something was changed by hand here, which no script can repeat." : $"It was played by hand here for {words[0]} s, which no script can repeat.";
    }

    internal static string[] Words(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Answer Misput(Answer answer, string what) =>
        answer with { Refused = new Refusal(RefusalKind.NoSuchCommand, "It isn't asked for in this way.") { Meant = [.. Asides.Where(one => one.Form.StartsWith(what)).Select(one => one.Form)] } };

    private Shown About(string name)
    {
        sight.Knows(name, out Sighting one);
        return Of(one, game.Played);
    }

    private Refusal? Meant(string word, out string name)
    {
        IReadOnlyList<string> found = Sight.Meant(word, sight.Known.Select(one => one.Thing.Name));
        name = found.Count > 0 ? found[0] : "";
        return found.Count switch
        {
            0 => new Refusal(RefusalKind.NothingByThatName, $"You know of no '{word}' here.") { Meant = [.. sight.Known.Select(one => one.Thing.Name)] },
            1 => null,
            _ => new Refusal(RefusalKind.WhichOne, $"Which one do you mean by '{word}'?") { Meant = found },
        };
    }

    /// <summary>
    /// Whether something is so, as far as the player knows: "hour 15", "health over 0.5", "wolf-1 dead", "wolf-1" for being in view,
    /// "told bites" for something that happened in this scene, "came you are at" for what came of the last command. "not" turns it
    /// round. A number is right when it agrees in as many digits as were given.
    /// </summary>
    private (bool So, string Found) Expect(string[] words)
    {
        if (words[0].Equals("not", StringComparison.OrdinalIgnoreCase) && words.Length > 1)
        {
            (bool so, string what) = Expect(words[1..]);
            return (!so, what);
        }
        string wanted = string.Join(' ', words.Skip(1));
        if (words[0].Equals("came", StringComparison.OrdinalIgnoreCase) && words.Length > 1)
            return (came.Contains(wanted, StringComparison.OrdinalIgnoreCase), $"The last answer was: {came}");
        if (words[0].Equals("told", StringComparison.OrdinalIgnoreCase) && words.Length > 1)
        {
            string? told = said.FindLast(one => one.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            return (told is not null, told is not null ? $"You were told: {told}" : "You were told of nothing like it.");
        }
        List<Fact> known = [];
        if (Meant(words[0], out string name) is null)
        {
            Shown one = About(name);
            known.AddRange([new Fact("seen", one is { Ago: null, OnMap: false }, ""), new Fact("hostile", one.Hostile, ""), .. one.Facts]);
            words = words.Length == 1 ? ["seen"] : words[1..];
        }
        else sight.Rules.Here(known);
        string all = known.Count == 0 ? $"There is nothing by the name of '{words[0]}' here." : $"It is: {string.Join(", ", known.Select(fact => $"{fact.Name} {Value(fact.Value)}"))}.";
        if (words.Length == 1) return (known.Exists(fact => Named(fact, words[0]) && fact.Value is true || fact.Value is string value && Same(value, words[0])), all);
        // In a terminal > means a file, so there are words for it.
        string compare = words.Length > 2 ? words[1].ToLowerInvariant() switch { "under" or "<" => "<", "over" or ">" => ">", _ => "" } : "";
        string to = string.Join(' ', words.Skip(compare.Length > 0 ? 2 : 1));
        return (known.Exists(fact => Named(fact, words[0]) && Holds(fact.Value, compare, to)), all);

        static bool Named(Fact fact, string name) => Same(fact.Name, name);
        static bool Same(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
        static string Value(object value) => Convert.ToString(value, CultureInfo.InvariantCulture)!.ToLowerInvariant();

        static bool Holds(object value, string compare, string to)
        {
            if (value is not IConvertible || value is string or bool || !decimal.TryParse(to, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal wanted)) return compare.Length == 0 && Same(Value(value), to);
            decimal is_ = Convert.ToDecimal(value, CultureInfo.InvariantCulture), digit = 1;
            for (int i = to.IndexOf('.') is int point and >= 0 ? to.Length - point - 1 : 0; i > 0; i--) digit *= 10;
            return compare switch { "<" => is_ < wanted, ">" => is_ > wanted, _ => Math.Floor(is_ * digit) == Math.Floor(wanted * digit) };
        }
    }

    /// <summary>Player-blind hint of what stands right ahead of the player when a walk stalls.</summary>
    private string StuckBlocker()
    {
        string? blockerName = null;
        string blockerWay = "";
        double nearest = 1.25;
        foreach (ref readonly Thing thing in sight.InView)
        {
            if (thing.Kind == ThingKind.Place) continue;
            Bearing at = Bearing.Of(thing.Feet - game.Feet, game.Yaw, thing.Body.Radius);
            bool inFront = at.Way.StartsWith("ahead", StringComparison.Ordinal) || at.Far <= 0.6;
            if (!inFront || at.Far > nearest) continue;
            (blockerName, blockerWay, nearest) = (thing.Name, at.Way, at.Far);
        }
        return blockerName is not null
            ? Number($"Blocked near {blockerName} ({nearest:0.#} m, {blockerWay}).")
            : "Blocked by terrain or geometry.";
    }

    /// <summary>A short mark of the whole world as it is now.</summary>
    internal string Print() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(game.Everything())))[..10];
    private static string Number(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
