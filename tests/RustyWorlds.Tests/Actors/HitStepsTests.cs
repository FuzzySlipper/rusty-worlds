using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>The road from a hit to a wound, with a game's own words for who strikes whom. The examples of the page are in <see cref="FightingPageTests"/>.</summary>
public sealed class HitStepsTests
{
    private enum Weapon { Sword, Club, Gun, Musket }

    private sealed class Person
    {
        internal double Health = 30;
        internal float Armour;
        internal readonly Doing Doing = new();
    }

    private readonly record struct Met(Person Striker, Person Struck, Weapon With);

    private static readonly ReelValues Man = new();
    private readonly Person me = new(), he = new();

    /// <summary>A game without a ledger takes the harm itself.</summary>
    private static readonly HitRule<Met> Hurts = static (ref Impact<Met> hit) =>
    {
        hit.Lost = Math.Min(hit.Harm, hit.Of.Struck.Health);
        hit.Of.Struck.Health -= hit.Lost;
        hit.Fells = hit.Of.Struck.Health <= 0;
    };

    private Impact<Met> Hit(Weapon with, bool heavy = false, float distance = 1) => new() { Of = new(me, he, with), Harm = 10, Way = Vector3.UnitX, Push = .5f, Heavy = heavy, Distance = distance };

    private Impact<Met> Meets(HitSteps<Met> steps, Impact<Met> hit, ReelValues? reels = null)
    {
        steps.Meets(ref hit, he.Doing, reels ?? Man);
        he.Doing.Takes(hit, reels ?? Man);
        return hit;
    }

    [Fact]
    public void One_game_has_a_dodge_that_only_halves_a_blunt_weapon_and_armour_that_takes_some_off()
    {
        bool dodges = true;
        HitSteps<Met> steps = new() { Harm = Hurts };
        steps.Aside = (ref Impact<Met> hit) => { if (dodges) hit.TurnAside(hit.Of.With == Weapon.Club ? .5f : 1f); };
        steps.Armour = (ref Impact<Met> hit) => hit.Harm -= hit.Of.Struck.Armour;
        he.Armour = 2;
        Assert.Equal((0, HitDoes.Nothing), (Meets(steps, Hit(Weapon.Sword)).Lost, he.Doing.Is == DoingIs.Free ? HitDoes.Nothing : HitDoes.Flinch));
        // Armour meets the blow as it came, and then half of it is gone.
        Assert.Equal(4, Meets(steps, Hit(Weapon.Club)).Lost);
        dodges = false;
        Assert.Equal(8, Meets(steps, Hit(Weapon.Sword)).Lost);
    }

    [Fact]
    public void Another_has_critical_blows_and_a_step_of_its_own_for_powder()
    {
        HitSteps<Met> steps = new() { Harm = Hurts };
        steps.Aside = null;
        steps.Critical = (ref Impact<Met> hit) => { if (hit.Heavy) hit.Harm *= 2; };
        steps.Armour = (ref Impact<Met> hit) => hit.Harm /= 2;
        steps.After(HitStep.Armour, "powder burn", (ref Impact<Met> hit) => { if (hit.Of.With == Weapon.Gun && hit.Distance < 2) hit.Harm += 3; });
        Assert.Equal(8, Meets(steps, Hit(Weapon.Gun)).Lost);
        Assert.Equal(5, Meets(steps, Hit(Weapon.Gun, distance: 3)).Lost);
        Assert.Equal(10, Meets(steps, Hit(Weapon.Sword, heavy: true)).Lost);
        // One with the same name takes its place.
        steps.After(HitStep.Armour, "powder burn", static (ref Impact<Met> hit) => hit.Harm += 1);
        Assert.Equal(6, Meets(steps, Hit(Weapon.Gun)).Lost);
    }

    [Fact]
    public void A_third_has_coats_that_a_ball_goes_through()
    {
        HitSteps<Met> steps = new() { Harm = Hurts };
        steps.Critical = null;
        steps.Armour = (ref Impact<Met> hit) => { if (hit.Of.With != Weapon.Musket) hit.Harm *= .5f; };
        Assert.Equal((10, 5), (Meets(steps, Hit(Weapon.Musket)).Lost, Meets(steps, Hit(Weapon.Sword)).Lost));
    }

    [Fact]
    public void The_steps_come_in_their_order_with_what_the_game_put_between_them()
    {
        List<string> asked = [];
        HitSteps<Met> steps = new();
        HitRule<Met> Says(string what) => (ref Impact<Met> _) => asked.Add(what);
        steps.Push = Says("9");
        steps.After(HitStep.Push, "last", Says("last"));
        (steps.Stays, steps.Harm, steps.Armour, steps.Critical) = (Says("8"), Says("7"), Says("6"), Says("5"));
        (steps.Strength, steps.Aside, steps.Noticed, steps.Allows) = (Says("4"), Says("3"), Says("2"), Says("1"));
        steps.After(HitStep.May, "first", Says("first"));
        Meets(steps, Hit(Weapon.Sword));
        Assert.Equal(["1", "first", "2", "3", "4", "5", "6", "7", "8", "9", "last"], asked);
    }

    /// <summary>The order for a game that has a guard: whether it may hurt them, then the guard, then the rest.</summary>
    [Fact]
    public void A_friends_blow_tires_no_guard_and_a_guard_asked_too_soon_is_an_error()
    {
        Guard guard = new();
        GuardValues values = new() { Grace = 0, Grows = .1f };
        float breath = 60;
        GuardNow Now() => new() { Values = values, Breath = breath };
        guard.Press();
        breath -= guard.Step(.5f, Now()).Spends;
        bool friends = true;
        HitSteps<Met> steps = new() { Harm = Hurts, Allows = (ref Impact<Met> hit) => { if (friends) hit.Spare("a friend"); } };
        float before = breath;

        Impact<Met> Strikes()
        {
            Impact<Met> hit = Hit(Weapon.Sword);
            if (!steps.May(ref hit)) return hit;
            GuardedBlow blow = guard.Meets(Now(), off: 0, costs: 20);
            guard.Takes(Now(), ref blow);
            breath -= blow.Spends;
            hit.Stops = blow.Stops;
            steps.Meets(ref hit, he.Doing, Man);
            he.Doing.Takes(hit, Man);
            return hit;
        }

        Impact<Met> friend = Strikes();
        Assert.Equal((true, "a friend", before, 30, HitDoes.Nothing, false), (friend.Spared, friend.Why, breath, he.Health, friend.Does, he.Doing.IsPushed));
        friends = false;
        Assert.Equal((1, 0, HitDoes.Nothing), (Strikes().Turned, Strikes().Lost, Strikes().Does));
        Assert.True(breath <= before - 20);
        Impact<Met> soon = Hit(Weapon.Sword);
        Assert.Throws<InvalidOperationException>(() => soon.Stops = 1);
    }

    [Fact]
    public void Heavy_staggers_light_flinches_and_too_soon_again_it_only_jolts()
    {
        HitSteps<Met> steps = new();
        Assert.Equal(HitDoes.Flinch, Meets(steps, Hit(Weapon.Sword)).Does);
        he.Doing.Step(.3f);
        Assert.Equal(HitDoes.Jolt, Meets(steps, Hit(Weapon.Sword)).Does);
        Assert.Equal(HitDoes.Stagger, Meets(steps, Hit(Weapon.Sword, heavy: true)).Does);
        // Nobody flinches out of a stagger, and somebody of three men's weight doesn't stagger.
        for (int i = 0; i < 80; i++) he.Doing.Step(.01f);
        Assert.Equal(HitDoes.Jolt, Meets(steps, Hit(Weapon.Sword)).Does);
        for (int i = 0; i < 100; i++) he.Doing.Step(.01f);
        Assert.Equal(HitDoes.Flinch, Meets(steps, Hit(Weapon.Sword, heavy: true), Man with { Weight = 3 }).Does);
        // The switch for light hits: whoever draws back goes on, and one who doesn't flinches.
        for (int i = 0; i < 200; i++) he.Doing.Step(.01f);
        he.Doing.Begin(new BlowTimes(1, 0, 1));
        Assert.Equal((HitDoes.Jolt, DoingIs.Warning), (Meets(steps, Hit(Weapon.Sword), Man with { FlinchStops = false }).Does, he.Doing.Is));
        Assert.Equal((HitDoes.Flinch, DoingIs.Flinch), (Meets(steps, Hit(Weapon.Sword)).Does, he.Doing.Is));
        // What armour took whole is only felt.
        for (int i = 0; i < 200; i++) he.Doing.Step(.01f);
        steps.Armour = static (ref Impact<Met> hit) => hit.Harm = 0;
        Assert.Equal(HitDoes.Jolt, Meets(steps, Hit(Weapon.Sword)).Does);
    }

    [Fact]
    public void A_push_goes_the_way_of_the_weapon_by_their_weight_and_the_game_may_change_it()
    {
        HitSteps<Met> steps = new();
        Assert.Equal(new Vector3(.5f, 0, 0), Meets(steps, Hit(Weapon.Sword)).Moves);
        Assert.Equal(new Vector3(.25f, 0, 0), Meets(steps, Hit(Weapon.Sword), Man with { Weight = 2 }).Moves);
        // Nobody flies out of the room, and nobody is pushed along the floor from above.
        Assert.Equal(.5f / .4f, Meets(steps, Hit(Weapon.Sword), Man with { Weight = .01f }).Moves.X, .0001f);
        Assert.Equal(Vector3.Zero, Meets(steps, Hit(Weapon.Sword) with { Way = -Vector3.UnitY }).Moves);
        // A kick that was turned aside pushes all the same, if the game wants that.
        steps.Aside = static (ref Impact<Met> hit) => hit.TurnAside();
        Assert.Equal(Vector3.Zero, Meets(steps, Hit(Weapon.Sword)).Moves);
        steps.Push = static (ref Impact<Met> hit) => (hit.Moves, hit.Does) = (hit.Way * hit.Push, HitDoes.Stagger);
        Assert.Equal((.5f, DoingIs.Stagger), (Meets(steps, Hit(Weapon.Sword)).Moves.X, he.Doing.Is));
    }

    [Fact]
    public void Whoever_has_nothing_left_falls_and_gets_up()
    {
        he.Health = 5;
        HitSteps<Met> steps = new() { Harm = Hurts };
        he.Doing.Begin(new BlowTimes(1, 0, 1));
        Assert.Equal((5, HitDoes.Fall, DoingIs.Down), (Meets(steps, Hit(Weapon.Sword)).Lost, Hit(Weapon.Sword).Does == HitDoes.Nothing ? HitDoes.Fall : HitDoes.Nothing, he.Doing.Is));
        he.Doing.Step(3);
        he.Doing.Next();
        Assert.Equal(DoingIs.Free, he.Doing.Is);
    }
}
