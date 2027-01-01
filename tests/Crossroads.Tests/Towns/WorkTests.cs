using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>Who does something at their place of work, and that nobody goes on with it anywhere else.</summary>
public sealed class WorkTests
{
    [Fact]
    public void They_work_at_their_place_and_nowhere_else() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId[] smiths = Workers(10);
        Assert.True(smiths.Length >= 3, "There is too little to do in the village.");
        // Time passes, and they are where they were.
        Assert.Equal(smiths, Workers(11));
        // At night they are in bed.
        game.Life.PassTo(23);
        game.Step(1);
        Assert.All(game.Life.People, who => Assert.False(game.Life.WorkOf(who).IsAt));
        Assert.Empty(game.NotThere());
        // They go on from a save.
        Assert.Equal(smiths, Workers(11.9));
        game.Reload();
        game.Step(1);
        Assert.Equal(smiths, Working());
        // At noon they put down what they have and walk off, each to where they are to be, and at one they come back.
        Walk(until: 12.05);
        Assert.All(smiths, who => Assert.False(game.Life.WorkOf(who).IsAt));
        Walk(until: 12.98);
        Assert.Empty(game.NotThere());
        Walk(until: 14);
        Assert.Equal(smiths, Working());

        ActorId[] Workers(double hour)
        {
            game.Life.PassTo(hour);
            game.Step(1);
            return Working();
        }

        ActorId[] Working() => [.. game.Life.People.Where(who => game.Life.WorkOf(who).Stage == Settles.In)];

        void Walk(double until)
        {
            for (int i = 0; i < 100_000 && game.Life.Hour < until; i++) game.Step();
        }
    });

    [Fact]
    public void Whoever_is_spoken_to_takes_their_tool_away_first_and_then_turns() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        foreach (string place in (string[])["anvil", "wood 1", "wood 2"])
        {
            game.Life.PassTo(10);
            game.Step(3);
            ActorId who = game.Life.People.Single(one => game.Town.NameOf(one) == place);
            Assert.Equal(Settles.In, game.Life.WorkOf(who).Stage);
            float yaw = game.Of(who).Yaw;
            game.Player = game.Of(who).Feet + Facing.Forward(yaw + MathF.PI / 2) * 1.2f;
            game.Life.Says(who, "\"Good day.\"");
            double stopped = 0;
            for (int i = 0; i < 100 && Turned() < .01f; i++)
            {
                if (game.Life.WorkOf(who).Pauses) stopped += TownPlay.Seconds;
                game.Step();
            }
            Assert.True(Turned() > .01f, $"Nobody turns at {place}.");
            Assert.True(stopped > Station.Reaches - TownPlay.Seconds && stopped < 1, $"They turn {stopped:0.00} s after they stop at {place}.");
            game.Player = new(-55, 0, -55);

            float Turned() => MathF.Abs(MathF.IEEERemainder(game.Of(who).Yaw - yaw, MathF.Tau));
        }
    });

    [Fact]
    public void Nobodys_tools_jump_when_one_speaks_to_them_while_they_take_those_up_or_put_them_down() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Station anvil = Station.Of("anvil")!;
        Bodies bodies = game.Drawn();
        game.Life.PassTo(11);
        game.Step();
        ActorId smith = game.Life.People.Single(who => game.Town.NameOf(who) == "anvil");
        game.Life.PassTo(12.9);
        string name = game.Life.NameOf(smith);
        ulong id = game.Life.DrawnAs(smith);
        int[] hands = [game.Joint(name, "hand_r"), game.Joint(name, "hand_l")];
        bool[] had = new bool[2];
        (int changes, float jumps, float turned, float leaves) = (0, 0, 0, 0);
        Spot? at = null;
        string when = "";
        // One speaks to them from the side just as they begin to take up their things, and again at the end of their day, so that they are to go while they face one.
        bool came = false, left = false;
        for (int i = 0; i < 200_000 && !(left && !game.Life.WorkOf(smith).IsAt); i++)
        {
            game.Step();
            AtWork works = game.Life.WorkOf(smith);
            if (works.IsAt) at ??= game.Town.SpotOf(smith);
            if (at is not Spot spot) continue;
            if (!came && works.Stage == Settles.GetsIn)
            {
                came = true;
                Speak(spot);
            }
            if (came && !left && game.Life.Hour > 16.975)
            {
                left = true;
                Speak(spot);
            }
            if (came && !left && works is { Stage: Settles.In, Pauses: false } && game.Life.Hour < 16.9) game.Life.PassTo(16.96);
            JointPose[] pose = game.Draw(id);
            float off = MathF.Abs(MathF.IEEERemainder(game.Of(smith).Yaw - spot.Yaw, MathF.Tau));
            if (!left) turned = MathF.Max(turned, off);
            else if (game.Life.Hour > 17 && works.Stage == Settles.In) leaves = MathF.Max(leaves, off);
            for (int tool = 0; tool < 2; tool++)
            {
                bool has = works.IsAt && bodies.Has(id, anvil, anvil.Tools[tool]);
                if (has == had[tool]) continue;
                changes++;
                had[tool] = has;
                foreach (Box part in anvil.Tools[tool].Parts)
                {
                    Transform hand = pose[hands[tool]].World;
                    Vector3 held = hand.Translation + Vector3.Transform(Fist.Holds(bodies.HandFrameOf(name, anvil.Tools[tool].Right), part.Centre).At, hand.Rotation);
                    float far = Vector3.Distance(held, Bodies.Lies(anvil.Tools[tool], part, spot.Feet, spot.Yaw).Centre);
                    if (far > jumps) (jumps, when) = (far, $"{(tool == 0 ? "the hammer" : "the tongs")} at {works.Stage} {works.Into:0.00}, turned {MathF.IEEERemainder(game.Of(smith).Yaw - spot.Yaw, MathF.Tau):0.00}");
                }
            }
        }
        Assert.True(turned > 1 && leaves > 1, $"They never turned to whoever spoke to them ({turned:0.0} and {leaves:0.0}).");
        Assert.True(changes >= 4 && !had.Contains(true), $"Their tools changed hands {changes} times.");
        // In one step of the town a hand gets as far as this by itself.
        Assert.True(jumps < .05f, $"They jump by {jumps * 1000:0} mm: {when}.");

        void Speak(Spot spot)
        {
            game.Player = spot.Feet + Facing.Forward(spot.Yaw + MathF.PI / 2) * 1.2f;
            game.Life.Says(smith, "\"Good day.\"");
        }
    }, files: true);
}
