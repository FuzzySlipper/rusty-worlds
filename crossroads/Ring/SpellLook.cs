using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>Draws spells: the light in the hand that grows until it leaves, and what flies. The bolt is small and blue, and the fireball is large and burns.</summary>
internal static class SpellLook
{
    private static readonly Color Pale = new(.75f, .9f, 1, 1), Blue = new(.35f, .6f, 1, 1), Yellow = new(1, .8f, .3f, 1), Fire = new(1, .45f, .1f, 1), Ash = new(.25f, .24f, .23f, 1), Skin = new(.44f, .33f, .25f, 1), Sleeve = new(.26f, .32f, .38f, 1);

    /// <summary>What a mage has in his hand: between both of them for the fireball, and in the right one for the bolt.</summary>
    internal static ulong InHand(BoxWorld world, Fighter mage, ulong id, RingLook.Frame stands, in RingLook.Holds holds)
    {
        if (mage.Spell is not { } spell || spell.Share <= 0) return id;
        bool burns = spell.Name == Casting.Fireball;
        Vector3 hand = burns ? (holds.Arm.Hand + holds.Left) / 2 : holds.Arm.Hand;
        float size = (burns ? .3f : .13f) * (.25f + .75f * spell.Share);
        for (int i = 0; i < 2; i++) world.Draw(id++, Light(stands.At(hand), size, burns, i), Turned(spell.Share * 9, i));
        return id;
    }

    /// <summary>What flies, with a trail behind it.</summary>
    internal static ulong Flying(BoxWorld world, in RustyWorlds.Actors.Shot spell, ulong id, double now)
    {
        bool burns = spell.Attack.Cast?.Bursts is not null;
        if (burns) for (int i = 0; i < 2; i++) world.Draw(id++, Light(spell.At, .3f, true, i), Turned((float)(now % 100) * 9, i));
        else world.Draw(id++, new Box(spell.At, new(.09f, .09f, .4f), Pale) { Shines = true }, RingLook.Along(spell.Way with { Z = -spell.Way.Z }));
        for (int i = 1; i <= 5; i++)
        {
            float behind = i * (burns ? .24f : .3f);
            // Not right where it began, which for your own is at your eyes.
            if (behind + .7f > spell.Gone) break;
            // It wavers a little, each bit its own way.
            Vector3 off = new Vector3(MathF.Sin(i * 2.4f + spell.Gone * 3), MathF.Cos(i * 1.7f + spell.Gone * 4), 0) * (burns ? .05f : .015f) * i;
            world.Draw(id++, new Box(spell.At - spell.Way * behind + off, new Vector3((burns ? .24f : .075f) * (1 - i * .15f)), !burns ? Blue : i < 4 ? Fire : Ash) { Shines = !burns || i < 4 }, Turned(spell.Gone * 2 + i, 0));
        }
        return id;
    }

    /// <summary>How many pieces a shield is drawn from. They stand in a ring, so that one sees through the middle of it.</summary>
    private const int Pieces = 9;

    /// <summary>
    /// What somebody keeps up. A beam runs from the hand to whatever it meets, and beats. A shield is a ring of light before the chest. Yours begins at your left hand, and not
    /// at your eyes, or it would hide where it goes.
    /// </summary>
    /// <param name="flown">Whether the view is away from your eyes.</param>
    internal static ulong Kept(BoxWorld world, in KeptUp kept, ulong id, double now, bool yours, bool flown)
    {
        float beat = kept.With.Cast!.Keeps!.Every, into = kept.For / beat % 1, time = (float)(now % 100);
        Vector3 flat = Vector3.Normalize(kept.Way with { Y = 0 } is var level && level.LengthSquared() > 1e-6f ? level : -Vector3.UnitZ), right = new(-flat.Z, 0, flat.X);
        if (kept.With.Name == Casting.Beam)
        {
            Vector3 end = kept.From + kept.Way * kept.Far, from = yours && !flown ? kept.From - kept.Way * .35f - right * .28f - Vector3.UnitY * .24f : kept.From, way = end - from;
            float far = way.Length(), wide = .05f + .035f * (1 - into);
            if (far < .05f) return id;
            Quaternion along = RingLook.Along((way / far) with { Z = -way.Z / far });
            world.Draw(id++, new Box((from + end) / 2, new(wide, wide, far), Pale) { Shines = true }, along);
            // Bits of it go round it and outward.
            for (int i = 0; i < 6; i++)
            {
                float share = (i / 6f + time * 1.4f) % 1, turn = i * 2.1f + time * 9;
                world.Draw(id++, new Box(from + way * share + (right * MathF.Cos(turn) + Vector3.UnitY * MathF.Sin(turn)) * (.03f + .07f * share), new(.03f, .03f, .28f), Blue) { Shines = true }, along);
            }
            if (kept.Far < kept.With.Reach - .01f) for (int i = 0; i < 2; i++) world.Draw(id++, Light(end, .16f + .1f * (1 - into), false, i), Turned(time * 11, i));
            return id;
        }
        // It is held toward where he faces. It comes up at once and flares a little at every beat.
        float up = MathF.Min(1, kept.For / .15f), wideness = (yours && !flown ? .62f : .55f) * up, big = .07f + .03f * (1 - into);
        Vector3 middle = kept.From + flat * (yours && !flown ? .35f : .1f) - Vector3.UnitY * (yours && !flown ? .1f : 0);
        for (int i = 0; i < Pieces; i++)
        {
            float turn = i * MathF.Tau / Pieces + time * .8f;
            world.Draw(id++, new Box(middle + (right * MathF.Cos(turn) + Vector3.UnitY * MathF.Sin(turn)) * wideness, new Vector3(big), i % 3 == 0 ? Pale : Blue) { Shines = true }, Turned(turn, i));
        }
        return id;
    }

    // In how many seconds your hand is up with a fireball, and how long the throw takes at the end of it. The motions run into each other for that long.
    private const float Rises = .35f, Throws = .3f, Lasts = 2.4f;

    /// <summary>
    /// Where Motion Studio's motions have your left hand while you cast or hold a spell ready, as somebody sees his own (<see cref="WeaponArm"/>), or null if you do neither.
    /// The motions are a right hand's, and yours has the weapon, so it is their mirror image. The bolt is just its motion. The one for the fireball takes both hands over
    /// the head, where you wouldn't see them, so with yours you come up to the one that holds a spell, and throw it as you do the bolt.
    /// </summary>
    internal static WeaponArm? HandOf(Bodies bodies, Casting spells, double now)
    {
        Doing yours = spells.Yours;
        WeaponArm held = At(Move.HoldsSpell, (float)(now / Lasts % 1));
        if (yours.Ready is not null) return held;
        if (yours.Attack is not Attack spell) return null;
        if (Casting.KeepsUp(yours) is string kept) return kept == Casting.Shield ? held : At(Move.Bolt, Fighting.Part(0, .97f + .03f * MathF.Sin((float)(now % 100) * 21)));
        if (!yours.IsUnderWay) return At(Move.Bolt, Fighting.Part(2, yours.Over));
        float whole = MathF.Max(.01f, spell.WindUp), share = Math.Clamp(yours.Into / whole, 0, 1);
        if (spell.Name == Casting.Shield) return Between(At(Move.Ready, (float)(now / Lasts % 1)), held, share);
        if (spell.Cast?.Bursts is null && !yours.IsRelease && !spells.Readies) return At(Move.Bolt, Fighting.Part(0, share));
        WeaponArm up = yours.IsRelease ? held : Between(At(Move.Ready, (float)(now / Lasts % 1)), held, yours.Into / MathF.Min(Rises, whole));
        if (spells.Readies && !yours.IsRelease) return up;
        float thrown = 1 - (whole - yours.Into) / MathF.Min(Throws, whole);
        return thrown <= 0 ? up : Between(up, At(Move.Bolt, Fighting.Part(0, .7f + .3f * thrown)), thrown);

        WeaponArm At(Move move, float into)
        {
            WeaponArm right = bodies.Loosely("enemy-mage", move, into, default, 1, 1);
            return new(right.Hand * new Vector3(-1, 1, 1), right.Blade * new Vector3(-1, 1, 1));
        }

        static WeaponArm Between(WeaponArm from, WeaponArm to, float far)
        {
            far = Swing.Eased(Math.Clamp(far, 0, 1));
            return new(Vector3.Lerp(from.Hand, to.Hand, far), Vector3.Normalize(Vector3.Lerp(from.Blade, to.Blade, far)));
        }
    }

    /// <summary>Your own left hand as you see it, with the light in it that grows until it leaves.</summary>
    internal static ulong Hand(BoxWorld world, Bodies bodies, Casting spells, ulong id, double now, float eyes)
    {
        Doing yours = spells.Yours;
        if (HandOf(bodies, spells, now) is not { } arm || (yours.Ready ?? yours.Attack) is not Attack spell) return id;
        bool burns = spell.Cast?.Bursts is not null, ready = yours.Ready is not null;
        // Before your eyes it is a little lower and further out, as your weapon is.
        Vector3 hand = new Vector3(arm.Hand.X, arm.Hand.Y - eyes, -arm.Hand.Z) + new Vector3(-.02f, -.12f, -.12f), elbow = new(-.38f, -.62f, .05f), along = hand - elbow;
        Draw(new Box((hand + elbow) / 2, new(.09f, .09f, along.Length()), Sleeve), RingLook.Along(along with { Z = -along.Z }));
        Draw(new Box(hand, new(.1f, .1f, .11f), Skin), RingLook.Along(arm.Blade));
        float into = ready || yours.IsRelease && yours.IsUnderWay ? 1 : yours.IsUnderWay ? Math.Clamp(yours.Into / MathF.Max(.01f, spell.WindUp), 0, 1) : 0;
        if (into <= 0) return id;
        float size = (burns ? .085f : .05f) * (.3f + .7f * into) * (ready ? 1 + .08f * MathF.Sin((float)(now % 100) * 5) : 1);
        for (int i = 0; i < 2; i++) Draw(Light(hand + new Vector3(0, .07f + size / 2, -.03f), size, burns, i), Turned(ready ? (float)(now % 100) * 2 : into * 7, i));
        return id;

        void Draw(Box box, Quaternion turned) => world.Draw(id++, box, turned, RenderLayer.Viewmodel);
    }

    /// <summary>Two cubes, one bright and one of its colour, each turned another way, look round enough.</summary>
    private static Box Light(Vector3 at, float size, bool burns, int which) => new(at, new Vector3(size * (which == 0 ? 1 : .92f)), burns ? which == 0 ? Fire : Yellow : which == 0 ? Blue : Pale) { Shines = true };
    private static Quaternion Turned(float by, int which) => Quaternion.CreateFromYawPitchRoll(by + which * .8f, by * .7f + which * .8f, which * .6f);
}
