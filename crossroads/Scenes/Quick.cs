using System.Numerics;
using System.Text;
using Rusty.Engine;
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
/// What the player reaches quickly: the unified radial (commands on Q, declared action headings, open-question prompts, and
/// thing/person uses when holding E), plus in a scene with a hotbar the ring of their own behind it, and filling both that
/// and the hotbar. While one of the two is open it has the keys, also over an open pack.
/// <para>The first ring keeps its fixed directions so a hand always finds the same there: declared headings and scene shortcuts
/// take the scene places (with overflow under "More"), and what a scene lacks leaves its direction empty.</para>
/// </summary>
internal sealed class Quick
{
    /// <summary>The ring and the filling, as time has them (<see cref="Stage.BehindCommands"/>), and as the player is told who has the keys.</summary>
    internal const string TheRing = "the command ring", Filling = "filling the hotbar";

    /// <summary>How many places the ring of their own has.</summary>
    internal const int OwnPlaces = 8;

    private readonly PlayerControls controls;
    private readonly HeldWay way;
    private readonly Hands? hands;
    private readonly Talking? talking;
    // The action that opened the radial by holding (Q, E, or Choose), the key action kept for unlocked-page release, and the single action confirming a minded entry.
    private InputAction? opener, openedAction, confirmAction;

    internal Quick(
        Hotbar? bar,
        HotbarState? own,
        IReadOnlyList<RingLine> scene,
        Actions actions,
        Hands? hands,
        Action<Asked> press,
        Func<Asked, Refusal?> wouldRefuse,
        Func<Asked?, Lot?, string> call,
        PlayerControls controls,
        Func<RadialPrompt?>? prompt = null,
        Talking? talking = null)
    {
        this.controls = controls;
        this.hands = hands;
        this.talking = talking;
        Search? search = hands?.Search;
        Bar = bar;
        if (bar is not null)
        {
            Own = new(OwnPlaces, press, wouldRefuse, own) { Pack = bar.Pack };
            Fills = new(new("the hotbar", bar), new("your own commands", Own)) { Search = search, Call = call, Picture = Pictures.Of };
        }

        // Scene shortcuts (IScene.OnTheRing) plus declared headings from Actions (via PlayerAction.Radial) fill the two scene
        // slots (1 and 7) on the root ring; any extra headings overflow into "More" without shifting existing directions.
        List<RadialSlot> sceneSlots = [];
        foreach (RingLine line in scene) sceneSlots.Add(new RadialSlot(null, () => line));
        sceneSlots.AddRange(Radial.Headings(actions));

        // If a scene has containers and didn't already place "take" under a heading of its own, offer "Take" in a free scene slot
        // (or under "More") while a container is open, without shifting any fixed direction.
        bool takeInHeading = actions.All.Any(a => a.Name == "take" && a.Radial is not null)
            || hands?.Words.Radial is not null;
        if (search is not null && !takeInHeading)
        {
            sceneSlots.Add(new RadialSlot(null, () =>
                search.IsOpen && search.Inside.Count > 0 && actions.Find("take") is PlayerAction take
                    ? Radial.ActionLine(take, "Take")
                    : null));
        }

        List<RadialSlot> moreSlots =
        [
            new(null, () => new RingLine("Wait until something happens", new("wait", "news"))),
            new(null, () => RingLine.To(new("Another scene", [.. SceneList.All.Select(one => new RingLine(one.Name, new("start", one.Name)))]))),
            new(null, () => new RingLine("Text log", new("log"))),
            new(null, () => new RingLine("Start this one again", new("restart"))),
        ];
        for (int i = 2; i < sceneSlots.Count; i++) moreSlots.Add(sceneSlots[i]);
        Ring more = Radial.Paged("More", moreSlots);

        RadialSlot? firstScene = sceneSlots.Count > 0 ? sceneSlots[0] : null;
        RadialSlot? secondScene = sceneSlots.Count > 1 ? sceneSlots[1] : null;
        RingLine? packLine = search is null ? null : new RingLine("Your pack", new("pack"));
        RingLine? ownLine = Own is null ? null : RingLine.To(Ring.Of("Your own", Own, asked => call(asked, asked is { Do: PackPlaces.Name, Much: double place } ? bar!.Pack?.At((int)place) : null)));
        RingLine? fillLine = bar is null ? null : new RingLine("Fill the hotbar", new(FillAction));
        RingLine pauseLine = new("Pause", new("pause"));
        RingLine worldLine = new("World waits or runs", new("world"));
        RingLine moreLine = RingLine.To(more);

        Ring first = Radial.Paged("Commands",
        [
            new(0, () => packLine),
            new(1, () => firstScene?.Build()),
            new(2, () => ownLine),
            new(3, () => fillLine),
            new(4, () => pauseLine),
            new(5, () => worldLine),
            new(6, () => moreLine),
            new(7, () => secondScene?.Build()),
        ], minPlaces: Ring.Places);

        Commands = new(first, press, wouldRefuse)
        {
            Prompt = prompt,
            OnPoint = tag =>
            {
                if (this.hands is { Key: { Showing: not null } key } && tag is >= 0 and int idx && idx < key.Shown.Count && idx != key.Chosen)
                    key.Move(idx - key.Chosen);
            },
        };
        if (hands is not null)
        {
            hands.OnShowUse = OpenUse;
            hands.OnCloseUse = () =>
            {
                if (Commands.IsTransient) Commands.Close();
            };
        }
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

    /// <summary>Which mouse buttons currently act as the opener of the radial (for letting go over the page).</summary>
    internal IEnumerable<PointerButton> OpenButtons =>
        opener == Keys.Choose ? KeyHelp.Buttons(controls, Keys.Choose)
        : opener == Keys.Use ? KeyHelp.Buttons(controls, Keys.Use)
        : KeyHelp.Buttons(controls, Keys.Commands);

    /// <summary>Which browser key codes currently act as the opener of the radial (for letting go over an unlocked desktop page).</summary>
    internal IEnumerable<string> OpenKeys =>
        openedAction is InputAction action ? KeyHelp.Codes(controls, action.Name) : [];

    /// <summary>
    /// Releases the C# gameplay opener tracking when pointer unlock hands input to the UI page (`InputClearReason.PointerLockLoss`),
    /// so the synthesized `Dropped` edge does not slam the radial shut while the player is still physically holding Q or E.
    /// </summary>
    internal void KeepOpenForPointerUnlock() => opener = null;

    /// <summary>Opens the unified radial on a thing or person's uses from <see cref="Hands.Key"/>.</summary>
    internal void OpenUse(string thing, InputAction? openedBy)
    {
        if (hands is null || hands.Key.Showing != thing) return;
        // Conversation topics belong only in the numbered talk list (not duplicated onto the person's radial).
        Func<Use, bool>? include = talking is not null && hands.IsPerson(thing) ? use => !talking.HasTopic(thing, use.Verb.Name) : null;
        Ring useRing = Radial.OfUses(hands.ListTitle(thing), hands.Key, out int? defaultSlot, Hands.VerbPlaces, (about, verb) => hands.Words.WouldRefuse(about, verb), hands.Search, include);
        opener = openedBy;
        openedAction = openedBy;
        confirmAction = null;
        Commands.Open(useRing, held: openedBy is not null, defaultSlot: defaultSlot, onClose: () =>
        {
            hands.ClearShowing();
            hands.Key.Close();
        });
    }

    /// <summary>Closes a transient use radial immediately if <see cref="Hands.Key"/> was closed externally.</summary>
    internal void Sync()
    {
        if (Commands.IsTransient && hands?.Key.Showing is null)
        {
            (opener, openedAction, confirmAction) = (null, null, null);
            Commands.Close();
        }
    }

    /// <summary>
    /// One of the player's actions began or ended. True when it is for the ring or the filling, and then for nothing else. Why nothing
    /// came of it, if anything speaks against it, is in <paramref name="refused"/>.
    /// </summary>
    internal bool Press(ActionEvent one, out Refusal? refused)
    {
        Sync();
        refused = null;
        bool down = one.Edge == ActionEdge.Pressed;
        if (one.Action == Keys.Commands)
        {
            if (down)
            {
                confirmAction = null;
                if (Commands.IsOpen)
                {
                    opener = null;
                    openedAction = null;
                    Commands.Back();
                }
                else
                {
                    opener = Keys.Commands;
                    openedAction = Keys.Commands;
                    Commands.Open(held: true);
                }
            }
            else if (opener == Keys.Commands)
            {
                opener = null;
                openedAction = null;
                if (one.Edge == ActionEdge.Dropped) Commands.Lose();
                else refused = Commands.LetGo();
            }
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
        // Releasing the key that opened the radial by holding (such as E on a thing/person) chooses what they pointed at
        // (unless minded!) or leaves the radial open if nothing was pointed at.
        if (!down && Commands.IsOpen && opener is not null && one.Action == opener)
        {
            opener = null;
            openedAction = null;
            if (one.Edge == ActionEdge.Dropped) Commands.Lose();
            else refused = Commands.LetGo();
            return true;
        }
        // Releasing the single confirmation input that started a minded hold cancels/refuses it immediately,
        // regardless of whether an opener key (E or Q) is still physically held down.
        if (!down && confirmAction is not null && one.Action == confirmAction)
        {
            confirmAction = null;
            if (Commands.IsOpen) refused = Commands.EndConfirm(dropped: one.Edge == ActionEdge.Dropped);
            return true;
        }
        if (!IsOpen) return false;
        if (!down) return one.Action == Keys.Use || one.Action == Keys.Choose || one.Action == Keys.PickUp || Array.IndexOf(Keys.Numbers, one.Action) >= 0;
        if (Fills is { IsOpen: true })
        {
            if (one.Action == Keys.PickUp) refused = Fills.PickUp();
            else if (one.Action == Keys.TakeOff) refused = Fills.Empty();
            else if (one.Action == Keys.OtherSide) Fills.Go(0, 1);
            else if (one.Action == Keys.Close) Fills.Back();
            else return false;
            return true;
        }
        if (one.Action == Keys.Use || one.Action == Keys.Choose || one.Action == Keys.PickUp)
        {
            opener = null;
            openedAction = null;
            confirmAction = one.Action;
            refused = Commands.StartConfirm();
            if (!Commands.IsConfirming) confirmAction = null;
            return true;
        }
        if (Array.IndexOf(Keys.Numbers, one.Action) is >= 0 and int index)
        {
            if (Commands.Picking is not null) return true;
            opener = null;
            openedAction = null;
            confirmAction = one.Action;
            refused = Commands.StartConfirm(index);
            if (!Commands.IsConfirming) confirmAction = null;
            return true;
        }
        if (one.Action == Keys.RingBack)
        {
            opener = null;
            openedAction = null;
            confirmAction = null;
            Commands.Back();
            return true;
        }
        return false;
    }

    /// <summary>The stick for walking points on the ring, and steps along rows or amounts while filling or picking a number.</summary>
    internal void Push(Vector2 by)
    {
        bool steps = IsFilled || Commands.Picking is not null;
        Commands.Push(steps ? default : by);
        way.Push(by, steps);
    }

    /// <summary>Checks whether an open radial sub-ring can still stay open (stepping back with why if its container was shut).</summary>
    internal Refusal? Update()
    {
        Sync();
        if (Commands.Update() is Refusal gone)
        {
            (opener, openedAction, confirmAction) = (null, null, null);
            return gone;
        }
        return null;
    }

    /// <summary>Told at every update, since a held key repeats or advances a minded hold confirmation.</summary>
    internal Refusal? Hold(float seconds)
    {
        if (Update() is Refusal gone) return gone;
        if (IsOpen) way.Step(seconds);
        else way.Stop();
        if (!Commands.IsOpen) (opener, openedAction, confirmAction) = (null, null, null);
        if (confirmAction is null || !Commands.IsOpen) return null;
        Refusal? refused = Commands.StepConfirm(seconds);
        if (!Commands.IsConfirming) confirmAction = null;
        return refused;
    }

    /// <summary>Forgets what is held, because the keys belong to something else. Whoever still held the ring open has chosen nothing.</summary>
    internal void LetGo()
    {
        (opener, openedAction, confirmAction) = (null, null, null);
        way.Stop();
        Commands.Lose();
    }

    internal void Close()
    {
        (opener, openedAction, confirmAction) = (null, null, null);
        Fills?.Close();
        Commands.Close();
        way.Stop();
    }

    private void Go(int right, int down, bool goesOn)
    {
        if (Fills is { IsOpen: true }) Fills.Go(right, down, goesOn);
        else if (Commands.Picking is not null) Commands.StepNumber(right != 0 ? right : -down);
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
            if (Commands.Picking is { } pick)
            {
                if (controls.OnController)
                    return pick.Minded
                        ? $"{Name(Keys.LineUp)}, {Name(Keys.LineDown)}: amount. Hold {Name(Keys.PickUp)} or {Name(Keys.Use)}: confirm. {Name(Keys.RingBack)}: back."
                        : $"{Name(Keys.LineUp)}, {Name(Keys.LineDown)}: amount. {Name(Keys.PickUp)} or {Name(Keys.Use)}: confirm. {Name(Keys.RingBack)}: back.";
                return pick.Minded
                    ? $"Type a number or {Name(Keys.LineUp)}/{Name(Keys.LineDown)}: amount. Hold Enter: confirm. Esc: back."
                    : $"Type a number or {Name(Keys.LineUp)}/{Name(Keys.LineDown)}: amount. Enter: confirm. Esc: back.";
            }
            if (controls.OnController) all.Append($"Point with the stick. {Name(Keys.PickUp)} or {Name(Keys.Use)}: do it. ");
            else all.Append($"Point with the mouse, 1–8, or {Name(Keys.ToRight)}/{Name(Keys.ToLeft)}: choose. {Name(Keys.Use)}, {Name(Keys.PickUp)} or Enter: do it. ");
            if (Fills is not null && !Commands.IsTransient) all.Append($"{Name(Keys.ToHotbar)}: put it on the hotbar. ");
            return all.Append($"{(controls.OnController ? Name(Keys.RingBack) : "Esc")}: {(Commands.HasBack ? "back" : "close")}.").ToString();

            string Name(InputAction action) => KeyHelp.Name(controls, action) is { Length: > 0 } key ? key : "no key";
        }
    }
}
