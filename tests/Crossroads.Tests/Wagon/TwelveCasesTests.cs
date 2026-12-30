using System.Numerics;
using Crossroads.Wagon;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Crossroads.Tests.Wagon;

/// <summary>The twelve cases of docs/journeys.md, each by its number there.</summary>
public sealed class TwelveCasesTests
{
    private const double Speed = WagonGame.Speed;

    public static TheoryData<string, double> Ways => new()
    {
        { "nobody", 1 }, { "all the way", 1 }, { "the middle", 1 }, { "nobody", 30 }, { "all the way", 30 }, { "the middle", 30 },
    };

    [Theory]
    [MemberData(nameof(Ways))]
    public void Case_1_nobody_interferes(string watched, double pace) => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Watching(watched);
        play.PlayTo(65 * pace);
        Assert.Equal((60 * pace, 14ul, 0ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
        // It stands before the store, with its driver at the end of the road.
        Assert.Equal((54.1f, 28f), play.Wagon);
    }, pace);

    [Fact]
    public void Case_2_six_are_taken_on_the_way() => WagonPlay.Run(play =>
    {
        play.PlayTo(10);
        play.Take(6);
        play.Go(WagonPlay.Far);
        play.PlayTo(20);
        play.RestTo(61);
        Assert.Equal((60, 8ul, 0ul, "11 beans, 6 grain"), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon, play.Game.Carries));
    });

    /// <summary>He is killed while the player looks on, or far away.</summary>
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    public void Case_3_the_driver_is_killed_after_20_seconds(bool near, int guards) => WagonPlay.Run(play =>
    {
        play.PlayTo(5);
        play.Take(6);
        play.Goes = near ? WagonPlay.Beside : WagonPlay.Watching("nobody");
        play.Game.Wounds(play.Driver, 20);
        play.PlayTo(25);
        play.SaveAndLoad(whole: !near);
        play.PlayTo(75);
        Assert.Equal(20, play.When("death"), 9);
        play.Go(new(24, 0, 5));
        // The driver lies 28 metres along, wherever the others are by now.
        Vector3 lies = play.Game.Roster.StandingOf(play.Driver).Feet;
        Assert.True(Vector3.Distance(new(28, 0, 0), lies) < .1f, $"{lies}");
        if (guards > 0)
        {
            Assert.Equal((70, 8ul, 0ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
            return;
        }
        Assert.Equal((20, false, 0ul, 8ul), (Math.Round(play.When("ended"), 6), play.Has("arrived"), play.Game.InTheStore, play.Game.OnTheWagon));
        Assert.Equal((26.1f, 0f), play.Wagon);
        play.Take(8);
        Assert.Equal((0ul, "11 beans, 14 grain"), (play.Game.OnTheWagon, play.Game.Carries));
    }, guards: guards);

    [Fact]
    public void Case_4_the_store_has_room_for_three() => WagonPlay.Run(play =>
    {
        play.Go(new(57, 0, -26.5f));
        HoldsThings pack = Pack(play);
        Assert.Null(play.Game.Uses.Begin(play.Game.Player, WagonMap.Store, "put", new Portion(pack.Lots.Single(), 11)));
        play.Go(WagonMap.PlayerStart);
        play.Take(6);
        play.Go(WagonPlay.Far);
        play.RestTo(61);
        Check();
        // Coming back changes neither, however often.
        for (int i = 0; i < 3; i++)
        {
            play.Go(new(50, 0, -24));
            Assert.True(play.Game.Things.TryGet(WagonMap.Wagon, out Usable _));
            Check();
            play.SaveAndLoad();
            play.PlayTo(play.Now + 2);
            play.Go(WagonPlay.Far);
            play.RestTo(play.Now + 100);
            Check();
        }

        void Check() => Assert.Equal((60, 3ul, 5ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
    });

    [Theory]
    [MemberData(nameof(Ways))]
    public void Case_5_the_gate_shuts_as_it_comes(string watched, double pace) => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Watching(watched);
        play.PlayTo(80 * pace);
        Assert.Equal((56, Halt.Gate), (play.Metres, play.Game.Way!.Held!.Kind));
        play.PlayTo(125 * pace);
        Assert.Equal((120 * pace, 14ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore));
    }, pace, gate: new(Shuts: 40 * pace, Opens: 100 * pace));

    [Theory]
    [MemberData(nameof(Ways))]
    public void Case_6_the_gate_shuts_right_behind_it(string watched, double pace) => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Watching(watched);
        play.PlayTo(50 * pace);
        Assert.True(play.Game.GateShut);
        // The leaf has closed behind the wagon with everyone who goes along, and not on them.
        play.Goes = null;
        play.Feet = new(33, 0, -25);
        play.Step();
        play.PlayTo(play.Now + 3 * pace);
        Assert.Equal(0, play.Game.GateFar);
        Assert.All(play.Game.Way!.People, who => Assert.True(play.Game.Roster.StandingOf(who).Feet.X > WagonMap.GateX));
        play.PlayTo(65 * pace);
        Assert.Equal((60 * pace, 14ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore));
    }, pace, gate: new(Shuts: pace == 1 ? 40.001 : 1201));

    /// <summary>The leaf stands open for a wagon that has passed, though the gate is shut, and so it does after a load.</summary>
    [Fact]
    public void A_save_in_the_gateway_does_not_shut_the_gate_on_it() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(41);
        Assert.Equal((true, 1), (play.Game.GateShut, play.Game.Way!.Passed));
        play.SaveAndLoad();
        Assert.True(play.Game.GateFar > .9f);
        play.PlayTo(65);
        Assert.Equal((0, 60), (play.Game.GateFar, Math.Round(play.When("arrived"), 6)));
    }, gate: new(Shuts: 40.001));

    /// <summary>Nobody was near when it passed, so the leaf has closed. Whoever comes just then sees it as soon as the last of them is through.</summary>
    [Fact]
    public void Whoever_comes_while_it_is_in_the_shut_gate_sees_it_beyond() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Watching("nobody");
        play.PlayTo(40.5);
        play.Goes = _ => new(33, 0, -25);
        play.PlayTo(41.5);
        Assert.Equal((false, 0), (play.Game.Way!.InPlay, play.Game.GateFar));
        play.PlayTo(46);
        Assert.Equal((true, 4), (play.Game.Way!.InPlay, play.Game.Roster.Here.Count));
        play.PlayTo(65);
        Assert.Equal(60, play.When("arrived"), 6);
    }, gate: new(Shuts: 40.001));

    [Fact]
    public void Case_7_something_solid_lies_a_centimetre_short_of_the_gate() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(30);
        string log = play.Game.PutDown(WagonMap.Log, new(WagonMap.Place, new(28, 0, -28.69f - WagonMap.LogSize.Z / 2)));
        play.PlayTo(45);
        Assert.Equal((new Held(Halt.InTheWay, log, Stays: true), 0), (play.Game.Way!.Held, play.Game.Way.Passed));
        Assert.Equal(55.99, play.Metres, .002);
        play.Game.Things.Remove(log);
        play.PlayTo(70);
        Assert.InRange(play.When("arrived"), 65.0001, 65.06);
    });

    /// <summary>He walks along with it, or is gone in the very step in which it was pushed. Either way there is no way round the gate.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Case_8_it_is_pushed_ten_metres_east(bool stays) => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(50 / Speed);
        Assert.True(play.Game.Push(new(10, 0, 0)));
        Assert.Equal((38f, -22f), Where(play));
        play.Goes = stays ? _ => new(35, 0, -17) : WagonPlay.Watching("nobody");
        play.PlayTo((50 + 5) / Speed);
        Assert.Equal((stays, 0), (play.Game.Way!.InPlay, play.Game.Way.Passed));
        play.SaveAndLoad();
        Assert.Equal(33, play.Game.Way!.SpotAt(play.Metres).Feet.X, .01);
        play.PlayTo(75);
        Assert.Equal(60 + 10 / Speed, play.When("arrived"), 3);
        Assert.Equal(14ul, play.Game.InTheStore);
    });

    [Fact]
    public void Case_9_it_is_pushed_back_round_the_first_bend() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(30 / Speed);
        Assert.True(play.Game.Push(new(-2, 0, 2)));
        Assert.Equal(26, play.Metres, .001);
        play.PlayTo(65);
        Assert.Equal(60 + 4 / Speed, play.When("arrived"), 3);
    });

    [Fact]
    public void Case_10_one_guard_finds_no_room() => WagonPlay.Run(play =>
    {
        ActorId first = play.Game.Of(WagonGame.First), second = play.Game.Of(WagonGame.Second);
        // The player lies just where the second guard will be.
        play.Go(new(14 - WagonGame.FirstGuard - WagonGame.NextGuard, 0, 0));
        play.RestTo(10);
        Assert.Equal((14, true), (Math.Round(play.Metres, 6), play.Game.Way!.InPlay));
        Assert.Equal((Presence.Awake, Presence.Away), (play.Game.Roster.PresenceOf(first), play.Game.Roster.PresenceOf(second)));
        play.Goes = WagonPlay.Beside;
        play.PlayTo(15);
        Assert.Equal(Presence.Awake, play.Game.Roster.PresenceOf(second));
        play.PlayTo(65);
        Assert.Equal(60, play.When("arrived"), 6);
    });

    [Fact]
    public void Case_11_you_lie_down_beside_it() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(10);
        play.RestTo(200);
        Assert.Equal(60, play.When("arrived"), 6);
        Assert.Equal(14ul, play.Game.InTheStore);
    });

    /// <summary>Whoever sleeps by the store sees all of them when they wake, without taking a step first.</summary>
    [Fact]
    public void Whoever_sleeps_where_it_arrives_wakes_beside_it() => WagonPlay.Run(play =>
    {
        play.Go(new(52, 0, -25));
        play.RestTo(70);
        Assert.Equal(4, play.Game.Roster.Here.Count);
        Assert.True(play.Game.Things.TryGet(WagonMap.Wagon, out Usable _));
        Assert.Equal(14ul, play.Game.InTheStore);
    });

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public void Case_12_the_driver_dies_unseen(int guards) => WagonPlay.Run(play =>
    {
        play.Game.Wounds(play.Driver, 20);
        play.PlayTo(5);
        play.Go(WagonPlay.Far);
        play.RestTo(500);
        play.Go(new(30, 0, 4));
        Assert.Equal(20, play.When("death"), 9);
        Assert.True(Vector3.Distance(new(28, 0, 0), play.Game.Roster.StandingOf(play.Driver).Feet) < .1f);
        if (guards == 0) Assert.Equal((20, 0ul, 14ul), (Math.Round(play.When("ended"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
        else Assert.Equal((70, 14ul, 0ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
    }, guards: guards);

    /// <summary>However the time is cut, wherever the player is and whenever it is saved, it is there at the same moment.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void It_does_not_matter_how_the_time_is_cut(int seed) => WagonPlay.Run(play =>
    {
        Random dice = new(seed);
        while (play.Now < 65)
        {
            play.Goes = WagonPlay.Watching(dice.Next(3) == 0 ? "nobody" : "all the way");
            double until = play.Now + dice.NextDouble() * 6;
            if (dice.Next(3) == 0)
            {
                play.Step(.001);
                play.RestTo(until);
            }
            else play.PlayTo(until);
            if (dice.Next(4) == 0) play.SaveAndLoad();
        }
        Assert.Equal((60, 14ul, 0ul), (Math.Round(play.When("arrived"), 6), play.Game.InTheStore, play.Game.OnTheWagon));
        Assert.Equal((54.1f, 28f), play.Wagon);
    });

    private static HoldsThings Pack(WagonPlay play) => play.Game.Roster.TryGet(play.Game.Player, out Rusty.Engine.Entities.Actor? you) ? you.Get<HoldsThings>() : throw new InvalidOperationException("The player isn't here.");

    private static (float X, float Z) Where(WagonPlay play)
    {
        Vector3 feet = play.Game.Roster.StandingOf(play.Driver).Feet;
        return (MathF.Round(feet.X, 2), MathF.Round(feet.Z, 2));
    }
}
