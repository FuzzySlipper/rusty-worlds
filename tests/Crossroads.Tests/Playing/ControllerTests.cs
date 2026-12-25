using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>Playing with nothing but a controller, in the real game.</summary>
public sealed class ControllerTests
{
    /// <summary>
    /// The raid from its first moment until no raider is left. Somebody plays who sees where the raiders are, and who has two
    /// sticks and the buttons and nothing else. They try their sword in the air, shoot from afar, run before several, strike whoever
    /// comes alone, and rest when they are down. How the fight goes is the village's affair, as long as it goes to its end.
    /// </summary>
    [Theory]
    [InlineData("sixty")]
    [InlineData("ten")]
    [InlineData("three hundred")]
    [InlineData("uneven")]
    public void A_raid_is_fought_from_beginning_to_end_with_a_controller_alone(string pace)
    {
        (string End, string[] Blows) first = Fight();
        Assert.Equal(["sword", "heavy sword"], first.Blows.Take(2));
        Assert.Contains("arrow", first.Blows);
        // Whoever plays it again in the same way comes to the same end.
        if (pace == "sixty") Assert.Equal(first.End, Fight().End);

        (string End, string[] Blows) Fight()
        {
            (string, string[]) end = default;
            InTheWindow("raid", pace, (product, window) =>
            {
                Stage stage = product.Stage;
                Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
                Controller pad = new(window);
                List<string> blows = [];
                long seen = 0;
                double drawn = 0;
                int struck = 0, hits = 0;
                Vector3? runs = null;
                while (village.Raiders.Count > 0)
                {
                    Assert.True(stage.Played < 300, $"After five minutes there still are {village.Raiders.Count} raiders. You are at {stage.Player.Feet} with {village.HealthOf(village.Player):0%}.");
                    Play();
                    pad.Send();
                    List<Happening> news = [];
                    stage.Scene.HappenedSince(seen, news);
                    seen = stage.Scene.Happened;
                    foreach (Happening one in news.Where(one => one.By == "player"))
                    {
                        if (one.What is "hit" or "miss") blows.Add(one.With!);
                        if (one.What == "hit" && one.Who!.StartsWith("raider")) hits++;
                    }
                }
                Assert.NotEqual(0, hits);
                // Nothing goes on by itself once they put the controller down.
                pad.LetGo();
                pad.Send();
                window.Update(30);
                Assert.Null(stage.Presses.Drawing);
                string stood = $"{stage.Player.Feet} {stage.Player.YawDegrees:R} {stage.Player.PitchDegrees:R}";
                window.Update(30);
                Assert.Equal(stood, $"{stage.Player.Feet} {stage.Player.YawDegrees:R} {stage.Player.PitchDegrees:R}");
                end = (Window.All(stage), [.. blows]);

                void Play()
                {
                    double now = stage.Played;
                    ActorId[] foes = [.. village.Roster.Here.Where(village.Raiders.Contains)];
                    float[] far = [.. foes.Select(one => Vector3.Distance(village.Roster.StandingOf(one).Feet, stage.Player.Feet)).Order()];
                    bool down = village.Ledger.FateOf(village.Player) == Fate.Down;
                    if (down || foes.Length == 0)
                    {
                        runs = null;
                        pad.LetGo();
                        // They leave alone whoever lies there, and come back for whoever gets up beside them.
                        if (down && (foes.Length == 0 || far[0] > 8)) pad.Tap(ControllerButton.Button5);
                        return;
                    }
                    if (now < 2.5)
                    {
                        pad.Hold(ControllerButton.Button7, now is > .5 and < .6 or > 1.4 and < 1.9);
                        return;
                    }
                    // The player is quicker than the raiders, and runs before several of them, along the walls and round the village.
                    if (runs is null && far[0] < 7 && far.Length > 1 && far[1] < 9)
                    {
                        Vector3 me = stage.Player.Feet;
                        runs = Corners.Where(corner => MathF.Min(MathF.Abs(corner.X - me.X), MathF.Abs(corner.Z - me.Z)) < 3 && Vector3.Distance(corner, me) > 1.5f)
                            .DefaultIfEmpty(Corners.MinBy(corner => Vector3.Distance(corner, me))).MaxBy(corner => foes.Min(Safe(corner)));
                    }
                    if (runs is Vector3 corner)
                    {
                        pad.Hold(ControllerButton.Button7, false);
                        (float across, _) = Turning(corner + Vector3.UnitY * 1.6f);
                        pad.Walk(0, MathF.Abs(across) < 40 ? 1 : 0);
                        if (far[0] > 10 || Vector3.Distance(corner, stage.Player.Feet) < 1) runs = null;
                        return;
                    }
                    ActorId foe = foes.MinBy(one => Vector3.Distance(village.Roster.StandingOf(one).Feet, stage.Player.Feet));
                    (float right, _) = Turning(village.Roster.StandingOf(foe).Middle);
                    pad.Walk(0, far[0] is > 16 or (> 1.5f and < 4) ? 1 : 0);

                    // Every other blow is a hard one, for which the trigger is held for half a second.
                    if (pad.Holds(ControllerButton.Button7)) pad.Hold(ControllerButton.Button7, now < drawn);
                    else if (far[0] < 1.9f && MathF.Abs(right) < 12 && !village.Attacking)
                    {
                        pad.Hold(ControllerButton.Button7, true);
                        drawn = now + (++struck % 2 == 0 ? .5 : 0);
                    }
                    else if (far[0] is >= 4 and < 18 && MathF.Abs(right) < 3 && !village.Attacking) pad.Tap(ControllerButton.Button6);
                }

                // How near a raider is to the way to a corner, or to the corner itself.
                Func<ActorId, float> Safe(Vector3 corner) => one =>
                {
                    Vector3 me = stage.Player.Feet, at = village.Roster.StandingOf(one).Feet, way = corner - me;
                    float along = Math.Clamp(Vector3.Dot(at - me, way) / MathF.Max(way.LengthSquared(), .01f), 0, 1);
                    return 2 * Vector3.Distance(at, me + way * along) + Vector3.Distance(at, corner);
                };

                // Pushes the stick toward something, harder the further it is from the middle, and says how far that is.
                (float Right, float Up) Turning(Vector3 at)
                {
                    Vector3 to = at - stage.Player.Eyes;
                    float right = MathF.IEEERemainder(MathF.Atan2(to.X, -to.Z) * 180 / MathF.PI - stage.Player.YawDegrees, 360);
                    float up = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) * 180 / MathF.PI - stage.Player.PitchDegrees;
                    pad.Turn(Push(right), -Push(up));
                    return (right, up);
                }

                static float Push(float degrees) => MathF.Abs(degrees) < 1 ? 0 : Math.Clamp(degrees / 25 + MathF.Sign(degrees) * .2f, -1, 1);
            });
            return end;
        }
    }

    /// <summary>
    /// The stick for walking goes through what is open as the cross does, once each time it is pushed. One that is still pushed from
    /// walking when it opens does nothing, and nobody walks.
    /// </summary>
    [Fact]
    public void The_stick_goes_through_what_is_open_as_the_cross_does() => InTheWindow("street", "sixty", (product, window) =>
    {
        Stage stage = product.Stage;
        Controller hands = new(window);
        var street = ((Crossroads.Street.StreetScene)stage.Scene).Street;
        foreach (ItemDefinition item in (ItemDefinition[])[Crossroads.Containers.Goods.Apple, Crossroads.Street.StreetGoods.Bread])
            Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, item, 4)));
        for (int i = 0; i < 60; i++) hands.Send();
        hands.Walk(0, 1);
        for (int i = 0; i < 10; i++) hands.Send();
        Assert.Null(stage.Ask(new("pack")));
        // They come to a halt with the stick still pushed.
        for (int i = 0; i < 20; i++) hands.Send();
        Search search = stage.Hands!.Search!;
        Vector3 stood = stage.Player.Feet;
        Assert.True(search.IsOpen && search.Own.Count > 1);
        Assert.Equal(0, search.Chosen);
        // Still pushed, and never quite in one place.
        hands.Walk(.02f, .97f);
        hands.Send();
        hands.Walk(0, -.2f);
        hands.Send();
        Assert.Equal(0, search.Chosen);

        Same(() => Pushed(0, -1), ControllerButton.Button13);
        Same(() => Pushed(.3f, -.9f), ControllerButton.Button13);
        Same(() => Pushed(0, 1), ControllerButton.Button12);
        Same(() => Pushed(-1, 0), ControllerButton.Button14);
        Same(() => Pushed(-1, 0), ControllerButton.Button14);
        Same(() => Pushed(1, 0), ControllerButton.Button15);
        Assert.Equal(stood, stage.Player.Feet);
        hands.Tap(ControllerButton.Button1);
        hands.Send();
        hands.Send();
        Assert.False(search.IsOpen);

        // However long it is pushed, and however little it comes back. The cross goes back to where it was, and then does the same.
        void Same(Action push, ControllerButton cross)
        {
            (int, ulong) before = (search.Chosen, search.Many);
            push();
            (int, ulong) after = (search.Chosen, search.Many);
            Assert.NotEqual(before, after);
            Press(Other(cross));
            Assert.Equal(before, (search.Chosen, search.Many));
            Press(cross);
            Assert.Equal(after, (search.Chosen, search.Many));
        }

        void Pushed(float right, float forward)
        {
            foreach (float far in (float[])[.4f, 1, 1, .5f, 1, 0])
            {
                hands.Walk(right * far, forward * far);
                hands.Send();
            }
        }

        void Press(ControllerButton button)
        {
            hands.Tap(button);
            hands.Send();
            hands.Send();
        }

        static ControllerButton Other(ControllerButton button) => button switch
        {
            ControllerButton.Button12 => ControllerButton.Button13,
            ControllerButton.Button13 => ControllerButton.Button12,
            ControllerButton.Button14 => ControllerButton.Button15,
            _ => ControllerButton.Button14,
        };
    });

    /// <summary>Between these there is room to run, along the walls of the village.</summary>
    private static readonly Vector3[] Corners = [new(-14.5f, 0, 21), new(14, 0, 21), new(14, 0, 4), new(-14.5f, 0, 4)];

    /// <summary>What two hands hold. Only what has changed since the last update is told, as by a real one.</summary>
    private sealed class Controller(Window window)
    {
        private readonly Dictionary<ControllerAxis, float> sticks = [];
        private readonly HashSet<ControllerButton> down = [];
        private readonly List<ProductInputEvent> news = [];
        private ControllerButton? tapped;

        internal void Walk(float right, float forward) => Push(ControllerAxis.Axis0, right, ControllerAxis.Axis1, -forward);
        internal void Turn(float right, float up) => Push(ControllerAxis.Axis2, right, ControllerAxis.Axis3, up);
        internal bool Holds(ControllerButton button) => down.Contains(button);

        internal void Hold(ControllerButton button, bool pressed)
        {
            if (pressed ? down.Add(button) : down.Remove(button)) news.Add(Button(button, pressed ? InputEdge.Pressed : InputEdge.Released));
        }

        /// <summary>Down now, and up at the next update.</summary>
        internal void Tap(ControllerButton button)
        {
            if (tapped is not null) return;
            Hold(button, true);
            tapped = button;
        }

        internal void Send()
        {
            window.Send([.. news]);
            news.Clear();
            if (tapped is ControllerButton button) Hold(button, false);
            tapped = null;
        }

        internal void LetGo()
        {
            Walk(0, 0);
            Turn(0, 0);
            foreach (ControllerButton button in down.ToArray()) Hold(button, false);
        }

        private void Push(ControllerAxis across, float x, ControllerAxis along, float y)
        {
            foreach ((ControllerAxis axis, float by) in ((ControllerAxis, float)[])[(across, x), (along, y)])
            {
                if (sticks.GetValueOrDefault(axis) == by) continue;
                sticks[axis] = by;
                news.Add(new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = by });
            }
        }

        private static ProductInputEvent Button(ControllerButton button, InputEdge edge) => new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
    }

    private static void InTheWindow(string scene, string pace, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Random random = new(3);
            int update = 0;
            Window window = pace switch
            {
                "ten" => new(engine, product, 6),
                "three hundred" => new(engine, product, 1) { Seconds = 1 / 300d, Uneven = () => ++update % 5 == 0 ? 1u : 0u },
                "uneven" => new(engine, product, 1) { Uneven = () => (uint)random.Next(0, 4) },
                _ => new(engine, product, 1),
            };
            product.Start();
            product.Stage.Start(scene);
            play(product, window);
        });
    }
}
