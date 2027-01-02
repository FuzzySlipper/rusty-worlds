using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// Draws the enemy, and what is in your hands. He has a real body if the table has one for his kind, and is made of boxes if not. His arm and weapon
/// are drawn just where the fight has them, because there the weapon itself can meet you. His legs and the way he leans are only for the eye.
/// </summary>
internal static class RingLook
{
    private static readonly Color Coat = new(.42f, .20f, .16f, 1), Trousers = new(.24f, .22f, .20f, 1), Skin = new(.80f, .62f, .48f, 1), Palm = new(.44f, .33f, .25f, 1), Steel = new(.78f, .80f, .84f, 1), Dull = new(.40f, .42f, .46f, 1),
        Wood = new(.40f, .27f, .15f, 1), Bright = new(.98f, .86f, .45f, 1), Strip = new(.85f, .25f, .15f, 1), Yours = new(.25f, .45f, .60f, 1), Sleeve = new(.26f, .32f, .38f, 1), Fur = new(.30f, .25f, .22f, 1), Smoke = new(.78f, .77f, .74f, 1), Dirt = new(.32f, .26f, .19f, 1);

    private static readonly Color Planks = new(.33f, .24f, .15f, 1), Dark = new(.03f, .03f, .04f, 1);

    private static readonly Vector3 RightShoulder = new(.24f, 1.42f, 0), LeftShoulder = new(-.24f, 1.42f, 0);

    /// <summary>Draws him, and returns the next number that is free.</summary>
    internal static ulong Draw(BoxWorld world, Fighter fight, ulong id, float walked, Bodies? bodies = null, double now = 0, string? who = null)
    {
        if (fight.Kind.Form == Form.Rat) return fight.IsOut ? id : Rat(world, fight, id, walked);
        // Whoever is through the gate isn't seen. What he let go of still lies there.
        if (fight.IsOut) return fight.Laid is { } left ? Weapon(world, fight, id, new(left.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -left.Yaw), Quaternion.Identity, 0), Holds.Of(fight, FightingBody.Flat(fight.Kind.Holds), 1), onBody: true, now) : id;
        // A giant is a man, only larger. His arms and his club are where the fight has them.
        float large = fight.Kind.Body.Height / 1.8f;
        if (bodies is not null && FightingBody.Show(bodies, fight, large, now, who) is { } shown) return Weapon(world, fight, id, shown.Stands, shown.Holds, onBody: true, now);
        (Quaternion lean, float sinks) = Lean(fight);
        Frame stands = new(fight.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -fight.Yaw), lean, sinks);
        Holds holds = Holds.Of(fight, fight.ArmDrawn(), large);
        return Weapon(world, fight, Boxes(world, fight, id, walked, stands, holds, large), stands, holds, onBody: false, now);
    }

    /// <summary>Where somebody stands, which way he faces, and how he is tipped over his feet.</summary>
    internal readonly record struct Frame(Vector3 Feet, Quaternion Faces, Quaternion Lean, float Sinks)
    {
        /// <summary>Where in the ring something is that is given as he sees it.</summary>
        internal Vector3 At(Vector3 his) => Feet + Vector3.Transform(Vector3.Transform(new Vector3(his.X, his.Y - Sinks * MathF.Min(1, his.Y), -his.Z), Faces), Lean);

        // One box of him, given as he sees it: to his right, up and ahead.
        internal ulong Part(BoxWorld world, ulong id, Vector3 at, Vector3 size, Color color, Quaternion turn)
        {
            world.Draw(id, new Box(At(at), size, color), Lean * Faces * turn);
            return id + 1;
        }
    }

    /// <summary>What his hands are at: his weapon's arm, his left hand, and for a bow the string and how far it is drawn.</summary>
    internal readonly record struct Holds(WeaponArm Arm, Vector3 Left, Vector3 String, float Draws)
    {
        internal static Holds Of(Fighter fight, in WeaponArm arm, float large, float reach = 1f)
        {
            Held held = fight.Kind.Holds;
            // With a bow the left hand is the one in front, and the right draws the string to just before his chin.
            float draws = held != Held.Bow || !fight.DrawsBack ? 0 : fight.Holds ? 1 : Swing.Eased(fight.Into / (fight.Values.CommitsAt * .8f));
            Vector3 left = held switch
            {
                // With empty hands the left one goes along with the right while he guards, and else it is held before him.
                Held.Nothing => Vector3.Lerp(reach == 1f ? new(-.2f, 1.25f, .34f) : new Vector3(-.2f, 1.25f, .34f) * reach, arm.Hand * new Vector3(-1, 1, 1), fight.GuardUp),
                Held.Bow => arm.Hand,
                Held.Gun => arm.Hand + arm.Blade * .2f,
                Held.Axe => arm.Hand - arm.Blade * .25f,
                _ => new Vector3(-.32f, 1.02f, .22f) * (reach == 1f ? large : large * reach),
            };
            return new(arm, left, arm.Hand - arm.Blade * (.16f + .2f * draws), draws);
        }
    }

    /// <summary>The man himself in boxes, for a kind that has no body.</summary>
    private static ulong Boxes(BoxWorld world, Fighter fight, ulong id, float walked, Frame stands, in Holds holds, float large)
    {
        WeaponArm arm = holds.Arm;
        bool bow = fight.Kind.Holds == Held.Bow;
        // He leans into a blow and away from it, and one can read a cut from the turn of his chest.
        float twist = Math.Clamp(-arm.Hand.X / large * .5f + .1f, -.4f, .4f), forward = Math.Clamp(arm.Hand.Z / large - .2f, -.25f, .4f) * .35f;
        float step = MathF.Sin(walked * 5) * .16f;

        Body(new(.12f, .43f, step), new(.17f, .86f, .19f), Trousers, Quaternion.Identity);
        Body(new(-.12f, .43f, -step), new(.17f, .86f, .19f), Trousers, Quaternion.Identity);
        Quaternion chest = Quaternion.CreateFromAxisAngle(Vector3.UnitY, twist) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -forward);
        Body(new(0, 1.14f, forward * .3f), new(.44f, .6f, .25f), Coat, chest);
        Body(new(0, 1.62f, forward * .5f), new(.22f, .26f, .23f), Skin, Quaternion.Identity);
        Body(new(0, 1.63f, forward * .5f + .12f), new(.14f, .05f, .02f), Trousers, Quaternion.Identity);

        Limb((RightShoulder + new Vector3(0, 0, forward * .4f)) * large, bow ? holds.String : arm.Hand, .11f * large, Coat);
        Limb((LeftShoulder + new Vector3(0, 0, forward * .4f)) * large, holds.Left, .11f * large, Coat);
        return id;

        void Body(Vector3 at, Vector3 size, Color color, Quaternion turn) => id = stands.Part(world, id, at * large, size * large, color, turn);
        void Limb(Vector3 from, Vector3 to, float thick, Color color) => id = stands.Part(world, id, (from + to) / 2, new(thick, thick, MathF.Max(.02f, Vector3.Distance(from, to))), color, Along(to - from));
    }

    /// <summary>What he strikes with, just where the fight has it.</summary>
    /// <param name="onBody">Whether he has hands of his own. Then a fist is only marked.</param>
    private static ulong Weapon(BoxWorld world, Fighter fight, ulong id, Frame stands, in Holds holds, bool onBody, double now)
    {
        Kind kind = fight.Kind;
        (WeaponArm arm, Vector3 left, Vector3 string_, float draws) = holds;
        bool axe = kind.Holds == Held.Axe, empty = kind.Holds == Held.Nothing, bow = kind.Holds == Held.Bow, gun = kind.Holds == Held.Gun;
        // His weapon is as long as the blow has it drawn, which is much the same for all of them.
        if (kind.Casts) return SpellLook.InHand(world, fight, id, stands, holds, now);
        float length = kind.Form.LengthOf(fight.UnderWay?.Blow ?? kind.Blows[0], fight.Drawn);
        Color blade = fight.UnderWay is { Committed: not null } ? Bright : Steel;
        Vector3 tip = arm.Hand + arm.Blade * length;
        if (kind.Form == Form.Giant)
        {
            Limb(arm.Hand - arm.Blade * .4f, arm.Hand + arm.Blade * (length * .5f), .16f, Wood);
            Limb(arm.Hand + arm.Blade * (length * .4f), tip, .32f, fight.UnderWay is { Committed: not null } ? Bright : Wood);
        }
        else if (empty && onBody)
        {
            // His own hands show where they are, and a bright band says when he means it.
            if (fight.UnderWay is { Committed: not null }) Turned(arm.Hand + arm.Blade * .04f, new(.12f, .12f, .05f), Bright, arm.Blade);
        }
        else if (empty)
        {
            Color fist = fight.UnderWay is { Committed: not null } ? Bright : Skin;
            foreach (Vector3 hand in (ReadOnlySpan<Vector3>)[arm.Hand, left])
                if (fight.AtFirst) Turned(hand + arm.Blade * .06f, new(.1f, .03f, .2f), Skin, arm.Blade);
                else Turned(hand + arm.Blade * .04f, new(.11f, .11f, .12f), hand == arm.Hand ? fist : Skin, arm.Blade);
        }
        else if (bow)
        {
            // Two limbs that bend back as he draws, the string, and the arrow while he has one on it.
            Vector3 across = Vector3.Normalize(Vector3.Cross(Vector3.Cross(arm.Blade, Vector3.UnitY), arm.Blade));
            for (int side = 1; side >= -1; side -= 2)
            {
                Vector3 end = arm.Hand + across * (side * (.72f - .1f * draws)) - arm.Blade * (.14f + .12f * draws);
                Limb(arm.Hand, end, .04f, Wood);
                Limb(end, string_, .012f, Steel);
            }
            if (fight.DrawsBack) Limb(string_, string_ + arm.Blade * .72f, .025f, blade);
        }
        else if (gun)
        {
            Limb(arm.Hand - arm.Blade * .35f, arm.Hand + arm.Blade * .1f, .08f, Wood);
            Limb(arm.Hand + arm.Blade * .05f, tip, .045f, fight.UnderWay is { Committed: not null } ? Bright : Dull);
            if (fight.Is == DoingIs.Recovery && fight.Into < .08f) Turned(tip + arm.Blade * .15f, new(.22f, .22f, .3f), Bright, arm.Blade);
            // Its smoke hangs before him for a while, and shows where he fired from.
            else if (fight.Is == DoingIs.Recovery) Turned(kind.Form.Back(Blow.Shot).Hand + Vector3.UnitZ * (length + .3f + .3f * fight.Into), new Vector3(.25f, .22f, .3f) * (1 + fight.Into), Smoke, Vector3.UnitZ);
        }
        else if (axe)
        {
            Limb(arm.Hand - arm.Blade * .3f, tip, .045f, Wood);
            Turned(arm.Hand + arm.Blade * (length - .1f), new(.05f, .3f, .2f), blade, arm.Blade);
        }
        else
        {
            Limb(arm.Hand - arm.Blade * .12f, arm.Hand + arm.Blade * .06f, .05f, Wood);
            Turned(arm.Hand + arm.Blade * .08f, new(.2f, .05f, .04f), Wood, arm.Blade);
            Limb(arm.Hand + arm.Blade * .1f, tip, .045f, blade);
            if (kind.HasSpells) id = SpellLook.InHand(world, fight, id, stands, holds, now);
        }
        return id;

        void Limb(Vector3 from, Vector3 to, float thick, Color color) => Turned((from + to) / 2, new(thick, thick, MathF.Max(.02f, Vector3.Distance(from, to))), color, to - from);
        void Turned(Vector3 middle, Vector3 size, Color color, Vector3 along) => id = stands.Part(world, id, middle, size, color, Along(along));
    }

    /// <summary>A rat, with its legs and its tail. Its jaws are what the fight has as its weapon, and open while it draws back.</summary>
    private static ulong Rat(BoxWorld world, Fighter rat, ulong id, float walked)
    {
        (Quaternion lean, _) = Lean(rat);
        Quaternion faces = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -rat.Yaw);
        bool committed = rat.UnderWay is { Committed: not null };
        WeaponArm arm = rat.ArmDrawn();
        float gapes = rat.Holds || rat.Is == DoingIs.Strike ? .45f : rat.DrawsBack ? .45f * Swing.Eased(rat.Into / rat.Values.Warning) : 0, step = MathF.Sin(walked * 14) * .06f;
        // It crouches before it leaps, and in the air its nose is up.
        Quaternion pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, rat.Rise > 0 ? .3f : rat.Wavers ? -.22f : -.1f * gapes);
        float ahead = arm.Hand.Z;
        Part(new(0, .2f, -.06f), new(.2f, .2f, .44f), Fur, Quaternion.Identity);
        Part(new(0, .26f, ahead), new(.13f, .12f, .17f), Fur, Quaternion.CreateFromAxisAngle(Vector3.UnitX, gapes));
        Part(new(0, .19f, ahead + .03f), new(.09f, .03f, .15f), Skin, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -gapes));
        Part(new(0, .215f, ahead + .1f), new(.05f, .05f, .02f), committed ? Bright : Steel, Quaternion.Identity);
        Part(new(.05f, .34f, ahead - .06f), new(.05f, .06f, .02f), Skin, Quaternion.Identity);
        Part(new(-.05f, .34f, ahead - .06f), new(.05f, .06f, .02f), Skin, Quaternion.Identity);
        foreach (float right in (ReadOnlySpan<float>)[.08f, -.08f])
            foreach (float along in (ReadOnlySpan<float>)[.1f, -.22f]) Part(new(right, .05f, along + (right > 0 == along > 0 ? step : -step)), new(.05f, .12f, .05f), Fur, Quaternion.Identity);
        Part(new(0, .16f, -.48f), new(.035f, .035f, .42f), Skin, Quaternion.Identity);
        return id;

        void Part(Vector3 at, Vector3 size, Color color, Quaternion turn)
        {
            Vector3 its = Vector3.Transform(new Vector3(at.X, at.Y, -at.Z), pitch);
            world.Draw(id++, new Box(rat.Feet + Vector3.UnitY * rat.Rise + Vector3.Transform(Vector3.Transform(its, faces), lean), size, color), lean * faces * pitch * turn);
        }
    }

    /// <summary>The gate in the wall behind them, for those who run and those who have yielded. Shut it has a bar across it, and open one sees the dark behind it.</summary>
    internal static ulong Gate(BoxWorld world, ulong id, bool open)
    {
        const float half = .95f, high = 2.3f, wall = -10;
        for (int side = -1; side <= 1; side += 2)
        {
            Part(new(side * (half + .1f), high / 2, wall + .08f), new(.2f, high, .2f), Wood);
            // A leaf of it, across its half of the way or back along the wall.
            Part(new(open ? side * (half * 1.5f + .22f) : side * half / 2, high / 2, wall + (open ? .06f : .05f)), new(half - .02f, high, .06f), Planks);
            for (int i = 0; i < 2; i++) Part(new(open ? side * (half * 1.5f + .22f) : side * half / 2, .5f + i * 1.3f, wall + .1f), new(half - .06f, .08f, .04f), Dull);
        }
        Part(new(0, high + .1f, wall + .08f), new(2 * half + .4f, .2f, .2f), Wood);
        if (open) Part(new(0, high / 2, wall + .01f), new(2 * half, high, .02f), Dark);
        else Part(new(0, 1.15f, wall + .16f), new(2 * half + .1f, .14f, .08f), Dull);
        return id;

        void Part(Vector3 at, Vector3 size, Color color) => world.Draw(id++, new Box(at, size, color), Quaternion.Identity);
    }

    /// <summary>Which way a struck body leans, and how far it sinks: the way the weapon went that struck it.</summary>
    private static (Quaternion Lean, float Sinks) Lean(Fighter fight)
    {
        Vector3 way = fight.Thrown with { Y = 0 };
        float across = way.Length(), much = 0, sinks = 0;
        if (fight.Is == DoingIs.Down)
        {
            float down = Swing.Eased(fight.Into / .45f) * (1 - Swing.Eased((fight.Into - (Fighter.Lies - .5f)) / .5f));
            // Struck straight down, he buckles before he lies.
            (much, sinks) = (down * MathF.PI / 2 * .97f, across < .2f ? down * .35f : 0);
            if (across < .2f) way = -Facing.Forward(fight.Yaw);
        }
        // In boxes he only goes down, and up again.
        else if (fight.Is == DoingIs.Free && fight.Bout == Bout.Kneels) sinks = .46f * Swing.Eased(fight.BoutFor / Fighter.KneelsDown);
        else if (fight.Is == DoingIs.Free && fight.Bout == Bout.Leaves) sinks = .46f * (1 - Swing.Eased(fight.BoutFor / Fighter.RisesFor));
        else if (fight.Is == DoingIs.Stagger) (much, sinks) = (MathF.Sin(MathF.PI * MathF.Min(1, fight.Into / Fighter.Staggered)) * .45f * across, MathF.Sin(MathF.PI * MathF.Min(1, fight.Into / Fighter.Staggered)) * .25f * (1 - across * .5f));
        else if (fight.Is == DoingIs.Flinch) much = MathF.Sin(MathF.PI * MathF.Min(1, fight.Into / Fighter.Flinches)) * .22f;
        // One who doesn't flinch goes on with what he is at, and all of it is seen.
        else if (fight.SinceStruck < Fighter.Jolts) much = MathF.Sin(MathF.PI * fight.SinceStruck / Fighter.Jolts) * .05f;
        if (much == 0 || way.LengthSquared() < 1e-6f) return (Quaternion.Identity, sinks);
        way = Vector3.Normalize(way);
        return (Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way)), much), sinks);
    }

    /// <summary>Draws what flies, and what is left where it struck: an arrow sticks, and a ball throws up dirt.</summary>
    internal static ulong Flying(BoxWorld world, Shot shot, ulong id)
    {
        Vector3 way = new(shot.Way.X, shot.Way.Y, -shot.Way.Z);
        if (shot.IsBall)
        {
            // It is too fast to be seen, but for a streak behind it.
            if (shot.Flies) world.Draw(id++, new Box(shot.At - shot.Way * .8f, new(.03f, .03f, 1.6f), Bright), Along(way));
            else if (shot.Rested < .5f && shot.Seen.Came is not (Came.Shot or Came.AnotherOne)) world.Draw(id++, new Box(shot.At - shot.Way * .1f + Vector3.UnitY * (.5f * shot.Rested), new Vector3(.2f, .26f, .2f) * (1 + shot.Rested * 2), Dirt), Quaternion.Identity);
            return id;
        }
        if (!shot.Flies && shot.Seen.Came is Came.Shot or Came.AnotherOne) return id;
        world.Draw(id++, new Box(shot.At - shot.Way * .36f, new(.025f, .025f, .72f), Wood), Along(way));
        world.Draw(id++, new Box(shot.At - shot.Way * .66f, new(.09f, .09f, .12f), Smoke), Along(way));
        return id;
    }

    /// <summary>The turn that has a box's length go along a way that is given as he sees it.</summary>
    internal static Quaternion Along(Vector3 way)
    {
        Vector3 to = Vector3.Normalize(new Vector3(way.X, way.Y, -way.Z));
        float right = MathF.Atan2(-to.X, -to.Z), up = MathF.Asin(Math.Clamp(to.Y, -1, 1));
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, right) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, up);
    }

    /// <summary>Draws what is in your hand, as it is seen from your eyes. It is there for the look alone.</summary>
    internal static ulong Hand(BoxWorld world, YourSide yours, ulong id, float eyes, bool leftToo = true)
    {
        WeaponArm arm = yours.ArmDrawn();
        // A blow that is caught drives your arms in, toward your eyes.
        float caught = yours.SinceCaught < YourSide.Jolts ? MathF.Sin(MathF.PI * yours.SinceCaught / YourSide.Jolts) : 0;
        // Before your eyes it is held a little lower and further out than he sees it, so that it doesn't hide him.
        // Empty hands are short, and would be under the edge of the picture there.
        Vector3 hand = Seen(arm.Hand) + (yours.Holding == Held.Nothing ? new Vector3(.02f, .05f, -.2f) : new Vector3(.02f, -.12f, -.12f)) + new Vector3(0, -.05f, .16f) * caught;
        Vector3 blade = new(arm.Blade.X, arm.Blade.Y, -arm.Blade.Z), tip = hand + blade * .85f;
        Quaternion turn = Along(arm.Blade);
        if (yours.Holding == Held.Nothing)
        {
            // The left one goes along with the right while you guard, and else it waits lower down.
            Vector3 left = Vector3.Lerp(new(-.22f, -.4f, -.58f), hand * new Vector3(-1, 1, 1), yours.Height);
            foreach (Vector3 one in (ReadOnlySpan<Vector3>)[hand, left])
            {
                if (one == left && !leftToo) continue;
                // Open hands reach for a weapon, and fists cover.
                if (yours.AtFirst) Draw(one + blade * .07f, new(.1f, .03f, .19f), Palm, turn);
                else Draw(one, new(.1f, .1f, .11f), Palm, turn);
                Forearm(one, one == hand ? .34f : -.34f);
            }
            return id;
        }
        Draw(hand + blade * .02f, new(.045f, .045f, .2f), Wood, turn);
        Draw(hand + blade * .12f, new(.18f, .035f, .035f), Wood, turn);
        Draw((hand + blade * .13f + tip) / 2, new(.05f, .014f, .72f), Dull, turn);
        Forearm(hand, .34f);
        return id;

        void Forearm(Vector3 to, float right)
        {
            Vector3 elbow = new(right, -.62f, .05f), along = to - elbow;
            Draw((to + elbow) / 2, new(.09f, .09f, along.Length()), Sleeve, Along(new(along.X, along.Y, -along.Z)));
        }

        Vector3 Seen(Vector3 at) => new(at.X, at.Y - eyes, -at.Z);
        void Draw(Vector3 at, Vector3 size, Color color, Quaternion turned) => world.Draw(id++, new Box(at, size, color), turned, RenderLayer.Viewmodel);
    }

    /// <summary>Lays on the floor what a blow counted in at that moment, a lane or the piece of a ring that goes round with the blade, and where you stood.</summary>
    internal static ulong Floor(BoxWorld world, Seen blow, Moment at, ulong id)
    {
        Vector3 foe = new(at.Foe.X, .012f, at.Foe.Y), ahead = Facing.Forward(at.Yaw);
        if (at.Reaches > 0 && Swing.SideOf(blow.Blow) != 0 && blow.Foe.Counts != Counts.AimedAtYou)
        {
            const int Rays = 6;
            for (int i = 0; i <= Rays; i++)
            {
                Vector2 to = Vector2.Lerp(at.Far, at.Front, i / (float)Rays) - at.Hand;
                world.Draw(id++, new Box(new(at.Hand.X + to.X / 2, .012f, at.Hand.Y + to.Y / 2), new(.05f, .01f, to.Length()), Strip), Facing.Yaw(new(to.X, 0, to.Y)));
            }
        }
        else if (at.Reaches > 0) world.Draw(id++, new Box(foe + ahead * (at.Reaches / 2), new(blow.Curve.ToSide * 2, .01f, at.Reaches), Strip), at.Yaw);
        world.Draw(id++, new Box(new(at.You.X, .02f, at.You.Y), new(.16f, .02f, .16f), Yours));
        return id;
    }
}
