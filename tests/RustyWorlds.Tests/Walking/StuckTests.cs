using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>A crowd that gets nobody any further, whatever the Engine's own does: its walkers want to go on and stay where they are.</summary>
public sealed class StuckTests
{
    private const float Seconds = 1f / 60, Speed = 1.3f;
    private static readonly Vector3 Goal = new(0, 0, -5);

    [Fact]
    public void One_whom_the_crowd_gets_no_further_arrives_all_the_same_and_each_time_is_told() => Bed.Run([], bed =>
    {
        Street street = new(bed, new(), new Vector3(0, 0, 3));
        StuckDebugModule commands = new(() => street.Crowd);
        DeveloperPage page = EveryGamesPages.Stuck(() => street.Crowd);
        Assert.Equal("Nobody in the crowd got stuck.", commands.List().Message);
        street.Walk(20, _ => Goal);
        Assert.True(Figures.Planar(street.All[0].Feet - Goal) < .1f, $"It stands at {street.All[0].Feet}.");
        int times = street.Crowd.TimesStuck;
        Assert.InRange(times, 1, 8);
        CrowdStuck[] last = [.. street.Crowd.LastStuck()];
        Assert.Equal(times, last.Length);
        Assert.True(Vector3.Distance(last[^1].Feet, new(0, 0, 3)) < .1f, $"The first time was at {last[^1].Feet}.");
        Assert.All(last, time => Assert.Equal((100ul, Goal, 1ul, Bed.Person), (time.Walker, time.Goal, time.Grid, time.Body)));
        Assert.Equal(times + 1, commands.List().Message.Split('\n').Length);
        JsonNode data = JsonNode.Parse(commands.Data().Message)!;
        Assert.Equal((times, times, 100ul, -5f), ((int)data["times"]!, data["last"]!.AsArray().Count, (ulong)data["last"]![0]!["walker"]!, (float)data["last"]![0]!["goal"]![2]!));
        JsonArray lines = JsonNode.Parse(new MenuDebugModule(() => [page]).Data("stuck").Message)!["lines"]!.AsArray();
        Assert.Equal(times, lines.Count(line => (string)line!["kind"]! == "row"));
    });

    [Theory]
    [InlineData(null)]
    [InlineData(3f)]
    [InlineData(6f)]
    public void The_game_says_how_long_it_takes_or_that_it_never_happens(float? after) => Bed.Run([], bed =>
    {
        Street street = new(bed, new(StuckAfter: after), new Vector3(0, 0, 3));
        street.Walk((after ?? 20) - .2f, _ => Goal);
        Assert.Equal(0, street.Crowd.TimesStuck);
        Assert.True(Figures.Planar(street.All[0].Feet - new Vector3(0, 0, 3)) < .2f, $"It went to {street.All[0].Feet}.");
        street.Walk(.5f, _ => Goal);
        Assert.Equal(after is null ? 0 : 1, street.Crowd.TimesStuck);
    });

    [Fact]
    public void Whoever_may_be_waiting_for_another_is_not_stuck_and_a_bystander_keeps_nobody() => Bed.Run([], bed =>
    {
        // Two on their way beside each other: it may be a queue.
        Street queue = new(bed, new(), new(0, 0, 3), new(1.5f, 0, 3));
        queue.Walk(10, figure => Goal with { X = figure.Feet.X });
        Assert.Equal(0, queue.Crowd.TimesStuck);
        // One who only stands there isn't in a queue. In the way they are, and nobody walks through them.
        Street beside = new(bed, new(), new(0, 0, 3), new(1.5f, 0, 3));
        beside.Walk(20, figure => figure.Id == 100 ? Goal : null);
        Assert.True(beside.Crowd.TimesStuck > 0 && Figures.Planar(beside.All[0].Feet - Goal) < .1f, $"It stands at {beside.All[0].Feet}.");
        Street before = new(bed, new(), new(0, 0, 3), new(0, 0, 2));
        before.Walk(10, figure => figure.Id == 100 ? Goal : null);
        Assert.True(before.Crowd.TimesStuck == 0 && before.All[0].Feet.Z > 2.5f, $"It stands at {before.All[0].Feet}.");
    });

    [Theory]
    [InlineData(0f, false)]
    [InlineData(.5f, false)]
    [InlineData(.7f, true)]
    [InlineData(1.5f, true)]
    public void One_near_its_goal_waits_for_whoever_stands_on_it_and_not_for_one_beside_it(float beside, bool arrives) => Bed.Run([], bed =>
    {
        Street street = new(bed, new(), new(0, 0, -3), Goal + new Vector3(beside, 0, 0));
        street.Walk(20, figure => figure.Id == 100 ? Goal : null);
        Assert.Equal((arrives, arrives), (street.Crowd.TimesStuck > 0, Figures.Planar(street.All[0].Feet - Goal) < .1f));
    });

    [Fact]
    public void One_that_has_arrived_is_not_stuck() => Bed.Run([], bed =>
    {
        // It gets no further for a while, and the game puts it on its goal just before it would have gone on by itself.
        int put = 0;
        for (int steps = 60; steps < 180; steps += 1)
        {
            Street street = new(bed, new(), new Vector3(0, 0, 3));
            street.Walk((steps + .5f) * Seconds, _ => Goal);
            if (street.Crowd.TimesStuck > 0) break;
            street.All[0].Feet = Goal + new Vector3(.04f, 0, 0);
            street.Walk(1.5f * Seconds, _ => Goal);
            Assert.True(street.Crowd.TimesStuck == 0, $"It counts as stuck on its goal after {steps} steps.");
            put++;
        }
        Assert.InRange(put, 30, 119);
    });

    [Fact]
    public void Where_nobody_walks_in_a_crowd_the_commands_say_so()
    {
        StuckDebugModule commands = new(() => null);
        Assert.False(commands.List().Succeeded || commands.Data().Succeeded);
    }

    /// <summary>People on an open floor in such a crowd. Whoever has no goal stands.</summary>
    private sealed class Street
    {
        private readonly Wayfinder ways;
        private ulong step;

        internal Street(Bed bed, WalkCrowdTuning tuning, params Vector3[] feet)
        {
            All = [.. feet.Select((at, index) => new Figure(100 + (ulong)index, at, Bed.Person))];
            bed.Grid(1, new(-12, -2, -12), new(12, 4, 12));
            Crowd = new(new GetsNobodyOn(bed.Engine.Crowd), bed.Session, new Figures(All), tuning);
            ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = Crowd });
        }

        internal Figure[] All { get; }
        internal WalkCrowd Crowd { get; }

        internal void Walk(float seconds, Func<Figure, Vector3?> to)
        {
            for (int left = (int)(seconds / Seconds); left > 0; left--)
            {
                step++;
                foreach (Figure figure in All)
                    figure.Place(to(figure) is Vector3 goal ? ways.Step(figure.Walker, new(goal, Speed * Seconds, Seconds, [1], 8192, step)) : ways.Rest(figure.Walker, Vector3.Zero, Seconds));
                Crowd.Step(Seconds);
            }
        }
    }

    /// <summary>The Engine's crowd, but told that everybody goes a millimetre a second.</summary>
    private sealed class GetsNobodyOn(ICrowdService real) : ICrowdService
    {
        public Crowd Create(CrowdCreateRequest request) => real.Create(request);
        public void SetBodies(CrowdBodiesRequest request)
        {
            CrowdBody[] slow = request.Bodies.ToArray();
            for (int i = 0; i < slow.Length; i++) slow[i] = slow[i] with { Speed = .001f };
            real.SetBodies(request with { Bodies = slow });
        }
        public void SetGoals(CrowdGoalsRequest request) => real.SetGoals(request);
        public void Place(CrowdPlacesRequest request) => real.Place(request);
        public void SetFocus(CrowdFocusRequest request) => real.SetFocus(request);
        public void SetDangers(CrowdDangersRequest request) => real.SetDangers(request);
        public void SetPoints(CrowdPointsRequest request) => real.SetPoints(request);
        public void SetIgnoredAreas(CrowdIgnoredAreasRequest request) => real.SetIgnoredAreas(request);
        public void Step(CrowdStepRequest request) => real.Step(request);
        public ReadOnlyMemory<CrowdWalker> ReadWalkers(Crowd crowd) => real.ReadWalkers(crowd);
        public ReadOnlyMemory<CrowdWalker> ReadWalkers(Crowd crowd, Memory<CrowdWalker> walkers) => real.ReadWalkers(crowd, walkers);
        public CrowdReadout Read(Crowd crowd) => real.Read(crowd);
    }
}
