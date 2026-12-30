using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Battles;
using Crossroads.Saving;
using Crossroads.Skirmish;
using Crossroads.Tests.Border;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using Battle = Crossroads.Skirmish.Skirmish;

namespace Crossroads.Tests.Skirmish;

/// <summary>Whether it stays the same battle when half of it is people and half of it numbers, and who is which changes all the time (#13235).</summary>
public sealed class SkirmishTests
{
    /// <summary>Beside the fighting, and so far away that nothing of it is near.</summary>
    private static readonly Vector3 There = new(3, 0, 2), Away = new(0, 0, 120);

    /// <summary>In and out every ten seconds, at a run past the end of the row, straight through the middle, and on its edge, where the border runs between two who fight.</summary>
    internal static Vector3 Walk(string how, double now) => how switch
    {
        "in and out" => now % 20 < 10 ? There : Away,
        "past" => new((float)(now * 4 % 120) - 60, 0, 10),
        "through" => new(2, 0, 50 - (float)(now * 3 % 100)),
        "at the edge" => new(-14 + MathF.Sin((float)now) * 3, 0, 0),
        "there" => There,
        _ => Away,
    };

    [Theory]
    [InlineData("in and out", 40, 0)]
    [InlineData("in and out", 40, 0, true)]
    [InlineData("at the edge", 6, 0, true)]
    [InlineData("in and out", 12, 0)]
    [InlineData("in and out", 40, 90)]
    [InlineData("past", 40, 0)]
    [InlineData("through", 12, 45)]
    [InlineData("at the edge", 40, 0)]
    [InlineData("at the edge", 6, 0)]
    [InlineData("there", 40, 0)]
    public void Everybody_is_one_of_three_at_every_step_and_nobody_comes_back(string how, int room, int loads, bool hearts = false) => Field(barriers =>
    {
        foreach (ulong seed in (ulong[])[1, 2])
        {
            Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = seed, Room = room, Loads = loads, SeesYou = seed == 2, Hearts = hearts }, Walk(how, 0));
            Accounts accounts = new(room);
            int came = 0, held = 0;
            while (battle.Winner is null && battle.Clock.Now < 600)
            {
                int near = battle.All.Count(one => one.IsNear);
                if (!battle.Step(Fought.Step, Walk(how, battle.Clock.Now))) Assert.True(++held < 100_000, "The ground never comes.");
                accounts.Check(battle);
                if (battle.All.Count(one => one.IsNear) > near) came++;
            }
            Assert.True(battle.Winner is "blue" or "red", $"{how}, {seed}: nobody has won. {string.Join(", ", battle.Companies.Select(one => $"{one.Name} {one.Order.Does} {one.Strength}"))}");
            Assert.True(came > 0, "Nobody ever came near.");
        }
    });

    /// <summary>A save at every step changes nothing: the same fall, at the same moments.</summary>
    [Theory]
    [InlineData("in and out", true, false, 1)]
    [InlineData("in and out", true, true, 3)]
    [InlineData("at the edge", false, false, 5)]
    [InlineData("at the edge", false, true, 5)]
    public void A_save_at_every_step_goes_on_exactly(string how, bool seesYou, bool hearts, ulong seed) => Field(barriers =>
    {
        // One of them is a mob. That is in the save too, so whoever loads it needn't say it again.
        SkirmishRules rules = new() { Seed = seed, SeesYou = seesYou, Hearts = hearts }, first = rules with { Soldiers = SoldiersHeart.Of(seed == 3 ? 0 : .5f) };
        Battle plain = new(barriers, Battle.TenAndTen(), first, Walk(how, 0)), saved = new(barriers, Battle.TenAndTen(), first, Walk(how, 0));
        for (int i = 0; i < 60 * 70; i++)
        {
            plain.Step(Fought.Step, Walk(how, plain.Clock.Now));
            saved.Step(Fought.Step, Walk(how, saved.Clock.Now));
            string text = JsonSerializer.Serialize(saved.Save(), AsJson.Whole);
            saved = new(barriers, Battle.TenAndTen(), rules, Walk(how, saved.Clock.Now), JsonSerializer.Deserialize<SkirmishSave>(text, AsJson.Whole));
            if (i % 20 == 0) Assert.Equal(Everything(plain), Everything(saved));
        }
        Assert.NotEqual(0, plain.Companies.Sum(one => one.Fallen.Count));
        Assert.Equal(Fallen(plain), Fallen(saved));
    });

    /// <summary>A battle that is over stays over in a save, whoever has won and also if nobody has.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_battle_that_is_over_is_over_in_a_save_too(bool hearts) => Field(barriers =>
    {
        SkirmishRules rules = new() { Seed = 2, SeesYou = false, Hearts = hearts };
        Battle plain = new(barriers, Battle.TenAndTen(reserves: false), rules, Away);
        while (plain.Winner is null) plain.Step(.1, Away);
        plain.Rest(60, .1, Away);
        while (!plain.Pass()) { }
        SkirmishSave save = plain.Save();
        Battle saved = Loaded(barriers, rules, save), nobodys = Loaded(barriers, rules, save with { Winner = "nobody" });
        Assert.Equal((plain.Winner, "nobody"), (saved.Winner, nobodys.Winner));
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Everything(plain), Everything(saved));
            foreach (Battle one in (Battle[])[plain, saved, nobodys]) one.Step(.1, Away);
        }
        Assert.Equal("nobody", nobodys.Winner);
        Assert.Equal((save.Round, save.Asked), (saved.Save().Round, saved.Save().Asked));
    });

    /// <summary>Whoever is a person again after a minute that passed at once waits for what they have left to wait, and not for that minute once more.</summary>
    [Fact]
    public void After_a_minute_at_once_nobody_near_you_waits_for_it_again() => Field(barriers =>
    {
        Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = 4, SeesYou = false }, There);
        battle.Rest(60, Fought.Step, There);
        while (!battle.Pass()) { }
        NearState[] near = [.. battle.Save().Near.Where(one => one.One >= 0)];
        Assert.NotEmpty(near);
        foreach (NearState one in near)
            Assert.True(one.Mind!.Value.Waits <= Math.Max(battle.All[one.One].Ready - battle.Clock.Now, 0) + .001, $"{battle.All[one.One].Name} waits {one.Mind!.Value.Waits:0.0} s and has {battle.All[one.One].Ready - battle.Clock.Now:0.0} s left.");
    });

    /// <summary>Hearts that are switched off for a while in the middle of it rest, in a save too, and nobody holds back meanwhile because they wavered before.</summary>
    [Fact]
    public void Hearts_switched_off_and_on_again_go_on_exactly_in_a_save() => Field(barriers =>
    {
        SkirmishRules rules = new() { Seed = 3, SeesYou = false, Hearts = true };
        Battle plain = new(barriers, Battle.TenAndTen(), rules, There), saved = new(barriers, Battle.TenAndTen(), rules, There);
        double off = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            if (off == 0 && plain.All.Count(one => one.Wavers) >= 3)
            {
                (plain.Hearts, saved.Hearts, off) = (false, false, plain.Clock.Now);
                Assert.DoesNotContain(plain.All, one => one.Wavers);
            }
            if (off > 0 && !plain.Hearts && plain.Clock.Now > off + 6) (plain.Hearts, saved.Hearts) = (true, true);
            plain.Step(Fought.Step, There);
            saved.Step(Fought.Step, There);
            saved = Loaded(barriers, rules, saved.Save());
            if (i % 20 == 0) Assert.Equal(Everything(plain), Everything(saved));
        }
        Assert.True(off > 0 && plain.Hearts && plain.Lost.Ran > 0);
        Assert.Equal(Fallen(plain), Fallen(saved));
    });

    private static Battle Loaded(Barriers barriers, SkirmishRules rules, SkirmishSave save) =>
        new(barriers, Battle.TenAndTen(), rules, There, JsonSerializer.Deserialize<SkirmishSave>(JsonSerializer.Serialize(save, AsJson.Whole), AsJson.Whole));

    /// <summary>The steadier they are, the more of them lie there before the first one runs, and the longer it takes. And they never all run at once.</summary>
    [Fact]
    public void The_steadier_they_are_the_longer_they_stand() => Field(barriers =>
    {
        double lay = -1, over = 0;
        foreach (float steady in (float[])[0, .5f, 1])
        {
            Fought[] all = [.. Enumerable.Range(1, 40).Select(seed => Fought.Of(barriers, Battle.TenAndTen(reserves: false), new() { Seed = (ulong)seed, Shows = Shows.Nobody, SeesYou = false, Hearts = true, Soldiers = SoldiersHeart.Of(steady) }))];
            (int Lay, double At, double Took)[] routs = [.. all.Where(one => one.Rout is not null).Select(one => one.Rout!.Value)];
            Assert.True(routs.Average(one => one.Lay) > lay + 1 && all.Average(one => one.Over) > over + 2, $"At {steady} {routs.Average(one => one.Lay):0.0} lay there and it was over after {all.Average(one => one.Over):0} s.");
            Assert.True(routs.Average(one => one.Took) > 2, $"At {steady} all ran within {routs.Average(one => one.Took):0.0} s.");
            (lay, over) = (routs.Average(one => one.Lay), all.Average(one => one.Over));
        }
    });

    /// <summary>All of a save, but for what nobody goes by: how long somebody has been doing nothing, and when they committed themselves to a blow that is over.</summary>
    private static string Everything(Battle battle)
    {
        SkirmishSave save = battle.Save();
        return JsonSerializer.Serialize(save with { Near = [.. save.Near.Select(one => one.Doing.Is == DoingIs.Free ? one with { Doing = one.Doing with { Into = 0 } } : one)], Strikes = save.Strikes with { UnderWay = [.. save.Strikes.UnderWay.Select(one => one.Commits ? one : one with { Committed = 0 })] } }, AsJson.Whole);
    }

    /// <summary>How long ground takes to load says nothing about who falls, because the world waits for it.</summary>
    [Fact]
    public void Slow_ground_changes_nothing() => Field(barriers =>
    {
        string[] Ends(int loads)
        {
            Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = 8, Loads = loads }, Walk("in and out", 0));
            while (battle.Winner is null) battle.Step(Fought.Step, Walk("in and out", battle.Clock.Now));
            return Fallen(battle);
        }
        Assert.Equal(Ends(0), Ends(90));
    });

    /// <summary>However the time is cut, numbers do the same, because their rounds are moments on the clock.</summary>
    [Fact]
    public void Far_away_it_does_not_matter_how_time_is_cut() => Field(barriers =>
    {
        string[] Ends(double step)
        {
            Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = 3 }, Away with { Z = 400 });
            while (battle.Winner is null) battle.Step(step, Away with { Z = 400 });
            return Fallen(battle);
        }
        Assert.Equal(Ends(1d / 60), Ends(1));
        Battle rests = new(barriers, Battle.TenAndTen(), new() { Seed = 3 }, Away with { Z = 400 });
        rests.Rest(600, Fought.Step, Away with { Z = 400 });
        while (!rests.Pass(7)) { }
        Assert.Equal(Ends(1), Fallen(rests));
    });

    /// <summary>When hours pass, whoever is a person ends their blow and becomes a number first, and nobody is left out of it.</summary>
    [Fact]
    public void Before_hours_pass_everybody_is_a_number() => Field(barriers =>
    {
        Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = 4 }, There);
        Accounts accounts = new(40);
        while (battle.Clock.Now < 16) battle.Step(Fought.Step, There);
        Assert.Contains(battle.All, one => one.IsNear);
        double before = battle.Clock.Now;
        battle.Rest(20, Fought.Step, There);
        Assert.DoesNotContain(battle.All, one => one.IsNear);
        Assert.True(battle.Clock.Now - before < 5, $"It took {battle.Clock.Now - before} s until nobody was at a blow.");
        while (!battle.Pass()) { }
        accounts.Check(battle);
        Assert.Contains(battle.All, one => one.IsNear);
    });

    /// <summary>You strike down three and leave. It goes on with exactly those who are left, and with what they had borne.</summary>
    [Fact]
    public void Whoever_you_struck_down_is_the_one_who_is_missing() => Field(barriers =>
    {
        Battle battle = new(barriers, Battle.TenAndTen(), new() { Seed = 6 }, There);
        while (battle.Clock.Now < 12) battle.Step(Fought.Step, There);
        One[] three = [.. battle.All.Where(one => one is { IsNear: true, Of.Side: "red" }).Take(3)];
        foreach (One one in three) battle.People.StrikeDown(one);
        Assert.All(three, one => Assert.False(one.Stands || one.IsNear));
        Dictionary<int, int> borne = [];
        foreach (NearState one in battle.Save().Near.Where(one => one.One >= 0)) borne[one.One] = battle.People.Bears - (int)one.Health;
        Accounts accounts = new(40);
        while (battle.All.Any(one => one.IsNear))
        {
            battle.Step(Fought.Step, Away);
            accounts.Check(battle);
        }
        Assert.All(battle.All.Where(one => one.Stands && borne.ContainsKey(one.Index)), one => Assert.True(one.Borne >= borne[one.Index], $"{one.Name} has got better by it."));
        Assert.All(three, one => Assert.Single(battle.Companies[1].Fallen, fallen => fallen.Number == one.Number));
    });

    private static void Field(Action<Barriers> play) => BorderPlay.OnAField((engine, session) => play(new Barriers(engine.Spatial, session)));
    private static string[] Fallen(Battle battle) => [.. battle.Companies.SelectMany(one => one.Fallen.Select(fallen => string.Create(CultureInfo.InvariantCulture, $"{fallen.At:0.000000} {one.Name} {fallen.Number} {fallen.How}")))];

    /// <summary>What has to be so between any two steps.</summary>
    private sealed class Accounts(int room)
    {
        private readonly HashSet<int> gone = [];
        private readonly Dictionary<int, int> borne = [];

        internal void Check(Battle battle)
        {
            string at = $"at {battle.Clock.Now:0.00}";
            HashSet<string> here = [.. battle.People.Roster.Here.Where(who => who != battle.People.Player).Select(who => battle.People.Ledger.OriginOf(who).Name)];
            foreach (One one in battle.All)
            {
                // A person has a body and a number has none. Whoever has fallen is neither, and stays so.
                Assert.True(one.IsNear == here.Contains(one.Name), $"{one.Name} is {(one.IsNear ? "a person without a body" : "a number with a body")} {at}.");
                Assert.True(!one.IsNear || one.IsHere, $"{one.Name} has fallen and is a person {at}.");
                Assert.True(one.Fled is null || !one.Stands, $"{one.Name} has run and still counts {at}.");
                Assert.True(one.IsHere == one.Lies is null, $"{one.Name} has fallen and lies nowhere, or lies and hasn't fallen {at}.");
                if (!one.IsHere) gone.Add(one.Index);
                else Assert.False(gone.Contains(one.Index), $"{one.Name} is alive again {at}.");
                if (!one.IsNear && one.IsHere)
                {
                    Assert.True(one.Borne >= borne.GetValueOrDefault(one.Index) && one.Borne < battle.People.Bears, $"{one.Name} has borne {one.Borne} {at}, and had {borne.GetValueOrDefault(one.Index)}.");
                    borne[one.Index] = one.Borne;
                }
            }
            Assert.True(here.Count <= room, $"{here.Count} are near {at}, and there is room for {room}.");
            foreach (Company one in battle.Companies)
            {
                Assert.Equal(one.Full, one.Strength + one.Fallen.Select(fallen => fallen.Number).Distinct().Count());
                Assert.Equal(one.Strength, battle.All.Count(soldier => soldier.Of == one && soldier.Stands));
            }
        }
    }
}
