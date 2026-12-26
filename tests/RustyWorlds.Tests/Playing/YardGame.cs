using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Maps;
using RustyWorlds.Reading;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Playing;

/// <summary>The smallest game that can be typed at: a player in the yard who can walk, wait and strike, in a world that waits for them.</summary>
internal sealed class YardGame : ITypedGame
{
    internal const float Seconds = 1f / 60, Speed = 3;
    private float striking;
    private Typist? typist;

    private readonly Bed bed;

    private YardGame(Bed bed, Vector3 feet)
    {
        (this.bed, Feet) = (bed, feet);
        Doors = new TestDoors(new Door(1, new(-.7f, 0, -.05f), new(.7f, 3, .05f), Shut: false));
        ShutDoors shut = new(Doors);
        Yard.Eyes = Eyes;
        Sight = new Sight(Yard, new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)));
        Grid = bed.Grid(1, new(-8, -1, -8), new(8, 3, 8), .5, shut);
        Going = new Going(Sight, Grid, Bed.Person);
        Actions = new Actions(Sight, middle => Yaw = Facing.Yaw(middle - Eyes));
        Actions.Add(new("go", "Walks there.", asked =>
        {
            if (Bearing.Winds.Contains(asked.To)) Going.Begin(Going.Along(Eyes, Feet, Bearing.Toward(asked.To!), (float)(asked.Much ?? 100))!.Value.Floor, Feet);
            else Going.Begin(asked.To!, Feet);
        }) { Plain = true, On = ActsOn.WhatIsKnown, NeedsOne = true, Choices = () => Bearing.Winds, Much = new("metres", 1, 100) });
        Actions.Add(new("wait", "Lets time pass.", asked => Time.LetPass(asked.Much ?? 600)) { Plain = true, Much = new("seconds", 0, 600) });
        Actions.Add(new("strike", "Strikes at someone.", _ => striking = .5f)
        {
            On = ActsOn.WhatIsSeen, Fits = thing => thing.Kind == ThingKind.Someone, Reach = 1.5f,
            Refuses = _ => striking > 0 ? new(RefusalKind.NotReady, "You are still at it.") : null,
        });
        Time.Takes("walking", () => Going.UnderWay, canAct: true);
        Time.Takes("your blow", () => striking > 0);
        Time.Holds("a question", () => Asks);
        Time.Holds("ground that is loading", () => Loads);
    }

    internal Yard Yard { get; } = new();
    internal TestDoors Doors { get; }

    /// <summary>It sits down once the yard is as the test has put it.</summary>
    internal Typist Typist => typist ??= new Typist(this);

    /// <summary>What goes on in the yard at each step, given how long it has been played.</summary>
    internal Action<double> Each { get; set; } = _ => { };

    /// <summary>Whether something that walking doesn't know of holds the player where they are.</summary>
    internal bool Caught { get; set; }

    internal bool Asks { get; set; }
    internal int Stopped { get; private set; }

    Typist? ITypedGame.Typist { get => typist; set => typist = value; }

    /// <summary>Whether ground is still loading, and no time passes until it is there.</summary>
    public bool Loads { get; set; }

    /// <summary>The player's maps, in a yard that has any.</summary>
    public MapBook? Maps { get; set; }
    public Journal? Journal { get; set; }

    public string Scene => "yard";
    public double Played { get; private set; }
    public Sight Sight { get; }
    public Actions Actions { get; }
    public PlayTime Time { get; } = new() { Waits = true };
    public Going Going { get; private set; }
    public WalkGrid Grid { get; private set; }
    WalkGrid? ITypedGame.Grid => Loads ? null : Grid;
    public Vector3 Feet { get; private set; }
    public Vector3 Eyes => Feet + Vector3.UnitY * 1.65f;
    public float Yaw { get; private set; }

    public Refusal? Ask(Asked asked) => Actions.Ask(asked);

    public void Stop()
    {
        Stopped++;
        Going.Stop();
        Time.Stop();
    }

    public string Everything() => $"{Feet} {Yaw} {striking} {string.Join(' ', Yard.Things)}";

    internal Answer Type(string line) => Typist.Do(line, Step);

    internal bool Step()
    {
        if (!Time.Goes) return false;
        Grid.Update();
        Vector3 way = Going.Step(Feet, Speed, Seconds);
        if (way != Vector3.Zero) Yaw = Facing.Yaw(way);
        if (!Caught) Feet += way * Speed * Seconds;
        striking -= Seconds;
        Played += Seconds;
        Each(Played);
        (Yard.Eyes, Yard.Forward) = (Eyes, Facing.Forward(Yaw));
        Sight.Look(Yard.Gaze, Played);
        Time.Passed(Seconds);
        typist?.Stepped(Seconds);
        return true;
    }

    /// <summary>Sets the player down on another piece of ground that is loaded for it, with a wall north of where they stand, as a trip does.</summary>
    internal void Carry(Vector3 to)
    {
        bed.Add(9, to, new Solid(new(-5, -1, -5), new(5, 0, 5)), new Solid(new(-5, 0, -3.2f), new(5, 3, -3)));
        Grid = bed.Grid(9, to + new Vector3(-5, -1, -5), to + new Vector3(5, 3, 5));
        Going = new Going(Sight, Grid, Bed.Person);
        (Feet, Yaw) = (to + new Vector3(.3f, 0, 2.2f), 0);
        (Yard.Eyes, Yard.Forward) = (Eyes, Facing.Forward(Yaw));
        typist?.SetDown();
    }

    /// <summary>The origin moves, and everything that knows a point of the yard goes with it: what a real game has on its list.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        bed.MoveOrigin(by);
        Feet += by;
        for (int i = 0; i < Yard.Things.Count; i++) Yard.Things[i] = Yard.Things[i] with { Feet = Yard.Things[i].Feet + by };
        (Yard.Eyes, Yard.Moved) = (Yard.Eyes + by, Yard.Moved + by);
        Yard.All.MoveOrigin(by);
        Doors.Move(by);
        Grid.MoveOrigin(by);
        Going.MoveOrigin(by);
        Sight.MoveOrigin(by);
        typist?.MoveOrigin(by);
    }

    internal static void Play(Vector3 feet, Action<YardGame> play) => Play(Yard.Walls, feet, play);
    internal static void Play(Solid[] walls, Vector3 feet, Action<YardGame> play) => Bed.Run(walls, bed => play(new YardGame(bed, feet)));
}
