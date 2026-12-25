using System.Numerics;
using System.Text;
using Crossroads.Player;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// What the player uses things with, in a scene that has any: where they point, the one key, and the list it shows. While
/// the list is open, the arrow keys go through it, E or a click does the line, a right click goes to the next one and Q closes
/// it. On a controller the use button (Button2) does it, the cross goes through it and Button1 closes it.
/// <para>With a chest open it is the same: E or a click does what is chosen, Up, Down or a right click goes to another line, Q
/// closes it. What somebody would mind is done by holding E or the button, and not by a tap. Left and Right are for fewer and more, F or the middle button has the key do something else, such as take
/// everything, and X goes over to their own pack. On a controller those are the cross, Button3 and Button5. I or Button8 opens
/// their pack anywhere.</para>
/// </summary>
internal sealed class Hands
{
    private readonly Uses uses;
    private readonly ActorId who;
    private readonly Sight sight;
    private readonly IScene scene;
    private readonly PlayTime play;
    private readonly ViewHelp view;
    // Whether the mouse's button is down for the list or for the chest, and not since before that was open.
    private bool clicked;

    internal Hands(Uses uses, ActorId who, IScene scene, Actions actions, Sight sight, PlayTime play, Func<Asked, Refusal?> ask)
    {
        (this.uses, this.who, this.sight, this.scene, this.play) = (uses, who, sight, scene, play);
        if (scene.Contents is Contents contents) scene.Opens(Search = new Search(uses, contents, who, ask));
        Pointing = new Pointing(uses, who);
        view = new ViewHelp(Pointing) { Foes = scene.Foes };
        Key = new UseKey(uses, Pointing, who, ask) { Search = Search };
        Words = new UseActions(actions, sight, uses, Key, who, Search) { Held = () => HeldBy(Looking, null), HeldFromPack = () => HeldBy(Looking, Stage.PauseKey) };

        string? HeldBy(string but, string? orBut) => play.HeldBy is string by && by != but && by != orBut ? $"The world is held by {by}." : null;
    }

    /// <summary>
    /// What the world is held by in a game where it waits while they look into something: <c>play.Holds(Hands.Looking, () => hands.IsLooking)</c>
    /// is all it takes. It doesn't keep them from taking what they see.
    /// </summary>
    internal const string Looking = "what you look into";
    internal bool IsLooking => Search is { IsOpen: true } && !uses.TryGetUnderway(who, out _);

    /// <summary>Whether they have done something that still keeps them. They stand still then, and can only look about.</summary>
    internal bool IsKept => uses.Owed(who) > 0;

    /// <summary>What they have open, or null in a scene where nothing holds anything.</summary>
    internal Search? Search { get; }

    internal Pointing Pointing { get; }
    internal UseKey Key { get; }
    internal UseActions Words { get; }

    /// <summary>Closes what is open. False when nothing was.</summary>
    internal bool CloseIfOpen()
    {
        bool open = Search is { IsOpen: true };
        Search?.Close();
        return open;
    }

    /// <summary>
    /// How far the view turns when the player turned it so far, with as much help as their device gets, or as they asked for. Only
    /// while they turn or walk, or it would wander off by itself, and not while something is open or holds the world.
    /// </summary>
    internal Vector2 Turn(PlayerBody player, PointingTuning? asked, Vector2 by, float seconds, bool walks)
    {
        Pointing.Tuning = asked ?? (player.OnStick ? PointingFor.Stick : PointingFor.Mouse);
        return view.Turn(player.Gaze, by, seconds, (walks || by != Vector2.Zero) && play.HeldBy is null && Key.Showing is null && Search is not { IsOpen: true });
    }

    /// <summary>What the player calls whatever they point at when they look this way, or null when they point at nothing they know.</summary>
    internal string? At(in Gaze gaze)
    {
        Pointing.Look(gaze);
        if (Pointing.At is Usable at) foreach (Sighting one in sight.Known) if (one.Thing.Id == at.Id) return one.Thing.Name;
        return null;
    }

    /// <summary>Takes this update's input. The list has the mouse's buttons while it is open, and then the answer is true.</summary>
    internal bool Update(PlayerBody player, bool held, float seconds, out Refusal? refused)
    {
        bool open = Key.Showing is not null;
        if (open)
        {
            if (player.Pressed(KeyboardControl.ArrowUp) || player.Pressed(ControllerButton.Button12)) Key.Move(-1);
            if (player.Pressed(KeyboardControl.ArrowDown) || player.Pressed(ControllerButton.Button13) || player.Pressed(PointerButton.Secondary)) Key.Move(1);
            if (player.Pressed(KeyboardControl.KeyQ) || player.Pressed(ControllerButton.Button1)) Key.Close();
        }
        else if (Search is { IsOpen: true } search)
        {
            open = true;
            if (player.Pressed(KeyboardControl.ArrowUp) || player.Pressed(ControllerButton.Button12)) search.Move(-1);
            if (player.Pressed(KeyboardControl.ArrowDown) || player.Pressed(ControllerButton.Button13) || player.Pressed(PointerButton.Secondary)) search.Move(1);
            if (player.Pressed(KeyboardControl.ArrowLeft) || player.Pressed(ControllerButton.Button14)) search.More(-1);
            if (player.Pressed(KeyboardControl.ArrowRight) || player.Pressed(ControllerButton.Button15)) search.More(1);
            if (player.Pressed(KeyboardControl.KeyF) || player.Pressed(ControllerButton.Button3) || player.Pressed(PointerButton.Middle)) search.Another();
            if (player.Pressed(KeyboardControl.KeyX) || player.Pressed(ControllerButton.Button5)) search.Turn();
            if (player.Pressed(KeyboardControl.KeyQ) || player.Pressed(ControllerButton.Button1)) search.Close();
        }
        clicked = open && (player.Pressed(PointerButton.Primary) || clicked && player.Holds(PointerButton.Primary));
        refused = Key.Update(held || clicked, seconds);
        return open;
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
            all.Append(use is { Minded: true, WhyNot: null } ? "Hold E or click: " : "E or click: ").Append(whose < 0 ? use.Words : use.Words[..whose]);
            if (search.Many > 1 && !search.MeansAll) all.Append(' ').Append(search.Many);
            if (whose >= 0) all.Append(use.Words[whose..]);
            if (use.WhyNot is string why) all.Append(": ").Append(why);
            all.Append('\n');
            if (search.Offered.Count > 1) all.Append("F: ").Append(search.Offered[(search.Doing + 1) % search.Offered.Count].Words).Append(" instead. ");
        }
        if (IsKept) all.Append($"What you have done takes {uses.Owed(who):0.#} s.\n");
        return all.Append("Arrows: another, fewer, more. ").Append(search.Showing is null ? "" : search.OnOwn ? $"X: the {search.Showing}. " : "X: your pack. ").Append("Q: close.").ToString();

        void Side(string title, IReadOnlyList<SearchLine> lines, bool chosen)
        {
            all.Append(title).Append(lines.Count == 0 ? " nothing\n" : "\n");
            for (int i = 0; i < lines.Count; i++) all.Append(chosen && i == search.Chosen ? "> " : "   ").Append(scene.Say(lines[i].Lot)).Append('\n');
        }
    }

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
                return all.Append("E or click: do it. Arrows or right click: another. Q: close.").ToString();
            }
            if (Search is { IsOpen: true } search) return Lists(search);
            if (uses.TryGetUnderway(who, out Underway at)) return $"{at.Named.Words}: {at.Into:0.0} of {at.Takes:0.#} s";
            if (IsKept) return $"Still at it: {uses.Owed(who):0.0} s";
            if (Pointing.At is not Usable pointed || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (Words.WouldRefuse(pointed.Id, first.Verb.Name) is Refusal why) return $"{first.Words}: {why.Why}";
            return $"E: {first.Words}{(Pointing.Offered.Count > 1 || first.Minded ? " (hold for more)" : "")}";
        }
    }
}
