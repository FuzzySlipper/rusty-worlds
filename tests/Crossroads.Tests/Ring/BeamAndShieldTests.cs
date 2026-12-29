using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using Fighter = Crossroads.Ring.Fighter;

namespace Crossroads.Tests.Ring;

/// <summary>The two spells in the ring that are kept up, the beam and the shield, yours and the mage's.</summary>
public sealed class BeamAndShieldTests
{
    private const float Step = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;

    /// <summary>It is one hit however long he stands in it, and costs you breath at every beat. Held to the last it has him stagger.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Your_beam(bool toTheLast) => Fight(RingValues.Mage, (fight, values) =>
    {
        // A mage who stands there and does nothing.
        Slide(values, RingValues.Mage, "waits", 10);
        Slide(values, RingValues.Mage, "shieldOften", 0);
        Slide(values, RingValues.You, "breath.most", 100);
        Slide(values, RingValues.You, "breath.back", 0);
        fight.Begin(new(0, 0, -6), default);
        Fighter he = fight.Foes[0];
        Assert.Null(fight.Casting!.Keeps(Casting.Beam, North, 0));
        Goes(fight, .7f);
        Assert.Equal((Casting.Beam, 1, 1), (Casting.KeepsUp(fight.Casting.Yours), fight.YouStruck, he.Bore));
        Assert.False(fight.Strike(false));
        Goes(fight, 1);
        Assert.Equal((1, 1), (fight.YouStruck, he.Bore));
        Assert.Equal(100 - 5 * 4, fight.Yours.Breath, .01f);
        if (toTheLast) Goes(fight, 2);
        else
        {
            Assert.True(fight.Casting.EndsIt());
            Goes(fight, Step);
        }
        Assert.Equal((toTheLast ? 2 : 1, toTheLast ? 3 : 1, DoingIs.Recovery), (fight.YouStruck, he.Bore, fight.Casting.Yours.Is));
        Assert.Equal(toTheLast, he.Is == DoingIs.Stagger);
        Goes(fight, .7f);
        Assert.False(fight.CastsNow);
    });

    [Fact]
    public void Out_of_breath_it_is_over() => Fight(RingValues.Sword, (fight, values) =>
    {
        fight.Begin(new(0, 0, -9), default);
        Slide(values, RingValues.You, "breath.back", 0);
        Slide(values, RingValues.Spells, "shield.costs", 20);
        Assert.Null(fight.Casting!.Keeps(Casting.Shield, North, 0));
        Goes(fight, 1);
        Assert.Equal(Casting.Shield, Casting.KeepsUp(fight.Casting.Yours));
        Goes(fight, 1);
        Assert.False(fight.CastsNow);
        Assert.Equal(20, fight.Yours.Breath, .01f);
        Assert.Equal("You are out of breath.", fight.Casting.Keeps(Casting.Shield, North, 0));
        Assert.Null(fight.Casting.Cast(Casting.Bolt, North));
    }, waits: 5);

    /// <summary>His beam hits you once, and the pause that you get after it is that of all of it.</summary>
    [Fact]
    public void His_beam() => Fight(RingValues.Mage, (fight, values) =>
    {
        Only(values, Casting.Beam);
        Until(fight, foe => Casting.KeepsUp(foe.Doing) == Casting.Beam);
        Goes(fight, .1f);
        Assert.Equal(1, fight.Struck);
        float first = fight.Pressure.Left;
        Goes(fight, 2);
        Assert.Equal((1, 0), (fight.Struck, fight.Missed));
        Assert.True(fight.Pressure.Left > first * 4, $"{fight.Pressure.Left} after {first}");
        Until(fight, foe => foe.Is == DoingIs.Recovery);
        // You stagger from the end of it, although you did nothing, and can't cast for that long. You have lost no spell by it.
        Assert.Contains(fight.Happened, static one => one.What == "his beam ends");
        Assert.DoesNotContain(fight.Happened, static one => one.What == "you lose your spell");
        Assert.Equal(DoingIs.Stagger, fight.Casting!.Yours.Is);
        foreach (string spell in Casting.Spells) Assert.Equal("You stagger.", fight.Casting.Cast(spell, North));
        Assert.Equal("You stagger.", fight.Casting.Keeps(Casting.Shield, North, 0));
        Assert.Null(fight.Casting.Yours.Attack);
        Goes(fight, 1);
        Assert.Equal((1, 0), (fight.Struck, fight.Casting.Broken));
        Assert.Null(fight.Casting.Cast(Casting.Bolt, North));
    });

    /// <summary>It comes after you slowly, so whoever steps out of it in time and goes on isn't hurt.</summary>
    [Fact]
    public void One_can_get_away_from_his_beam() => Fight(RingValues.Mage, (fight, values) =>
    {
        Only(values, Casting.Beam);
        Slide(values, RingValues.Spells, "beam.turns", 15);
        Until(fight, foe => foe.Is == DoingIs.Committed);
        for (int i = 0; i < 90; i++) Goes(fight, Step, fight.You with { X = MathF.Min(5, fight.You.X + 3.5f * Step) });
        Assert.Equal(Casting.Beam, Casting.KeepsUp(fight.Foes[0].Doing));
        Assert.Equal(0, fight.Struck);
    });

    /// <summary>Your shield stops every spell of his from the front, and none from behind.</summary>
    [Theory]
    [InlineData(Casting.Bolt, true)]
    [InlineData(Casting.Fireball, true)]
    [InlineData(Casting.Beam, true)]
    [InlineData(Casting.Bolt, false)]
    [InlineData(Casting.Fireball, false)]
    [InlineData(Casting.Beam, false)]
    public void Your_shield_stops_spells(string spell, bool front) => Fight(RingValues.Mage, (fight, values) =>
    {
        Only(values, spell);
        Slide(values, RingValues.Spells, "shield.costs", 0);
        Slide(values, RingValues.Spells, "shield.longest", 30);
        Vector3 looks = front ? North : -North;
        Assert.Null(fight.Casting!.Keeps(Casting.Shield, looks, 0));
        List<string> told = [];
        for (int i = 0; i < 60 * 9; i++)
        {
            Goes(fight, Step, looks: looks);
            told.AddRange(fight.Happened.Select(static one => one.What));
        }
        Assert.Equal(front, fight.Struck == 0);
        Assert.Equal(front, told.Contains("your shield stops it"));
        // Of a beam it is told once.
        if (front) Assert.InRange(told.Count(static what => what == "your shield stops it"), 1, 5);
        // A light bolt in the back doesn't take it from you, and the other two do.
        Assert.Equal(front || spell == Casting.Bolt, Casting.KeepsUp(fight.Casting.Yours) == Casting.Shield);
    });

    [Fact]
    public void Your_shield_stops_no_blow() => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, RingValues.Spells, "shield.costs", 0);
        Assert.Null(fight.Casting!.Keeps(Casting.Shield, North, 0));
        Goes(fight, 6);
        Assert.True(fight.Struck > 0);
    });

    /// <summary>He raises his against yours if the dice say so, and lets it down a moment after that is over.</summary>
    [Theory]
    [InlineData(Casting.Bolt, 1)]
    [InlineData(Casting.Fireball, 1)]
    [InlineData(Casting.Beam, 1)]
    [InlineData(Casting.Bolt, 0)]
    public void His_shield(string spell, float often) => Fight(RingValues.Mage, (fight, values) =>
    {
        Slide(values, RingValues.Mage, "shieldOften", often);
        Slide(values, RingValues.Mage, "waits", 10);
        fight.Begin(new(0, 0, -7), default);
        Fighter mage = fight.Foes[0];
        Goes(fight, .2f);
        Assert.Null(spell == Casting.Beam ? fight.Casting!.Keeps(spell, North, 1) : fight.Casting!.Cast(spell, North));
        bool raised = false;
        for (int i = 0; i < 150; i++)
        {
            Goes(fight, Step);
            raised |= Casting.KeepsUp(mage.Doing) == Casting.Shield;
        }
        Assert.Equal((often > 0, often > 0 ? 0 : 1), (raised, fight.YouStruck));
        Goes(fight, 1);
        Assert.Equal(DoingIs.Free, mage.Is);
    });

    /// <summary>A blow from above takes it from you, as it does every spell. That isn't a miss as well.</summary>
    [Theory]
    [InlineData(Casting.Beam)]
    [InlineData(Casting.Shield)]
    public void A_heavy_blow_breaks_yours(string what) => Fight(RingValues.Sword, (made, values) =>
    {
        RingFight fight = new(values, made.Barriers) { Only = Crossroads.Ring.Blow.Above };
        Slide(values, RingValues.Spells, $"{what}.costs", 0);
        Slide(values, RingValues.Spells, $"{what}.longest", 30);
        fight.Begin(new(0, 0, -1.8f), default);
        Assert.Null(fight.Casting!.Keeps(what, Vector3.UnitZ, 0));
        for (int i = 0; i < 600 && fight.Struck == 0; i++) Goes(fight, Step);
        Assert.DoesNotContain(fight.Happened, static one => one.What == "your spell misses");
        Assert.Equal((1, 1, DoingIs.Stagger), (fight.Struck, fight.Casting.YoursBroken, fight.Casting.Yours.Is));
        Assert.Equal(0, fight.Casting.KeptUp.Length);
    });

    /// <summary>With one thing at a time, your guard comes before it, as before every spell.</summary>
    [Fact]
    public void Your_guard_ends_it() => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, RingValues.Ring, "twoHands", 0);
        fight.Begin(new(0, 0, -9), default);
        Assert.Null(fight.Casting!.Keeps(Casting.Shield, North, 0));
        Goes(fight, 1);
        fight.Yours.Asks(down: true);
        Goes(fight, .5f);
        Assert.True(fight.Yours.Counts);
        Assert.Null(Casting.KeepsUp(fight.Casting.Yours));
    }, waits: 5);

    /// <summary>They lie on two keys that are held. While you keep one up you walk and don't jump, and the panel says what you are at.</summary>
    [Theory]
    [InlineData(Casting.Beam)]
    [InlineData(Casting.Shield)]
    public void Yours_are_kept_up_for_as_long_as_the_key_is_held(string what) => Loaded.Play("ring", stage =>
    {
        RingScene scene = Alone(stage);
        Assert.True(scene.Values.Look("wandering"));
        Slide(scene.Values, RingValues.Mage, "waits", 10);
        Assert.Null(stage.Ask(new("keep", what)));
        for (int i = 0; i < 60; i++) scene.Step(Step, Vector3.Zero);
        Assert.Equal(what, Casting.KeepsUp(scene.Fight.Spells!.Yours));
        Assert.Equal("You can't jump while you cast.", scene.CantJump);
        // Slower than with a spell that leaves your hand, where it is half.
        Assert.InRange(scene.Pace, .2f, .3f);
        Assert.Contains($"keeps-{what}", scene.Panel);
        Assert.Equal("You are still at your last spell.", stage.Ask(new("keep", Casting.Shield))?.Why);
        Assert.Null(stage.Ask(new("keep", "stop")));
        for (int i = 0; i < 60; i++) scene.Step(Step, Vector3.Zero);
        Assert.False(scene.Fight.CastsNow);
        Assert.Equal((null, 1f), (scene.CantJump, scene.Pace));
        // With a time it ends by itself.
        Assert.Null(stage.Ask(new("keep", what, .5)));
        for (int i = 0; i < 120; i++) scene.Step(Step, Vector3.Zero);
        Assert.False(scene.Fight.CastsNow);
    });

    /// <summary>Your own hand is where you can see it for as long as you keep one up, and it never jumps: not as it comes up, not from one round of its motion to the next, and not when you let go in the middle of one.</summary>
    [Theory]
    [InlineData(Casting.Beam)]
    [InlineData(Casting.Shield)]
    public void You_see_your_hand(string what) => Loaded.Play("ring", stage =>
    {
        RingScene scene = Alone(stage);
        Slide(scene.Values, RingValues.Spells, $"{what}.costs", 0);
        Slide(scene.Values, RingValues.Spells, $"{what}.longest", 30);
        foreach (float held in (float[])[1.3f, 2.9f, 5])
        {
            Assert.Null(stage.Ask(new("keep", what)));
            Vector3? last = null;
            int seen = 0;
            for (int i = 0; i < 60 * 8; i++)
            {
                if (i == (int)(held * 60)) Assert.Null(stage.Ask(new("keep", "stop")));
                scene.Step(Step, Vector3.Zero);
                Vector3? hand = SpellLook.HandOf(scene.Bodies, scene.Fight.Spells!, i * Step)?.Hand;
                if (last is { } was && hand is { } now) Assert.InRange(Vector3.Distance(was, now), 0, .09f);
                last = hand;
                if (Casting.KeepsUp(scene.Fight.Spells!.Yours) != what) continue;
                seen++;
                // Your eyes are 1.6 m up, and see about 35 degrees down.
                Assert.InRange((1.6f - hand!.Value.Y) / hand.Value.Z, -.2f, .7f);
            }
            Assert.InRange(seen, held * 60 - 60, held * 60 + 1);
        }
    });

    /// <summary>What he keeps up goes out from his hands, which are where the motion has them: before him and as high as his chest, or higher.</summary>
    [Theory]
    [InlineData(Casting.Beam)]
    [InlineData(Casting.Shield)]
    public void His_comes_from_his_hands(string what) => Loaded.Play("ring", stage =>
    {
        RingScene scene = Alone(stage);
        Only(scene.Values, what);
        Slide(scene.Values, RingValues.Mage, "shieldOften", 1);
        Fighter mage = scene.Fight.Foes[0];
        int seen = 0;
        for (int i = 0; i < 60 * 12; i++)
        {
            if (what == Casting.Shield && i % 120 == 0) stage.Ask(new("cast", Casting.Bolt));
            scene.Step(Step, Vector3.Zero);
            scene.Publish();
            Assert.Equal(Casting.KeepsUp(mage.Doing), mage.KeptUp?.With.Name);
            if (mage.KeptUp?.With.Name != what) continue;
            seen++;
            RingLook.Holds holds = FightingBody.Show(scene.Bodies, mage, 1, i * Step)!.Value.Holds;
            foreach (Vector3 hand in (Vector3[])[holds.Arm.Hand, (holds.Arm.Hand + holds.Left) / 2]) Assert.InRange(hand.Y, .9f, 1.8f);
            Assert.InRange(holds.Arm.Hand.Z, .1f, 1);
        }
        Assert.True(seen > 60, $"Only {seen} steps.");
    });

    /// <summary>Neither keeping one up nor drawing it leaves anything behind for the garbage collector.</summary>
    [Theory]
    [InlineData(Casting.Beam)]
    [InlineData(Casting.Shield)]
    public void It_makes_no_garbage(string what) => Memory.None(() =>
    {
        long left = 0;
        Loaded.Play("ring", stage =>
        {
            RingScene scene = Alone(stage);
            foreach (string name in (string[])["costs", "recovery"]) Slide(scene.Values, RingValues.Spells, $"{what}.{name}", 0);
            Slide(scene.Values, RingValues.Spells, $"{what}.longest", 30);
            Slide(scene.Values, RingValues.Mage, "waits", 10);
            Slide(scene.Values, RingValues.Mage, "shieldOften", 0);
            int kept = 0;
            for (int round = 0; round < 3; round++)
            {
                Assert.Null(stage.Ask(new("keep", what)));
                for (int i = 0; i < 60 * 5; i++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    scene.Fight.Step(Step, Vector3.Zero, Vector3.UnitY * 1.6f, North);
                    scene.Publish();
                    long took = GC.GetAllocatedBytesForCurrentThread() - before;
                    // The first round has all of it in it once, and he is free to cast at any time.
                    if (round == 0 || i < 60 || scene.Fight.Foes[0].Is != DoingIs.Free) continue;
                    kept++;
                    left += took;
                }
                Assert.Null(stage.Ask(new("keep", "stop")));
                for (int i = 0; i < 60; i++) scene.Step(Step, Vector3.Zero);
            }
            Assert.True(kept > 150, $"Only {kept} steps.");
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

    /// <summary>He takes only that spell.</summary>
    private static void Only(RingValues values, string spell)
    {
        Slide(values, RingValues.Mage, "longOften", spell == Casting.Fireball ? 1 : 0);
        Slide(values, RingValues.Mage, "beamOften", spell == Casting.Beam ? 1 : 0);
    }

    private static void Until(RingFight fight, Func<Fighter, bool> so)
    {
        for (int i = 0; i < 1200 && !so(fight.Foes[0]); i++) Goes(fight, Step);
        Assert.True(so(fight.Foes[0]));
    }

    private static void Goes(RingFight fight, float seconds, Vector3? to = null, Vector3? looks = null)
    {
        for (int i = 0; i < Math.Max(1, MathF.Round(seconds / Step)); i++)
        {
            Vector3 feet = to ?? fight.You;
            fight.Step(Step, feet, feet + Vector3.UnitY * 1.6f, looks ?? North);
        }
    }

    private static void Slide(RingValues values, string owner, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static void Fight(string who, Action<RingFight, RingValues> play, float? waits = null) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(who);
        foreach (string name in (string[])["guard.often", "guard.against"]) Slide(scene.Values, RingValues.Sword, name, 0);
        if (waits is float wait) Slide(scene.Values, RingValues.Sword, "waits", wait);
        RingFight fight = new(scene.Values, scene.Ground.Barriers);
        fight.Begin(new(0, 0, -scene.Values.Foe.Threatens), default);
        play(fight, scene.Values);
    });
}
