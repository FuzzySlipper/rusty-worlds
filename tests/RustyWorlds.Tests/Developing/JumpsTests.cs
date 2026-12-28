using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Developing;

/// <summary>A developer jumps about on a flat floor with a wall across it, a chest, and people near and far.</summary>
public sealed class JumpsTests : IJumpRules
{
    private readonly Hamlet game = new() { Alone = Hamlet.Mill };
    private readonly Dictionary<ActorId, string> names = [];
    private readonly List<Thing> things = [];
    private readonly ActorId child, guard;
    private readonly Meddling meddling = new();
    private readonly JumpDebugModule commands;
    private string? held;
    private HourCame hour = HourCame.Refused("You are down.");
    private BodySize? away = Hamlet.Person;
    private string weather = "fine";
    private string[] weathers = ["fine", "rain"];

    public JumpsTests()
    {
        (child, guard) = (Make("child", new(0, 0, 0)), Make("guard", new(0, 0, -6)));
        People = new(game.Roster, game.Ledger, who => names[who], at => $"{at:0}h", () => child);
        things.Add(new("chest", ThingKind.Something, new(4, 0, 0), new(.4f, 1)));
        Jumps jumps = new(this);
        commands = new(() => jumps, meddling);
    }

    private ActorId Make(string kind, Vector3 at)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, at));
        names[who] = kind;
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    public (Vector3 Feet, float Yaw, BodySize Body) Player { get; private set; } = (default, 0, Hamlet.Person);
    public Inspector? People { get; }
    void IJumpRules.About(List<Thing> into) => into.AddRange(things);
    public string PlaceAt(Vector3 feet) => Hamlet.Gate;

    /// <summary>The floor ends at 20 m, and a wall 20 cm thick runs along x = 5.</summary>
    public Landing Under(Vector3 eyes, BodySize body)
    {
        Vector3 feet = eyes with { Y = 0 };
        return new(feet, MathF.Abs(feet.X) > 20 || MathF.Abs(feet.Z) > 20 ? LandingStop.NoGround : MathF.Abs(feet.X - 5) < .1f + body.Radius ? LandingStop.NoRoom : LandingStop.None);
    }

    public bool Clear(Vector3 from, Vector3 to) => from.X < 5 == to.X < 5;

    public HourCame PassTo(double to) => hour;
    public IReadOnlyList<string> Weathers => weathers;
    public string? Weather => weathers.Length > 0 ? weather : null;

    public string? HaveWeather(string kind)
    {
        if (held is null) weather = kind;
        return held;
    }

    public BodySize? BodyOf(ActorId who) => away;

    public string? Stand(Vector3 feet, float yaw)
    {
        if (held is null) Player = (feet, yaw, Player.Body);
        return held;
    }

    [Fact]
    public void The_player_is_stood_beside_whoever_or_whatever_is_named_on_the_side_that_reaches_it()
    {
        Assert.StartsWith("You stand by guard", commands.To("Guard").Message);
        Assert.Equal((0, -4.95f), (MathF.Round(Player.Feet.X, 2), MathF.Round(Player.Feet.Z, 2)), (one, other) => MathF.Abs(one.Item1 - other.Item1) < .1f && MathF.Abs(one.Item2 - other.Item2) < .1f);
        Assert.True(MathF.Abs(MathF.Sin(Player.Yaw)) < .01f && MathF.Cos(Player.Yaw) > 0);
        // From beyond the wall the nearest side of the chest is in the wall, and what is free first has the wall in between.
        Player = (new(9, 0, 0), 0, Hamlet.Person);
        Assert.StartsWith("You stand by chest", commands.To("chest").Message);
        Assert.InRange(Player.Feet.X, 3, 4.6f);
        Assert.InRange(Vector3.Distance(Player.Feet, new(4, 0, 0)), .7f, 2.4f);
        Assert.True(Vector3.Dot(Facing.Forward(Player.Yaw), Vector3.Normalize(new Vector3(4, 0, 0) - Player.Feet)) > .99f);
        // What has "the" before it is meant without that too, as a player types it.
        things.Add(new("the old mill", ThingKind.Something, new(-4, 0, 0), new(.2f, 1)));
        Assert.StartsWith("You stand by the old mill", commands.To("old mill").Message);
    }

    [Fact]
    public void A_spot_where_the_body_does_not_fit_is_refused_with_the_reason_and_nothing_changes()
    {
        Assert.Equal("You can't stand at 5.0 0.0 0.0. Something solid is in the way.", commands.At(5, 0, 0).Message);
        Assert.Equal("You can't stand at 0.0 0.0 -30.0. There is no ground there, or it isn't loaded.", commands.On(30).Message);
        Assert.Equal("guard can't stand at 5.0 0.0 1.0. Something solid is in the way.", commands.Put("guard", 5, 0, 1).Message);
        Assert.Equal("There is nothing called 'gua' here. There is guard.", commands.To("gua").Message);
        things.Add(new("bell", ThingKind.Something, new(40, 0, 0), new(.2f, 1)));
        Assert.Equal("There is no room beside bell. There is no ground there, or it isn't loaded.", commands.To("bell").Message);
        held = "You are being beaten.";
        Assert.Equal("You are being beaten.", commands.At(1, 0, 0).Message);
        Assert.Equal((default, false), (Player.Feet, meddling.Happened));
        game.Roster.Step(1);
        Assert.Equal(new Vector3(0, 0, -6), game.Roster.StandingOf(guard).Feet);
    }

    [Fact]
    public void Somebody_near_or_far_is_put_before_the_player_and_stays_there()
    {
        Assert.StartsWith("guard is at 0.0 0.0 -2.0 from the next step on.", commands.Bring("guard").Message);
        game.Roster.Step(1);
        Assert.Equal(new Vector3(0, 0, -2), game.Roster.StandingOf(guard).Feet);
        game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        game.Roster.Send(guard, Whereabouts.At(new Spot(Hamlet.Mill, new Vector3(3, 0, 3))));
        game.Roster.Step(2);
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(guard));
        // The mill is on other ground, so there is no way beside them, but they can be brought.
        Assert.StartsWith("guard is in mill, and there is no way there from here.", commands.To("guard").Message);
        Assert.StartsWith("guard is at 0.0 0.0 -2.0", commands.Bring("guard").Message);
        game.Roster.Step(3);
        Assert.Equal((Presence.Awake, new Vector3(0, 0, -2)), (game.Roster.PresenceOf(guard), game.Roster.StandingOf(guard).Feet));
        // Before the wall they stand nearer, and never behind it.
        Player = (new(3, 0, 0), MathF.PI / 2, Hamlet.Person);
        Assert.StartsWith("guard is at 4.2 0.0 0.0", commands.Bring("guard").Message);
        Player = (new(4.5f, 0, 0), MathF.PI / 2, Hamlet.Person);
        Assert.StartsWith("guard is at 4.6 0.0 ", commands.Bring("guard").Message);
        Assert.Equal("That is the player. Jump there yourself.", commands.Bring("child").Message);
    }

    [Fact]
    public void What_there_is_is_found_and_said_the_nearest_first_and_changes_nothing()
    {
        Assert.Equal("chest at 4.0 0.0 0.0, 4.0 m", commands.Find("CHE").Message);
        Assert.Equal("You are at 0.0 0.0 0.0 in gate, facing 0°. Nearest: chest, 4.0 m; guard, 6.0 m.", commands.Where().Message);
        Assert.False(meddling.Happened);
    }

    /// <summary>Under a low beam the player crouches, and whoever comes from far away has to fit there as tall as they are.</summary>
    [Fact]
    public void Whoever_is_away_is_measured_as_they_are_and_not_as_the_player()
    {
        game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        Spot mill = new(Hamlet.Mill, new Vector3(3, 0, 3));
        game.Roster.Send(guard, Whereabouts.At(mill));
        game.Roster.Step(1);
        away = Hamlet.Person with { Radius = 1.5f };
        Player = (new(3.5f, 0, 0), 0, new(.3f, 1));
        Assert.Equal("guard can't stand at 3.5 0.0 1.0. Something solid is in the way.", commands.Put("guard", 3.5, 0, 1).Message);
        away = null;
        Assert.Equal("guard is away, and nobody can say how much room they take.", commands.Bring("guard").Message);
        game.Roster.Step(2);
        Assert.Equal((mill, false), (game.Roster.Where(guard), meddling.Happened));
    }

    [Fact]
    public void The_weather_is_one_of_those_the_game_has_here_and_to_set_it_is_meddling()
    {
        Assert.Equal("There is no weather called 'hail' here. There is fine, rain.", commands.Weather("hail").Message);
        held = "The ground is still loading.";
        DebugCommandResult not = commands.Weather("rain");
        Assert.Equal((false, held, false), (not.Succeeded, not.Message, meddling.Happened));
        held = null;
        DebugCommandResult so = commands.Weather("Rain");
        Assert.Equal((true, $"The weather is rain. {Meddling.Says}", "rain", "jump.weather"), (so.Succeeded, so.Message, weather, meddling.By));
        JsonNode data = JsonNode.Parse(commands.Data().Message)!;
        Assert.Equal(("rain", "[\"fine\",\"rain\"]"), ((string?)data["weather"], data["weathers"]!.ToJsonString()));
        weathers = [];
        Assert.Equal("There is no weather here.", commands.Weather("rain").Message);
        Assert.Null(JsonNode.Parse(commands.Data().Message)!["weather"]);
    }

    [Fact]
    public void An_hour_that_is_broken_off_on_the_way_has_changed_the_game_and_a_refused_one_has_not()
    {
        Assert.Equal((DebugCommandStatus.InvalidArguments, "You are down."), (commands.Hour(4).Status, commands.Hour(4).Message));
        Assert.False(meddling.Happened);
        hour = HourCame.BrokenOff("You are down. It is 3:00 now.");
        DebugCommandResult came = commands.Hour(4);
        Assert.Equal((DebugCommandStatus.InvalidArguments, $"You are down. It is 3:00 now. {Meddling.Says}", true), (came.Status, came.Message, meddling.Happened));
        hour = HourCame.Done;
        Assert.Equal("It is 4:00.", commands.Hour(4).Message);
    }

    [Fact]
    public void Whether_a_body_fits_is_asked_without_going_there_and_all_of_it_is_there_as_data()
    {
        Assert.Equal("You could stand there, at 1.0 0.0 0.0.", commands.Fits(1, 0, 0, false).Message);
        Assert.Equal("You can't stand at 5.0 0.0 0.0. Something solid is in the way. The floor is at 0.0.", commands.Fits(5, 0, 0, false).Message);
        Assert.Equal("{\"fits\":true,\"why\":\"None\",\"floor\":0}", commands.Fits(1, 0, 0, true).Message);
        Assert.Equal("{\"fits\":false,\"why\":\"NoGround\",\"floor\":null}", commands.Fits(30, 0, 0, true).Message);
        JsonNode told = JsonNode.Parse(commands.Data().Message)!;
        Assert.Equal(("gate", "chest", "guard"), ((string?)told["place"], (string?)told["things"]![0]!["name"], (string?)told["things"]![1]!["name"]));
        Assert.Equal((6, false), ((float)told["things"]![1]!["metres"]!, (bool)told["things"]![1]!["away"]!));
        Assert.Equal((default, false), (Player.Feet, meddling.Happened));
    }

    [Fact]
    public void It_is_said_once_that_the_game_no_longer_saves_itself()
    {
        Assert.EndsWith(Meddling.Says, commands.On(1).Message);
        Assert.Equal("You stand at 0.0 0.0 -2.0.", commands.On(1).Message);
        Assert.Equal("jump.on", meddling.By);
        Assert.Equal("An hour is from 0 to 24.", commands.Hour(24).Message);
        meddling.Begin();
        Assert.False(meddling.Happened);
    }
}
