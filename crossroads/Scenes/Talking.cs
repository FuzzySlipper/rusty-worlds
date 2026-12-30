using System.Numerics;
using Rusty.Engine.Input;
using RustyWorlds.Conversing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Crossroads.Scenes;

/// <summary>
/// An open conversation in the window: what keys, numbers and controller buttons do while talking (<see cref="TalkView"/>),
/// including scrolling the lower-left text panel with LT/RT or -/=.
/// </summary>
internal sealed class Talking
{
    /// <summary>Talking as time has it (<see cref="Stage.BehindTalking"/>), and as the player is told what has the keys.</summary>
    internal const string TheTalking = "a conversation";

    private readonly ITalkViewRules rules;
    private readonly PlayerControls controls;
    private readonly HeldWay way;
    private readonly Action<int> scrollLog;
    private readonly List<TalkTopic> topicScratch = [];

    internal Talking(ITalkViewRules rules, PlayerControls controls, Action<int> scrollLog)
    {
        this.rules = rules;
        this.controls = controls;
        this.scrollLog = scrollLog;
        View = new TalkView(rules);
        way = new HeldWay(Go);
    }

    internal TalkView View { get; }
    internal bool IsOpen => View.IsOpen;

    /// <summary>True when <paramref name="verbName"/> is a conversation topic for <paramref name="person"/> (which belongs in the talk list, not on the radial).</summary>
    internal bool HasTopic(string person, string verbName)
    {
        topicScratch.Clear();
        rules.Topics(person, topicScratch);
        for (int i = 0; i < topicScratch.Count; i++)
            if (string.Equals(topicScratch[i].Id, verbName, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>What keys are active while talking, or null when closed.</summary>
    internal string? Place => IsOpen ? Keys.Talking : null;

    /// <summary>Handles one action event while talking. True when this conversation took it.</summary>
    internal bool Press(ActionEvent one, out Refusal? refused)
    {
        refused = null;
        bool down = one.Edge == ActionEdge.Pressed;
        if (Hands.WayOf(one.Action) is (int right, int below))
        {
            if (!down) way.Release(right, below);
            else if (IsOpen) way.Press(right, below);
            return down && IsOpen;
        }
        if (!IsOpen || !down) return false;
        if (one.Action == Keys.Close) View.Back();
        else if (one.Action == Keys.PickUp || one.Action == Keys.Use) refused = View.Choose();
        else if (one.Action == Keys.Fewer) scrollLog(-4);
        else if (one.Action == Keys.More) scrollLog(4);
        else if (Array.IndexOf(Keys.Numbers, one.Action) is >= 0 and int index) refused = View.Choose(index);
        else return false;
        return true;
    }

    internal void Push(Vector2 by) => way.Push(by, IsOpen);

    internal void Hold(float seconds)
    {
        if (IsOpen) way.Step(seconds);
        else way.Stop();
    }

    internal void LetGo() => way.Stop();

    private void Go(int right, int down, bool goesOn)
    {
        if (down != 0) View.Go(down, goesOn);
    }

    /// <summary>What the keys do while talking, by the names they have now.</summary>
    internal string KeysHelp
    {
        get
        {
            if (!IsOpen) return "";
            if (controls.OnController)
                return $"D-pad or stick: choose. {Key(Keys.PickUp)} or {Key(Keys.Use)}: ask. {Key(Keys.Fewer)}, {Key(Keys.More)}: scroll text. {Key(Keys.Close)}: leave.";
            return $"1–{Math.Min(9, View.Topics.Count)} or click: ask. {Key(Keys.LineUp)}, {Key(Keys.LineDown)}: choose. {Key(Keys.PickUp)}, {Key(Keys.Use)} or Enter: ask. PgUp, PgDn: scroll text. Esc: leave.";

            string Key(InputAction action) => KeyHelp.Name(controls, action) is { Length: > 0 } key ? key : "no key";
        }
    }
}
