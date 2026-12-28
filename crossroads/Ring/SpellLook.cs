using System.Numerics;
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

    /// <summary>Your own left hand as you see it: it comes up, gathers the spell and pushes it off. One that you hold ready stays in it.</summary>
    internal static ulong Hand(BoxWorld world, Doing yours, ulong id, double now)
    {
        if ((yours.Ready ?? yours.Attack) is not Attack spell) return id;
        bool burns = spell.Cast?.Bursts is not null, ready = yours.Ready is not null;
        float into = yours.IsUnderWay ? Math.Clamp(yours.Into / MathF.Max(.01f, spell.WindUp), 0, 1) : ready ? 1 : 0, over = ready || yours.IsUnderWay ? 0 : yours.Over;
        // One that was held ready is up already when it leaves.
        float up = ready || yours.IsRelease ? 1 : yours.IsUnderWay ? Swing.Eased(MathF.Min(1, yours.Into / MathF.Min(.25f, spell.WindUp))) : 1;
        up *= 1 - Swing.Eased((over - .25f) / .75f);
        Vector3 hand = Vector3.Lerp(new(-.34f, -.72f, -.45f), new(-.27f, -.25f, -.62f), up) + new Vector3(.05f, .06f, -.2f) * (over > 0 ? 1 - Swing.Eased(over) : 0);
        Vector3 elbow = new(-.38f, -.62f, .05f), arm = hand - elbow;
        Draw(new Box((hand + elbow) / 2, new(.09f, .09f, arm.Length()), Sleeve), RingLook.Along(arm with { Z = -arm.Z }));
        Draw(new Box(hand, new(.11f, .035f, .16f), Skin), Quaternion.CreateFromAxisAngle(Vector3.UnitX, .5f));
        if (into <= 0) return id;
        float size = (burns ? .085f : .05f) * (.3f + .7f * into) * (ready ? 1 + .08f * MathF.Sin((float)(now % 100) * 5) : 1);
        for (int i = 0; i < 2; i++) Draw(Light(hand + new Vector3(0, .05f + size / 2, -.03f), size, burns, i), Turned(ready ? (float)(now % 100) * 2 : into * 7, i));
        return id;

        void Draw(Box box, Quaternion turned) => world.Draw(id++, box, turned, RenderLayer.Viewmodel);
    }

    /// <summary>Two cubes, one bright and one of its colour, each turned another way, look round enough.</summary>
    private static Box Light(Vector3 at, float size, bool burns, int which) => new(at, new Vector3(size * (which == 0 ? 1 : .92f)), burns ? which == 0 ? Fire : Yellow : which == 0 ? Blue : Pale) { Shines = true };
    private static Quaternion Turned(float by, int which) => Quaternion.CreateFromYawPitchRoll(by + which * .8f, by * .7f + which * .8f, which * .6f);
}
