using System.Numerics;
using System.Text;
using Crossroads.Player;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// What the player uses things with, in a scene that has any: where they point, the one key (<see cref="Keys.Use"/>), and the list
/// it shows. While that is open, the keys for what is open go through it (<see cref="Keys.LineDown"/>), do the chosen line and
/// close it.
/// <para>With a chest open it is the same. There are fewer and more besides, something else to do with it, such as taking
/// everything, and the other side, which is their own pack. What somebody would mind is done by holding the key, and not by a
/// tap.</para>
/// </summary>
internal sealed class Hands
{
    private readonly Uses uses;
    private readonly ActorId who;
    private readonly Sight sight;
    private readonly IScene scene;
    private readonly PlayTime play;
    private readonly ViewHelp view;
    private readonly PlayerControls controls;
    // Whether the key for things is held, and the one that does what is chosen.
    private bool held, chooses;

    internal Hands(Uses uses, ActorId who, IScene scene, Actions actions, Sight sight, PlayTime play, PlayerControls controls, Func<Asked, Refusal?> ask)
    {
        (this.uses, this.who, this.sight, this.scene, this.play, this.controls) = (uses, who, sight, scene, play, controls);
        if (scene.Contents is Contents contents) scene.Opens(Search = new Search(uses, contents, who, ask));
        Pointing = new Pointing(uses, who);
        view = new ViewHelp(Pointing) { Foes = scene.Foes };
        Key = new UseKey(uses, Pointing, who, ask) { Search = Search };
        Words = new UseActions(actions, sight, uses, Key, who, Search) { Held = () => HeldBy(Looking, null), HeldFromPack = () => HeldBy(Looking, Stage.PauseKey) };

        if (scene.PackHasPlaces) Places = new PackPlaces(actions, Words, uses, who);

        string? HeldBy(string but, string? orBut) => play.HeldBy is string by && by != but && by != orBut ? $"The world is held by {by}." : null;
    }

    /// <summary>
    /// The screen for what they look into, their pack or a chest, as time has it (<see cref="Stage.BehindLooking"/>). Even one that
    /// holds the world doesn't keep them from taking what they see, for that takes no time.
    /// </summary>
    internal const string Looking = "what you look into";
    internal bool IsLooking => Search is { IsOpen: true };

    /// <summary>Whether they have done something that still keeps them. They stand still then, and can only look about.</summary>
    internal bool IsKept => uses.Owed(who) > 0;

    /// <summary>What they have open, or null in a scene where nothing holds anything.</summary>
    internal Search? Search { get; }

    internal Pointing Pointing { get; }
    internal UseKey Key { get; }
    internal UseActions Words { get; }

    /// <summary>The places of the player's pack, in a scene where it has some.</summary>
    internal PackPlaces? Places { get; }

    /// <summary>Whether a list or a chest is open, which has keys of its own for as long.</summary>
    internal bool IsOpen => Key.Showing is not null || Search is { IsOpen: true };

    /// <summary>What they have open, of the places that have keys of their own, or null when nothing is.</summary>
    internal string? Place => Key.Showing is not null ? Keys.List : Search is { IsOpen: true } ? Keys.Open : null;

    /// <summary>
    /// How far the view turns when the player turned it so far, with as much help as their device gets, or as they asked for. Only
    /// while they turn or walk, or it would wander off by itself, and not while something is open.
    /// </summary>
    internal Vector2 Turn(PlayerBody player, PointingTuning? asked, Vector2 by, float seconds, bool walks)
    {
        Pointing.Tuning = asked ?? (controls.OnController ? PointingFor.Stick : PointingFor.Mouse);
        return view.Turn(player.Gaze, by, seconds, (walks || by != Vector2.Zero) && Key.Showing is null && Search is not { IsOpen: true });
    }

    /// <summary>What the player calls whatever they point at when they look this way, or null when they point at nothing they know.</summary>
    internal string? At(in Gaze gaze)
    {
        Pointing.Look(gaze);
        if (Pointing.At is Usable at) foreach (Sighting one in sight.Known) if (one.Thing.Id == at.Id) return one.Thing.Name;
        return null;
    }

    /// <summary>
    /// One of the player's actions began or ended. True when it is for what they have open or for using things, and then for nothing
    /// else. Why nothing came of it, if anything speaks against it, is in <paramref name="refused"/>.
    /// </summary>
    internal bool Press(ActionEvent one, out Refusal? refused)
    {
        refused = null;
        bool down = one.Edge == ActionEdge.Pressed;
        if (one.Action == Keys.Use) held = down;
        else if (one.Action == Keys.Choose) chooses = down;
        else return down && IsOpen && Moves(one.Action);
        // One that is taken from them does nothing, as a click does nothing more in the list that it closes.
        if (one.Edge == ActionEdge.Dropped && !held && !chooses) Key.LetGo();
        else refused = Key.Update(held || chooses, 0);
        return true;
    }

    /// <summary>Whether they hold the key for using things.</summary>
    internal bool IsHeld => held;

    /// <summary>Told at every update, since a key that is held shows the list after a while.</summary>
    internal Refusal? Hold(float seconds) => Key.Update(held || chooses, seconds);

    /// <summary>Forgets what is held, because the keys belong to something else.</summary>
    internal void LetGo()
    {
        (held, chooses) = (false, false);
        Key.LetGo();
    }

    /// <summary>How far they push the stick to go one line on, and how far back it comes before it can go another. A menu of the Engine takes as much.</summary>
    private const float Pushed = .6f, AtRest = .35f;
    // Whether the stick has done its one thing and has yet to come back. It may still be pushed from walking when something opens.
    private bool pushed;

    /// <summary>The stick for walking does with what is open what the cross does at first, once each time they push it.</summary>
    internal void Push(Vector2 by)
    {
        float far = MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y));
        bool again = !pushed && far >= Pushed;
        pushed = far >= (pushed ? AtRest : Pushed);
        if (again && IsOpen) Moves(MathF.Abs(by.X) > MathF.Abs(by.Y) ? by.X < 0 ? Keys.Fewer : Keys.More : by.Y < 0 ? Keys.LineDown : Keys.LineUp);
    }

    /// <summary>What the other keys do with what is open. False for one that means nothing there.</summary>
    private bool Moves(InputAction action)
    {
        if (Key.Showing is not null)
        {
            if (action == Keys.LineUp) Key.Move(-1);
            else if (action == Keys.LineDown) Key.Move(1);
            else if (action == Keys.Close) Key.Close();
            else return false;
            return true;
        }
        Search search = Search!;
        if (action == Keys.LineUp) search.Move(-1);
        else if (action == Keys.LineDown) search.Move(1);
        else if (action == Keys.Fewer) search.More(-1);
        else if (action == Keys.More) search.More(1);
        else if (action == Keys.AnotherUse) search.Another();
        else if (action == Keys.OtherSide) search.Turn();
        else if (action == Keys.Close || action == Keys.Pack) search.Close();
        else return false;
        return true;
    }

    /// <summary>What the player calls the key for it, on what they have in their hands.</summary>
    private string Name(InputAction action) => KeyHelp.Name(controls, action) is { Length: > 0 } key ? key : "no key";

    /// <summary>What does the chosen line: the key for things, and the one that is only for this, which is a click at first.</summary>
    private string DoesIt
    {
        get
        {
            string use = controls.Label(Keys.Use, controls.OnController), choose = controls.Label(Keys.Choose, controls.OnController);
            if (use.Length > 0 && choose.Length > 0) return $"{use} or {choose}";
            return use.Length + choose.Length > 0 ? use + choose : Name(controls.Label(Keys.Use).Length > 0 ? Keys.Use : Keys.Choose);
        }
    }

    /// <summary>What they have open, line by line, and what the key would do with the chosen one.</summary>
    private string Lists(Search search)
    {
        StringBuilder all = new();
        if (search.Showing is string thing) Side($"{(uses.TryGet(thing, out Usable its) && its.Person is not null ? "On" : "In")} the {thing}:", search.Inside, chosen: !search.OnOwn);
        Side("You carry:", search.Own, chosen: search.OnOwn);
        if (search.Offered.Count > 0)
        {
            Use use = search.Offered[search.Doing];
            // How many goes before whose they are: "Take 6 (the neighbour's)".
            int whose = use.Whose.IsNobody ? -1 : use.Words.LastIndexOf(" (", StringComparison.Ordinal);
            all.Append(use is { Minded: true, WhyNot: null } ? "Hold " : "").Append(DoesIt).Append(": ").Append(whose < 0 ? use.Words : use.Words[..whose]);
            if (search.Many > 1 && !search.MeansAll) all.Append(' ').Append(search.Many);
            if (whose >= 0) all.Append(use.Words[whose..]);
            if (use.WhyNot is string why) all.Append(": ").Append(why);
            // In the middle of a blow the key does nothing. While they are kept by what they have used, that stands there by itself.
            else if (play.BusyWith is not null && !IsKept) all.Append(": You are still at something else.");
            all.Append('\n');
            if (search.Offered.Count > 1) all.Append(Name(Keys.AnotherUse)).Append(": ").Append(search.Offered[(search.Doing + 1) % search.Offered.Count].Words).Append(" instead. ");
        }
        if (AtIt is string at) all.Append(at).Append('\n');
        return all.Append($"{Name(Keys.LineUp)}, {Name(Keys.LineDown)}: another. {Name(Keys.Fewer)}, {Name(Keys.More)}: fewer, more. ")
            .Append(search.Showing is null ? "" : $"{Name(Keys.OtherSide)}: {(search.OnOwn ? $"the {search.Showing}" : "your pack")}. ").Append($"{Name(Keys.Close)}: close.").ToString();

        void Side(string title, IReadOnlyList<SearchLine> lines, bool chosen)
        {
            all.Append(title).Append(lines.Count == 0 ? " nothing\n" : "\n");
            for (int i = 0; i < lines.Count; i++) all.Append(chosen && i == search.Chosen ? "> " : "   ").Append(scene.Say(lines[i].Lot)).Append('\n');
        }
    }

    /// <summary>What their hands are at, and how long that still takes, or null when it is nothing.</summary>
    private string? AtIt => uses.TryGetUnderway(who, out Underway at) ? $"{at.Named.Words}: {at.Into:0.0} of {at.Takes:0.#} s"
        : IsKept ? $"Still at it: {uses.Owed(who):0.0} s" : null;

    /// <summary>What is shown under the mark: the list, or what the key would do now and why it can't.</summary>
    internal string Shown
    {
        get
        {
            StringBuilder all = new();
            if (Key.Showing is string thing)
            {
                for (int i = 0; i < Key.Shown.Count; i++)
                {
                    Use use = Key.Shown[i];
                    all.Append(i == Key.Chosen ? "> " : "   ").Append(use.Words);
                    if (use.Minded) all.Append(", which somebody would mind");
                    if (Words.WouldRefuse(thing, use.Verb.Name) is Refusal no) all.Append(": ").Append(no.Why);
                    all.Append('\n');
                }
                return all.Append($"{DoesIt}: do it. {Name(Keys.LineUp)}, {Name(Keys.LineDown)}: another. {Name(Keys.Close)}: close.").ToString();
            }
            if (Search is { IsOpen: true } search) return Lists(search);
            if (AtIt is string at) return at;
            if (Pointing.At is not Usable pointed || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (Words.WouldRefuse(pointed.Id, first.Verb.Name) is Refusal why) return $"{first.Words}: {why.Why}";
            return $"{Name(Keys.Use)}: {first.Words}{(Pointing.Offered.Count > 1 || first.Minded ? " (hold for more)" : "")}";
        }
    }
}
