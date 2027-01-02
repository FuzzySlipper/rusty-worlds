using System.Diagnostics;
using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Answering;
using RustyWorlds.Noticing;
using RustyWorlds.Towns;
using RustyWorlds.Walking;
using Xunit.Abstractions;
using Shot = Crossroads.Towns.Shot;

namespace Crossroads.Tests.Towns;

/// <summary>There is a shot at the well of the old village, and the twelve who live there do something about it.</summary>
public sealed class ShotTests(ITestOutputHelper output)
{
    /// <summary>Play goes on for so many hours of the village's.</summary>
    private static void Hours(TownPlay game, double hours) => game.Step(hours / TownLife.Pace);

    private static Shot ShotAt(TownPlay game, double hour)
    {
        game.Life.PassTo(hour);
        game.Step(1);
        return game.Life.Answers.Shoot();
    }

    [Fact]
    public void Some_run_home_some_look_somebody_helps_the_guard_is_fetched_and_the_day_goes_on() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        ActorId guard = answers.Guard!.Value;
        Shot shot = ShotAt(game, 10);
        ActorId hit = shot.Hit!.Value;
        Assert.Equal(Fate.Down, game.Life.Ledger.FateOf(hit));
        Spot post = game.Town.SpotOf(guard)!.Value;
        Hours(game, .6);
        foreach (string line in answers.Tells()) output.WriteLine(line);
        string?[] does = [.. answers.Responses.To(shot.Matter, game.Life.Clock.Now).Select(one => one.Response)];
        Assert.All((string[])[TownAnswers.Home, TownAnswers.Helps, TownAnswers.Fetches, TownAnswers.Comes], name => Assert.Contains(name, does));
        Assert.InRange(does.Count(name => name == TownAnswers.Helps), 1, 2);
        // The guard knows by now whom it hit, and stands by the one who lies there.
        Learned known = answers.Knows.GoesBy(game.Life.NameOf(guard), shot.Matter, game.Life.Clock.Now / TownLife.Pace).Goes!;
        output.WriteLine($"The guard: {known.How} {known.From} {known.Account.What}");
        Assert.NotNull(known.Account.Who);
        Assert.True(Vector3.Distance(game.Of(guard).Feet, shot.Where.Feet) < 3, $"The guard is at {game.Of(guard).Feet}.");
        Assert.True(Vector3.Distance(game.Of(guard).Feet, post.Feet) > 3);
        // Somebody has helped, so they are up before their time, and nobody has died.
        Hours(game, 1.6);
        Assert.Equal(Fate.Alive, game.Life.Ledger.FateOf(hit));
        Hours(game, .5);
        Assert.Equal([], game.NotThere());
        Assert.Empty(answers.SetOut.Read());
    });

    /// <summary>Both helpers return cleanly to their scheduled posts after helping someone up, and nobody chooses to help after the victim is already up.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_helpers_return_cleanly_to_their_schedule_after_helping_someone_up(bool helpedByPlayer) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        Shot shot = ShotAt(game, 10);
        ActorId hit = shot.Hit!.Value;
        Assert.Equal(Fate.Down, game.Life.Ledger.FateOf(hit));

        if (helpedByPlayer)
        {
            // Help up early, while some villagers have already started helping and others are still deciding or about to hear of the shot.
            game.Step(10);
            Assert.NotNull(answers.HelpUp(hit));
            Assert.Equal(Fate.Alive, game.Life.Ledger.FateOf(hit));
            // Walk forward 20 game minutes: nobody may start a fresh 6-hour Helps stay for an already-standing victim,
            // and both helpers (plus the victim) must be back at their scheduled work spots.
            Hours(game, .45);
            Assert.DoesNotContain(answers.SetOut.Read(), entry => entry.What == shot.Matter && entry.Stay.Does.StartsWith("sees to ", StringComparison.Ordinal) && entry.Who != answers.Guard);
        }
        else
        {
            // Wait until both helpers have chosen Helps and are attending the victim on the green.
            Hours(game, .35);
            ActorId[] helpers = [.. answers.Responses.To(shot.Matter, game.Life.Clock.Now).Where(one => one.Response == TownAnswers.Helps).Select(one => one.Who)];
            Assert.Equal(2, helpers.Length);
            // Wait until the victim gets up naturally (HelpedFor = 1 hour) and give everyone time to walk back to work (still within Work hours, before noon!).
            Hours(game, 1.0);
            Assert.Equal(Fate.Alive, game.Life.Ledger.FateOf(hit));
            Assert.InRange(game.Life.Hour, 11.0, 11.9);
            foreach (ActorId helper in helpers)
            {
                Assert.Null(answers.SetOut.Of(helper, game.Life.Clock.Now));
                Spot expected = game.Town.SpotOf(helper)!.Value;
                Assert.True(Vector3.Distance(game.Of(helper).Feet, expected.Feet) < .15f,
                    $"Helper {game.Life.NameOf(helper)} stayed idling at {game.Of(helper).Feet} instead of returning to {expected.Feet} ({game.Life.Answer(helper)}).");
            }
        }

        // Nobody left idling on the green with an unresolved Helps stay.
        Assert.DoesNotContain(answers.SetOut.Read(), entry => entry.What == shot.Matter && entry.Stay.Does.StartsWith("sees to ", StringComparison.Ordinal) && entry.Who != answers.Guard);
    });

    /// <summary>Whoever helps pulls them up by the hand, and neither goes anywhere before that is done. Without anybody at their feet they get up alone.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void Whoever_lies_there_is_pulled_up_and_only_then_do_both_go_on(bool alone) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        Shot shot = ShotAt(game, 10);
        ActorId hit = shot.Hit!.Value;
        Spot stands = TownAnswers.AtTheFeet(shot.Where);
        Standing lies = game.Of(hit);
        ActorId? helper = null;
        for (int i = 0; i < 60 / TownPlay.Seconds && helper is null; i++)
        {
            game.Step();
            foreach (ActorId who in game.Life.People) if (who != hit && Vector3.Distance(game.Of(who).Feet, stands.Feet) < .02f) helper = who;
        }
        Assert.NotNull(helper);
        game.Step(2);
        Standing helps = game.Of(helper.Value);
        output.WriteLine($"{game.Life.NameOf(helper.Value)} stands at the feet of {game.Life.NameOf(hit)}");
        // They look at whoever lies there, whose head is where they looked when it hit them.
        Assert.InRange(Vector3.Dot(Facing.Forward(helps.Yaw), Facing.Forward(lies.Yaw)), .99f, 1);
        Assert.InRange(Vector3.Distance(helps.Feet, lies.Feet), .75f, .85f);
        if (alone)
        {
            answers.HelpUp(hit);
            game.Life.Answers.Shoot(null, helper);
        }
        else
        {
            for (int i = 0; i < 200 / TownPlay.Seconds && !answers.IsUp(hit); i++) game.Step();
            Assert.True(answers.IsUp(hit));
        }
        Vector3 Feet() => game.Of(hit).Feet;
        float up = Until(() => Vector3.Distance(Feet(), lies.Feet) > .01f || MathF.Abs(MathF.IEEERemainder(game.Of(hit).Yaw - lies.Yaw - MathF.PI, MathF.Tau)) > .05f);
        output.WriteLine($"They go on after {up:0.0} s.");
        Assert.InRange(up, Raising.Up - .1f, Raising.Up + 20);
        if (alone) return;
        float over = up + Until(() => Vector3.Distance(game.Of(helper.Value).Feet, helps.Feet) > .01f || MathF.Abs(MathF.IEEERemainder(game.Of(helper.Value).Yaw - helps.Yaw, MathF.Tau)) > .05f);
        output.WriteLine($"The other goes on after {over:0.0} s.");
        Assert.InRange(over, Raising.Over - .1f, Raising.Over + 5);

        float Until(Func<bool> done)
        {
            float at = 0;
            for (; at < 30 && !done(); at += TownPlay.Seconds) game.Step();
            return at;
        }
    });

    /// <summary>Both are given the same knowledge at the same moments: one village with the player in it, and one that is far away.</summary>
    [Theory]
    [InlineData(10), InlineData(12.5), InlineData(18), InlineData(23)]
    public void They_decide_the_same_near_and_far_when_they_know_the_same(double hour)
    {
        List<(ActorId Who, Learned Learned, double At)> learnt = [];
        List<string> near = [], far = [], pieces = [];
        Shot? shot = null;
        TownPlay.Play(OldVillage.Lay(default), game =>
        {
            game.Life.Answers.Learnt += (who, learned, at) => learnt.Add((who, learned, at));
            shot = ShotAt(game, hour);
            near.Add(Lines(game));
            Hours(game, .8);
            near.AddRange(Decided(game, shot.Matter));
        });
        foreach (string line in near) output.WriteLine(line);
        Assert.NotEmpty(learnt);
        foreach ((List<string> into, double piece) in new[] { (far, .8), (pieces, .007) })
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                TownAnswers answers = game.Life.Answers;
                game.Life.BeNear(false, deferred: false);
                game.Life.PassTo(hour);
                Pass(game, shot!.At - game.Life.Clock.Now, 1);
                answers.TakesIn = false;
                Shot same = answers.Shoot(null, shot.Hit);
                into.Add(Lines(game));
                double end = same.At + .8;
                foreach ((ActorId who, Learned learned, double at) in learnt.OrderBy(one => one.At))
                {
                    Pass(game, at - game.Life.Clock.Now, piece);
                    // As they would have learned it themselves.
                    if (learned.From is string from) answers.Knows.Hears(game.Life.NameOf(who), from, learned.Account, How.Told, at / TownLife.Pace);
                    else answers.Knows.Learns(game.Life.NameOf(who), learned.Account, learned.How, at / TownLife.Pace);
                    answers.Reaches(who, learned, at);
                }
                Pass(game, end - game.Life.Clock.Now, piece);
                into.AddRange(Decided(game, same.Matter));
            });
        Same(far, pieces);
        Same(near, far);

        static string Lines(TownPlay game) => $"hit: {string.Join(' ', game.Life.Answers.Shots.Select(one => one.Hit))}";
        static void Pass(TownPlay game, double hours, double piece)
        {
            while (hours > 1e-9)
            {
                double now = Math.Min(hours, piece);
                game.Life.Clock.Begin("waits", now);
                game.Life.Clock.Pass();
                hours -= now;
            }
        }
    }

    // When, who, what and out of what. To a hundredth of a second, for a moment that is reached in pieces is a sum.
    private static IEnumerable<string> Decided(TownPlay game, string matter) => game.Life.Answers.Responses.To(matter, game.Life.Clock.Now)
        .Select(one => $"{one.At / TownLife.Pace:0.00} {game.Life.NameOf(one.Who)}: {one.Response}, {one.By.How} '{one.By.Account.What}', {string.Join(", ", one.Options.Where(it => it.Weight > 0).Select(it => $"{it.Response} {it.Weight:0.##}{(it.Enough ? "!" : "")}"))}");

    private static void Same(IReadOnlyList<string> one, IReadOnlyList<string> other)
    {
        for (int i = 0; i < Math.Max(one.Count, other.Count); i++)
            Assert.True(i < one.Count && i < other.Count && one[i] == other[i], $"Line {i} differs:\n{(i < one.Count ? one[i] : "nothing")}\n{(i < other.Count ? other[i] : "nothing")}");
    }

    /// <summary>A way takes as long as it is long: nothing comes of it that somebody has set out before they are there.</summary>
    [Theory]
    [InlineData(24), InlineData(.013)]
    public void Far_away_whoever_runs_arrives_after_the_length_of_the_way(double piece) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        game.Life.BeNear(false, deferred: false);
        game.Life.PassTo(10);
        List<(ActorId Who, Learned Learned, double At)> learnt = [];
        answers.Learnt += (who, learned, at) => learnt.Add((who, learned, at));
        Shot shot = answers.Shoot();
        string guard = game.Life.NameOf(answers.Guard!.Value);
        double alone = shot.Up;
        for (double left = 3; left > 1e-9; left -= piece)
        {
            game.Life.Clock.Begin("waits", Math.Min(left, piece));
            game.Life.Clock.Pass();
        }
        Responded[] all = [.. answers.Responses.To(shot.Matter, game.Life.Clock.Now)];
        foreach (string line in answers.Tells()) output.WriteLine(line);
        // Nobody works nearer than eight metres to the guard's post, or to the one who lies there but for one.
        Responded fetches = all.First(one => one.Response == TownAnswers.Fetches);
        (_, Learned told, double at) = learnt.First(one => one.Learned.How == How.Told);
        Assert.Equal(game.Life.NameOf(fetches.Who), told.From);
        output.WriteLine($"{told.From} is with {guard} after {(at - fetches.At) / TownLife.Pace:0.0} s");
        Assert.InRange((at - fetches.At) / TownLife.Pace, 3, 30);
        // They are up an hour after the first who helps is there, and not after that one has decided.
        double helped = shot.Up - TownAnswers.HelpedFor - all.Where(one => one.Response == TownAnswers.Helps).Min(one => one.At);
        output.WriteLine($"help is there after {helped / TownLife.Pace:0.0} s");
        Assert.InRange(helped / TownLife.Pace, .3, 30);
        Assert.True(shot.Up < alone);
    });

    /// <summary>What is over with the first shot stays over: the second has its own place and its own time.</summary>
    [Theory]
    [InlineData(true), InlineData(false)]
    public void Whoever_is_hit_again_on_the_same_day_lies_there_as_long_as_the_first_time(bool near) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        game.Life.BeNear(near, deferred: false);
        game.Life.PassTo(10);
        game.Step(1);
        // Nobody knows of either, so nobody helps.
        answers.TakesIn = false;
        Shot first = answers.Shoot();
        ActorId hit = first.Hit!.Value;
        game.Life.PassTo(17.5);
        Assert.Equal(Fate.Alive, game.Life.Ledger.FateOf(hit));
        game.Step(1);
        Shot second = answers.Shoot(null, hit);
        game.Step(5);
        Assert.Equal(Fate.Down, game.Life.Ledger.FateOf(hit));
        Assert.NotEqual(first.Where, second.Where);
        game.Life.PassTo(23.4);
        Assert.Equal(Fate.Down, game.Life.Ledger.FateOf(hit));
        if (near) Assert.True(Vector3.Distance(game.Of(hit).Feet, second.Where.Feet) < 1);
        game.Life.PassTo(23.7);
        Assert.Equal(Fate.Alive, game.Life.Ledger.FateOf(hit));
    });

    [Fact]
    public void Whoever_is_hit_on_a_chair_no_longer_sits_there_and_whoever_has_set_out_does_not_either() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        game.Life.PassTo(12.5);
        game.Step(1);
        ActorId[] sit = [.. game.Life.People.Where(who => game.Life.RestsOn(who) is not null)];
        Assert.NotEmpty(sit);
        Shot shot = answers.Shoot(null, sit[0]);
        // Before the next step already.
        Assert.Null(game.Life.RestsOn(sit[0]));
        for (int i = 0; i < 600; i++)
        {
            game.Step();
            Assert.Null(game.Life.RestsOn(sit[0]));
            foreach (ActorId who in game.Life.People)
                if (answers.SetOut.Of(who, game.Life.Clock.Now)?.Stay.Where is not null) Assert.Null(game.Life.RestsOn(who));
        }
        Assert.Contains(answers.Responses.To(shot.Matter, game.Life.Clock.Now), one => one.Response is TownAnswers.Helps or TownAnswers.Comes);
    });

    /// <summary>Whoever was on the way when the player left is there after as long as is left, and whoever comes back finds them on the way.</summary>
    [Fact]
    public void It_goes_on_when_the_player_leaves_and_comes_back() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        Shot shot = ShotAt(game, 10);
        string guard = game.Life.NameOf(answers.Guard!.Value);
        for (int i = 0; i < 400 && !answers.Responses.To(shot.Matter, game.Life.Clock.Now).Any(one => one.Response == TownAnswers.Fetches); i++) game.Step();
        game.Step(1);
        ActorId runs = answers.Responses.To(shot.Matter, game.Life.Clock.Now).Single(one => one.Response == TownAnswers.Fetches).Who;
        Vector3 left = game.Of(runs).Feet;
        game.Life.BeNear(false, deferred: false);
        game.Step(1);
        game.Life.BeNear(true, deferred: false);
        game.Step();
        Assert.InRange(Vector3.Distance(left, game.Of(runs).Feet), 1, 7);
        Assert.Equal(Fate.Down, game.Life.Ledger.FateOf(shot.Hit!.Value));
        Assert.True(Vector3.Distance(game.Of(shot.Hit.Value).Feet, shot.Where.Feet) < 1);
        game.Life.BeNear(false, deferred: false);
        game.Step(20);
        Assert.NotNull(answers.Knows.GoesBy(guard, shot.Matter, game.Life.Clock.Now / TownLife.Pace).Goes);
        Assert.Contains(answers.Responses.To(shot.Matter, game.Life.Clock.Now), one => one.Response == TownAnswers.Comes);
    });

    [Fact]
    public void Far_away_it_plays_out_by_itself_and_is_the_same_in_pieces()
    {
        List<string> once = [], pieces = [];
        foreach ((List<string> into, double piece) in new[] { (once, 24.0), (pieces, .013) })
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                game.Life.BeNear(false, deferred: false);
                game.Life.PassTo(10);
                Shot shot = game.Life.Answers.Shoot();
                for (double left = 5; left > 1e-9; left -= piece)
                {
                    game.Life.Clock.Begin("waits", Math.Min(left, piece));
                    game.Life.Clock.Pass();
                }
                into.AddRange(Decided(game, shot.Matter));
                into.Add($"{game.Life.Ledger.FateOf(shot.Hit!.Value)} {shot.Up:0.0000}");
            });
        foreach (string line in once) output.WriteLine(line);
        Assert.Contains(once, line => line.Contains($": {TownAnswers.Comes}"));
        Assert.StartsWith($"{Fate.Alive}", once[^1]);
        Same(once, pieces);
    }

    [Fact]
    public void Whoever_is_indoors_only_hears_it_and_whoever_sees_the_player_fire_can_name_them() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        game.Life.PassTo(10);
        // Beside the well, before the eyes of whoever works at the wood.
        game.Player = new(0, 0, -5);
        game.Step(1);
        Shot shot = answers.Shoot(game.Life.Player);
        game.Step();
        Learned[] first = [.. game.Life.People.Where(who => who != shot.Hit).Select(who => answers.Knows.GoesBy(game.Life.NameOf(who), shot.Matter, game.Life.Clock.Now / TownLife.Pace).Goes).OfType<Learned>()];
        foreach (Learned one in first) output.WriteLine($"{one.Account.Began}: {one.How} {one.Account.What}, by {one.Account.By}");
        Assert.Equal(11, first.Length);
        Assert.Contains(first, one => one is { How: How.Saw, Account.By: "player" });
        foreach (Learned one in first)
        {
            ActorId who = game.Life.People.Single(who => game.Life.NameOf(who) == one.Account.Began);
            if (game.Town.Of(who) is Seat seat && game.Town.BuildingOf(seat.Building)!.Kind is "inn" or "bakery" or "shop") Assert.Equal((How.Heard, null), (one.How, one.Account.By));
        }
    });

    /// <summary>As long as nothing goes on it costs nothing, and afterwards it isn't more with every one of them. The times are for whoever reads them.</summary>
    [Fact]
    public void What_it_costs() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownAnswers answers = game.Life.Answers;
        game.Life.PassTo(10);
        game.Step(2);
        Senses(200);
        Memory.None(() => Senses(200));
        for (int i = 0; i < 2; i++)
        {
            long began = Stopwatch.GetTimestamp();
            answers.Shoot();
            output.WriteLine($"a shot: {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.00} ms, and after it {Steps(400)}");
        }
        Senses(200);
        Memory.None(() => Senses(200));
        game.Life.PassTo(11.99);
        output.WriteLine($"an ordinary noon: {Steps(400)}");

        long Senses(int steps)
        {
            long from = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < steps; i++) answers.Step();
            bytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / steps;
            output.WriteLine($"the senses alone: {Stopwatch.GetElapsedTime(from).TotalMilliseconds / steps:0.0000} ms and {bytes} bytes a step");
            return bytes;
        }

        string Steps(int steps)
        {
            List<double> took = [];
            for (int i = 0; i < steps; i++)
            {
                long at = Stopwatch.GetTimestamp();
                game.Step();
                took.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            }
            return $"{took.Average():0.000} ms a step of everything, with the longest {string.Join(", ", took.OrderDescending().Take(4).Select(one => $"{one:0.0}"))}";
        }
    });
}
