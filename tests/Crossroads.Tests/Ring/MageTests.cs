using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using Fighter = Crossroads.Ring.Fighter;

namespace Crossroads.Tests.Ring;

/// <summary>A mage in the ring, and your own two spells: the rules alone, whatever any of it looks like.</summary>
public sealed class MageTests
{
    private const float Step = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;

    /// <summary>Left alone he casts again and again, and hits whoever stands still with both.</summary>
    [Fact]
    public void He_casts_at_whoever_stands_still() => Fight(RingValues.Mage, (fight, values) =>
    {
        Goes(fight, 30);
        Assert.InRange(fight.Struck, 6, 20);
        Assert.Equal((0, 0), (fight.Missed, fight.Casting!.Broken));
        Assert.InRange(Vector3.Distance(fight.You, fight.Foes[0].Feet), 6, 8);
    });

    /// <summary>A light blow of yours doesn't take his spell from him, unless the slider says so. A heavy one does, unless he stands too firmly.</summary>
    [Theory]
    [InlineData(false, 0, 1, false)]
    [InlineData(false, 1, 1, true)]
    [InlineData(true, 0, 1, true)]
    [InlineData(true, 0, 3.5f, false)]
    public void What_takes_his_spell(bool hard, float flinchStops, float weight, bool breaks) => Fight(RingValues.Mage, (fight, values) =>
    {
        Slide(values, RingValues.Mage, "threatens", 3);
        Slide(values, RingValues.Mage, "longOften", 1);
        Slide(values, RingValues.Mage, "flinchStops", flinchStops);
        Slide(values, RingValues.Mage, "weight", weight);
        fight.Begin(new(0, 0, -3), default);
        Fighter mage = fight.Foes[0];
        for (int i = 0; i < 600 && !mage.Doing.IsUnderWay; i++) Goes(fight, Step);
        Assert.Equal(DoingIs.Warning, mage.Is);
        // You go up to him and strike.
        Vector3 to = mage.Feet + new Vector3(0, 0, 1.4f);
        Goes(fight, Step, to);
        Assert.True(fight.Strike(hard));
        Goes(fight, .6f, to);
        Assert.Equal((1, breaks ? 1 : 0), (fight.YouStruck, fight.Casting!.Broken));
        Assert.Equal(breaks, !mage.Doing.IsUnderWay);
        Assert.EndsWith(breaks ? "and loses his spell." : "goes on with his spell.", fight.YourCame);
    });

    /// <summary>He falls from as many hits as his kind bears, lies there, gets up and casts again.</summary>
    [Fact]
    public void He_falls_and_gets_up_again() => Fight(RingValues.Mage, (fight, values) =>
    {
        Slide(values, RingValues.Mage, "threatens", 3);
        fight.Begin(new(0, 0, -3), default);
        Fighter mage = fight.Foes[0];
        for (int i = 0; i < 1800 && mage.Stands; i++)
        {
            fight.Strike(hard: true);
            Goes(fight, Step, mage.Feet + new Vector3(0, 0, 1.4f));
        }
        Assert.Equal(DoingIs.Down, mage.Is);
        int struck = fight.Struck;
        Goes(fight, 2.5f);
        Assert.False(mage.Stands);
        Goes(fight, 12);
        Assert.True(mage.Stands && fight.Struck > struck);
    });

    /// <summary>You can step out of the way of a fireball once he has settled where it goes, and no further than it bursts you can't.</summary>
    [Fact]
    public void One_can_get_away_from_it() => Fight(RingValues.Mage, (fight, values) =>
    {
        Slide(values, RingValues.Mage, "longOften", 1);
        Fighter mage = fight.Foes[0];
        for (int i = 0; i < 600 && mage.Is != DoingIs.Committed; i++) Goes(fight, Step);
        Assert.Equal(DoingIs.Committed, mage.Is);
        // Past you it flies on to the wall, and only there has it missed.
        for (int i = 0; i < 120; i++) Goes(fight, Step, fight.You with { X = MathF.Min(5, fight.You.X + 3.5f * Step) });
        Assert.Equal((0, 1), (fight.Struck, fight.Missed));
    });

    // Yours.

    [Theory]
    [InlineData(Casting.Bolt)]
    [InlineData(Casting.Fireball)]
    public void Your_spells_meet_him(string spell) => Fight(RingValues.Sword, (fight, values) =>
    {
        // With one-thing-at-a-time on, neither a bolt nor a fireball overlaps a swing.
        Slide(values, RingValues.Ring, "twoHands", 0);
        Fighter he = fight.Foes[0];
        fight.Begin(new(0, 0, -5), default);
        he = fight.Foes[0];
        Assert.Null(fight.Casting!.Cast(spell, North));
        Assert.Equal("You are still at your last spell.", fight.Casting.Cast(spell, North));
        // Whoever casts has no hand for a blow.
        Assert.False(fight.Strike(false));
        Goes(fight, 3);
        Assert.Equal((1, spell == Casting.Fireball ? 2 : 1), (fight.YouStruck, he.Bore));
        Goes(fight, 1);
        Assert.True(fight.Strike(false));
        Assert.Equal("You are still at your blow.", fight.Casting.Cast(spell, North));
    }, waits: 60);

    /// <summary>Held ready it costs nothing to put away, and your guard does that for you.</summary>
    [Fact]
    public void Yours_can_be_held_and_your_guard_comes_before_it() => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, RingValues.Ring, "twoHands", 0);
        // He is far enough off that he isn't at you before this is over.
        fight.Begin(new(0, 0, -9), default);
        Casting casting = fight.Casting!;
        Assert.Null(casting.Cast(Casting.Fireball, North, holds: true));
        Goes(fight, 1.7f);
        Assert.Equal((Casting.Fireball, 0), (casting.Yours.Ready?.Name, fight.YouStruck));
        fight.Yours.Asks(down: true);
        Assert.False(casting.Busy);
        Goes(fight, .5f);
        Assert.True(fight.Yours.Counts);
        Assert.Equal("Your guard is up.", casting.Cast(Casting.Bolt, North));
        fight.Yours.Asks(down: false);
        Goes(fight, .5f);
        fight.Begin(new(0, 0, -9), default);
        casting = fight.Casting!;
        Assert.Null(casting.Cast(Casting.Fireball, North, holds: true));
        Goes(fight, 1.7f);
        Assert.True(casting.LetsGo());
        Goes(fight, 1.5f);
        Assert.Equal(1, fight.YouStruck);
    }, waits: 60);

    /// <summary>A blow from above takes your spell from you, and one from the side doesn't.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void What_takes_yours(bool above, bool breaks) => Fight(RingValues.Sword, (made, values) =>
    {
        RingFight fight = new(values, made.Barriers) { Only = above ? Crossroads.Ring.Blow.Above : Crossroads.Ring.Blow.FromRight };
        fight.Begin(new(0, 0, -1.8f), default);
        for (int i = 0; i < 1200 && !fight.Foes[0].Doing.IsUnderWay; i++) Goes(fight, Step);
        Assert.Null(fight.Casting!.Cast(Casting.Fireball, Vector3.UnitZ));
        for (int i = 0; i < 90 && fight.Struck == 0; i++) Goes(fight, Step);
        Assert.Equal((1, breaks ? 1 : 0), (fight.Struck, fight.Casting.YoursBroken));
        Assert.Equal(!breaks, fight.Casting.Yours.IsUnderWay);
    });

    /// <summary>Beside a swordsman the mage waits for his turn, and no spell of his comes within a moment of a blow.</summary>
    [Fact]
    public void His_spells_and_the_blows_of_others_take_turns() => Fight(RingValues.Sword, (fight, values) =>
    {
        Assert.True(values.JoinedBy(RingValues.Mage) && values.Joined(RingValues.InFront));
        fight.Begin(new(0, 0, -2.4f), default);
        List<(double At, int By)> hits = [];
        for (int i = 0; i < 90 * 60; i++)
        {
            Goes(fight, Step);
            foreach (Told told in fight.Happened) if (told.What is "hit" or "his spell hits") hits.Add((fight.Clock, told.Foe));
        }
        Assert.All((int[])[1, 2], by => Assert.True(hits.Count(hit => hit.By == by) > 8, string.Join(' ', hits)));
        double nearest = hits.Zip(hits.Skip(1), static (one, next) => next.At - one.At).Min();
        Assert.True(nearest > values.Pressure.Apart - .06, $"Two came {nearest:0.00} s apart.");
    });

    /// <summary>What came of the last blow is told while he who struck it is there, and not of the one chosen after him.</summary>
    [Theory]
    [InlineData(RingValues.Mage)]
    [InlineData(RingValues.Axe)]
    public void Another_enemy_is_not_told_the_last_blow_of_the_one_before(string next) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        Assert.True(scene.Values.Choose(RingValues.Sword));
        for (int i = 0; i < 60 * 60 && scene.Fight.Last is not { Came: not Came.UnderWay }; i++) scene.Step(Step, new(0, 0, 0));
        string last = scene.Fight.Last!.Lines;
        Assert.Contains(last, scene.Notice(static (_, after) => after));
        Assert.True(scene.Values.Choose(next));
        // He first finishes what he is at.
        for (int i = 0; i < 10 * 60 && scene.Fight.Foes[0].Kind == Kind.All[RingValues.Sword]; i++) scene.Step(Step, new(0, 0, 0));
        Assert.DoesNotContain(scene.Fight.Last!.Lines, scene.Notice(static (_, after) => after));
    });

    /// <summary>The same fight goes the same way, and without a mage or a spell nothing of this is there.</summary>
    [Fact]
    public void It_goes_the_same_way_each_time() => Fight(RingValues.Mage, (fight, values) =>
    {
        string one = Run(), other = Run();
        Assert.Equal(one, other);
        string Run()
        {
            RingFight again = new(values, fight.Barriers, 7);
            again.Begin(new(0, 0, -7), default);
            Goes(again, 20);
            return again.Everything;
        }
    });

    /// <summary>The panel can make a mage of him and take it back at any moment, also in the middle of a spell or a blow, and with a bolt in the air.</summary>
    [Fact]
    public void He_can_become_a_mage_and_stop_being_one_at_any_moment() => Fight(RingValues.Sword, (fight, values) =>
    {
        (int mage, int sword) = (0, 0);
        for (int i = 0; i < 40; i++)
        {
            bool casts = i % 2 == 0;
            Assert.True(values.Choose(casts ? RingValues.Mage : RingValues.Sword));
            for (int j = 0; j < 100 + 37 * i; j++)
            {
                Goes(fight, Step);
                foreach (Told told in fight.Happened)
                {
                    if (told.What == "his spell hits") mage++;
                    if (told.What == "hit") sword++;
                }
            }
            Assert.Equal(casts, fight.Foes[0].IsMage);
        }
        Assert.True(mage > 20 && sword > 20, $"{mage} spells and {sword} blows");
    });

    /// <summary>Whoever is chosen to be a mage while he is at a blow becomes one when it is over, also when that is within a step.</summary>
    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Archer)]
    public void He_becomes_a_mage_when_his_blow_is_over(string from) => Fight(from, (made, values) =>
    {
        int during = 0;
        for (int moment = 90; moment < 240; moment += 3)
        {
            Assert.True(values.Choose(from));
            RingFight fight = new(values, made.Barriers, 7);
            fight.Begin(new(0, 0, -values.Foe.Threatens), default);
            for (int i = 0; i < moment; i++) Goes(fight, Step);
            if (fight.Foes[0].UnderWay is not null) during++;
            Assert.True(values.Choose(RingValues.Mage));
            Goes(fight, 2.5f);
            Assert.True(fight.Foes[0].IsMage);
        }
        Assert.True(during > 10, $"{during} times he was at a blow");
    });

    /// <summary>He also becomes one when your blow from above or your fireball takes his from him, and casts after it.</summary>
    [Theory]
    [InlineData(false, 60)]
    [InlineData(true, 0)]
    public void He_becomes_a_mage_when_you_break_his_blow_off(bool withASpell, int from) => Fight(RingValues.Sword, (made, values) =>
    {
        int broken = 0;
        // A fireball takes longer to reach him than his blow lasts, so it leaves before that begins.
        for (int moment = from; moment < from + 80; moment += 2)
        {
            Assert.True(values.Choose(RingValues.Sword));
            RingFight fight = new(values, made.Barriers, 7);
            fight.Begin(new(0, 0, -1.6f), default);
            for (int i = 0; i < moment; i++) Goes(fight, Step);
            if (withASpell) fight.Casting!.Cast(Casting.Fireball, North);
            else fight.Strike(hard: true);
            bool breaks = false;
            for (int i = 0; i < 180; i++)
            {
                Fighter he = fight.Foes[0];
                bool was = he.UnderWay is { Came: Came.UnderWay };
                if (was) Assert.True(values.Choose(RingValues.Mage));
                Goes(fight, Step);
                breaks |= was && he.Last is { Came: Came.BrokenOff };
            }
            if (!breaks) continue;
            broken++;
            Assert.True(fight.Foes[0].IsMage);
            for (int i = 0; i < 600 && fight.Foes[0].Spell is null; i++) Goes(fight, Step);
            Assert.NotNull(fight.Foes[0].Spell);
        }
        Assert.True(broken > 5, $"{broken} blows broken off");
    });

    /// <summary>Your fireball fells a mage in the middle of his spell, and he gets up from that too.</summary>
    [Fact]
    public void Your_spells_fell_a_mage() => Fight(RingValues.Mage, (fight, values) =>
    {
        Fighter mage = fight.Foes[0];
        for (int i = 0; i < 3600 && mage.Stands; i++)
        {
            if (!fight.Casting!.Busy) fight.Casting.Cast(Casting.Fireball, Vector3.Normalize(mage.Middle - (fight.You + Vector3.UnitY * 1.6f)));
            Goes(fight, Step);
        }
        Assert.Equal(DoingIs.Down, mage.Is);
        Goes(fight, 4);
        Assert.True(mage.Stands);
    });

    /// <summary>Your two spells lie on the number keys, and a third holds one ready.</summary>
    [Fact]
    public void Yours_are_actions_on_the_number_keys() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        Assert.Equal(["cast bolt", "cast fireball", "ready fireball"], new[] { Crossroads.Scenes.Keys.CastBolt, Crossroads.Scenes.Keys.CastFireball, Crossroads.Scenes.Keys.ReadyFireball }.Select(action => scene.Keys.Single(key => key.Action == action).Stands!.Asks.First().ToString()));
        Assert.Null(stage.Ask(new("ready", Casting.Fireball)));
        Assert.True(scene.Fight.CastsNow);
        Assert.Equal("You are at a spell.", stage.Ask(new("strike"))?.Why);
        Assert.Equal("You are still at your last spell.", stage.Ask(new("cast", Casting.Bolt))?.Why);
    });

    /// <summary>He has no blows at all, and the scene, its panel, its notice and what is saved of it can do with that, whichever of them he is.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_scene_can_do_with_somebody_without_blows(int number) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        Assert.True(scene.Values.Choose(number == 1 ? RingValues.Mage : RingValues.Sword));
        if (number > 1) Assert.True(scene.Values.JoinedBy(number == 2 ? RingValues.Mage : RingValues.Sword) && scene.Values.Joined(RingValues.InFront));
        if (number == 3) Assert.True(scene.Values.ThirdBy(RingValues.Mage) && scene.Values.Thirds(RingValues.Behind));
        scene.Look(North);
        HashSet<string> says = [];
        for (int i = 0; i < 40 * 60; i++)
        {
            if (i % 200 == 0) stage.Ask(new("cast", Casting.Spells[i / 200 % 2]));
            scene.Step(Step, new(0, 0, 0));
            says.UnionWith(scene.Fight.Happened.Select(static told => told.What));
            if (i % 5 != 0) continue;
            scene.Publish();
            Assert.Contains("hit you", scene.Notice(static (_, after) => after));
            Assert.NotEmpty(scene.Panel);
        }
        Assert.Contains("his spell hits", says);
        Assert.True(scene.Fight.Foes[number - 1].IsMage);
        Assert.Contains(RingValues.Mage, scene.Values.Write().ToJsonString());
    });

    /// <summary>The same fight twice, and only one of them is drawn. Nothing in it is a bit sooner, nearer or elsewhere for that.</summary>
    [Fact]
    public void The_fight_is_the_same_whether_it_is_drawn_or_not()
    {
        List<string> drawn = Goes(true), alone = Goes(false);
        Assert.Contains(drawn, static said => said.Contains("Warning fireball"));
        Assert.Equal(alone, drawn);

        static List<string> Goes(bool draws)
        {
            List<string> says = [];
            Loaded.Play("ring", stage =>
            {
                RingScene scene = Alone(stage);
                Fighter mage = scene.Fight.Foes[0];
                for (int i = 0; i < 60 * 30; i++)
                {
                    if (i % 400 == 200) stage.Ask(new("cast", Casting.Spells[i / 400 % 2]));
                    if (i > 1200 && i % 45 == 0) scene.Fight.Strike(hard: true);
                    scene.Step(Step, Vector3.Zero);
                    if (draws) scene.Publish();
                    says.Add($"{mage.Is} {mage.Spell?.Name} {mage.Into:R} {mage.Feet} {mage.Yaw:R} {scene.Fight.Struck} {scene.Fight.Missed} {scene.Fight.Casting?.Flying.Length}");
                }
            });
            return says;
        }
    }

    /// <summary>His spell grows in his hand until it leaves, and is over with whatever breaks it.</summary>
    [Fact]
    public void His_spell_is_in_his_hand_for_as_long_as_he_is_at_it() => Fight(RingValues.Mage, (fight, values) =>
    {
        Fighter mage = fight.Foes[0];
        float before = 0;
        int left = 0;
        for (int i = 0; i < 60 * 20; i++)
        {
            Goes(fight, Step);
            Assert.Equal(mage.Is is DoingIs.Warning or DoingIs.Committed, mage.Spell is not null);
            if (mage.Spell is { } spell)
            {
                Assert.True(before == 0 || spell.Share >= before);
                before = spell.Share;
            }
            else if (before > 0)
            {
                Assert.InRange(before, .9f, 1);
                (before, left) = (0, left + 1);
            }
        }
        Assert.InRange(left, 4, 14);
    });

    /// <summary>Where a spell ended there is something to be seen for a moment: a pale spark for the bolt, and as much fire as it reached for the fireball.</summary>
    [Fact]
    public void Something_is_seen_where_a_spell_ends() => Fight(RingValues.Mage, (fight, values) =>
    {
        HashSet<(float Reach, bool Cold)> seen = [];
        int most = 0;
        for (int i = 0; i < 60 * 30; i++)
        {
            Goes(fight, Step);
            most = Math.Max(most, fight.Casting?.Flashes.Count ?? 0);
            foreach (Flash flash in fight.Casting?.Flashes ?? [])
            {
                Assert.InRange(fight.Casting!.Over(flash), 0, 1.01f);
                seen.Add((flash.Reach, flash.Cold));
            }
        }
        Assert.Equal(new HashSet<(float, bool)> { (.8f, true), (2, false) }, seen);
        Assert.InRange(most, 1, 3);
    });

    /// <summary>
    /// You can't jump while a spell is under way, but with one that you hold ready you can. The long one has you walk until it has left, which only slows whoever runs:
    /// with Dagger's eyes you walk anyway.
    /// </summary>
    [Theory]
    [InlineData(Casting.Bolt, "wandering", 1)]
    [InlineData(Casting.Fireball, "wandering", .5f)]
    [InlineData(Casting.Fireball, "dagger", 1)]
    public void You_walk_and_dont_jump_while_you_cast(string spell, string eyes, float pace) => Loaded.Play("ring", stage =>
    {
        RingScene scene = Alone(stage);
        Assert.True(scene.Values.Look(eyes));
        Assert.Equal((null, 1f), (scene.CantJump, scene.Pace));
        Assert.Null(stage.Ask(new("ready", spell)));
        for (int i = 0; i < 120 && scene.Fight.Spells!.Yours.Ready is null; i++)
        {
            Assert.Equal(("You can't jump while you cast.", pace), (scene.CantJump, scene.Pace));
            scene.Step(Step, Vector3.Zero);
        }
        Assert.True(scene.Fight.CastsNow);
        Assert.Equal((null, 1f), (scene.CantJump, scene.Pace));
        Assert.True(scene.Fight.Spells!.PutsAway());
        Assert.Null(stage.Ask(new("cast", spell)));
        Assert.Equal("You can't jump while you cast.", stage.Ask(new("jump"))?.Why);
        Assert.Equal(pace, scene.Pace);
        for (int i = 0; i < 60 * 3; i++) scene.Step(Step, Vector3.Zero);
        Assert.Equal((null, 1f), (scene.CantJump, scene.Pace));
    });

    /// <summary>Drawing him, what flies and your own hand leaves nothing behind for the garbage collector.</summary>
    [Fact]
    public void Drawing_spells_makes_no_garbage() => Memory.None(() =>
    {
        long left = 0;
        Loaded.Play("ring", stage =>
        {
            RingScene scene = Alone(stage);
            for (int i = 0; i < 60 * 40; i++)
            {
                if (i % 150 == 0) stage.Ask(new("cast", Casting.Spells[i / 150 % 2]));
                scene.Step(Step, Vector3.Zero);
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.Publish();
                // The first twenty seconds have all of it in them once.
                if (i >= 1200) left += GC.GetAllocatedBytesForCurrentThread() - before;
            }
        });
        return left;
    });

    /// <summary>Your hand is where Motion Studio's motions have it: the bolt's from its beginning to its end, and that of a spell held ready for as long as you hold it.</summary>
    [Fact]
    public void Your_hand_goes_by_the_motions() => Loaded.Play("ring", stage =>
    {
        RingScene scene = Alone(stage);
        // His bolts are light and take no spell from you.
        foreach (string name in (string[])["longOften", "beamOften"]) Slide(scene.Values, RingValues.Mage, name, 0);
        Vector3 Of(Move move, float into) => scene.Bodies.Loosely("enemy-mage", move, into, default, 1, 1).Hand * new Vector3(-1, 1, 1);
        Vector3? Yours(double now = 0) => SpellLook.HandOf(scene.Bodies, scene.Fight.Spells!, now)?.Hand;
        void Same(Vector3 motion, Vector3? hand) => Assert.InRange(Vector3.Distance(motion, hand!.Value), 0, .0005f);

        Assert.Null(Yours());
        Assert.Null(stage.Ask(new("cast", Casting.Bolt)));
        Doing yours = scene.Fight.Spells!.Yours;
        int before = 0, after = 0;
        for (; yours.IsUnderWay; before++, scene.Step(Step, Vector3.Zero)) Same(Of(Move.Bolt, Fighting.Part(0, yours.Into / yours.Attack!.WindUp)), Yours());
        for (; yours.Attack is not null; after++, scene.Step(Step, Vector3.Zero)) Same(Of(Move.Bolt, Fighting.Part(2, yours.Over)), Yours());
        Assert.True(before > 20 && after > 15, $"{before} steps before it left and {after} after");
        Assert.Null(Yours());

        // Ready it stays so, whatever else goes on, until it is let go or put away.
        foreach (bool lets in (bool[])[true, false])
        {
            Assert.Null(stage.Ask(new("ready", Casting.Fireball)));
            for (int i = 0; i < 120 && yours.Ready is null; i++) scene.Step(Step, Vector3.Zero);
            for (int i = 0; i < 30; i++, scene.Step(Step, Vector3.Zero)) Same(Of(Move.HoldsSpell, i / 60f / 2.4f), Yours(i / 60f));
            if (!lets)
            {
                Assert.True(scene.Fight.Spells.PutsAway());
                Assert.Null(Yours());
                continue;
            }
            Assert.Null(stage.Ask(new("cast", Casting.Fireball)));
            Vector3 last = Yours()!.Value;
            for (; yours.Attack is not null || yours.Ready is not null; scene.Step(Step, Vector3.Zero))
            {
                Vector3 hand = Yours()!.Value;
                // It never jumps from one motion to the other.
                Assert.InRange(Vector3.Distance(last, hand), 0, .2f);
                last = hand;
            }
        }
    });

    /// <summary>While one of them is at a long spell the other waits for his turn, asks for it again and again, and leaves nothing behind for that.</summary>
    [Theory]
    [InlineData(RingValues.InFront)]
    [InlineData(RingValues.Behind)]
    public void Waiting_for_a_turn_makes_no_garbage(string place) => Memory.None(() =>
    {
        long left = 0;
        Loaded.Play("ring", stage =>
        {
            RingScene scene = (RingScene)stage.Scene;
            scene.Values.Reset();
            Assert.True(scene.Values.Choose(RingValues.Mage) && scene.Values.JoinedBy(RingValues.Mage) && scene.Values.Joined(place));
            Slide(scene.Values, RingValues.Ring, "atOnce", 1);
            Slide(scene.Values, RingValues.Mage, "beamOften", 0);
            scene.Look(North);
            scene.Step(Step, Vector3.Zero);
            int waited = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                (Fighter one, Fighter two) = (scene.Fight.Foes[0], scene.Fight.Foes[1]);
                bool waits = one.Spell is not null && two.Threat.WantsTurn || two.Spell is not null && one.Threat.WantsTurn;
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.Fight.Step(Step, Vector3.Zero, Vector3.UnitY * 1.6f, North);
                long took = GC.GetAllocatedBytesForCurrentThread() - before;
                bool still = one.Spell is not null && two.Threat.WantsTurn || two.Spell is not null && one.Threat.WantsTurn;
                // The first twenty seconds have all of it in them once.
                if (i < 1200 || !waits || !still) continue;
                waited++;
                left += took;
            }
            Assert.True(waited > 100, $"Only {waited} steps of waiting.");
        });
        return left;
    });

    private static RingScene Alone(Stage stage)
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        Assert.True(scene.Values.Choose(RingValues.Mage));
        scene.Look(North);
        scene.Step(Step, Vector3.Zero);
        return scene;
    }

    private static void Goes(RingFight fight, float seconds, Vector3? to = null)
    {
        for (int i = 0; i < Math.Max(1, MathF.Round(seconds / Step)); i++)
        {
            Vector3 feet = to ?? fight.You;
            fight.Step(Step, feet, feet + Vector3.UnitY * 1.6f, North);
        }
    }

    private static void Slide(RingValues values, string owner, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    /// <param name="waits">How long whoever has a sword waits between two blows, for a test in which he is only to stand there.</param>
    private static void Fight(string who, Action<RingFight, RingValues> play, float? waits = null) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(who);
        foreach (string name in (string[])["guard.often", "guard.against"]) Slide(scene.Values, RingValues.Sword, name, 0);
        if (waits is not null) Slide(scene.Values, RingValues.Sword, "waits", 5);
        RingFight fight = new(scene.Values, scene.Ground.Barriers);
        fight.Begin(new(0, 0, -scene.Values.Foe.Threatens), default);
        play(fight, scene.Values);
    });
}
