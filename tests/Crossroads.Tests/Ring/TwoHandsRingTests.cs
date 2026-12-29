using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using Hands = RustyWorlds.Actors.Hands;

namespace Crossroads.Tests.Ring;

/// <summary>Two hands at once in Crossroads' ring (#13181): sword + left bolt/shield, panel switch, spellsword enemy, and save/load.</summary>
public sealed class TwoHandsRingTests
{
    private const float Step = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;

    private static void Slide(RingValues values, string owner, string name, float to) =>
        values.Set(RingValues.All.Single(d => d.Owner == owner && d.Name == name), to);

    private static void Goes(RingFight fight, float seconds)
    {
        for (int i = 0; i < (int)MathF.Ceiling(seconds / Step); i++)
            fight.Step(Step, Vector3.Zero, Vector3.UnitY * 1.6f, North);
    }

    /// <summary>With two hands on (default), you can swing your sword with the right hand during a left-hand bolt or while keeping up a left-hand shield, while a two-hand fireball or beam still blocks the sword.</summary>
    [Fact]
    public void You_can_swing_sword_during_left_bolt_and_shield_but_not_during_two_hand_spells() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        RingValues values = scene.Values;
        RingFight fight = scene.Fight;
        Assert.True(values.TwoHands);
        Slide(values, RingValues.Sword, "waits", 60);
        Slide(values, RingValues.Sword, "guard.often", 0);
        Slide(values, RingValues.Sword, "guard.against", 0);
        Slide(values, RingValues.You, "push", 0);
        Slide(values, RingValues.Spells, "shield.costs", 0);
        fight.Begin(new(0, 0, -2.0f), Vector3.Zero);
        Fighter foe = fight.Foes[0];

        // Cast left bolt, then immediately swing right sword while bolt is winding up!
        Assert.Null(fight.Casting!.Cast(Casting.Bolt, North));
        Assert.Equal(Hands.Left, fight.YourSpellHands);
        Assert.True(fight.Strike(hard: false));
        Assert.Equal(Hands.Right, fight.YourWeaponHands);
        Goes(fight, 1.5f);
        // Both sword and bolt landed on him!
        Assert.Equal(2, fight.YouStruck);
        Assert.Equal(2, foe.Bore);

        // Start right sword first, then cast left bolt during the swing!
        Assert.True(fight.Strike(hard: false));
        Assert.Null(fight.Casting.Cast(Casting.Bolt, North));
        Goes(fight, 1.5f);
        Assert.Equal(4, fight.YouStruck);

        // Keep left shield up while swinging right sword!
        Assert.Null(fight.Casting.Keeps(Casting.Shield, North, 0));
        Goes(fight, .5f);
        Assert.Equal(Casting.Shield, Casting.KeepsUp(fight.Casting.Yours));
        Assert.True(fight.Strike(hard: false));
        Goes(fight, 1.0f);
        Assert.Equal(5, fight.YouStruck);
        Assert.Equal(Casting.Shield, Casting.KeepsUp(fight.Casting.Yours)); // shield stays up!
        Assert.True(fight.Casting.EndsIt());
        Goes(fight, .5f);

        // Two-handed fireball and beam still occupy both hands and block your sword!
        Assert.Null(fight.Casting.Cast(Casting.Fireball, North));
        Assert.Equal(Hands.Both, fight.YourSpellHands);
        Assert.False(fight.Strike(hard: false));
        fight.PutsYourSpellAway();
        Goes(fight, .1f);

        Assert.Null(fight.Casting.Keeps(Casting.Beam, North, 0));
        Assert.Equal(Hands.Both, fight.YourSpellHands);
        Assert.False(fight.Strike(hard: false));
    });

    /// <summary>Flipping the panel's twoHands switch off restores the old one-thing-at-a-time rules.</summary>
    [Fact]
    public void Panel_switch_returns_to_one_thing_at_a_time() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        RingValues values = scene.Values;
        RingFight fight = scene.Fight;
        Slide(values, RingValues.Ring, "twoHands", 0);
        Assert.False(values.TwoHands);
        Slide(values, RingValues.Sword, "waits", 60);
        fight.Begin(new(0, 0, -2.0f), Vector3.Zero);

        Assert.Null(fight.Casting!.Cast(Casting.Bolt, North));
        Assert.False(fight.Strike(hard: false));
        fight.PutsYourSpellAway();
        Goes(fight, .1f);

        Assert.True(fight.Strike(hard: false));
        Assert.Equal("You are still at your blow.", fight.Casting.Cast(Casting.Bolt, North));
    });

    /// <summary>The spellsword enemy uses sword in right and bolt/shield in left simultaneously when twoHands is on, and one thing at a time when off.</summary>
    [Fact]
    public void Spellsword_enemy_overlaps_sword_and_bolt_when_two_hands_on_and_separates_when_off() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        RingValues values = scene.Values;
        Assert.True(values.Choose(RingValues.Spellsword));
        Slide(values, RingValues.Spellsword, "waits", .4f);
        Slide(values, RingValues.Spellsword, "boltWaits", .4f);
        Slide(values, RingValues.Ring, "twoHands", 1);
        scene.Fight.Begin(new(0, 0, -2.2f), Vector3.Zero);
        Fighter foe = scene.Fight.Foes[0];
        Assert.True(foe.IsSpellsword);

        bool overlapped = false;
        int swordHits = 0, spellHits = 0;
        for (int i = 0; i < 60 * 12; i++)
        {
            scene.Step(Step, Vector3.Zero);
            scene.Publish();
            if (foe.UnderWay is not null && foe.Spell is not null) overlapped = true;
            foreach (Told told in scene.Fight.Happened)
            {
                if (told.What == "hit") swordHits++;
                if (told.What == "his spell hits") spellHits++;
            }
        }
        Assert.True(overlapped, "Expected spellsword to swing sword and cast left bolt at the same time.");
        Assert.True(swordHits > 0 && spellHits > 0, $"swordHits={swordHits}, spellHits={spellHits}");

        // With twoHands OFF, spellsword NEVER overlaps sword and spell!
        Slide(values, RingValues.Ring, "twoHands", 0);
        scene.Fight.Begin(new(0, 0, -2.2f), Vector3.Zero);
        foe = scene.Fight.Foes[0];
        bool overlappedOff = false;
        for (int i = 0; i < 60 * 8; i++)
        {
            scene.Step(Step, Vector3.Zero);
            if (foe.UnderWay is not null && foe.Spell is not null) overlappedOff = true;
        }
        Assert.False(overlappedOff);
    });

    /// <summary>Saving and reloading the ring mid-overlap preserves both hands cleanly.</summary>
    [Fact]
    public void Reloading_mid_overlap_in_ring_preserves_both_hands() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        Slide(scene.Values, RingValues.Sword, "waits", 60);
        Slide(scene.Values, RingValues.Sword, "guard.often", 0);
        Slide(scene.Values, RingValues.Sword, "guard.against", 0);
        Slide(scene.Values, RingValues.You, "push", 0);
        scene.Fight.Begin(scene.PlayerFeet + North * 2.0f, scene.PlayerFeet);
        scene.Look(North);

        Assert.Null(scene.Fight.Casting!.Cast(Casting.Bolt, North));
        Assert.True(scene.Fight.Strike(hard: false));
        for (int i = 0; i < 10; i++) stage.Step(Step);

        Assert.Null(stage.Ask(new("reload")));
        RingScene restored = (RingScene)stage.Scene;
        Assert.NotSame(scene, restored);
        Assert.True(restored.Fight.Yours.Strikes);
        Assert.True(restored.Fight.CastsNow);

        for (int i = 0; i < 90; i++) restored.Step(Step, restored.PlayerFeet);
        Assert.Equal(2, restored.Fight.YouStruck);
    });
}
