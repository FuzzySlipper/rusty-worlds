using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using Xunit.Abstractions;
using HeartIs = RustyWorlds.Actors.Heart;
using Thing = RustyWorlds.Playing.Thing;

namespace Crossroads.Tests.Ring;

/// <summary>Enemies who can lose heart, behind the ring's switch (docs/minds.md, "Courage").</summary>
public sealed class HeartsTests(ITestOutputHelper says)
{
    private const float Seconds = 1f / 60;
    private const float Reach = 1.9f;

    /// <summary>Somebody who walks to the nearest who still fights and strikes him, now and then guards, and leaves alone whoever has yielded.</summary>
    private sealed class You(RingFight fight, float speed = 3.5f)
    {
        internal Vector3 Feet = new(0, 0, 3);
        internal Vector3 Way = -Vector3.UnitZ;
        internal bool Strikes = true;

        internal void Step(float seconds)
        {
            Fighter? him = null;
            foreach (Fighter one in fight.Foes) if (one.Stands && !one.HasYielded && (him is null || Vector3.Distance(one.Feet, Feet) < Vector3.Distance(him.Feet, Feet))) him = one;
            if (him is not null)
            {
                Vector3 to = (him.Feet - Feet) with { Y = 0 };
                float far = to.Length();
                Way = to / far;
                if (far > Reach) Feet = Vector3.Clamp(Feet + Way * MathF.Min(far - Reach, speed * seconds), new(-9.7f, 0, -9.7f), new(9.7f, 0, 9.7f));
                if (Strikes && far < Reach + .3f && !fight.Yours.Strikes) fight.Strike(hard: false);
            }
            Vector3 eyes = Feet + Vector3.UnitY * 1.65f;
            fight.Step(seconds, Feet, eyes, him is null ? Way : Vector3.Normalize(him.Feet + Vector3.UnitY * MathF.Min(1.1f, him.Kind.Body.Height * .7f) - eyes));
        }
    }

    private static void Slide(RingValues values, string owner, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static RingFight Fight(RingScene scene, string who, int more, bool gate, uint seed)
    {
        RingValues values = scene.Values;
        values.Reset();
        Assert.True(values.Choose(who));
        if (more > 0) Assert.True(values.Joined(RingValues.InFront));
        if (more > 1) Assert.True(values.Thirds(RingValues.InFront));
        values.Switch(RingValues.WithHearts, true);
        values.Switch(RingValues.OpenGate, gate);
        RingFight fight = new(values, scene.Ground.Barriers, seed) { Rules = EmptyHands.Rules };
        fight.Begin(new(0, 0, -2.5f), new(0, 0, 3));
        return fight;
    }

    /// <summary>With the first step under the switch all of them are made anew. From then on they are who they are.</summary>
    private static void First(RingFight fight) => fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), -Vector3.UnitZ);

    /// <summary>To begin with nobody has a heart, and whoever is down gets up as ever.</summary>
    [Fact]
    public void To_begin_with_nobody_loses_heart()
    {
        RingValues values = new();
        Assert.False(values.Courage);
        RingFight fight = new(values, null);
        fight.Begin(new(0, 0, -2.5f), new(0, 0, 3));
        You you = new(fight);
        for (int i = 0; i < 1200; i++) you.Step(Seconds);
        Assert.Null(fight.Foes[0].Heart);
        Assert.Equal(Bout.Fights, fight.Foes[0].Bout);
        Assert.Null(fight.Save().Foes[0].Heart);
    }

    /// <summary>Some fights of every kind: each comes to an end, nobody breaks before he has been seen to waver, whoever runs doesn't run through you, and each only does what his kind does.</summary>
    [Theory]
    [InlineData(RingValues.Sword, 0, true)]
    [InlineData(RingValues.Sword, 0, false)]
    [InlineData(RingValues.Sword, 2, true)]
    [InlineData(RingValues.Sword, 2, false)]
    [InlineData(RingValues.Axe, 0, false)]
    [InlineData(RingValues.Fists, 1, false)]
    [InlineData(RingValues.Spellsword, 1, true)]
    [InlineData(RingValues.Archer, 0, true)]
    [InlineData(RingValues.Archer, 2, false)]
    [InlineData(RingValues.Mage, 0, true)]
    [InlineData(RingValues.Mage, 0, false)]
    [InlineData(RingValues.Rat, 2, true)]
    [InlineData(RingValues.Rat, 2, false)]
    [InlineData(RingValues.Giant, 0, true)]
    public void A_fight_has_an_end_and_each_does_what_his_kind_does(string who, int more, bool gate) => Loaded.Play("ring", stage =>
    {
        const int fights = 12, most = 60 * 150;
        Dictionary<string, int> told = [];
        double lasts = 0, near = 9;
        List<double> wavered = [];
        for (uint seed = 1; seed <= fights; seed++)
        {
            RingFight fight = Fight((RingScene)stage.Scene, who, more, gate, seed);
            You you = new(fight);
            Dictionary<int, double> since = [];
            Dictionary<int, int> ran = [];
            int i = 0;
            for (; i < most; i++)
            {
                you.Step(Seconds);
                foreach (Fighter one in fight.Foes)
                {
                    if (one.Bout is Bout.Runs or Bout.Leaves && one.Is == DoingIs.Free) near = Math.Min(near, Vector3.Distance(one.Feet, you.Feet));
                    Assert.True(one.Bout is not (Bout.Kneels or Bout.Leaves) || one.UnderWay is null && one.Spell is null, $"{who} strikes though he has yielded.");
                    float edge = 10 - one.Kind.Body.Radius + .02f;
                    if (one.Bout is Bout.Runs or Bout.Kneels or Bout.Leaves && one.Is == DoingIs.Free) Assert.True(MathF.Abs(one.Feet.X) < edge && MathF.Abs(one.Feet.Z) < edge, $"{who} stands in the wall at {one.Feet}.");
                }
                foreach (Told one in fight.Happened)
                {
                    told[one.What] = told.GetValueOrDefault(one.What) + 1;
                    if (one.What == "wavers") since[one.Foe] = i * Seconds;
                    if (one.What == "loses heart") wavered.Add(i * Seconds - since[one.Foe]);
                    if (one.What == "comes back") Assert.Equal(1, ran[one.Foe] = ran.GetValueOrDefault(one.Foe) + 1);
                }
                if (fight.Happened.Exists(static one => one.What == "a new fight")) break;
            }
            Assert.True(i < most, $"Fight {seed} has no end.");
            lasts += i * Seconds;
        }
        double Of(string what) => told.GetValueOrDefault(what) / (double)fights;
        string all = string.Join(", ", new[] { "wavers", "is steady again", "loses heart", "runs", "gets away", "comes back", "yields", "is gone", "gets up again", "fights on", "hit" }.Select(what => string.Create(CultureInfo.InvariantCulture, $"{what} {Of(what):0.##}")));
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"## {who} and {more}, gate {(gate ? "open" : "shut")}: {lasts / fights:0} s; a fight: {all}; wavered {(wavered.Count == 0 ? 0 : wavered.Min()):0.0} to {(wavered.Count == 0 ? 0 : wavered.Max()):0.0} s; nearest he ran by you {near:0.00} m"));
        Assert.All(wavered, one => Assert.InRange(one, .79, 60));
        Assert.True(near > .55, $"He ran by at {near} m.");
        if (!gate) Assert.Equal(0, Of("gets away"));
        if (who is RingValues.Rat or RingValues.Giant) Assert.Equal(0, Of("yields"));
        if (who == RingValues.Giant) Assert.Equal(0, Of("wavers"));
        else Assert.True(Of("loses heart") > 0);
        if (who == RingValues.Sword) Assert.True(Of(gate ? "gets away" : "yields") > .2);
    });

    /// <summary>He kneels until you go, and then leaves by the gate, shut or not. Your blow goes past him, unless you aim at him. Then he gets up, and never yields again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_has_yielded_is_let_be_unless_you_aim_at_him(bool strikes) => Loaded.Play("ring", stage =>
    {
        RingFight fight = Yielded((RingScene)stage.Scene, out You you);
        Fighter he = fight.Foes[0];
        Assert.True(he is { HasYielded: true, Stands: true });
        int bore = he.Bore;
        Vector3 to = Vector3.Normalize((he.Feet - you.Feet) with { Y = 0 }), beside = new(-to.Z, 0, to.X);
        you.Feet = he.Feet - to * 1.5f;
        // The first two blows go just beside him, near enough to meet anybody else with their width.
        for (int i = 0; i < 100; i++) Strikes(he.Feet + beside * (he.Kind.Body.Radius + .1f));
        Assert.Equal((bore, Bout.Kneels), (he.Bore, he.Bout));
        if (strikes)
        {
            for (int i = 0; i < 60 && he.Bore == bore; i++) Strikes(he.Feet);
            Assert.True(he.Bore > bore);
            for (int i = 0; i < 1200; i++)
            {
                you.Step(Seconds);
                Assert.True(he.Is == DoingIs.Down || he.Bout != Bout.Kneels);
            }
            return;
        }
        List<string> told = [];
        for (int i = 0; i < 600 && he.Bout != Bout.Gone; i++)
        {
            fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), Vector3.UnitZ);
            told.AddRange(fight.Happened.Select(static one => one.What));
        }
        Assert.Equal(["gets up and goes", "is gone"], told);
        Assert.False(he.Stands);

        void Strikes(Vector3 at)
        {
            if (!fight.Yours.Strikes) fight.Strike(hard: false);
            Vector3 eyes = you.Feet + Vector3.UnitY * 1.65f;
            fight.Step(Seconds, you.Feet, eyes, Vector3.Normalize(at + Vector3.UnitY * 1.1f - eyes));
        }
    });

    /// <summary>Whoever kneels is lower. So you can strike over his head at somebody behind him.</summary>
    [Fact]
    public void A_blow_over_the_head_of_whoever_kneels_is_not_meant_for_him() => Loaded.Play("ring", stage =>
    {
        RingFight fight = Yielded((RingScene)stage.Scene, out You you);
        Fighter he = fight.Foes[0];
        for (int i = 0; i < 60; i++) fight.Step(Seconds, you.Feet, you.Feet + Vector3.UnitY * 1.65f, Vector3.UnitY);
        int bore = he.Bore;
        Vector3 to = Vector3.Normalize((he.Feet - you.Feet) with { Y = 0 });
        you.Feet = he.Feet - to * 1.2f;
        for (int i = 0; i < 100; i++)
        {
            if (!fight.Yours.Strikes) fight.Strike(hard: false);
            fight.Step(Seconds, you.Feet, you.Feet + Vector3.UnitY * 1.65f, to);
        }
        Assert.Equal((bore, Bout.Kneels), (he.Bore, he.Bout));
    });

    /// <summary>Every kind is drawn through all of it, with a body and in boxes, and the camera, the labels and the page go along.</summary>
    [Theory]
    [InlineData(RingValues.Sword, false)]
    [InlineData(RingValues.Axe, false)]
    [InlineData(RingValues.Fists, false)]
    [InlineData(RingValues.Archer, true)]
    [InlineData(RingValues.Gunner, false)]
    [InlineData(RingValues.Mage, true)]
    [InlineData(RingValues.Rat, true)]
    public void Whoever_runs_or_kneels_is_drawn(string who, bool gate) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        HashSet<Bout> seen = [];
        for (uint seed = 1; seed < 6; seed++)
        {
            RingValues values = scene.Values;
            values.Reset();
            Assert.True(values.Choose(who));
            // A rat alone is down before it has lost heart.
            if (who == RingValues.Rat) Assert.True(values.Joined(RingValues.InFront) && values.JoinedBy(RingValues.Rat));
            values.Switch(RingValues.WithHearts, true);
            values.Switch(RingValues.OverHeads, true);
            values.Switch(RingValues.OpenGate, gate);
            scene.InBoxes = seed == 5;
            Vector3 feet = new(0, 0, 3);
            for (int i = 0; i < 60 * 40; i++)
            {
                Fighter he = scene.Fight.Foes[0];
                Vector3 to = (he.Feet - feet) with { Y = 0 };
                if (he.Bout == Bout.Kneels) feet = new(0, 0, 9);
                else if (to.Length() > Reach) feet += Vector3.Normalize(to) * (3.5f * Seconds);
                scene.Look(Vector3.Normalize(he.Middle - feet - Vector3.UnitY * 1.65f));
                if (he.Stands && !he.HasYielded && to.Length() < Reach + .3f && !scene.Fight.Yours.Strikes) scene.Fight.Strike(hard: false);
                scene.Step(Seconds, feet);
                if (i % 4 == 0) scene.Publish();
                // Another one may stand in his place by now.
                he = scene.Fight.Foes[0];
                foreach (Fighter one in scene.Fight.Foes) seen.Add(one.Bout);
                List<Thing> things = [];
                scene.About(things);
                Assert.Equal(!he.IsOut, things.Exists(static one => one.Id == RingScene.Foe));
                Assert.True(he.Heart is null || he.IsOut || he.OverHead.Length > 0 || he.Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down || he.Heart.Why() is null);
                if (scene.Fight.Happened.Exists(static one => one.What == "a new fight")) break;
            }
        }
        Assert.Contains(Bout.Runs, seen);
        if (!gate && who is RingValues.Sword or RingValues.Fists or RingValues.Gunner) Assert.Contains(Bout.Kneels, seen);
        // With the gate open some still yield, when you are in their way.
        if (gate) Assert.True(seen.Contains(Bout.Out) || seen.Contains(Bout.Kneels));
    });

    /// <summary>Whoever wavers, runs, kneels and goes leaves nothing behind for the garbage collector, neither in the fight nor in the picture.</summary>
    [Fact]
    public void A_lost_heart_makes_no_garbage() => Memory.None(() =>
    {
        long left = 0;
        HashSet<Bout> counted = [];
        Loaded.Play("ring", stage =>
        {
            RingScene scene = (RingScene)stage.Scene;
            scene.Values.Reset();
            Assert.True(scene.Values.Choose(RingValues.Archer));
            scene.Values.Switch(RingValues.WithHearts, true);
            scene.Values.Switch(RingValues.OpenGate, false);
            int round = 0;
            Fighter was = scene.Fight.Foes[0];
            Vector3 feet = new(0, 0, 3);
            for (int i = 0; i < 60 * 400 && round < 6; i++)
            {
                Fighter he = scene.Fight.Foes[0];
                if (he != was)
                {
                    (was, round) = (he, round + 1);
                    // In every other fight he can get out.
                    scene.Values.Switch(RingValues.OpenGate, round % 2 == 1);
                }
                Vector3 to = (he.Feet - feet) with { Y = 0 };
                // He goes only once you are gone. Beyond 18 m he would get his plainer body, which takes some room once.
                if (he.Bout == Bout.Kneels && he.BoutFor > 3) feet = -he.Feet / 2;
                else if (to.Length() > Reach && he.Bout is Bout.Fights or Bout.Runs) feet += Vector3.Normalize(to) * (3.5f * Seconds);
                scene.Look(Vector3.Normalize(he.Middle - feet - Vector3.UnitY * 1.65f));
                bool strikes = he.Stands && he.Bout == Bout.Fights && to.Length() < Reach + .3f && !scene.Fight.Yours.Strikes;
                if (strikes) scene.Fight.Strike(hard: false);
                bool quiet = he.Bout != Bout.Fights;
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.Step(Seconds, feet);
                scene.Publish();
                long took = GC.GetAllocatedBytesForCurrentThread() - before;
                // The first two have all of it in them once. What happens is written down, and may take room.
                if (round < 2 || !quiet || scene.Fight.Happened.Count > 0) continue;
                left += took;
                counted.Add(he.Bout);
            }
        });
        Assert.Superset(new HashSet<Bout> { Bout.Runs, Bout.Kneels, Bout.Leaves }, counted);
        return left;
    });

    /// <summary>
    /// The leader really falls. Whoever sees it has all that is lost with him at one moment, a little later, and until then nothing. Whoever has the post between them goes on counting on him, until he comes
    /// to where the leader lies. Whom they lose for their leader is a setting.
    /// </summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public void They_lose_heart_only_from_what_they_saw(bool hidden, int leads) => Loaded.Play("ring", stage =>
    {
        RingFight fight = Fight((RingScene)stage.Scene, RingValues.Sword, 1, gate: true, 1);
        Slide(fight.Values, RingValues.Ring, "heart.leads", leads);
        First(fight);
        Fighter first = fight.Foes[0], other = fight.Foes[1];
        // The post stands between them, or it doesn't.
        Vector3 post = RingScene.Pillar.Centre with { Y = 0 }, near = post - Vector3.UnitX, far = hidden ? post + Vector3.UnitX : near + Vector3.UnitZ * 3;
        HashSet<float> sums = [];
        Steps(60);
        float with = 55 + 5 + (leads == 1 ? 10 : 0), without = 55 - 10 - (leads == 1 ? 25 : 0);
        Assert.Equal([with], sums);
        while (first.Stands) fight.SpellMeets(null, first, Vector3.UnitX, heavy: true);
        Steps(10);
        Assert.Equal([with], sums);
        Assert.Equal(0, other.Heart!.Of(Loss.Fell));
        Steps(90);
        Assert.Equal(hidden ? [with] : [with, without], sums.Order().Reverse());
        far = near + Vector3.UnitZ * 3;
        Steps(90);
        // He came upon him, and lost him no more than once.
        Assert.Equal([with, without], sums.Order().Reverse());
        Assert.Equal((1, leads == 1 ? 1 : 0), (other.Heart.Of(Loss.Fell), other.Heart.Of(Loss.Leader)));

        void Steps(int many)
        {
            for (int i = 0; i < many; i++)
            {
                if (first.Stands) first.Stand(near, 0);
                other.Stand(far, 0);
                fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), -Vector3.UnitZ);
                sums.Add(other.Heart!.Sum.Number);
            }
        }
    });

    /// <summary>The leader gets away while the post hides it. Whoever then sees the empty gate has seen no flight: he only counts on him no longer.</summary>
    [Fact]
    public void An_empty_gate_shows_no_flight() => Loaded.Play("ring", stage =>
    {
        RingFight fight = Out((RingScene)stage.Scene, hides: true, out Fighter first, out Fighter other);
        Assert.Equal((0, 0), (other.Heart!.Of(Loss.Ran), other.Heart.Of(Loss.Leader)));
        for (int i = 0; i < 90; i++)
        {
            other.Stand(RingFight.Gate + new Vector3(3, 0, 3), 0);
            fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), -Vector3.UnitZ);
        }
        Assert.True(first.IsOut);
        Assert.Equal((0, 0, 55f), (other.Heart.Of(Loss.Ran), other.Heart.Of(Loss.Leader), other.Heart.Sum.Number));
    });

    /// <summary>Whoever is through the gate stops no spell where he was.</summary>
    [Fact]
    public void A_spell_goes_through_where_somebody_was() => Loaded.Play("ring", stage =>
    {
        RingFight fight = Out((RingScene)stage.Scene, hides: false, out Fighter first, out Fighter other);
        Vector3 beside = Vector3.UnitX * 4;
        Assert.Null(fight.Casting!.Cast(Casting.Bolt, Vector3.UnitX));
        int bore = other.Bore;
        for (int i = 0; i < 180 && other.Bore == bore; i++)
        {
            other.Stand(first.Feet + beside, 0);
            Vector3 you = first.Feet - beside;
            fight.Step(Seconds, you, you + Vector3.UnitY * 1.65f, Vector3.UnitX);
        }
        Assert.True(first.IsOut);
        Assert.True(other.Bore > bore, "It ended before it came to him.");
    });

    /// <summary>The first of two runs out through the gate, and the other sees it or doesn't.</summary>
    private static RingFight Out(RingScene scene, bool hides, out Fighter first, out Fighter other)
    {
        RingFight fight = Fight(scene, RingValues.Sword, 1, gate: true, 1);
        Slide(fight.Values, RingValues.Ring, "heart.waversFor", 0);
        First(fight);
        (first, other) = (fight.Foes[0], fight.Foes[1]);
        Vector3 post = RingScene.Pillar.Centre with { Y = 0 }, behind = post + Vector3.Normalize(post - RingFight.Gate with { Y = 0 }) * .9f;
        for (int i = 0; i < 60 * 20 && !first.IsOut; i++)
        {
            // All that he bears short of one takes his heart.
            while (first.Bore < first.Kind.Bears - 1) fight.SpellMeets(null, first, Vector3.UnitX, heavy: false);
            if (first.Bout == Bout.Fights) first.Stand(RingFight.Gate + Vector3.UnitZ * 1.5f, 0);
            other.Stand(hides ? behind : new(5, 0, 5), 0);
            fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), -Vector3.UnitZ);
        }
        Assert.True(first.IsOut);
        return fight;
    }

    /// <summary>Only people yield, and nobody comes back more than once. No slider and no file has it otherwise.</summary>
    [Fact]
    public void No_slider_has_an_animal_yield_or_anybody_come_back_twice()
    {
        Assert.DoesNotContain(RingValues.All, static dial => dial.Owner is RingValues.Rat or RingValues.Giant && dial.Name == "heart.yields");
        RingValues values = new();
        System.Text.Json.Nodes.JsonObject file = values.Write();
        (file["ring"]!["heart.returns"], file["rat"]!["heart.yields"], file["giant"]!["heart.yields"]) = (3d, 1d, 1d);
        values.Take(file);
        Assert.Equal(1, values.Lines.Returns);
        foreach (string who in (string[])[RingValues.Rat, RingValues.Giant])
        {
            Assert.True(values.Choose(who));
            Assert.Equal(0, values.Foe.Heart.Yields);
        }
    }

    /// <summary>While somebody runs, kneels, goes or is outside, a step isn't cut into more pieces than in any other fight.</summary>
    [Theory]
    [InlineData(RingValues.Sword, 1, false)]
    [InlineData(RingValues.Sword, 1, true)]
    [InlineData(RingValues.Spellsword, 0, false)]
    [InlineData(RingValues.Archer, 1, false)]
    public void Losing_heart_makes_no_more_steps(string who, int more, bool gate) => Loaded.Play("ring", stage =>
    {
        HashSet<Bout> seen = [];
        for (uint seed = 1; seed < 7; seed++)
        {
            RingFight fight = Fight((RingScene)stage.Scene, who, more, gate, seed);
            fight.Values.Switch(RingValues.Answering, true);
            You you = new(fight);
            long most = 0;
            int i = 0;
            for (; i < 60 * 60; i++)
            {
                long before = fight.Pieces;
                you.Step(Seconds);
                most = Math.Max(most, fight.Pieces - before);
                foreach (Fighter one in fight.Foes) seen.Add(one.Bout);
            }
            Assert.InRange(most, 1, 12);
            Assert.InRange(fight.Pieces / (double)i, 1, 3.5);
        }
        // A spellsword loses heart one blow before he falls, and seldom lives to leave.
        Assert.Superset(gate ? new HashSet<Bout> { Bout.Runs, Bout.Out } : who == RingValues.Spellsword ? new() { Bout.Runs, Bout.Kneels } : new HashSet<Bout> { Bout.Runs, Bout.Kneels, Bout.Leaves }, seen);
    });

    /// <summary>A spellsword loses heart while his other hand is at a bolt. He lets it go, and nothing flies from somebody who kneels.</summary>
    [Fact]
    public void Nothing_flies_from_whoever_has_yielded() => Loaded.Play("ring", stage =>
    {
        int kneels = 0;
        for (uint seed = 1; seed < 9; seed++)
        {
            RingFight fight = Fight((RingScene)stage.Scene, RingValues.Spellsword, 0, gate: false, seed);
            Slide(fight.Values, RingValues.Ring, "heart.waversFor", 0);
            Slide(fight.Values, RingValues.Spellsword, "heart.yields", 1);
            First(fight);
            Fighter he = fight.Foes[0];
            Vector3 corner = new(-9.5f, 0, -9.5f), you = corner + new Vector3(1.6f, 0, 1.6f);
            for (int i = 0; i < 1200 && !(he.SpellDoing.IsUnderWay && he.Is == DoingIs.Free); i++) Steps(stands: true);
            if (!he.SpellDoing.IsUnderWay) continue;
            Slide(fight.Values, RingValues.Spellsword, "heart.starts", 0);
            bool ends = false;
            for (int i = 0; i < 60 && !he.HasYielded; i++)
            {
                Steps(stands: true);
                ends |= !he.SpellDoing.IsUnderWay && !he.HasYielded;
            }
            // That one was out before he broke.
            if (ends || !he.HasYielded) continue;
            kneels++;
            for (int i = 0; i < 240; i++)
            {
                Assert.False(he.SpellDoing.IsUnderWay);
                Assert.Equal(0, fight.Casting!.Flying.Length);
                Steps(stands: false);
            }

            void Steps(bool stands)
            {
                if (stands) he.Stand(corner, Facing.Yaw(you - corner));
                fight.Step(Seconds, you, you + Vector3.UnitY * 1.65f, Vector3.Normalize(corner - you));
            }
        }
        Assert.True(kneels > 1, $"{kneels} knelt.");
    });

    /// <summary>Whoever yielded gets out though you stand in the gate, and a new fight begins. And whoever runs for an open gate and doesn't get there does something else after a while.</summary>
    [Fact]
    public void Nobody_is_kept_for_ever() => Loaded.Play("ring", stage =>
    {
        RingFight fight;
        // You stand in the gate and he walks round you, or something holds him near it, or far from it.
        foreach ((Vector3? held, double most) in (ReadOnlySpan<(Vector3?, double)>)[(null, 14), (new(0, 0, -7.5f), Fighter.SlipsAfter + .1), (default(Vector3), Fighter.IsOutAfter + .1)])
        {
            fight = Yielded((RingScene)stage.Scene, out _);
            Fighter yielded = fight.Foes[0];
            Vector3 inTheGate = RingFight.Gate + Vector3.UnitZ * .5f;
            double leaves = 0;
            for (int i = 0; i < 60 * 60 && yielded.Bout != Bout.Gone; i++)
            {
                if (yielded.Bout == Bout.Leaves && (leaves += Seconds) > 0 && (held ?? (leaves < .5 ? default(Vector3) : null)) is Vector3 there) yielded.Stand(there, 0);
                fight.Step(Seconds, inTheGate, inTheGate + Vector3.UnitY * 1.65f, Vector3.UnitZ);
            }
            Assert.Equal(Bout.Gone, yielded.Bout);
            Assert.InRange(leaves, held is null ? 1 : most - .3, most);
            bool begins = false;
            for (int i = 0; i < 60 * 5; i++)
            {
                fight.Step(Seconds, inTheGate, inTheGate + Vector3.UnitY * 1.65f, Vector3.UnitZ);
                begins |= fight.Happened.Exists(static one => one.What == "a new fight");
            }
            Assert.True(begins);
        }

        fight = Fight((RingScene)stage.Scene, RingValues.Sword, 0, gate: true, 1);
        Slide(fight.Values, RingValues.Sword, "heart.starts", 0);
        First(fight);
        Fighter he = fight.Foes[0];
        for (int i = 0; i < 60 * 5 && he.Bout != Bout.Runs; i++) Steps();
        Assert.Equal(Bout.Runs, he.Bout);
        for (int i = 0; i < 60 * 9; i++) Steps();
        Assert.True(he.Bout is Bout.Kneels or Bout.Fights, $"He is still at it: {he.Bout}.");

        // Somebody always holds him.
        void Steps()
        {
            he.Stand(new(4, 0, 0), he.Yaw);
            fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), -Vector3.UnitZ);
        }
    });

    /// <summary>Whoever was let go tells of it, and the next ones begin with less heart. That fades, a save keeps it, and rats don't speak.</summary>
    [Fact]
    public void Who_got_away_tells_the_next_ones() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        RingFight fight = Yielded(scene, out _);
        Assert.Equal(0, fight.Hearsay.FearAt(fight.Clock));
        for (int i = 0; i < 60 * 60 && !fight.Happened.Exists(static one => one.What == "a new fight"); i++) fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), Vector3.UnitZ);
        Assert.InRange(fight.Hearsay.FearAt(fight.Clock), 4.5f, 5);
        fight = Again(fight);
        for (int i = 0; i < 30; i++) fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), Vector3.UnitZ);
        Assert.Equal("50: what he has 55, what he has heard of you -5", fight.Foes[0].Heart!.Sum.ToString());
        // Nothing of that changes while he fights.
        Assert.Equal(0, fight.Hearsay.FearAt(fight.Clock + Hearsay.Fades));
        for (int i = 0; i < 9; i++) fight.Hearsay.Tells("one more", 5, fight.Clock);
        for (int i = 0; i < 60; i++) fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), Vector3.UnitZ);
        Assert.Equal(50, fight.Foes[0].Heart!.Sum.Number);
        // It takes no more than so much from anybody, and nothing from a rat.
        foreach ((string who, float sum) in (ReadOnlySpan<(string, float)>)[(RingValues.Axe, 45), (RingValues.Rat, 45)])
        {
            Assert.True(fight.Values.Choose(who));
            fight.Begin(new(0, 0, -2.5f), new(0, 0, 9));
            fight.Step(Seconds, new(0, 0, 9), new(0, 1.65f, 9), Vector3.UnitZ);
            Assert.Equal(sum, fight.Foes[0].Heart!.Sum.Number);
        }

        RingFight Again(RingFight one)
        {
            RingSave saved = JsonSerializer.Deserialize<RingSave>(JsonSerializer.Serialize(one.Save(), AsJson.Whole), AsJson.Whole)!;
            RingFight other = new(scene.Values, scene.Ground.Barriers, 3) { Rules = EmptyHands.Rules };
            other.Restore(saved);
            return other;
        }
    });

    /// <summary>The same fight whether it is saved after every step or not.</summary>
    [Theory]
    [InlineData(RingValues.Sword, 2, true, 5)]
    [InlineData(RingValues.Sword, 0, false, 2)]
    [InlineData(RingValues.Archer, 1, true, 3)]
    [InlineData(RingValues.Rat, 2, false, 4)]
    public void A_save_after_every_step_goes_on_exactly(string who, int more, bool gate, uint seed) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        string[] Plays(bool saves)
        {
            RingFight fight = Fight(scene, who, more, gate, seed);
            You you = new(fight);
            string[] all = new string[2400];
            for (int i = 0; i < all.Length; i++)
            {
                you.Step(Seconds);
                all[i] = fight.Everything;
                if (!saves) continue;
                RingSave saved = JsonSerializer.Deserialize<RingSave>(JsonSerializer.Serialize(fight.Save(), AsJson.Whole), AsJson.Whole)!;
                fight = new(scene.Values, scene.Ground.Barriers, seed) { Rules = EmptyHands.Rules };
                fight.Restore(saved);
                you = new(fight) { Feet = you.Feet, Way = you.Way };
            }
            return all;
        }
        string[] plain = Plays(false), loaded = Plays(true);
        for (int i = 0; i < plain.Length; i++) Assert.True(plain[i] == loaded[i], $"Step {i}:\n{plain[i]}\n{loaded[i]}");
    });

    /// <summary>In longer steps the same comes of it: who loses heart, and what he does then.</summary>
    [Fact]
    public void Hearts_go_by_moments_and_not_by_steps() => Loaded.Play("ring", stage =>
    {
        foreach (int pieces in (ReadOnlySpan<int>)[1, 2, 4])
        {
            RingFight fight = Fight((RingScene)stage.Scene, RingValues.Sword, 0, gate: false, 1);
            fight.Step(1f / 60, new(0, 0, 3), new(0, 1.65f, 3), -Vector3.UnitZ);
            fight.Foes[0].Heart!.Sees(Loss.Leader, .2f);
            fight.Foes[0].Heart!.Sees(Loss.Fell, .2f);
            fight.Foes[0].Heart!.Sees(Loss.Ran, .2f);
            Dictionary<string, double> at = [];
            for (int i = 1; i <= 240 / pieces; i++)
            {
                fight.Step(pieces / 60f, new(0, 0, 3), new(0, 1.65f, 3), -Vector3.UnitZ);
                foreach (Told one in fight.Happened) at.TryAdd(one.What, i * pieces / 60d);
            }
            Assert.InRange(at["wavers"], .19, .21 + pieces / 60d);
            Assert.InRange(at["loses heart"] - at["wavers"], .8 - pieces / 60d, .82 + pieces / 60d);
        }
    });

    /// <summary>A lone man who has yielded with the gate shut.</summary>
    private static RingFight Yielded(RingScene scene, out You you)
    {
        for (uint seed = 1; seed < 40; seed++)
        {
            RingFight fight = Fight(scene, RingValues.Sword, 0, gate: false, seed);
            you = new(fight);
            for (int i = 0; i < 3600 && fight.Foes[0].Is != DoingIs.Down; i++)
            {
                you.Step(Seconds);
                if (fight.Foes[0].HasYielded && fight.Foes[0].Bore < fight.Foes[0].Kind.Bears) return fight;
            }
        }
        throw new InvalidOperationException("Nobody yields.");
    }
}
