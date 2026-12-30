using System.Numerics;
using System.Text.Json;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using Blow = Crossroads.Ring.Blow;

namespace Crossroads.Tests.Ring;

/// <summary>What the ring's enemies choose from when they go by the dice alone. It has to come to what the dice alone came to before there was a list, throw for throw.</summary>
public sealed class ChoicesTests
{
    private const float Seconds = 1f / 60;

    private static Deed Chooses(Chooser<Situation> with, FoeValues he, After after, Blow? only = null)
    {
        with.Happens();
        with.Look(new(he, after, only));
        return (Deed)with.Chosen!;
    }

    public static TheoryData<string> Everybody => [.. RingValues.Everybody];

    [Theory]
    [MemberData(nameof(Everybody))]
    public void One_blow_is_as_good_as_another(string who)
    {
        FoeValues he = Values(who).Foe;
        if (he.Kind.Blows.Length < 2) return;
        Dice dice = new(5), same = new(5);
        Chooser<Situation> mind = new(ByTheDice.For(he.Kind), ByTheDice.Values, dice);
        for (int i = 0; i < 2000; i++) Assert.Equal(he.Kind.Blows[(int)(same.Next() * he.Kind.Blows.Length)], Chooses(mind, he, After.HisWait).Blow);
        Assert.Equal(same.State, dice.State);
        // Held to one of them, nobody throws.
        Assert.Equal(he.Kind.Blows[1], Chooses(mind, he, After.HisWait, he.Kind.Blows[1]).Blow);
        Assert.Equal(same.State, dice.State);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.35f, .45f)]
    [InlineData(.7f, .1f)]
    [InlineData(1, 1)]
    public void He_guards_as_often_as_the_sliders_say(float often, float against)
    {
        RingValues values = Values(RingValues.Sword);
        Slide(values, RingValues.Sword, "guard.often", often);
        Slide(values, RingValues.Sword, "guard.against", against);
        FoeValues he = values.Foe;
        Dice dice = new(9), same = new(9);
        Chooser<Situation> mind = new(ByTheDice.For(he.Kind), ByTheDice.Values, dice);
        for (int i = 0; i < 2000; i++)
        {
            Assert.Equal(same.Next() < he.Guard.Often, Chooses(mind, he, After.ADeed).Name == ByTheDice.Guard);
            Assert.Equal(same.Next() < he.Guard.Against, Chooses(mind, he, After.YourBlow).Name == ByTheDice.Guard);
        }
        Assert.Equal(same.State, dice.State);
    }

    [Theory]
    [InlineData(.3f, .2f, .5f)]
    [InlineData(.6f, .6f, 1)]
    [InlineData(0, 0, 0)]
    [InlineData(1, .5f, .1f)]
    [InlineData(.1f, .7f, .9f)]
    public void The_mage_casts_each_spell_as_often_as_the_sliders_say(float fireball, float beam, float shield)
    {
        RingValues values = Values(RingValues.Mage);
        foreach ((string name, float to) in ((string, float)[])[("longOften", fireball), ("beamOften", beam), ("shieldOften", shield)]) Slide(values, RingValues.Mage, name, to);
        FoeValues he = values.Foe;
        Dice dice = new(13), same = new(13);
        Chooser<Situation> mind = new(ByTheDice.For(he.Kind), ByTheDice.Values, dice);
        for (int i = 0; i < 2000; i++)
        {
            float threw = same.Next();
            Assert.Equal(threw < he.LongOften ? Casting.Fireball : threw < he.LongOften + he.BeamOften ? Casting.Beam : Casting.Bolt, Chooses(mind, he, After.HisWait).Spell);
            Assert.Equal(same.Next() < he.ShieldOften, Chooses(mind, he, After.YourSpell).Spell == Casting.Shield);
        }
        Assert.Equal(same.State, dice.State);
    }

    /// <summary>With a save after every step he does the same, blow for blow, and what he is at and why he may look again is in it.</summary>
    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Giant)]
    public void A_save_after_every_step_changes_nothing_he_does(string who)
    {
        List<string> plain = Fights(who, saves: false);
        Assert.Contains("commits", plain);
        Assert.Equal(plain, Fights(who, saves: true));
    }

    private static List<string> Fights(string who, bool saves)
    {
        RingFight fight = new(Values(who), null, 3);
        fight.Begin(new(0, 0, -fight.Values.Foe.Threatens), default);
        List<string> told = [];
        for (int i = 0; i < 900; i++)
        {
            if (i % 130 == 60) fight.Strike(hard: i % 4 == 0);
            fight.Step(Seconds, default, Vector3.UnitY * 1.6f, -Vector3.UnitZ);
            told.AddRange(fight.Happened.Select(static one => one.What));
            told.Add($"{fight.Foes[0].Is} {fight.Foes[0].Save().Dice}");
            if (!saves) continue;
            string json = JsonSerializer.Serialize(fight.Save(), AsJson.Whole);
            fight = new(Values(who), null);
            fight.Restore(JsonSerializer.Deserialize<RingSave>(json, AsJson.Whole)!);
        }
        return told;
    }

    [Fact]
    public void He_says_why_he_struck_and_what_he_couldnt_do()
    {
        RingFight fight = new(Values(RingValues.Sword), null, 3);
        fight.Begin(new(0, 0, -fight.Values.Foe.Threatens), default);
        fight.Foes[0].Explains = true;
        for (int i = 0; i < 600 && fight.Foes[0].UnderWay is null; i++) fight.Step(Seconds, default, Vector3.UnitY * 1.6f, -Vector3.UnitZ);
        Assert.Matches(@"^1: one blow is as good as another \(the dice said 0\.\d\d\); before strike .*; couldn't raise the guard, keep the distance \(his wait is over\)$", fight.Foes[0].Why);
    }

    /// <summary>
    /// He settles on a spell, has to wait for his turn, and says no to his shield meanwhile. When he casts it the reason is that of the spell, and not of the shield.
    /// </summary>
    [Fact]
    public void A_mage_who_had_to_wait_says_why_he_took_that_spell() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(RingValues.Mage);
        Slide(scene.Values, RingValues.Mage, "shieldOften", 0);
        // One blow at once, and a giant whose club takes long to come down.
        scene.Values.JoinedBy(RingValues.Giant);
        scene.Values.Joined(RingValues.InFront);
        Slide(scene.Values, RingValues.Ring, "atOnce", 1);
        Slide(scene.Values, RingValues.Giant, "warning", 2);
        RingFight fight = new(scene.Values, scene.Ground.Barriers, 3) { Rules = EmptyHands.Rules };
        fight.Begin(new(0, 0, -fight.Values.Foe.Threatens), default);
        List<FollowedDecision> told = [];
        RingFollowed followed = new(fight, static number => $"{number}", static () => -Vector3.UnitZ);
        followed.Tells(1, told.Add);
        Fighter mage = fight.Foes[0];
        void Goes()
        {
            fight.Step(Seconds, default, Vector3.UnitY * 1.6f, Vector3.Normalize(mage.Feet with { Y = 0 }));
            followed.Step();
        }
        // Until he has settled on one, may not begin it while the giant's club comes down, and has to say no to his shield because a bolt of yours is on its way.
        string? settled = null;
        for (int i = 0; i < 6000 && settled is null; i++)
        {
            Goes();
            if (mage.Save().Spell is not string means || !mage.Threat.WantsTurn || fight.Casting!.Cast(Casting.Bolt, fight.Looks) is not null) continue;
            uint dice = mage.Save().Dice;
            Goes();
            if (mage.Save() is var now && now.Spell == means && now.Dice != dice) settled = means;
        }
        Assert.NotNull(settled);
        told.Clear();
        for (int i = 0; i < 400 && !told.Exists(static one => one.Does.StartsWith("cast")); i++) Goes();
        FollowedDecision cast = told.First(static one => one.Does.StartsWith("cast"));
        Assert.Equal($"cast the {settled}", cast.Does);
        Assert.Matches(@"^0\.\d+: he does so in that share of the times \(the dice said 0\.\d\d\); before cast the .*; couldn't raise the shield \(it stops no blow\), keep the distance \(his wait is over\)$", cast.Why);
    });

    /// <summary>He has settled on a guard for later, and says no to one against your blow meanwhile. The guard that comes has its own reason.</summary>
    [Fact]
    public void A_guard_that_comes_later_has_its_own_reason()
    {
        RingValues values = Values(RingValues.Sword);
        Slide(values, RingValues.Sword, "guard.often", 1);
        Slide(values, RingValues.Sword, "guard.against", 0);
        Slide(values, RingValues.Sword, "waits", 5);
        RingFight fight = new(values, null, 3);
        fight.Begin(new(0, 0, -values.Foe.Threatens), default);
        Fighter he = fight.Foes[0];
        he.Explains = true;
        for (int i = 0; i < 900 && he.Save().RaisesAt < 0; i++) fight.Step(Seconds, default, Vector3.UnitY * 1.6f, -Vector3.UnitZ);
        Assert.StartsWith("the guard comes in this wait, 1: he does so", he.Why);
        uint dice = he.Save().Dice;
        Assert.True(fight.Strike(hard: false));
        Assert.NotEqual(dice, he.Save().Dice);
        for (int i = 0; i < 600 && he.Is != DoingIs.Guard; i++) fight.Step(Seconds, new(0, 0, 3), new(0, 1.6f, 3), -Vector3.UnitZ);
        Assert.StartsWith("1: he does so in that share of the times", he.Why);
    }

    private static RingValues Values(string who)
    {
        RingValues values = new();
        values.Choose(who);
        return values;
    }

    private static void Slide(RingValues values, string owner, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);
}
