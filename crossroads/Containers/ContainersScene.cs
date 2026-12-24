using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Containers;

namespace Crossroads.Containers;

/// <summary>
/// A chest to the left and a corpse to the right, each showing what it holds as small cubes. Beside either, E takes from
/// it and F puts apples in.
/// </summary>
internal sealed class ContainersScene : IScene
{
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
    private Container? near;
    private ulong drawnRevision;

    internal ContainersScene(IEngineContext engine)
    {
        world = new BoxWorld(engine, Boxes, new Vector3(0, 3, 0));
        Show();
    }

    public SpatialSession Session => world.Session;
    public Vector3 PlayerFeet => new(0, 0, 3);
    public float PlayerYawDegrees => 0;
    public string Notice { get; private set; } = "";

    public void Step(float seconds, Vector3 playerFeet)
    {
        Container? before = near;
        near = Vector3.Distance(playerFeet, ChestAt) < Reach ? holdings.Chest : Vector3.Distance(playerFeet, CorpseAt) < Reach ? holdings.Corpse : null;
        if (near != before) Show();
    }

    public void Take()
    {
        if (near is null) return;
        holdings.Take(near);
        Show();
    }

    public void Stow()
    {
        if (near is null) return;
        holdings.Stow(near);
        Show();
    }

    public void Publish()
    {
        for (int i = 0; i < shown.Count; i++) world.Draw((ulong)i, shown[i]);
        world.Publish();
    }

    public JsonObject Observe() => new()
    {
        ["held"] = JsonSerializer.SerializeToNode(holdings.Save()),
        ["near"] = near == holdings.Chest ? "chest" : near == holdings.Corpse ? "corpse" : null,
        ["outcome"] = holdings.Outcome,
    };

    public void Dispose() => world.Dispose();

    /// <summary>Words and cubes for what is held now. Nothing here runs unless something changed.</summary>
    private void Show()
    {
        Saved held = holdings.Save();
        string keys = near == holdings.Chest ? "E takes the next stack for a coin each, F puts in two apples."
            : near == holdings.Corpse ? "E takes what the pack can hold, F puts in two apples." : "Walk up to the chest or the corpse.";
        Notice = $"Pack: {Describe(held.Pack)}\nChest: {Describe(held.Chest)}\nCorpse: {Describe(held.Corpse)}\n{keys} {holdings.Outcome}";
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
