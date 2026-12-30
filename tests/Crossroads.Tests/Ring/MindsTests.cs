using System.Numerics;
using System.Text.Json;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using Blow = Crossroads.Ring.Blow;

namespace Crossroads.Tests.Ring;

/// <summary>Enemies who answer to what you do, behind the ring's switch (docs/minds.md).</summary>
public sealed class MindsTests
{
    private const float Seconds = 1f / 60;
    private static readonly YourBody still = default, armBack = new() { Arm = YourArm.BackHard }, armComesBack = new() { Arm = YourArm.ComesBack }, guards = new() { Guards = true };

    [Fact]
    public void To_begin_with_nobody_answers()
    {
        RingValues values = new();
        Assert.False(values.Minds);
        Assert.False(values.Reasons);
        Assert.False(values.Tactical);
        RingFight fight = Fight(values);
        for (int i = 0; i < 300; i++) Step(fight, default);
        Assert.Equal(Does.None, fight.Foes[0].Moving);
        Assert.Equal("", fight.Foes[0].OverHead);
    }

    [Fact]
    public void What_you_do_is_seen_only_after_it_has_been_so_for_long_enough()
    {
        Sight sight = new();
        for (int i = 0; i < 17; i++) Assert.False(sight.Looks(guards, Seconds, .3f));
        Assert.False(sight.Seen.Guards);
        // It was over sooner than that, so it was never seen, and the time begins anew.
        Assert.False(sight.Looks(still, Seconds, .3f));
        for (int i = 0; i < 18; i++) Assert.False(sight.Looks(guards, Seconds, .3f));
        Assert.True(sight.Looks(guards, Seconds, .3f));
        Assert.True(sight.Seen.Guards);
    }

    [Fact]
    public void An_arm_that_goes_back_is_no_older_for_a_guard_that_has_long_been_up()
    {
        Sight sight = new();
        for (int i = 0; i < 60; i++) sight.Looks(guards, Seconds, .3f);
        Assert.False(sight.Looks(armBack with { Guards = true }, Seconds, .3f));
        Assert.Equal(YourArm.Still, sight.Seen.Arm);
        Assert.InRange(sight.Until(.3f), .27f, .3f);
    }

    [Fact]
    public void Where_you_are_is_seen_as_late_as_what_you_do()
    {
        Sight sight = new();
        for (int i = 0; i < 17; i++) sight.Looks(YourPlace.FarOff | YourPlace.AtHisSide, Seconds, .3f);
        Assert.Equal(YourPlace.None, sight.At);
        // One of the two was over too soon. The other goes on.
        for (int i = 0; i < 2; i++) sight.Looks(YourPlace.AtHisSide, Seconds, .3f);
        Assert.Equal(YourPlace.AtHisSide, sight.At);
        for (int i = 0; i < 18; i++) sight.Looks(YourPlace.None, Seconds, .3f);
        Assert.Equal(YourPlace.AtHisSide, sight.At);
        sight.Looks(YourPlace.None, Seconds, .3f);
        Assert.Equal(YourPlace.None, sight.At);
    }

    [Theory]
    // Far off for a shorter time than it needs to see it, for longer, and for longer but behind it.
    [InlineData(.4f, false, false)]
    [InlineData(3, false, true)]
    [InlineData(3, true, false)]
    public void The_big_beast_runs_only_at_somebody_it_has_seen_far_off(float away, bool behind, bool runs)
    {
        RingValues values = Minds(RingValues.Giant);
        Slide(values, RingValues.Giant, "mind.chance", 0);
        Slide(values, RingValues.Giant, "turnsBetween", 10);
        RingFight fight = Fight(values);
        Fighter he = fight.Foes[0];
        // It has rested, but as you stand beside it, it only turns.
        he.Stand(he.Feet, he.Yaw + 1.9f);
        for (int i = 0; i < 180; i++) Step(fight, default);
        Assert.Equal(DoingIs.Free, he.Is);
        if (behind) he.Stand(he.Feet, Facing.Yaw(he.Feet - fight.You));
        else he.Stand(he.Feet, Facing.Yaw(fight.You - he.Feet) + 1.2f);
        float first = -1;
        for (int i = 0; i < 240; i++)
        {
            float at = i * Seconds;
            Vector3 feet = at < away ? he.Feet + new Vector3(0, 0, he.Values.Threatens + 2.5f) : he.Feet + new Vector3(0, 0, he.Values.Threatens);
            fight.Step(Seconds, feet, feet + Vector3.UnitY * 1.65f, -Vector3.UnitZ);
            if (first < 0 && he.Moving == Does.Charge) first = at;
        }
        Assert.Equal(runs, first >= 0);
        if (runs) Assert.True(first >= values.Foe.Thinks.Sees - 2 * Seconds, $"It ran after {first} s.");
    }

    [Theory]
    [InlineData(RingValues.Mage)]
    [InlineData(RingValues.Spellsword)]
    public void Nobody_raises_a_shield_against_a_spell_that_he_has_not_seen(string who) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        Assert.True(scene.Values.Choose(who));
        scene.Values.Switch(RingValues.Answering, true);
        Slide(scene.Values, who, "shieldOften", 1);
        Slide(scene.Values, who, "waits", 10);
        Slide(scene.Values, who, "turnsBetween", 10);
        Slide(scene.Values, who, "mind.sees", .2f);
        RingFight fight = new(scene.Values, scene.Ground.Barriers, 3) { Rules = EmptyHands.Rules };
        fight.Begin(new(0, 0, -8), default);
        Fighter he = fight.Foes[0];
        he.Stand(he.Feet, 0);
        Assert.Null(fight.Casting!.Cast(Casting.Fireball, -Vector3.UnitZ));
        // Three times as long as he would need, but behind his back.
        Assert.False(Goes(.6f));
        he.Stand(he.Feet, MathF.PI);
        Assert.False(Goes(.15f));
        Assert.True(Goes(.1f));

        bool Goes(float seconds)
        {
            bool raises = false;
            for (int i = 0; i < seconds / Seconds - .5f; i++)
            {
                fight.Step(Seconds, default, Vector3.UnitY * 1.65f, -Vector3.UnitZ);
                raises |= fight.Happened.Exists(static one => one.What == "raises his shield");
            }
            return raises;
        }
    });

    [Fact]
    public void A_key_that_moves_nothing_is_not_seen()
    {
        RingFight fight = Fight(Minds(RingValues.Sword), out Vector3 him);
        // Your guard can't come up while your arm is thrown aside, however long you hold the key.
        fight.Yours.TurnedAside(3);
        fight.Yours.Asks(true);
        for (int i = 0; i < 90; i++) Step(fight, him);
        Assert.Equal(YourArm.ComesBack, fight.Foes[0].SeenOfYou.Arm);
        Assert.False(fight.Foes[0].SeenOfYou.Guards);
    }

    [Fact]
    public void Behind_his_back_he_sees_nothing()
    {
        RingFight fight = Fight(Minds(RingValues.Sword), out _);
        fight.Yours.Asks(true);
        Fighter he = fight.Foes[0];
        // He would turn to you, so he is turned away again and again, for three times as long as he needs to see something.
        for (int i = 0; i < 60; i++)
        {
            he.Stand(new(0, 0, -2.2f), 0);
            Step(fight, default);
        }
        Assert.Equal((default, YourPlace.None), (he.SeenOfYou, he.SeenAt));
        for (int i = 0; i < 60; i++) Step(fight, default);
        Assert.True(he.SeenOfYou.Guards);
    }

    [Theory]
    [MemberData(nameof(ChoicesTests.Everybody), MemberType = typeof(ChoicesTests))]
    public void The_fight_never_goes_on_in_the_smallest_of_steps(string who)
    {
        RingFight fight = Fight(Minds(who), out Vector3 him, 3);
        int small = 0;
        for (int i = 0; i < 1800; i++)
        {
            if (i % 70 == 10) fight.Strike(hard: i % 140 == 10);
            Step(fight, him);
            if (fight.Foes[0].Asks < .001f) small++;
        }
        Assert.InRange(small, 0, 90);
    }

    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Mage)]
    public void An_arm_that_is_back_makes_him_guard_or_go_back(string who)
    {
        FoeValues he = Minds(who).Foe;
        Assert.True(Of(he, armBack, ByReasons.Back, ByReasons.Dart) > Of(he, still, ByReasons.Back, ByReasons.Dart));
        if (he.Kind.Guards) Assert.True(Of(he, armBack, ByReasons.Guard) > Of(he, still, ByReasons.Guard));
    }

    [Fact]
    public void Nobody_stays_behind_a_guard_that_stops_nothing()
    {
        // Fists stop hardly any blow of a sword.
        RingValues values = Minds(RingValues.Fists, tactical: true);
        int blows = 0;
        for (uint seed = 1; seed <= 5; seed++)
        {
            RingFight fight = Fight(values, seed * 2654435761);
            for (int i = 0; i < 1800; i++)
            {
                if (i % 63 == 0) fight.Strike(hard: false);
                Vector3 feet = Vector3.Normalize(fight.Foes[0].Feet with { Y = 0 }) * (fight.Foes[0].Feet.Length() - 1.8f);
                fight.Step(Seconds, feet, feet + Vector3.UnitY * 1.65f, Vector3.Normalize(fight.Foes[0].Middle - feet - Vector3.UnitY * 1.65f));
                if (fight.Happened.Exists(static one => one.What == "draws back")) blows++;
            }
        }
        // Two and a half minutes.
        Assert.True(blows > 10, $"He struck {blows} times.");
    }

    [Fact]
    public void Your_arm_means_nothing_to_the_big_beast()
    {
        FoeValues he = Minds(RingValues.Giant).Foe;
        foreach (Act act in ByReasons.For(he.Kind)!) Assert.Equal(act.Weighs(Now(he, still)).Number, act.Weighs(Now(he, armBack)).Number);
    }

    [Fact]
    public void The_big_beast_runs_at_you_from_afar()
    {
        RingFight fight = Fight(Minds(RingValues.Giant), out _, 5);
        Fighter he = fight.Foes[0];
        for (int i = 0; i < 600 && he.Is != DoingIs.Recovery; i++) Step(fight, default);
        // You go while it recovers from its blow, as one would.
        Vector3 far = new(0, 0, 6);
        bool ran = false;
        for (int i = 0; i < 300; i++)
        {
            fight.Step(Seconds, far, far + Vector3.UnitY * 1.65f, -Vector3.UnitZ);
            ran |= he.Moving == Does.Charge;
        }
        Assert.True(ran);
    }

    [Fact]
    public void The_rat_is_fooled_twice_at_most_and_then_it_bites()
    {
        FoeValues he = Minds(RingValues.Rat).Foe;
        Assert.True(Dart(0) > Bite());
        Assert.True(Dart(2) < Bite());
        Assert.True(Dart(3) < Dart(1));

        float Dart(int fooled) => ByReasons.For(he.Kind)!.First(act => act.Name == ByReasons.Dart).Weighs(Now(he, armBack) with { Fooled = fooled }).Number;
        float Bite() => ByReasons.For(he.Kind)!.First(act => act.Blow == Blow.Bite).Weighs(Now(he, armBack)).Number;
    }

    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Mage)]
    [InlineData(RingValues.Giant)]
    public void While_your_arm_comes_back_every_blow_is_worth_more(string who)
    {
        FoeValues he = Minds(who).Foe;
        foreach (Act act in ByReasons.For(he.Kind)!.Where(static act => act.Blow is not null || act.Spell is not null))
            Assert.True(act.Weighs(Now(he, armComesBack)).Number > act.Weighs(Now(he, still)).Number, act.Name);
    }

    [Fact]
    public void The_beam_comes_against_a_guard_and_only_if_you_could_walk_out_of_it()
    {
        FoeValues he = Minds(RingValues.Mage).Foe;
        Act beam = ByReasons.For(he.Kind)!.First(static act => act.Spell == Casting.Beam);
        Assert.True(beam.Weighs(Now(he, guards)).Number > beam.Weighs(Now(he, still)).Number);
        Assert.False(beam.Weighs(Now(he, guards) with { At = YourPlace.None }).IsPossible);
    }

    [Theory]
    [InlineData(.3f, 0)]
    [InlineData(3, 1)]
    public void Whoever_steps_aside_in_time_is_not_hit_by_the_beam(float after, int hits) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(RingValues.Mage);
        scene.Values.Switch(RingValues.Answering, true);
        RingFight fight = new(scene.Values, scene.Ground.Barriers, 7) { Rules = EmptyHands.Rules };
        fight.Begin(new(0, 0, -3), default);
        fight.Yours.Asks(true);
        Fighter he = fight.Foes[0];
        Vector3 feet = default;
        float since = -1;
        int before = 0;
        for (int i = 0; i < 3600 && (since < 0 || he.Spell is not null); i++)
        {
            Vector3 to = Vector3.Normalize((he.Feet - feet) with { Y = 0 });
            const float Pace = 3.5f * Seconds;
            if (since < 0) feet += to * Math.Clamp(Vector3.Distance(he.Feet, feet) - 3, -Pace, Pace);
            else if ((since += Seconds) > after) feet += new Vector3(-to.Z, 0, to.X) * Pace;
            Vector3 eyes = feet + Vector3.UnitY * 1.65f;
            fight.Step(Seconds, feet, eyes, Vector3.Normalize(he.Middle - eyes));
            if (since < 0 && he.Spell?.Name == Casting.Beam) (since, before) = (0, fight.Struck);
        }
        Assert.True(since > 0);
        Assert.Equal(hits, fight.Struck - before);
    });

    [Fact]
    public void Whoever_waits_for_a_moment_strikes_all_the_same_after_a_while()
    {
        FoeValues he = Minds(RingValues.Sword).Foe;
        Act watch = ByReasons.For(he.Kind)!.First(static act => act.Name == ByReasons.Watch), thrust = ByReasons.For(he.Kind)!.First(static act => act.Blow == Blow.Thrust);
        Faced now = Now(he, still) with { Patient = true };
        Assert.True(watch.Weighs(now).Number > thrust.Weighs(now).Number);
        Assert.True(watch.Weighs(now with { Late = 2 }).Number < thrust.Weighs(now with { Late = 2 }).Number);
        Assert.True(watch.Weighs(now with { You = armComesBack }).Number < thrust.Weighs(now with { You = armComesBack }).Number);
    }

    [Fact]
    public void The_tactical_way_sees_sooner_and_keeps_the_kinds_apart()
    {
        RingValues rat = Minds(RingValues.Rat), giant = Minds(RingValues.Giant);
        float before = rat.Foe.Thinks.Sees;
        rat.Switch(RingValues.InATacticalWay, true);
        giant.Switch(RingValues.InATacticalWay, true);
        Assert.True(rat.Foe.Thinks.Sees < before);
        Assert.True(rat.Foe.Thinks.Sees < giant.Foe.Thinks.Sees);
        Assert.True(rat.Foe.Thinks.Chance < new RingValues().Foe.Thinks.Chance);
    }

    [Theory]
    [InlineData(RingValues.Sword, false)]
    [InlineData(RingValues.Sword, true)]
    [InlineData(RingValues.Giant, false)]
    [InlineData(RingValues.Giant, true)]
    public void A_guard_that_is_up_makes_nothing_certain(string who, bool tactical)
    {
        Dictionary<string, int> did = [];
        for (uint seed = 1; seed <= 40; seed++)
        {
            RingFight fight = Fight(Minds(who, tactical), out Vector3 him, seed * 2654435761);
            Fighter foe = fight.Foes[0];
            for (int i = 0; i < 1200; i++)
            {
                if (i % 90 == 0) fight.Yours.Asks(false);
                if (i % 90 == 6) fight.Yours.Asks(true);
                Step(fight, him);
                if (foe.SeenOfYou.Guards && fight.Happened.Exists(static one => one.What == "draws back")) Count($"{foe.UnderWay?.Blow}");
            }
        }
        int all = did.Values.Sum();
        Assert.True(all > 80, $"{all}");
        Assert.True(did.Count >= 2 && did.Values.Max() < all * .8f, string.Join(", ", did));

        void Count(string what) => did[what] = did.GetValueOrDefault(what) + 1;
    }

    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Axe)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Giant)]
    public void A_save_changes_nobodys_mind(string who)
    {
        RingFight straight = Fight(Minds(who), out Vector3 him, 77);
        for (int i = 0; i < 1500; i++)
        {
            Do(straight, i);
            Step(straight, him);
            if (i % 211 != 0) continue;
            RingFight loaded = new(new RingValues(), null);
            loaded.Restore(JsonSerializer.Deserialize<RingSave>(JsonSerializer.Serialize(straight.Save(), AsJson.Whole), AsJson.Whole)!);
            for (int next = i + 1; next < i + 200; next++)
            {
                Do(straight, next);
                Do(loaded, next);
                Step(straight, him);
                Step(loaded, him);
            }
            Assert.Equal(straight.Everything, loaded.Everything);
            i += 199;
        }

        static void Do(RingFight fight, int i)
        {
            if (i % 130 == 20) fight.Strike(hard: i % 260 == 20);
            if (i % 130 == 80) fight.Yours.Asks(true);
            if (i % 130 == 120) fight.Yours.Asks(false);
        }
    }

    /// <summary>Looking at you and choosing leaves nothing behind for the garbage collector, in front of you or behind you, as long as nobody begins anything.</summary>
    [Theory]
    [InlineData(RingValues.Sword, false)]
    [InlineData(RingValues.Sword, true)]
    [InlineData(RingValues.Rat, true)]
    [InlineData(RingValues.Giant, true)]
    public void Thinking_makes_no_garbage(string who, bool behind) => Memory.None(() =>
    {
        // Whoever waits for a good moment asks again and again whether he may.
        RingFight fight = Fight(Minds(who, tactical: true));
        Fighter he = fight.Foes[0];
        (long left, int quiet) = (0, 0);
        for (int i = 0; i < 60 * 60; i++)
        {
            bool still = he.Is == DoingIs.Free;
            Vector3 to = Vector3.Normalize(he.Feet with { Y = 0 });
            long before = GC.GetAllocatedBytesForCurrentThread();
            fight.Step(Seconds, default, Vector3.UnitY * 1.65f, behind ? -to : to);
            long took = GC.GetAllocatedBytesForCurrentThread() - before;
            // The first twenty seconds have all of it in them once.
            if (i < 1200 || !still || he.Is != DoingIs.Free) continue;
            quiet++;
            left += took;
        }
        Assert.True(quiet > 300, $"Only {quiet} steps in which he began nothing.");
        return left;
    });

    [Fact]
    public void His_reasons_stand_over_his_head_once_they_are_switched_on()
    {
        RingValues values = Minds(RingValues.Sword);
        RingFight fight = Fight(values, out Vector3 him);
        for (int i = 0; i < 60; i++) Step(fight, him);
        Assert.Equal("", fight.Foes[0].OverHead);
        values.Switch(RingValues.OverHeads, true);
        fight.Yours.Asks(true);
        for (int i = 0; i < 60; i++) Step(fight, him);
        Assert.Contains("\n", fight.Foes[0].OverHead);
    }

    private static void Slide(RingValues values, string owner, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static float Of(FoeValues he, YourBody you, params string[] names) => ByReasons.For(he.Kind)!.First(act => names.Contains(act.Name)).Weighs(Now(he, you) with { At = YourPlace.AtHand }).Number;

    // In reach, in front of him, and he may strike at once.
    private static Faced Now(FoeValues he, YourBody you) => new(he, you, YourPlace.WayOut | YourPlace.WellAway, null, 0, false, false, null, 0, 0, 0, false, true, true, true);

    private static RingValues Minds(string who, bool tactical = false)
    {
        RingValues values = new();
        Assert.True(values.Choose(who));
        values.Switch(RingValues.Answering, true);
        values.Switch(RingValues.InATacticalWay, tactical);
        return values;
    }

    private static RingFight Fight(RingValues values, uint seed = 1) => Fight(values, out _, seed);

    private static RingFight Fight(RingValues values, out Vector3 him, uint seed = 1)
    {
        RingFight fight = new(values, null, seed);
        fight.Begin(him = new(0, 0, -values.Foe.Threatens), default);
        return fight;
    }

    private static void Step(RingFight fight, Vector3 _) => fight.Step(Seconds, default, Vector3.UnitY * 1.65f, Vector3.Normalize(fight.Foes[0].Middle - Vector3.UnitY * 1.65f));
}
