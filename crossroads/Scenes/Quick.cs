using System.Numerics;
using System.Text;
using Rusty.Engine.Input;
using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Crossroads.Scenes;

// Crossroads has a scene of that name too, with a namespace of its own.
using Ring = RustyWorlds.Commands.Ring;

/// <summary>
/// What the player reaches quickly: the ring of commands, and in a scene with a hotbar the ring of their own behind it, and filling both
/// that and the hotbar. While one of the two is open it has the keys, also over an open pack.
/// <para>The first ring is Crossroads' own, with two directions for what the scene has to add. It stays as it is, so that the same is
/// always found in the same direction, and what a scene hasn't got leaves its direction empty.</para>
/// </summary>
internal sealed class Quick
{
    /// <summary>The ring and the filling, as time has them (<see cref="Stage.BehindCommands"/>), and as the player is told who has the keys.</summary>
    internal const string TheRing = "the command ring", Filling = "filling the hotbar";

    /// <summary>How many places the ring of their own has.</summary>
    internal const int OwnPlaces = 8;

    private readonly PlayerControls controls;
    private readonly HeldWay way;

    /// <param name="bar">The hotbar, in a scene that has one.</param>
    /// <param name="own">What lies on the ring of their own, to begin with or as a save has it.</param>
    /// <param name="scene">What the scene adds to the first ring, two lines at most.</param>
    /// <param name="search">What they have open, from which something can be laid on the hotbar.</param>
    /// <param name="press">Asks for something as the press of a key does. What was open has given the keys back by then.</param>
    /// <param name="wouldRefuse">Why something wouldn't be done once the ring has closed.</param>
    /// <param name="call">What a request or a pile is called.</param>
    /// <param name="controls">The player's keys.</param>
    internal Quick(Hotbar? bar, HotbarState? own, IReadOnlyList<RingLine> scene, Search? search, Action<Asked> press, Func<Asked, Refusal?> wouldRefuse, Func<Asked?, Lot?, string> call, PlayerControls controls)
    {
        this.controls = controls;
        Bar = bar;
        if (bar is not null)
        {
            Own = new(OwnPlaces, press, wouldRefuse, own) { Pack = bar.Pack };
            Fills = new(new("the hotbar", bar), new("your own commands", Own)) { Search = search, Call = call, Picture = Pictures.Of };
        }
        Ring more = new("More",
            new RingLine("Wait until something happens", new("wait", "news")),
            RingLine.To(new("Another scene", [.. SceneList.All.Select(one => new RingLine(one.Name, new("start", one.Name)))])),
            new RingLine("Text log", new("log")),
            new RingLine("Start this one again", new("restart")));
        Ring first = new("Commands",
            search is null ? null : new RingLine("Your pack", new("pack")),
            scene.ElementAtOrDefault(0),
            Own is null ? null : RingLine.To(Ring.Of("Your own", Own, asked => call(asked, asked is { Do: PackPlaces.Name, Much: double place } ? bar!.Pack?.At((int)place) : null))),
            bar is null ? null : new RingLine("Fill the hotbar", new(FillAction)),
            new RingLine("Pause", new("pause")),
            new RingLine("World waits or runs", new("world")),
            RingLine.To(more),
            scene.ElementAtOrDefault(1));
        Commands = new(first, press, wouldRefuse);
        way = new HeldWay(Go);
    }

    /// <summary>The action that shows the hotbar to be filled, which is a line of the ring.</summary>
    internal const string FillAction = "arrange";

    internal Hotbar? Bar { get; }
    internal Hotbar? Own { get; }
    internal CommandRing Commands { get; }
    internal Arranging? Fills { get; }

    internal bool IsOpen => IsFilled || Commands.IsOpen;
    private bool IsFilled => Fills is { IsOpen: true };

    /// <summary>Which of the two has the keys, as the player is told, or null.</summary>
    internal string? Name => IsFilled ? Filling : Commands.IsOpen ? TheRing : null;

    /// <summary>The same as one of the places that have keys of their own.</summary>
    internal string? Place => IsFilled ? Keys.Filling : Commands.IsOpen ? Keys.Ringed : null;

    /// <summary>
    /// One of the player's actions began or ended. True when it is for the ring or the filling, and then for nothing else. Why nothing
    /// came of it, if anything speaks against it, is in <paramref name="refused"/>.
    /// </summary>
    internal bool Press(ActionEvent one, out Refusal? refused)
    {
        refused = null;
        bool down = one.Edge == ActionEdge.Pressed;
        if (one.Action == Keys.Commands)
        {
            if (down) Commands.Press();
            else if (one.Edge == ActionEdge.Dropped) Commands.Lose();
            else refused = Commands.LetGo();
            return true;
        }
        if (one.Action == Keys.ToHotbar)
        {
            if (Fills is null) return IsOpen;
            if (down) refused = Commands.IsOpen ? Commands.Line is RingLine line ? Fills.Take(line) : Fills.Take((RingLine?)null) : Fills.Take();
            return true;
        }
        if (Hands.WayOf(one.Action) is (int right, int below))
        {
            if (!down) way.Release(right, below);
            else if (IsOpen) way.Press(right, below);
            return down && IsOpen;
        }
        if (!IsOpen) return false;
        // What was held for a blow ends as ever. The key for things would do something with what lies beneath.
        if (!down) return one.Action == Keys.Use || one.Action == Keys.Choose;
        if (Fills is { IsOpen: true })
        {
            if (one.Action == Keys.PickUp) refused = Fills.PickUp();
            else if (one.Action == Keys.TakeOff) refused = Fills.Empty();
            else if (one.Action == Keys.OtherSide) Fills.Go(0, 1);
            else if (one.Action == Keys.Close) Fills.Back();
            else return false;
        }
        else if (one.Action == Keys.Use || one.Action == Keys.Choose) refused = Commands.Choose();
        else if (one.Action == Keys.RingBack) Commands.Back();
        else return false;
        return true;
    }

    /// <summary>The stick for walking points on the ring, and goes along the rows while they are filled.</summary>
    internal void Push(Vector2 by)
    {
        Commands.Push(IsFilled ? default : by);
        way.Push(by, IsFilled);
    }

    /// <summary>Told at every update, since a key that is held goes on.</summary>
    internal void Hold(float seconds)
    {
        if (IsOpen) way.Step(seconds);
        else way.Stop();
    }

    /// <summary>Forgets what is held, because the keys belong to something else. Whoever still held the ring open has chosen nothing.</summary>
    internal void LetGo()
    {
        way.Stop();
        Commands.Lose();
    }

    internal void Close()
    {
        Fills?.Close();
        Commands.Close();
        way.Stop();
    }

    private void Go(int right, int down, bool goesOn)
    {
        if (Fills is { IsOpen: true }) Fills.Go(right, down, goesOn);
        else Commands.Go(right != 0 ? right : down);
    }

    /// <summary>What the keys do with what is open, by the names they have now.</summary>
    internal string KeysHelp
    {
        get
        {
            StringBuilder all = new();
            if (Fills is { IsOpen: true })
            {
                all.Append($"{Name(Keys.ToLeft)}, {Name(Keys.ToRight)}: another place. {Name(Keys.OtherSide)}: the other row. ");
                return all.Append(Fills.Carried is null ? $"{Name(Keys.PickUp)}: pick it up. {Name(Keys.TakeOff)}: take it off. {Name(Keys.Close)}: done." : $"{Name(Keys.PickUp)}: put it here. {Name(Keys.Close)}: let go.").ToString();
            }
            if (controls.OnController) all.Append("Point with the stick. ");
            else all.Append($"Point with the mouse. {Name(Keys.ToRight)}, {Name(Keys.ToLeft)}: round. ");
            return all.Append($"{Name(Keys.Use)}: do it. {(Fills is null ? "" : $"{Name(Keys.ToHotbar)}: put it on the hotbar. ")}{Name(Keys.RingBack)}: back.").ToString();

            string Name(InputAction action) => KeyHelp.Name(controls, action) is { Length: > 0 } key ? key : "no key";
        }
    }
}
