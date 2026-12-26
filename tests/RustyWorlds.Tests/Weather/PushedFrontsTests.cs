using System.Numerics;
using System.Text.Json;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

public sealed class PushedFrontsTests
{
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    private static readonly WeatherOdds Half = new((Kinds.Fine, 50), (Kinds.Rain, 50));

    private static FrontsByOdds Own() => new(4, new(2400, 0), 60_000, (_, _, _) => Half);

    [Fact]
    public void A_push_at_any_moment_changes_nothing_that_was_before_it()
    {
        for (int i = 0; i < 40; i++)
        {
            double from = 200 + i * 7.3;
            PushedFronts pushed = new(Own());
            Front front = Own().Near(0, 0, 0, from, from + 20)[i % 2];
            pushed.Push(front.Id, from, new(900 - i * 40, 1500), -.1, "mast");
            if (i % 3 == 0) pushed.Stop("mast", from + 6);
            foreach (double before in new[] { 90, 15, 3, .01, 0 })
                foreach (double x in new[] { -40_000.0, 0, 55_000 })
                    Assert.Equal(Covers(Own(), x, from - before), Covers(pushed, x, from - before));
            Assert.NotEqual(front.Middle(from + 5), pushed.Find(front.Id)!.Middle(from + 5));
        }

        static string Covers(IFronts fronts, double x, double hours) =>
            string.Join(";", fronts.Near(x, 3000, 0, hours, hours).OrderBy(front => front.Id, StringComparer.Ordinal).Select(front => FormattableString.Invariant($"{front.Id}:{front.Covers(x, 3000, hours):R}")));
    }

    [Fact]
    public void When_its_cause_ends_a_front_goes_on_from_where_it_is_by_then()
    {
        PushedFronts pushed = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, 0, 0, 10_000, 0, 0, 10, 5000)));
        pushed.Push("storm", 2, new(0, 4000), -.25, "mast");
        Assert.Equal((20_000, 0), pushed.Find("storm")!.Middle(2));
        Assert.Equal((40_000, 8000), pushed.Find("storm")!.Middle(4));
        Assert.True(pushed.Stop("mast", 4));
        Assert.False(pushed.Stop("mast", 5));
        Front after = pushed.Find("storm")!;
        Assert.Equal((90_000, 8000), after.Middle(9));
        Assert.Equal(.5, after.Strength(9), 6);
        Assert.Equal(new Vector2(10_000, 4000), after.Goes(3));
        Assert.Equal(new Vector2(10_000, 0), after.Goes(6));
        // It is found where it is now, and no longer where it would have been.
        Assert.Single(pushed.Near(90_000, 12_000, 0, 9, 9));
        Assert.Empty(pushed.Near(90_000, -4000, 0, 9, 9));
    }

    [Fact]
    public void Two_who_push_the_same_front_both_count()
    {
        PushedFronts pushed = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, 0, 0, 10_000, 0, 0, 10, 5000)));
        pushed.Push("storm", 1, new(0, 4000), by: "one");
        pushed.Push("storm", 3, new(0, -1000), by: "other");
        Assert.Equal((50_000, 14_000), pushed.Find("storm")!.Middle(5));
    }

    [Fact]
    public void A_called_front_comes_like_any_other_and_is_the_same_after_a_save()
    {
        PushedFronts pushed = new(Own(), Kinds.Rain, Kinds.Downpour);
        Front called = pushed.Call(Kinds.Downpour, -80_000, 0, new(20_000, 0), 100, 8, 9000, "the witch");
        pushed.Push(called.Id, 101, new(0, 500), by: "the mast");
        Assert.Contains(pushed.Near(0, 0, 0, 104, 104), front => front.Kind == Kinds.Downpour);
        Assert.DoesNotContain(pushed.Near(0, 0, 0, 100, 101), front => front.Kind == Kinds.Downpour);

        PushedFronts loaded = new(Own(), Kinds.Rain, Kinds.Downpour);
        loaded.Restore(JsonSerializer.Deserialize<PushedState>(JsonSerializer.Serialize(pushed.Read(), Plain), Plain)!);
        Assert.Equal(pushed.Find(called.Id)!.Middle(104), loaded.Find(called.Id)!.Middle(104));
        Assert.Equal(pushed.Find(called.Id)!.Strength(107), loaded.Find(called.Id)!.Strength(107));
        // It goes on being pushed, by whoever it was.
        Assert.True(loaded.Stop("the mast", 105));
        Assert.NotEqual(called.Id, loaded.Call(Kinds.Rain, 0, 0, new(1, 0), 100, 8, 9000).Id);
        Assert.Throws<ArgumentException>(() => loaded.Call(Kinds.Snow, 0, 0, new(1, 0), 100, 8, 9000));
    }

    /// <summary>Whoever has a kind of weather at once has that and nothing else for as long, near and far, and nothing that was before it is another.</summary>
    [Fact]
    public void What_a_developer_has_at_once_is_whole_and_alone_and_leaves_what_was()
    {
        for (int i = 0; i < 20; i++)
        {
            double from = 200 + i * 7.3;
            PushedFronts had = new(Own(), Kinds.Rain, Kinds.Downpour);
            had.Have(Kinds.Downpour, 500, 0, from, 24, 30_000, "developer");
            foreach (double after in new[] { 0, .001, 5, 23.9 }) Assert.Equal(("downpour", 1), Assert.Single(There(had, from + after)));
            Assert.DoesNotContain(There(had, from + 24), one => one.Kind == "downpour");
            foreach (double before in new[] { 90, 15, 3, .01, .0005, 1e-8 }) Assert.Equal(There(Own(), from - before), There(had, from - before));
            // Another in its place, and then none, also after a save.
            had.Have(Kinds.Rain, 500, 0, from + 2, 24, 30_000);
            Assert.Equal("rain", Assert.Single(There(had, from + 2)).Kind);
            Assert.Equal("downpour", Assert.Single(There(had, from + 1.9)).Kind);
            had.Have(null, 500, 0, from + 4, 24, 30_000);
            PushedFronts loaded = new(Own(), Kinds.Rain, Kinds.Downpour);
            loaded.Restore(JsonSerializer.Deserialize<PushedState>(JsonSerializer.Serialize(had.Read(), Plain), Plain)!);
            foreach (double at in new[] { 1, 2, 3.9, 4, 20 }) Assert.Equal(There(had, from + at), There(loaded, from + at));
            foreach (double at in new[] { 4, 9, 27.9 }) Assert.Empty(There(loaded, from + at));
        }
        Assert.Throws<ArgumentException>(() => new PushedFronts(Own(), Kinds.Rain).Have(Kinds.Snow, 0, 0, 1, 1, 1));

        static (string Kind, double Much)[] There(IFronts fronts, double hours) =>
            [.. fronts.Near(500, 0, 0, hours, hours).Select(front => (front.Kind.Name, front.Covers(500, 0, hours))).Where(one => one.Item2 > 0).Order()];
    }

    [Fact]
    public void A_front_that_somebody_ended_doesnt_come_back_when_that_is_forgotten()
    {
        PushedFronts pushed = new(new FrontsByHand(Kinds.Straight("long", Kinds.Rain, 0, 0, 0, 0, 0, 100, 5000)), Kinds.Fine);
        pushed.Have(null, 0, 0, 10, 5, 5000);
        pushed.Forget(60, keeps: 16);
        Assert.Empty(pushed.Near(0, 0, 0, 60, 60));
        Assert.Equal((true, false), (pushed.Find("long")!.IsAlive(9.999), pushed.Find("long")!.IsAlive(10)));
        pushed.Forget(200, keeps: 16);
        Assert.Equal((0, 0, 100d), (pushed.Pushes.Count, pushed.Sudden.Count, pushed.KnownSince));
    }

    [Fact]
    public void What_was_done_to_a_front_is_kept_for_as_long_as_the_game_says_and_never_less_than_the_ground_is_wet()
    {
        PushedFronts pushed = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, 0, 0, 10_000, 0, 0, 10, 5000)));
        pushed.Push("storm", 2, new(0, 4000));
        pushed.Forget(10 + PushedFronts.Dries, keeps: 1);
        Assert.Single(pushed.Pushes);
        pushed.Forget(10 + 48, keeps: 48);
        Assert.Single(pushed.Pushes);
        pushed.Forget(10 + 48.1, keeps: 48);
        Assert.Empty(pushed.Pushes);
        Assert.Equal(10, pushed.KnownSince);
        PushedFronts loaded = new(new FrontsByHand());
        loaded.Restore(pushed.Read());
        Assert.Equal(10, loaded.KnownSince);
    }
}
