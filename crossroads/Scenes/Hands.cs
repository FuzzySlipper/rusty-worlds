using System.Numerics;
using System.Text;
using Crossroads.Player;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// What the player uses things with, in a scene that has any: where they point, the one key (<see cref="Keys.Use"/>), and what
/// holding it opens on the unified radial (<see cref="Quick.Commands"/>).
/// <para>With a chest open it is the same. There are fewer and more besides, something else to do with it, such as taking
/// everything, and the other side, which is their own pack. What somebody would mind is done by holding the key, and not by a
/// tap.</para>
/// </summary>
internal sealed class Hands
{
    /// <summary>
    /// Crossroads' verb table for the unified radial when holding Use on a thing or person: talk, search, open/shut, take,
    /// shove/kick/knock, read and pick always sit in the same clock direction across every scene. Unlisted verbs fill free slots
    /// in declared order.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, int> VerbPlaces = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["talk"] = 0,
        ["ask"] = 0,
        ["search"] = 1,
        ["open"] = 2,
        ["shut"] = 2,
        ["take"] = 3,
        ["lift"] = 3,
        ["put"] = 4,
        ["shove"] = 4,
        ["kick"] = 4,
        ["knock"] = 4,
        ["read"] = 5,
        ["prices"] = 5,
        ["pick"] = 6,
        ["cut"] = 6,
        ["disable"] = 6,
    };

    private readonly Uses uses;
    private readonly ActorId who;
    private readonly Sight sight;
    private readonly IScene scene;
    private readonly PlayTime play;
    private readonly ViewHelp view;
    private readonly PlayerControls controls;
    private readonly HeldWay way;
    private readonly Func<Asked, Refusal?> ask;
    // The single action (Use or Choose) that owns the current UseKey press/hold, or null when none does.
    private InputAction? heldAction;
    private bool reportedShowing;

    internal Hands(Uses uses, ActorId who, IScene scene, Actions actions, Sight sight, PlayTime play, PlayerControls controls, Func<Asked, Refusal?> ask)
    {
        (this.uses, this.who, this.sight, this.scene, this.play, this.controls, this.ask) = (uses, who, sight, scene, play, controls, ask);
        if (scene.Contents is Contents contents) scene.Opens(Search = new Search(uses, contents, who, ask) { Gear = scene.Gear, Filters = scene.Filters });
        Pointing = new Pointing(uses, who);
        view = new ViewHelp(Pointing) { Foes = scene.Foes };
        way = new HeldWay(Go);
        Key = new UseKey(uses, Pointing, who, ask) { Search = Search };
        Words = new UseActions(actions, sight, uses, Key, who, Search)
        {
            Held = () => HeldBy(Looking, null), HeldFromPack = () => HeldBy(Looking, Stage.PauseKey),
            Radial = scene.UseRadial,
        };
        Key.WouldRefuse = (thing, verb) => Words.WouldRefuse(thing, verb);

        if (scene.PackHasPlaces) Places = new PackPlaces(actions, Words, uses, who);
        if (Search is not null) _ = new PackOrder(actions, Words, scene.Contents!, Search);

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

    /// <summary>Notified when holding or tapping Use opens a thing/person's uses on the unified radial (with the held opener action, or null).</summary>
    internal Action<string, InputAction?>? OnShowUse { get; set; }

    /// <summary>Notified when an open thing/person's uses close (for example because the player walked away or the thing vanished).</summary>
    internal Action? OnCloseUse { get; set; }

    /// <summary>The places of the player's pack, in a scene where it has some.</summary>
    internal PackPlaces? Places { get; }

    /// <summary>Whether a list or a chest is open, which has keys of its own for as long.</summary>
    internal bool IsOpen => Key.Showing is not null || Search is { IsOpen: true };

    internal bool IsPerson(string thing) => uses.TryGet(thing, out Usable its) && its.Person is not null;

    /// <summary>What they have open, of the places that have keys of their own, or null when nothing is.</summary>
    internal string? Place => Key.Showing is not null ? Keys.Ringed : Search is { IsOpen: true } ? Keys.Open : null;

    /// <summary>Syncs pointing and view-help tuning for the active device and game opt-in.</summary>
    internal void SyncTuning(PointingTuning? asked, bool assistEnabled) =>
        Pointing.Tuning = asked ?? (controls.OnController && assistEnabled ? PointingFor.Stick : PointingFor.Mouse);

    /// <summary>
    /// How far the view turns when the player turned it so far, with as much help as their device gets, or as they asked for. Only
    /// while they turn or walk, or it would wander off by itself, and not while something is open.
    /// </summary>
    internal Vector2 Turn(PlayerBody player, PointingTuning? asked, bool assistEnabled, Vector2 by, float seconds, bool walks)
    {
        SyncTuning(asked, assistEnabled);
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
        if (one.Action == Keys.Use && !IsOpen && scene.Carrying is { } carry && carry.IsCarrying())
        {
            if (down) refused = ask(new Asked(carry.PlaceAction));
            return true;
        }
        if (one.Action == Keys.Use || one.Action == Keys.Choose)
        {
            Confirm(one, down, ref refused);
            SyncShowing();
            return true;
        }
        if (WayOf(one.Action) is (int right, int below) toward)
        {
            if (!down) way.Release(right, below);
            else if (IsOpen) way.Press(right, below);
            return down && IsOpen;
        }
        return down && IsOpen && Moves(one.Action, ref refused);
    }

    private void Confirm(ActionEvent one, bool down, ref Refusal? refused)
    {
        if (down)
        {
            if (heldAction == one.Action) return;
            if (heldAction is not null) Key.LetGo();
            heldAction = one.Action;
            refused = Key.Update(true, 0);
            return;
        }
        if (heldAction != one.Action) return;
        heldAction = null;
        // One that is taken from them does nothing, as a click does nothing more in the list that it closes.
        if (one.Edge == ActionEdge.Dropped) Key.LetGo();
        else refused = Key.Update(false, 0);
    }

    /// <summary>Whether they hold a key for using things.</summary>
    internal bool IsHeld => heldAction is not null;

    /// <summary>Told at every update, since a key that is held shows the radial after a while or confirms a minded choice in a chest.</summary>
    internal Refusal? Hold(float seconds)
    {
        if (IsOpen && Key.Showing is null) way.Step(seconds);
        else way.Stop();
        Refusal? refused = Key.Showing is not null ? Key.Update(false, 0) : Key.Update(heldAction is not null, seconds);
        SyncShowing();
        return refused;
    }

    /// <summary>Forgets what is held, because the keys belong to something else.</summary>
    internal void LetGo()
    {
        heldAction = null;
        way.Stop();
        Key.LetGo();
    }

    /// <summary>Called when the unified radial closes so we forget that we reported the previous showing.</summary>
    internal void ClearShowing() => reportedShowing = false;

    internal void SyncShowing()
    {
        if (Key.Showing is string thing)
        {
            if (reportedShowing) return;
            reportedShowing = true;
            InputAction? opener = heldAction;
            if (opener is not null)
            {
                heldAction = null;
                Key.LetGo();
            }
            OnShowUse?.Invoke(thing, opener);
        }
        else if (reportedShowing)
        {
            reportedShowing = false;
            OnCloseUse?.Invoke();
        }
    }

    /// <summary>The stick for walking does with what is open what the cross does at first.</summary>
    internal void Push(Vector2 by, bool isCovered) => way.Push(by, IsOpen && Key.Showing is null && !isCovered);

    internal static (int Right, int Down)? WayOf(InputAction action) => action == Keys.LineUp ? (0, -1) : action == Keys.LineDown ? (0, 1) : action == Keys.ToLeft ? (-1, 0) : action == Keys.ToRight ? (1, 0) : null;

    /// <summary>One further through what is open. Whoever holds the key stops at the end of the list.</summary>
    private void Go(int right, int down, bool goesOn)
    {
        if (Key.Showing is null) Search?.Go(right, down, goesOn);
    }

    /// <summary>What the other keys do with what is open. False for one that means nothing there.</summary>
    private bool Moves(InputAction action, ref Refusal? refused)
    {
        if (Key.Showing is not null)
        {
            if (action == Keys.Close)
            {
                Key.Close();
                SyncShowing();
                return true;
            }
            return false;
        }
        Search search = Search!;
        if (action == Keys.PickUp) refused = search.PickUp();
        else if (action == Keys.PickHalf) refused = search.PickUp(half: true);
        else if (action == Keys.SortPack) refused = search.Sort();
        else if (action == Keys.Fewer) search.More(-1);
        else if (action == Keys.More) search.More(1);
        else if (action == Keys.AnotherUse) search.Another();
        else if (action == Keys.OtherSide) search.Turn();
        else if (action == Keys.Close) search.Back();
        // Where there is nothing to look for, the button of the controller that opened the pack puts it away.
        else if (action == Keys.NextFilter && search.Filters.Count > 0) search.NextFilter();
        else if (action == Keys.PackAway || action == Keys.NextFilter) search.Close();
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
        if (search.Filter >= 0) all.Append($"What you look for: {search.Filters[search.Filter].Name.ToLowerInvariant()}. The rest stands in brackets.\n");
        if (search.Showing is string thing) Side($"{(IsPerson(thing) ? "On" : "In")} the {thing}:", search.Open, chosen: !search.OnOwn);
        Side("You carry:", search.Mine, chosen: search.OnOwn && search.ChosenWorn < 0);
        for (int i = 0; i < search.Mine.Worn.Count; i++)
        {
            WornPlace place = search.Mine.Worn[i];
            all.Append(i == search.ChosenWorn ? "> " : "   ").Append(place.Place.Name).Append(": ").Append(place.Line is SearchLine worn ? scene.Say(worn.Lot) : "nothing").Append('\n');
        }
        if (search.Carried is Lot lot) all.Append($"In your hand: {search.Many} {scene.Call(lot)}\n");
        if (search.Offered.Count > 0)
        {
            Use use = search.Offered[search.Doing];
            all.Append(use is { Minded: true, WhyNot: null } ? "Hold " : "").Append(DoesIt).Append(": ").Append(search.Says(search.Doing));
            if (use.WhyNot is string why) all.Append(": ").Append(why);
            // In the middle of a blow the key does nothing. While their hands are at something, that stands there by itself.
            else if (play.BusyWith is not null && AtIt is null) all.Append(": You are still at something else.");
            all.Append('\n');
        }
        if (AtIt is string at) all.Append(at).Append('\n');
        return all.Append(KeysFor(search)).ToString();

        void Side(string title, SearchSide side, bool chosen)
        {
            // Of a pack with places the free ones are left out, but for the one they are on.
            bool any = side.Lines.Count > 0;
            all.Append(title).Append(any ? "\n" : " nothing\n");
            for (int i = 0; i < side.Places.Count; i++)
            {
                bool here = chosen && i == search.Chosen;
                if (side.Places[i] is not SearchLine line && !(here && (any || search.Carried is not null))) continue;
                all.Append(here ? "> " : "   ").Append(side.Places[i] is SearchLine its ? search.Fades(its.Lot) ? $"({scene.Say(its.Lot)})" : scene.Say(its.Lot) : $"(place {i + 1} is free)").Append('\n');
            }
        }
    }

    /// <summary>What their hands are at, and how long that still takes, or null when it is nothing.</summary>
    internal string? AtIt => uses.TryGetUnderway(who, out Underway at) ? $"{at.Named.Words}: {at.Into:0.0} of {at.Takes:0.#} s"
        : IsKept ? $"Still at it: {uses.Owed(who):0.0} s" : null;

    /// <summary>The same for the page, where the mouse button is for clicking and what is chosen stands on a button of its own.</summary>
    internal string DoesWhat(Search search)
    {
        if (search.Offered.Count == 0 || search.Offered[search.Doing] is { WhyNot: not null }) return KeysFor(search);
        return $"{(search.Offered[search.Doing].Minded ? "Hold " : "")}{Name(Keys.Use)}: {search.Says(search.Doing)}. {KeysFor(search)}";
    }

    /// <summary>What the keys do with what is open, by the names they have now.</summary>
    internal string KeysFor(Search search)
    {
        StringBuilder all = new();
        if (search.Offered.Count > 1) all.Append(Name(Keys.AnotherUse)).Append(": ").Append(search.Offered[(search.Doing + 1) % search.Offered.Count].Words).Append(" instead. ");
        all.Append($"{Name(Keys.LineUp)}, {Name(Keys.LineDown)}: another. {Name(Keys.Fewer)}, {Name(Keys.More)}: fewer, more. ");
        if (search.Showing is not null) all.Append($"{Name(Keys.OtherSide)}: {(!search.OnOwn ? "your pack" : scene.Titled(search.Showing) is null ? $"the {search.Showing}" : "the other side")}. ");
        else if (search.Mine.Worn.Count > 0) all.Append($"{Name(Keys.OtherSide)}: {(search.ChosenWorn < 0 ? "what you wear" : "your pack")}. ");
        if (search.Filters.Count > 0) all.Append($"{Name(Keys.NextFilter)}: {(search.Filter + 1 < search.Filters.Count ? $"only {search.Filters[search.Filter + 1].Name.ToLowerInvariant()}" : "show everything")}. ");
        if (search.Carried is not null)
        {
            // What somebody would mind isn't put down like that, and the key for it stands before this.
            bool minded = search.Offered.Count > 0 && search.Offered[search.Doing] is { Minded: true, WhyNot: null };
            return all.Append(minded ? "" : $"{Name(Keys.PickUp)}: put it down. ").Append($"{Name(Keys.Close)}: let go.").ToString();
        }
        all.Append($"{Name(Keys.PickUp)}: pick it up. {Name(Keys.PickHalf)}: half of it. ");
        if ((search.OnOwn ? search.Mine : search.Open).HasPlaces) all.Append($"{Name(Keys.SortPack)}: sort{(search.OnlySortsFrom(search.OnOwn) is int from ? $" from place {from} on" : "")}. ");
        if (search.OnOwn && search.Mine.Lines.Count > 0 && scene.Hotbar is not null) all.Append($"{Name(Keys.ToHotbar)}: put it on the hotbar. ");
        return all.Append($"{Name(Keys.Close)}: close.").ToString();
    }

    /// <summary>What stands as the title of the radial for a thing or person.</summary>
    internal string ListTitle(string thing)
    {
        if (scene.Titled(thing) is { Length: > 0 } titled) return titled;
        string name = thing;
        foreach (Sighting one in sight.Known) if (one.Thing.Id == thing && one.Thing.Name.Length > 0) { name = one.Thing.Name; break; }
        if (name == thing && name.LastIndexOfAny(['/', '.']) is >= 0 and int sep && sep + 1 < name.Length) name = name[(sep + 1)..];
        return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : "";
    }

    /// <summary>What is shown under the mark: the list in words, or what the key would do now and why it can't.</summary>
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
            if (scene.Carrying is { } carry && carry.IsCarrying())
                return $"{Name(Keys.Use)}: Put down. {Name(Keys.ThrowCarried)}: Throw.";
            if (Pointing.At is not Usable pointed || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (Words.WouldRefuse(pointed.Id, first.Verb.Name) is Refusal why) return $"{first.Words}: {why.Why}";
            return $"{Name(Keys.Use)}: {first.Words}{(Pointing.Offered.Count > 1 || first.Minded || Search?.HasTakeOptions(pointed.Id) == true ? " (hold for more)" : "")}";
        }
    }
}
