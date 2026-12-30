using System.Text.Json;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>How one person chooses (docs/minds.md, "One choice"), without a game around it.</summary>
public sealed class ChooserTests
{
    /// <summary>What they go by here: how far their foe is, and whether that one's guard is up.</summary>
    private readonly record struct Foe(float Far, bool Guards = false);

    private static readonly Worth TooFar = Worth.Cannot("too far");
    private static readonly Choice<Foe> Quick = new("a quick blow", static (in Foe foe) => foe.Far > 2 ? TooFar : Worth.Of(40, "in reach")),
        Hard = new("a hard blow", static (in Foe foe) => foe.Far > 2 ? TooFar : Worth.Of(30, "in reach").And(foe.Guards ? 30 : 0, "a guard is up")),
        Nearer = new("go nearer", static (in Foe foe) => foe.Far > 2 ? Worth.Of(20, "too far to strike") : Worth.Cannot("near enough")),
        Round = new("go round", static (in Foe _) => Worth.Of(18, "always"));
    private static readonly Choice<Foe>[] all = [Quick, Hard, Nearer, Round];
    private static readonly ChooserValues Sure = new() { Nearly = 1 };

    private static Chooser<Foe> Of(ChooserValues values, params Choice<Foe>[] list) => new(list.Length == 0 ? all : list, values, new(7));

    private static Choice<Foe> Worthy(string name, float worth) => new(name, (in Foe _) => Worth.Of(worth, "so it is"));

    [Fact]
    public void What_cant_be_done_is_never_chosen_and_says_why()
    {
        Chooser<Foe> one = Of(new() { Nearly = 0 });
        for (int i = 0; i < 200; i++)
        {
            one.Happens();
            one.Look(new(5));
            Assert.True(one.Chosen == Nearer || one.Chosen == Round);
        }
        Assert.Equal("too far", one.WorthOf(0).WhyNot);
        Assert.EndsWith("; couldn't a quick blow, a hard blow (too far)", one.Why());
    }

    [Fact]
    public void They_answer_to_what_they_see()
    {
        Chooser<Foe> one = Of(Sure);
        one.Look(new(1));
        Assert.Equal(Quick, one.Chosen);
        one.Happens();
        Assert.True(one.Look(new(1, Guards: true)));
        Assert.Equal(Hard, one.Chosen);
        Assert.Equal("60: in reach 30, a guard is up 30; before a quick blow 40: in reach, go round 18: always; couldn't go nearer (near enough)", one.Why());
    }

    [Fact]
    public void The_dice_decide_only_among_what_is_nearly_as_good()
    {
        Dice dice = new(3);
        Chooser<Foe> one = new([Worthy("good", 10), Worthy("nearly", 9), Worthy("poor", 7)], new() { Nearly = .8f }, dice);
        Dictionary<string, int> times = [];
        for (int i = 0; i < 4000; i++)
        {
            one.Happens();
            one.Look(default);
            times[one.Chosen!.Name] = times.GetValueOrDefault(one.Chosen.Name) + 1;
        }
        Assert.Equal(["good", "nearly"], times.Keys.Order());
        Assert.InRange(times["good"] / 4000f, .50f, .55f);
    }

    /// <summary>With the same worth for all it is a flat draw of one throw, and with one possible there is none.</summary>
    [Fact]
    public void One_look_is_one_throw_at_most()
    {
        Dice dice = new(11), same = new(11);
        Chooser<Foe> one = new([Worthy("0", 1), Worthy("1", 1), Worthy("2", 1)], new() { Nearly = 0 }, dice);
        for (int i = 0; i < 500; i++)
        {
            one.Happens();
            one.Look(default);
            Assert.Equal($"{(int)(same.Next() * 3)}", one.Chosen!.Name);
        }
        Assert.Equal(same.State, dice.State);
        one.List = [Quick, Round];
        one.Look(new(5));
        Assert.Equal((Round, same.State), (one.Chosen, dice.State));
    }

    [Fact]
    public void Something_worth_nothing_is_never_chosen()
    {
        Chooser<Foe> one = Of(new() { Nearly = 0 }, Worthy("nothing", 0), Worthy("something", .1f), Worthy("worse than nothing", -5));
        for (int i = 0; i < 300; i++)
        {
            one.Happens();
            one.Look(default);
            Assert.Equal("something", one.Chosen!.Name);
        }
        one.List = [Worthy("nothing", 0), Worthy("less", -1)];
        one.Look(default);
        Assert.Null(one.Chosen);
        Assert.StartsWith("there was nothing worth doing", one.Why());
    }

    /// <summary>When nothing has happened, only something clearly better changes their mind. When something has, anything better does.</summary>
    [Fact]
    public void They_stay_with_what_they_chose()
    {
        float other = 10;
        Chooser<Foe> one = Of(Sure with { Clearly = 1.25f, Every = .3f }, new("first", static (in Foe _) => Worth.Of(11, "good")), new("other", (in Foe _) => Worth.Of(other, "grows")));
        one.Look(default);
        other = 13;
        one.Step(.3f);
        Assert.True(one.IsDue);
        Assert.False(one.Look(default));
        Assert.EndsWith("(nothing was clearly better); before other 13: grows", one.Why());
        one.Happens();
        Assert.True(one.Look(default));
        Assert.Equal("other", one.Chosen!.Name);
        other = 5;
        one.Step(.3f);
        Assert.True(one.Look(default));
        Assert.Equal("first", one.Chosen.Name);
    }

    /// <summary>When nothing has happened, something only a little better isn't taken either because something else is much better. When something has, both may be.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_what_is_clearly_better_is_in_the_draw_when_nothing_has_happened(bool happened)
    {
        HashSet<string> taken = [];
        for (uint seed = 0; seed < 100; seed++)
        {
            bool others = false;
            Choice<Foe> Other(string name, float worth) => new(name, (in Foe _) => others ? Worth.Of(worth, "now") : Worth.Cannot("not yet"));
            Chooser<Foe> one = new([Worthy("own", 100), Other("a little better", 105), Other("clearly better", 130), Other("clearly too", 126)], new(), new(seed * 2654435761));
            one.Look(default);
            others = true;
            one.Step(.33f);
            if (happened) one.Happens();
            one.Look(default);
            taken.Add(one.Chosen!.Name);
        }
        Assert.Equal(happened ? ["a little better", "clearly better", "clearly too"] : ["clearly better", "clearly too"], taken.Order());
    }

    [Fact]
    public void They_keep_to_it_for_as_long_as_it_takes_unless_it_cant_be_done_any_more()
    {
        Choice<Foe> keeps = Nearer with { AtLeast = 1 };
        Chooser<Foe> one = Of(Sure with { Every = .25f }, keeps, new("better", static (in Foe foe) => foe.Guards ? Worth.Of(100, "a guard is up") : Worth.Cannot("no guard")), Round);
        one.Look(new(5));
        for (int i = 0; i < 3; i++)
        {
            one.Step(.25f);
            Assert.False(one.Look(new(5, Guards: true)));
        }
        one.Step(.25f);
        Assert.True(one.Look(new(5, Guards: true)));
        one.Ends();
        one.Look(new(5));
        Assert.Equal(keeps, one.Chosen);
        one.Step(.25f);
        Assert.True(one.Look(new(1)));
        Assert.Equal(Round, one.Chosen);
    }

    [Fact]
    public void What_somebody_else_does_they_have_to_see_first()
    {
        Chooser<Foe> one = Of(Sure with { Every = float.PositiveInfinity, Answers = .3f });
        one.Look(new(1));
        one.Step(.1f);
        Assert.False(one.IsDue);
        one.Sees();
        Assert.Equal(.3f, one.Until);
        one.Step(.2f);
        one.Sees();
        Assert.False(one.IsDue);
        one.Step(.1f);
        Assert.True(one.IsDue);
        one.Look(new(1));
        // The second thing has its own moment.
        Assert.Equal(.2f, one.Until, .0001f);
        one.Happens();
        Assert.True(one.IsDue);
    }

    /// <summary>However much there is still to see, what they feel is felt at once, and nothing is seen too soon.</summary>
    [Fact]
    public void Much_at_once_delays_nothing_they_feel()
    {
        Chooser<Foe> one = Of(Sure with { Every = float.PositiveInfinity, Answers = .3f });
        one.Look(new(1));
        for (int i = 0; i < 9; i++)
        {
            one.Sees();
            one.Step(.01f);
        }
        Assert.Equal(.21f, one.Until, .0001f);
        one.Happens();
        Assert.True(one.IsDue);
        one.Look(new(1));
        Assert.Equal(.21f, one.Until, .0001f);
        one.Step(.29f);
        while (one.IsDue) one.Look(new(1));
        Assert.Equal(float.PositiveInfinity, one.Until);
    }

    /// <summary>Somebody whose foe is near for a while and then far, with a guard that comes and goes, all at whole half seconds.</summary>
    private static List<string> Goes(Func<int, float[]> cuts, bool saves)
    {
        ChooserValues values = new() { Nearly = .5f, Every = .33f, Answers = .21f };
        List<string> chosen = [];
        Foe foe = new(1);
        Dice dice = new(5);
        Chooser<Foe> one = new(all, values, dice);
        for (int half = 0; half < 200; half++)
        {
            foe = new(half / 7 % 2 == 0 ? 1 : 5, half % 3 == 0);
            if (half % 3 == 0) one.Sees();
            if (half % 11 == 5) one.Happens();
            if (half % 5 == 4) one.Ends();
            foreach (float seconds in cuts(half))
            {
                one.Step(seconds, foe, static now => now);
                if (!saves) continue;
                ChoosingState state = JsonSerializer.Deserialize<ChoosingState>(JsonSerializer.Serialize(one.State))!;
                dice = new(dice.State);
                one = new(all, values, dice) { State = state };
            }
            chosen.Add($"{one.Chosen?.Name} {one.For:0.000} {one.Until:0.000} {dice.State}");
        }
        return chosen;
    }

    [Fact]
    public void How_the_time_is_cut_changes_nothing_and_neither_does_a_save()
    {
        Random dice = new(1);
        float[] sixtieths = [.. Enumerable.Repeat(1 / 60f, 30)];
        List<string> plain = Goes(_ => sixtieths, saves: false);
        Assert.True(plain.Select(static one => one.Split(' ')[^1]).Distinct().Count() > 50);
        Assert.Equal(plain, Goes(_ => [.. Enumerable.Repeat(1 / 30f, 15)], saves: false));
        Assert.Equal(plain, Goes(_ => [.5f], saves: false));
        Assert.Equal(plain, Goes(_ => [0, .2f, 0, 0, .3f], saves: false));
        Assert.Equal(plain, Goes(_ => sixtieths, saves: true));
        Assert.Equal(plain, Goes(_ =>
        {
            float first = .01f + .2f * dice.NextSingle(), second = .01f + .2f * dice.NextSingle();
            return [first, second, .5f - first - second];
        }, saves: true));
    }

    /// <summary>The same as a mind in a roster. It is asked at every step and looks only when it is time to.</summary>
    [Fact]
    public void A_mind_wants_what_it_chose_until_its_deed_is_over()
    {
        int asked = 0;
        ChoosingMind<Foe> mind = new(Of(Sure with { Every = float.PositiveInfinity }), _ => new(1, Guards: asked++ > 0), static (what, _) => new(Do: what.Name));
        Hamlet hamlet = new() { MindOf = trade => trade == "guard" ? mind : null };
        ActorId who = hamlet.Roster.Make(ActorOrigin.Made("guard", "inn", 1), new Spot("inn", default));
        hamlet.Roster.Step(0);
        hamlet.Minds.Follow(who);
        for (int i = 0; i < 10; i++) hamlet.Minds.Step(1 / 60f);
        mind.Told(new News(NewsKind.Refused, Why: "no breath"));
        hamlet.Minds.Step(1 / 60f);
        Assert.Equal(1, asked);
        mind.Told(new News(NewsKind.Landed));
        hamlet.Minds.Step(1 / 60f);
        Assert.Equal(["a quick blow", "a hard blow"], hamlet.Minds.Decided.Select(static one => one.Wish.Do));
        Assert.StartsWith("60: in reach 30, a guard is up 30; before a quick blow 40", hamlet.Minds.Decided[^1].Why);
    }

    [Fact]
    public void A_choice_the_game_no_longer_has_is_dropped_by_an_old_save()
    {
        Chooser<Foe> one = Of(Sure);
        one.State = new("bite", 2, .2, []);
        Assert.Equal((null, true), (one.Chosen, one.IsDue));
    }

    [Fact]
    public void Lists_and_values_that_make_no_sense_are_refused()
    {
        Assert.Throws<ArgumentException>(() => Of(Sure, Quick, Quick));
        Assert.Throws<ArgumentException>(() => new Chooser<Foe>([], Sure, new(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Of(Sure with { Nearly = 1.1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Of(Sure with { Clearly = .9f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Of(Sure with { Every = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Of(Sure with { Answers = float.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Worth.Of(float.NaN, "nothing"));
    }

    [Fact]
    public void Looking_makes_no_new_memory()
    {
        Chooser<Foe> one = Of(new() { Nearly = .3f });
        void Looks()
        {
            for (int i = 0; i < 1000; i++)
            {
                one.Sees();
                one.Step(.35f);
                if (one.IsDue) one.Look(new(i % 2 * 4, i % 3 == 0));
                if (i % 9 == 0) one.Ends();
            }
        }
        long least = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Looks();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
