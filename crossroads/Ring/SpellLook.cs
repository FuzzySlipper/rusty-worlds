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

    /// <summary>What a mage or spellsword has in his hand: between both of them for the fireball, in the left for a spellsword's bolt, and in the right for a mage's bolt. A beam goes out from there, and a shield stands before him.</summary>
    internal static ulong InHand(BoxWorld world, Fighter mage, ulong id, RingLook.Frame stands, in RingLook.Holds holds, double now)
    {
        if (mage.KeptUp is { } kept)
            return kept.With.Name == Casting.Beam ? Beam(world, kept, id, stands.At(holds.Arm.Hand), now) : Shield(world, kept, id, stands.At((holds.Arm.Hand + holds.Left) / 2) + mage.Ahead * .3f, mage.Ahead, .5f, now);
        if (mage.Spell is not { } spell || spell.Share <= 0) return id;
        bool burns = spell.Name == Casting.Fireball;
        Vector3 hand = burns ? (holds.Arm.Hand + holds.Left) / 2 : mage.IsSpellsword ? holds.Left : holds.Arm.Hand;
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

    /// <summary>A beam, from the hand to whatever it meets. It is widest at each beat, and bits of light go round it and outward.</summary>
    private static ulong Beam(BoxWorld world, in KeptUp kept, ulong id, Vector3 from, double now)
    {
        float into = Into(kept), time = (float)(now % 100), wide = .028f + .03f * (1 - into);
        Vector3 end = kept.From + kept.Way * kept.Far, way = end - from;
        float far = way.Length();
        if (far < .05f) return id;
        way /= far;
        Vector3 right = Vector3.Normalize(new(-way.Z, 0, way.X + 1e-6f)), up = Vector3.Cross(right, way);
        Quaternion along = RingLook.Along(way with { Z = -way.Z });
        world.Draw(id++, new Box((from + end) / 2, new(wide, wide, far), Blue) { Shines = true }, along);
        for (int i = 0; i < 6; i++)
        {
            float share = (i / 6f + time * 1.4f) % 1, turn = i * 2.1f + time * 9;
            world.Draw(id++, new Box(from + way * (far * share) + (right * MathF.Cos(turn) + up * MathF.Sin(turn)) * (.02f + .07f * share), new(.02f, .02f, .24f), Pale) { Shines = true }, along);
        }
        if (kept.Far < kept.With.Reach - .01f) for (int i = 0; i < 2; i++) world.Draw(id++, Light(end, .16f + .1f * (1 - into), false, i), Turned(time * 11, i));
        return id;
    }

    /// <summary>How many pieces a shield is drawn from.</summary>
    private const int Pieces = 14;

    /// <summary>A shield is a ring of light, so that one sees through the middle of it. It opens out as it comes up, turns, and flares a little at every beat.</summary>
    private static ulong Shield(BoxWorld world, in KeptUp kept, ulong id, Vector3 middle, Vector3 ahead, float wide, double now)
    {
        float opens = MathF.Min(1, kept.For / .15f), big = .035f + .02f * (1 - Into(kept));
        Vector3 right = Vector3.Normalize(new(-ahead.Z, 0, ahead.X + 1e-6f)), up = Vector3.Cross(right, ahead);
        for (int i = 0; i < Pieces; i++)
        {
            float turn = i * MathF.Tau / Pieces + (float)(now % 100) * .8f;
            world.Draw(id++, new Box(middle + (right * MathF.Cos(turn) + up * MathF.Sin(turn)) * (wide * opens), new Vector3(big), i % 2 == 0 ? Pale : Blue) { Shines = true }, Turned(turn, i));
        }
        return id;
    }

    private static float Into(in KeptUp kept) => kept.For / kept.With.Cast!.Keeps!.Every % 1;

    /// <summary>What you keep up, from your own hand as you see it.</summary>
    /// <param name="eyes">Where your eyes are.</param>
    /// <param name="looks">And which way they look.</param>
    /// <param name="high">How high they are above your feet.</param>
    internal static ulong Yours(BoxWorld world, Bodies bodies, Casting spells, ulong id, double now, Vector3 eyes, Vector3 looks, float high)
    {
        foreach (ref readonly KeptUp kept in spells.KeptUp)
        {
            if (!spells.IsYours(kept) || HandOf(bodies, spells, now) is not { } arm) continue;
            Vector3 right = Vector3.Normalize(new(-looks.Z, 0, looks.X + 1e-6f)), up = Vector3.Cross(right, looks), hand = Seen(arm, high);
            return kept.With.Name == Casting.Beam ? Beam(world, kept, id, eyes + right * hand.X + up * (hand.Y + .04f) - looks * (hand.Z - .08f), now) : Shield(world, kept, id, eyes + looks, looks, .44f, now);
        }
        return id;
    }

    /// <summary>Before your eyes your hand is a little lower and further out, as your weapon is.</summary>
    private static Vector3 Seen(WeaponArm arm, float eyes) => new Vector3(arm.Hand.X, arm.Hand.Y - eyes, -arm.Hand.Z) + new Vector3(-.02f, -.12f, -.12f);

    // In how many seconds your hand is up with a fireball, and how long the throw takes at the end of it. The motions run into each other for that long.
    private const float Rises = .35f, Throws = .3f, Lasts = 2.4f;

    // The motions of the beam and of the ward: when they are there, when what goes round is over, and when all of it is, in seconds.
    private const float Up = .5f, Round = 2.5f, Down = 2.9f;

    /// <summary>
    /// The motion of somebody who begins a beam or a shield, keeps it up or lets it down, and how far along it is. Null for any other spell. It comes up and goes down in
    /// the time that the spell takes for that, and goes round for as long as it is kept up.
    /// </summary>
    internal static (Move Move, float Into)? KeptMove(Doing doing)
    {
        if (doing.Attack is not { Cast.Keeps: not null } kept) return null;
        float into = doing.Is switch
        {
            DoingIs.Keeping => Up + MathF.Max(0, doing.Into - kept.WindUp) % (Round - Up),
            DoingIs.Recovery => Round + (Down - Round) * Math.Clamp(doing.Over, 0, 1),
            _ => Up * Math.Clamp(doing.Into / MathF.Max(.01f, kept.WindUp), 0, 1),
        };
        return (kept.Name == Casting.Beam ? Move.Beam : Move.Ward, into / Down);
    }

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
        if (KeptMove(yours) is { } kept)
        {
            // A ward is held before the chest, where you would only see your fingertips. So yours comes up further, and goes down again at the end.
            WeaponArm there = At(kept.Move, kept.Into);
            float raised = kept.Move != Move.Ward ? 0 : Swing.Eased(MathF.Min(1, MathF.Min(kept.Into * Down / Up, (1 - kept.Into) * Down / (Down - Round))));
            return there with { Hand = there.Hand + new Vector3(-.04f, .14f, .14f) * raised };
        }
        if (!yours.IsUnderWay) return At(Move.Bolt, Fighting.Part(2, yours.Over));
        float whole = MathF.Max(.01f, spell.WindUp), share = Math.Clamp(yours.Into / whole, 0, 1);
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
        Vector3 hand = Seen(arm, eyes), elbow = new(-.38f, -.62f, .05f), along = hand - elbow;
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
