using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Containers;

/// <summary>
/// A chest to the left and a corpse to the right, each showing what it holds as small cubes. Beside either, E takes from
/// it and F puts apples in.
/// </summary>
internal sealed class ContainersScene : IScene
{
    private const string Chest = "chest", Corpse = "corpse", Take = "take", Coin = "coin";
    private const float Reach = 2, HalfSize = 5;

    private static readonly Color Wall = new(.55f, .56f, .52f, 1);
    private static readonly Vector3 ChestAt = new(-2, 0, -1), CorpseAt = new(2, 0, -1);
    private static readonly Box[] Boxes =
    [
        new(new(0, -.25f, 0), new(2 * HalfSize, .5f, 2 * HalfSize), new(.34f, .30f, .25f, 1)),
        new(new(-HalfSize, 1, 0), new(.4f, 2, 2 * HalfSize), Wall),
        new(new(HalfSize, 1, 0), new(.4f, 2, 2 * HalfSize), Wall),
        new(new(0, 1, -HalfSize), new(2 * HalfSize, 2, .4f), Wall),
        new(new(0, 1, HalfSize), new(2 * HalfSize, 2, .4f), Wall),
        new(ChestAt + new Vector3(0, .3f, 0), new(1.2f, .6f, .7f), new(.40f, .26f, .14f, 1)),
        new(CorpseAt + new Vector3(0, .15f, 0), new(1.8f, .3f, .6f), new(.42f, .45f, .40f, 1)),
    ];

    private readonly BoxWorld world;
    private readonly Holdings holdings = new(Saved.Start);
    private readonly List<Box> shown = [];
    private readonly Happenings happenings = new(kept: 40);
    private Container? near;
    private string lies = "";
    private Vector3 player;
    private WalkGrid? grid;
    private ulong drawnRevision;

    // The time here, which is how long the scene has been played.
    private double played;

    internal ContainersScene(Making making)
    {
        IEngineContext engine = making.Engine;
        world = making.World(Boxes, new Vector3(0, 3, 0));
        player = PlayerFeet;
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        Show();
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid ??= world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
    public Vector3 PlayerFeet => new(0, 0, 3);
    public float PlayerYawDegrees => 0;
    public string Place => Scenes.Keys.Containers;
    public string Notice(Func<InputAction, string, string> key) =>
        holdings.Outcome.Length > 0 ? $"{lies}\n{holdings.Outcome}" : lies;

    public string Help(Func<InputAction, string, string> key) =>
        near == holdings.Chest ? $"{key(Scenes.Keys.Take, " takes the next stack for a coin each. ")}{key(Scenes.Keys.Stow, " puts in two apples.")}".Trim()
        : near == holdings.Corpse ? $"{key(Scenes.Keys.Take, " takes what the pack can hold. ")}{key(Scenes.Keys.Stow, " puts in two apples.")}".Trim()
        : $"Walk up to the chest or the corpse. {key(Scenes.Keys.Take, " takes from it. ")}{key(Scenes.Keys.Stow, " puts in two apples.")}".Trim();

    public void Step(float seconds, Vector3 playerFeet)
    {
        played += seconds;
        player = playerFeet;
        Container? before = near;
        near = Vector3.Distance(playerFeet, ChestAt) < Reach ? holdings.Chest : Vector3.Distance(playerFeet, CorpseAt) < Reach ? holdings.Corpse : null;
        if (near != before) Show();
    }

    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Take, new Asked("take")), Key.Of(Scenes.Keys.Stow, new Asked("stow"))];

    /// <summary>Both are done to whatever is at hand, or to one of the two by name, if it is at hand.</summary>
    public void Offer(Actions actions)
    {
        actions.Add(OnOne(Take, "Takes from the chest or the corpse, whichever you are beside: the next kind of thing in the chest, for a coin each, or for nothing all you can carry of what the corpse has.", holdings.Take, holdings.WhyNotTake));
        actions.Add(OnOne("stow", "Puts two of your apples into the chest or onto the corpse, whichever you are beside.", holdings.Stow, holdings.WhyNotStow));

        PlayerAction OnOne(string name, string says, Action<Container> does, Func<Container, string?> whyNot) => new(name, says, _ =>
        {
            Dictionary<string, long> had = Counted(holdings.Save().Pack);
            does(near!);
            Dictionary<string, long> has = Counted(holdings.Save().Pack), got = Less(has, had), gave = Less(had, has);
            happenings.Add(new Happening(0, played, name) { With = List(name == Take ? got : gave), Much = name == Take && gave.Count > 0 ? gave[Coin] : null, Why = holdings.Rest });
            Show();
        })
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => thing.Id is Chest or Corpse,
            Unknown = word => !Names(word) ? null : name == Take ? "You can't pick one thing out. From the chest you get the next kind of thing, and from the corpse all you can carry." : "You can only put in apples, two at a time.",
            Refuses = asked => near is null || asked.To is string one && one != Near ? new(RefusalKind.TooFar, asked.To is string to ? $"The {to} is {Off(to):0.#} m away, and you have to be beside it." : "You have to be beside the chest or the corpse.") { Meant = asked.To is null ? [$"go {Chest}", $"go {Corpse}"] : [$"go {asked.To}"] }
                : whyNot(near) is string why ? new(RefusalKind.AgainstTheRules, why) : null,
        };
    }

    /// <summary>How far off the edge of the chest or the corpse is, as the list of what is in view has it.</summary>
    private float Off(string which) => MathF.Max(0, Vector3.Distance(player with { Y = 0 }, which == Chest ? ChestAt : CorpseAt) - (which == Chest ? .7f : .95f));

    /// <summary>Whether a word names something that lies in the chest or the corpse, or that the player carries.</summary>
    private bool Names(string word)
    {
        var all = holdings.Save();
        return ((SavedContainer[])[all.Chest, all.Corpse, all.Pack]).Any(held => held.Stacks.Select(stack => stack.Item).Concat(held.Items.Select(item => item.Item)).Any(item => word.StartsWith(item, StringComparison.OrdinalIgnoreCase)));
    }

    private string? Near => near == holdings.Chest ? Chest : near == holdings.Corpse ? Corpse : null;

    public void About(List<Thing> things)
    {
        things.Add(new Thing(Chest, ThingKind.Something, ChestAt, new(.7f, .6f)));
        things.Add(new Thing(Corpse, ThingKind.Something, CorpseAt, new(.95f, .3f)));
    }

    public void Describe(string id, List<Fact> facts) => facts.Add(Holds("holds", "holds", id == Chest ? holdings.Save().Chest : holdings.Save().Corpse));
    public void Here(List<Fact> facts) => facts.Add(Holds("pack", "you carry", holdings.Save().Pack));
    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public string Say(Happening known) =>
        (known.What == Take ? $"You get {known.With}{(known.Much is double coins ? $" and give {coins} coin" : "")}." : $"You put in {known.With}.") + (known.Why is string rest ? $" {rest}" : "");
    public long Happened => happenings.Count;
    private static Fact Holds(string name, string words, SavedContainer held)
    {
        string all = Counted(held) is { Count: > 0 } counted ? List(counted) : "nothing";
        return new(name, all, $"{words} {all}");
    }

    /// <summary>How many there are of each thing, however they are stacked.</summary>
    private static Dictionary<string, long> Counted(SavedContainer held)
    {
        Dictionary<string, long> all = [];
        foreach (SavedStack stack in held.Stacks) Add(stack.Minutes is int left ? $"{stack.Item} ({left} min)" : stack.Item, (long)stack.Quantity);
        foreach (SavedItem item in held.Items) Add($"{item.Item} ({item.Oil} min of oil)", 1);
        return all;

        void Add(string what, long many) => all[what] = all.GetValueOrDefault(what) + many;
    }

    /// <summary>What there is in one that isn't in the other.</summary>
    private static Dictionary<string, long> Less(Dictionary<string, long> one, Dictionary<string, long> other) =>
        one.Select(each => (each.Key, Many: each.Value - other.GetValueOrDefault(each.Key))).Where(each => each.Many > 0).ToDictionary(each => each.Key, each => each.Many);

    private static string List(Dictionary<string, long> things) => string.Join(", ", things.Select(thing => $"{thing.Value} {thing.Key}"));

    public void Publish()
    {
        for (int i = 0; i < shown.Count; i++) world.Draw((ulong)i, shown[i]);
        world.Publish();
    }

    public JsonObject Observe() => new()
    {
        ["held"] = AsJson.Seen(holdings.Save()),
        ["near"] = Near,
        ["outcome"] = holdings.Outcome,
    };

    public void Dispose() => world.Dispose();

    /// <summary>Words and cubes for what is held now. Nothing here runs unless something changed.</summary>
    private void Show()
    {
        Saved held = holdings.Save();
        lies = $"Pack: {Describe(held.Pack)}\nChest: {Describe(held.Chest)}\nCorpse: {Describe(held.Corpse)}";
        if (drawnRevision == holdings.Revision) return;
        drawnRevision = holdings.Revision;
        shown.Clear();
        Pile(held.Chest, ChestAt + new Vector3(0, .7f, 0));
        Pile(held.Corpse, CorpseAt + new Vector3(0, .4f, 0));
    }

    /// <summary>A row for each stack and one for each lantern, a cube for each item.</summary>
    private void Pile(SavedContainer held, Vector3 at)
    {
        int row = 0;
        foreach ((string item, ulong count) in held.Stacks.Select(stack => (stack.Item, stack.Quantity)).Concat(held.Items.Select(item => (item.Item, 1UL))))
        {
            for (ulong i = 0; i < count; i++)
                shown.Add(new Box(at + new Vector3(-.5f + .11f * i, 0, -.25f + .12f * row), new Vector3(.08f), Tint(item)));
            row++;
        }
    }

    private static Color Tint(string item) => item switch
    {
        "apple" => new(.70f, .14f, .10f, 1),
        "coin" => new(.85f, .68f, .22f, 1),
        "torch" => new(.55f, .36f, .18f, 1),
        _ => new(.55f, .75f, .85f, 1),
    };

    private static string Describe(SavedContainer held) => held.Stacks.Length + held.Items.Length == 0 ? "nothing" : string.Join(", ",
        held.Stacks.Select(stack => $"{stack.Quantity} {stack.Item}{(stack.Minutes is int left ? $" ({left} min)" : "")}")
            .Concat(held.Items.Select(item => $"a {item.Item} ({item.Oil} min of oil)")));
}
