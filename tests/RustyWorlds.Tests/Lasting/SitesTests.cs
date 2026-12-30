using RustyWorlds.Lasting;

namespace RustyWorlds.Tests.Lasting;

/// <summary>What happens to houses and walls while nobody is there, and who decides about it when somebody is.</summary>
public sealed class SitesTests
{
    private const double Hour = 3600;

    [Fact]
    public void A_fire_goes_on_and_comes_out_the_same_however_the_time_is_cut()
    {
        Shore whole = Alight();
        whole.Pass(6 * Hour);
        Assert.Contains(whole.Told, said => said.EndsWith("left's roof front Gone", StringComparison.Ordinal));
        Assert.True(whole.Told.Count > 15, string.Join('\n', whole.Told));
        Assert.Null(whole.Sites.NextAt);
        Shore six = Alight();
        for (int i = 0; i < 6; i++) six.Pass(Hour);
        Assert.Equal(whole.Told, six.Told);
        for (int seed = 1; seed <= 20; seed++)
        {
            Random dice = new(seed);
            Shore pieces = Alight();
            // The fire is over long before the end, so most of the cuts are where it burns.
            for (double left = 6 * Hour; left > 0;)
            {
                double piece = Math.Min(left, 40 * dice.NextDouble() * (pieces.Clock.Now > 900 ? 200 : 1));
                pieces.Pass(piece);
                left -= piece;
                if (dice.Next(2) == 0) pieces = new Shore(pieces);
            }
            Assert.Equal(whole.Told, pieces.Told);
        }
    }

    [Fact]
    public void The_first_shot_lets_a_person_through_the_second_the_wagon_and_masons_close_it()
    {
        Shore shore = new();
        shore.Fires("wall", "foot", 0);
        shore.Fires("wall", "foot", 60);
        shore.Pass(100);
        shore.Mend("wall", "foot", 48 * Hour);
        shore.Pass(50 * Hour);
        shore.Mend("wall", "walk", Hour);
        shore.Pass(2 * Hour);
        Assert.Equal(
        [
            "10 lands on wall's foot", "10 wall's foot Through", "10 a person gets through wall's foot",
            "70 lands on wall's foot", "70 wall's foot Gone", "70 wall's walk Gone", "70 a wagon gets through wall's foot",
            "172900 wall's foot Whole", "172900 a person no longer gets through wall's foot", "172900 a wagon no longer gets through wall's foot",
            "183700 wall's walk Whole",
        ], shore.Told);
    }

    [Fact]
    public void A_shot_in_the_air_is_saved_and_lands_once_and_never_on_what_is_mended_since()
    {
        Shore shore = new();
        shore.Fires("wall", "walk", 0);
        shore.Pass(4);
        Shore early = new(shore);
        early.Told.Clear();
        early.Pass(20);
        Assert.Equal(["10 lands on wall's walk", "10 wall's walk Through"], early.Told);
        early.Mend("wall", "walk", Hour);
        early.Pass(2 * Hour);
        Shore late = new(new Shore(early));
        late.Pass(100 * Hour);
        Assert.Equal(Left.Whole, late.At("wall", "walk").Left);
        // A new shot breaks it like any other.
        late.Fires("wall", "walk", late.Clock.Now);
        late.Pass(60);
        Assert.Equal(Left.Through, late.At("wall", "walk").Left);
    }

    [Fact]
    public void What_is_finished_at_the_moment_a_shot_lands_is_finished_first_and_then_hit()
    {
        Shore shore = new();
        shore.Sites.Set(shore.At("wall", "foot"), Left.Gone, 0);
        shore.Told.Clear();
        shore.Fires("wall", "foot", 0);
        shore.Mend("wall", "foot", 10);
        shore.Pass(20);
        Assert.Equal(["10 wall's foot Whole", "10 a person no longer gets through wall's foot", "10 a wagon no longer gets through wall's foot", "10 lands on wall's foot", "10 wall's foot Through", "10 a person gets through wall's foot"], shore.Told);
    }

    [Fact]
    public void Of_two_shots_that_land_at_one_moment_the_first_that_left_is_the_first()
    {
        Shore shore = new();
        shore.Fires("wall", "walk", 0);
        shore.Fires("left", "door", 0);
        shore.Fires("right", "door", 0);
        shore.Pass(5);
        shore = new(shore);
        shore.Pass(10);
        Assert.Equal(["10 lands on wall's walk", "10 lands on left's door", "10 lands on right's door"], shore.Told.Where(said => said.Contains("lands", StringComparison.Ordinal)));
    }

    [Fact]
    public void Whoever_waits_is_told_after_loading_only_of_what_changes_then()
    {
        Shore shore = new();
        shore.Fires("wall", "foot", 0);
        shore.Pass(20);
        shore = new(shore);
        shore.Told.Clear();
        shore.Fires("wall", "foot", 20);
        shore.Pass(20);
        // A person got through before.
        Assert.Equal(["30 lands on wall's foot", "30 wall's foot Gone", "30 wall's walk Gone", "30 a wagon gets through wall's foot"], shore.Told);
        shore = new(shore);
        shore.Told.Clear();
        shore.Mend("wall", "foot", 10);
        shore.Pass(20);
        Assert.Equal(["50 wall's foot Whole", "50 a person no longer gets through wall's foot", "50 a wagon no longer gets through wall's foot"], shore.Told);
    }

    [Fact]
    public void Work_is_lost_with_what_it_was_done_on()
    {
        Shore shore = new();
        // Half built again, and hit: nothing of it is left.
        shore.Sites.Set(shore.At("wall", "foot"), Left.Gone, 0);
        shore.Mend("wall", "foot", 100);
        shore.Fires("wall", "foot", 40);
        shore.Pass(60);
        Assert.Empty(shore.Sites.Ongoing);
        shore.Mend("wall", "foot", 100);
        shore.Pass(90);
        Assert.Equal(Left.Gone, shore.At("wall", "foot").Left);
        shore.Pass(20);
        Assert.Equal(Left.Whole, shore.At("wall", "foot").Left);
        // Whatever stood on it isn't there again by itself, and can't come before it.
        Assert.Equal(Left.Gone, shore.At("wall", "walk").Left);
        shore.Sites.Set(shore.At("wall", "foot"), Left.Gone, shore.Clock.Now);
        Assert.False(shore.Sites.Set(shore.At("wall", "walk"), Left.Whole, shore.Clock.Now));
    }

    [Fact]
    public void A_shot_that_goes_on_through_the_door_hits_twice_also_with_a_save_between()
    {
        Shore shore = new();
        shore.Fires("left", "door", 0, through: 1);
        shore.Pass(10.1);
        Assert.Equal(["10 lands on left's door", "10 left's door Through", "10 a person gets through left's door"], shore.Told);
        shore = new(shore);
        shore.Pass(60);
        Assert.Equal(["10.25 lands on left's back", "10.25 left's back Through"], shore.Told.Skip(3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_rests_on_a_part_goes_with_it_near_and_far(bool near)
    {
        Shore shore = new();
        if (near) shore.Sites.Come(shore.Of("left"));
        if (near) shore.Sites.Saw(shore.At("left", "back"), Left.Gone, 0);
        else shore.Sites.Set(shore.At("left", "back"), Left.Gone, 0);
        shore.Clock.Step(1);
        Assert.Equal(["0 left's back Gone", "0 left's stair Gone", "0 left's upper back Gone", "0 left's roof back Gone"], shore.Told);
        Assert.All(shore.Of("right").Parts, part => Assert.Equal(Left.Whole, part.Left));
    }

    [Fact]
    public void A_shot_and_a_repair_stay_on_the_list_while_the_part_burns_before_you()
    {
        Shore shore = new();
        shore.Light("left", "front");
        shore.Fires("left", "front", 0);
        shore.Mend("left", "upper back", 8);
        shore.Pass(2);
        shore.Sites.Come(shore.Of("left"));
        Assert.Equal(["burns"], shore.Near.Select(one => one.What));
        Assert.Equal(["shot", "mends"], shore.Sites.Ongoing.Select(one => one.What));
        for (int i = 0; i < 20; i++) shore.Clock.Step(.5);
        Assert.Equal(["10 lands on left's front", "10 left's front Through"], shore.Told);
        // The fire before you goes on by its own rule. The list knows nothing of it.
        Assert.Null(shore.Sites.NextAt);
        Assert.Throws<InvalidOperationException>(() => shore.Light("left", "back"));
    }

    [Fact]
    public void Mending_a_part_leaves_the_fire_above_it_alone()
    {
        Shore shore = new();
        shore.Sites.Set(shore.At("left", "front"), Left.Through, 0);
        shore.Light("left", "upper front");
        shore.Mend("left", "front", 5);
        shore.Pass(6);
        Assert.Equal(Left.Whole, shore.At("left", "front").Left);
        Assert.Equal(["burns"], shore.Sites.Ongoing.Select(one => one.What));
        // But if what held it up is gone, so is what burns there.
        shore.Fires("left", "front", -4);
        shore.Fires("left", "front", -3);
        shore.Pass(2);
        Assert.Equal(Left.Gone, shore.At("left", "roof front").Left);
        Assert.Empty(shore.Sites.Ongoing);
    }

    [Fact]
    public void What_is_seen_near_you_comes_first_and_never_gives_anything_back()
    {
        Shore shore = new();
        shore.Sites.Come(shore.Of("left"));
        shore.Mend("left", "front", 1);
        // At one moment: the last cubes of the front burn, the masons would have been done, and a shot lands.
        shore.Fires("left", "front", -9);
        shore.Sites.Saw(shore.At("left", "front"), Left.Gone, 1);
        shore.Clock.Step(1);
        Assert.Equal(["1 left's front Gone", "1 left's upper front Gone", "1 left's roof front Gone", "1 lands on left's front"], shore.Told);
        shore.Clock.Step(.1);
        Assert.Equal(Left.Gone, shore.At("left", "front").Left);
        Assert.DoesNotContain(shore.Told, said => said.EndsWith("Whole", StringComparison.Ordinal));
        // The picture is a step behind, and still sees something of it.
        shore.Sites.Saw(shore.At("left", "front"), Left.Through, shore.Clock.Now);
        shore.Clock.Step(.1);
        Assert.Equal(Left.Gone, shore.At("left", "front").Left);
    }

    [Fact]
    public void What_was_seen_and_not_yet_counted_is_in_the_save()
    {
        Shore shore = new();
        shore.Sites.Come(shore.Of("left"));
        shore.Sites.Saw(shore.At("left", "door"), Left.Gone, 0);
        Shore loaded = new(shore);
        Assert.False(loaded.Of("left").IsNear);
        loaded.Clock.Step(.1);
        Assert.Equal(["0 left's door Gone", "0 a person gets through left's door"], loaded.Told);
    }

    /// <summary>Two fires are due at one moment. One of them is handed over and back, or is in a save from while it was near, and still it is the first.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_begun_first_stays_the_first_when_it_was_near_for_a_while(bool saves)
    {
        Shore there = Both(), away = Both();
        there.Sites.Come(there.Of("left"));
        // This one is new, and was begun after both.
        there.Near.Add(new("stair", "burns", 0, 20));
        if (saves) there = new(there);
        else there.Sites.Leave(there.Of("left"));
        away.Light("left", "stair");
        Assert.Equal(["left's front 1", "right's front 2", "left's stair 3"], there.Sites.Ongoing.Select(one => $"{one.Part} {one.Number}"));
        there.Pass(3 * Hour);
        away.Pass(3 * Hour);
        Assert.Equal(["20 burns in left's front", "20 burns in right's front"], there.Told.Take(2));
        Assert.Equal(away.Told, there.Told);

        static Shore Both()
        {
            Shore shore = new();
            shore.Light("left", "front");
            shore.Light("right", "front");
            return shore;
        }
    }

    /// <summary>What went out near the player and was lit again is another fire, also on the same part.</summary>
    [Fact]
    public void What_begins_anew_near_the_player_gets_a_number_of_its_own()
    {
        Shore shore = new();
        shore.Light("left", "front");
        shore.Sites.Come(shore.Of("left"));
        shore.Clock.Step(5);
        shore.Near[0] = shore.Near[0] with { Since = 5, Next = 25 };
        shore.Sites.Leave(shore.Of("left"));
        Assert.Equal(2, Assert.Single(shore.Sites.Ongoing).Number);
    }

    /// <summary>The walk is being built again when the foot of the wall is shot away under it. A new foot doesn't bring that work back, and a shot in the air still lands.</summary>
    [Fact]
    public void Work_on_what_is_gone_is_lost_when_what_would_hold_it_falls()
    {
        Shore shore = new();
        shore.Sites.Set(shore.At("wall", "walk"), Left.Gone, 0);
        shore.Told.Clear();
        shore.Mend("wall", "walk", 100);
        shore.Fires("wall", "walk", 95);
        shore.Clock.Step(10);
        shore.Sites.Set(shore.At("wall", "foot"), Left.Gone, 10);
        Assert.Equal(["shot"], shore.Sites.Ongoing.Select(one => one.What));
        Assert.Equal(1, shore.Told.Count(said => said.Contains("wall's", StringComparison.Ordinal) && said.EndsWith("Gone", StringComparison.Ordinal)));
        shore.Mend("wall", "foot", 10);
        shore.Pass(150);
        Assert.Equal((Left.Whole, Left.Gone), (shore.At("wall", "foot").Left, shore.At("wall", "walk").Left));
        shore.Mend("wall", "walk", 10);
        shore.Pass(20);
        Assert.Equal(Left.Whole, shore.At("wall", "walk").Left);
    }

    /// <summary>The last cubes of the door burnt in the very step in which the player goes, or in which a save is written.</summary>
    [Fact]
    public void What_near_you_tells_only_when_it_is_asked_counts_as_you_go_and_in_the_save()
    {
        Shore shore = new();
        shore.Sites.Come(shore.Of("left"));
        shore.Untold = () => shore.Sites.Saw(shore.At("left", "door"), Left.Gone, shore.Clock.Now);
        SitesState first = shore.Sites.Read();
        // It is asked again before that has counted, and says the same.
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(first), System.Text.Json.JsonSerializer.Serialize(shore.Sites.Read()));
        Assert.Equal(["door"], first.All[0].Ongoing.Select(one => one.Part));
        Shore loaded = new(shore);
        shore.Sites.Leave(shore.Of("left"));
        foreach (Shore one in (Shore[])[loaded, shore])
        {
            one.Clock.Step(.1);
            Assert.Equal(Left.Gone, one.At("left", "door").Left);
        }
        Assert.Equal(["0 left's door Gone", "0 a person gets through left's door", "0 left's door Gone", "0 a person gets through left's door"], shore.Told);
    }

    [Fact]
    public void A_fire_goes_over_and_comes_back_and_saving_beside_it_changes_nothing()
    {
        Shore away = Alight(), back = Alight();
        away.Pass(3 * Hour);
        back.Pass(50);
        back.Sites.Come(back.Of("left"));
        Assert.NotEmpty(back.Near);
        SitesState saved = back.Sites.Read();
        NearState[] burning = [.. back.Near];
        Assert.Equal(burning.Length, saved.All[0].Ongoing.Count);
        Assert.Equal(burning, back.Near);
        Assert.Equal(1, back.Asked);
        // With no time before them the list goes on as if nobody had come.
        back.Sites.Leave(back.Of("left"));
        Assert.Empty(back.Near);
        Assert.Equal(saved.All[0].Ongoing.Select(one => one with { Number = 0 }), back.Sites.Read().All[0].Ongoing.Select(one => one with { Number = 0 }));
        back.Pass(3 * Hour - 50);
        Assert.Equal(away.Told, back.Told);
    }

    [Fact]
    public void Asking_when_something_goes_on_next_makes_nothing()
    {
        Shore shore = Alight();
        double? next = shore.Sites.NextAt;
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 1000; i++) next = shore.Sites.NextAt;
        }));
        Assert.NotNull(next);
    }

    [Fact]
    public void A_plan_that_makes_no_sense_is_refused()
    {
        Shore shore = new();
        Assert.Throws<ArgumentException>(() => shore.Sites.Add(new SitePlan("wall", new PartPlan("foot"))));
        Assert.Throws<ArgumentException>(() => shore.Sites.Add(new SitePlan("gate", new PartPlan("arch"), new PartPlan("arch"))));
        Assert.Throws<ArgumentException>(() => shore.Sites.Add(new SitePlan("gate", new PartPlan("arch") { RestsOn = ["pillar"] }, new PartPlan("pillar"))));
        Assert.Throws<ArgumentException>(() => new Sites(shore, [new OngoingKind("shot", (_, _) => { }), new OngoingKind("shot", (_, _) => { })]));
        Assert.Throws<ArgumentException>(() => new Sites(shore, [new OngoingKind("burns", (_, _) => { }) { FinerNear = true }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => shore.Sites.Begin(shore.Shot, shore.At("wall", "foot"), 5, 4));
    }

    private static Shore Alight()
    {
        Shore shore = new();
        shore.Light("left", "front");
        return shore;
    }
}
