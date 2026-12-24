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
/// </summary>
internal sealed class Hands
{
    private readonly Uses uses;
    private readonly ActorId who;
    private readonly Sight sight;

    internal Hands(Uses uses, ActorId who, Actions actions, Sight sight, PlayTime play, Func<Asked, Refusal?> ask)
    {
        (this.uses, this.who, this.sight) = (uses, who, sight);
        Pointing = new Pointing(uses, who);
        Key = new UseKey(uses, Pointing, who, ask);
        Words = new UseActions(actions, sight, uses, Key, who) { Held = () => play.HeldBy is string by ? $"The world is held by {by}." : null };
    }

    internal Pointing Pointing { get; }
    internal UseKey Key { get; }
    internal UseActions Words { get; }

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
        refused = Key.Update(held || open && player.Pressed(PointerButton.Primary), seconds);
        return open;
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
                    if (use.Minded) all.Append(" (somebody would mind)");
                    if (Words.WouldRefuse(thing, use.Verb.Name) is Refusal no) all.Append(": ").Append(no.Why);
                    all.Append('\n');
                }
                return all.Append("E or click: do it. Arrows or right click: another. Q: close.").ToString();
            }
            if (uses.TryGetUnderway(who, out Underway at)) return $"{at.Named.Words}: {at.Into:0.0} of {at.Takes:0.#} s";
            if (Pointing.At is not Usable pointed || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (Words.WouldRefuse(pointed.Id, first.Verb.Name) is Refusal why) return $"{first.Words}: {why.Why}";
            return $"E: {first.Words}{(Pointing.Offered.Count > 1 || first.Minded ? " (hold for more)" : "")}";
        }
    }
}
