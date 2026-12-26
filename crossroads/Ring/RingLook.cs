using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// Draws the enemy from boxes, and what is in your hands. His arm and weapon are drawn just where the fight has them, because there the weapon
/// itself can meet you. His legs and the way he leans are only for the eye.
/// </summary>
internal static class RingLook
{
    private static readonly Color Coat = new(.42f, .20f, .16f, 1), Trousers = new(.24f, .22f, .20f, 1), Skin = new(.80f, .62f, .48f, 1), Steel = new(.78f, .80f, .84f, 1), Dull = new(.40f, .42f, .46f, 1),
        Wood = new(.40f, .27f, .15f, 1), Bright = new(.98f, .86f, .45f, 1), Strip = new(.85f, .25f, .15f, 1), Yours = new(.25f, .45f, .60f, 1), Sleeve = new(.26f, .32f, .38f, 1);

    private static readonly Vector3 RightShoulder = new(.24f, 1.42f, 0), LeftShoulder = new(-.24f, 1.42f, 0);

    /// <summary>Draws him, and returns the next number that is free.</summary>
    internal static ulong Draw(BoxWorld world, RingFight fight, ulong id, float walked)
    {
        bool axe = fight.Armed == RingValues.Axe;
        (Quaternion lean, float sinks) = Lean(fight);
        Quaternion faces = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -fight.Yaw);
        // He leans into a blow and away from it, and one can read a cut from the turn of his chest.
        Swing.Arm arm = fight.ArmNow();
        float twist = Math.Clamp(-arm.Hand.X * .5f + .1f, -.4f, .4f), forward = Math.Clamp(arm.Hand.Z - .2f, -.25f, .4f) * .35f;
        float step = MathF.Sin(walked * 5) * .16f;

        Part(new(.12f, .43f, step), new(.17f, .86f, .19f), Trousers, Quaternion.Identity);
        Part(new(-.12f, .43f, -step), new(.17f, .86f, .19f), Trousers, Quaternion.Identity);
        Quaternion chest = Quaternion.CreateFromAxisAngle(Vector3.UnitY, twist) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -forward);
        Part(new(0, 1.14f, forward * .3f), new(.44f, .6f, .25f), Coat, chest);
        Part(new(0, 1.62f, forward * .5f), new(.22f, .26f, .23f), Skin, Quaternion.Identity);
        Part(new(0, 1.63f, forward * .5f + .12f), new(.14f, .05f, .02f), Trousers, Quaternion.Identity);

        Limb(RightShoulder + new Vector3(0, 0, forward * .4f), arm.Hand, .11f, Coat);
        Limb(LeftShoulder + new Vector3(0, 0, forward * .4f), axe ? arm.Hand - arm.Blade * .25f : new(-.32f, 1.02f, .22f), .11f, Coat);
        // His weapon is as long as the blow has it drawn, which is much the same for all of them.
        float length = Swing.LengthOf(fight.UnderWay?.Blow ?? Blow.Above, fight.Drawn);
        Color blade = fight.UnderWay is { Committed: not null } ? Bright : Steel;
        Vector3 tip = arm.Hand + arm.Blade * length;
        if (axe)
        {
            Limb(arm.Hand - arm.Blade * .3f, tip, .045f, Wood);
            Turned(arm.Hand + arm.Blade * (length - .1f), new(.05f, .3f, .2f), blade, arm.Blade);
        }
        else
        {
            Limb(arm.Hand - arm.Blade * .12f, arm.Hand + arm.Blade * .06f, .05f, Wood);
            Turned(arm.Hand + arm.Blade * .08f, new(.2f, .05f, .04f), Wood, arm.Blade);
            Limb(arm.Hand + arm.Blade * .1f, tip, .045f, blade);
        }
        return id;

        // One box of him, given as he sees it: to his right, up and ahead.
        void Part(Vector3 at, Vector3 size, Color color, Quaternion turn)
        {
            Vector3 his = new(at.X, at.Y - sinks * MathF.Min(1, at.Y), -at.Z);
            world.Draw(id++, new Box(fight.Feet + Vector3.Transform(Vector3.Transform(his, faces), lean), size, color), lean * faces * turn);
        }

        void Limb(Vector3 from, Vector3 to, float thick, Color color) => Turned((from + to) / 2, new(thick, thick, MathF.Max(.02f, Vector3.Distance(from, to))), color, to - from);
        void Turned(Vector3 middle, Vector3 size, Color color, Vector3 along) => Part(middle, size, color, Along(along));
    }

    /// <summary>Which way a struck body leans, and how far it sinks: the way the weapon went that struck it.</summary>
    private static (Quaternion Lean, float Sinks) Lean(RingFight fight)
    {
        Vector3 way = fight.Thrown with { Y = 0 };
        float across = way.Length(), much = 0, sinks = 0;
        if (fight.Does == Doing.Fallen)
        {
            float down = RingFight.Eased(fight.Into / .45f) * (1 - RingFight.Eased((fight.Into - (RingFight.Lies - .5f)) / .5f));
            // Struck straight down, he buckles before he lies.
            (much, sinks) = (down * MathF.PI / 2 * .97f, across < .2f ? down * .35f : 0);
            if (across < .2f) way = -Facing.Forward(fight.Yaw);
        }
        else if (fight.Does == Doing.Staggered) (much, sinks) = (MathF.Sin(MathF.PI * MathF.Min(1, fight.Into / RingFight.Staggers)) * .45f * across, MathF.Sin(MathF.PI * MathF.Min(1, fight.Into / RingFight.Staggers)) * .25f * (1 - across * .5f));
        else if (fight.SinceStruck < RingFight.Flinches) much = MathF.Sin(MathF.PI * fight.SinceStruck / RingFight.Flinches) * .22f;
        if (much == 0 || way.LengthSquared() < 1e-6f) return (Quaternion.Identity, sinks);
        way = Vector3.Normalize(way);
        return (Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way)), much), sinks);
    }

    /// <summary>The turn that has a box's length go along a way that is given as he sees it.</summary>
    private static Quaternion Along(Vector3 way)
    {
        Vector3 to = Vector3.Normalize(new Vector3(way.X, way.Y, -way.Z));
        float right = MathF.Atan2(-to.X, -to.Z), up = MathF.Asin(Math.Clamp(to.Y, -1, 1));
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, right) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, up);
    }

    /// <summary>Draws what is in your hand, as it is seen from your eyes. It is there for the look alone.</summary>
    internal static ulong Hand(BoxWorld world, RingFight fight, ulong id, float eyes, float warning, float recovery)
    {
        float into = fight.YouInto / MathF.Max(.01f, fight.YouDo == YourDoing.Warning ? warning : recovery);
        // The arm goes back for the first half of the time until the hit point, and comes round in the second.
        Swing.Arm arm = fight.YouDo switch
        {
            YourDoing.Warning when into < .55f => Swing.Between(Swing.AtRest, Swing.Back(fight.YourBlow), RingFight.Eased(into / .55f)),
            YourDoing.Warning => Swing.Struck(fight.YourBlow, (into - .55f) / .45f),
            YourDoing.Recovery => RingFight.Runs(fight.YourBlow, into),
            _ => Swing.AtRest,
        };
        // Before your eyes it is held a little lower and further out than he sees it, so that it doesn't hide him.
        Vector3 hand = Seen(arm.Hand) + new Vector3(.02f, -.12f, -.12f);
        Vector3 blade = new(arm.Blade.X, arm.Blade.Y, -arm.Blade.Z), tip = hand + blade * .85f;
        Quaternion turn = Along(arm.Blade);
        Draw(hand + blade * .02f, new(.045f, .045f, .2f), Wood, turn);
        Draw(hand + blade * .12f, new(.18f, .035f, .035f), Wood, turn);
        Draw((hand + blade * .13f + tip) / 2, new(.05f, .014f, .72f), Dull, turn);
        Vector3 elbow = new(.34f, -.62f, .05f), along = hand - elbow;
        Draw((hand + elbow) / 2, new(.09f, .09f, along.Length()), Sleeve, Along(new(along.X, along.Y, -along.Z)));
        return id;

        Vector3 Seen(Vector3 at) => new(at.X, at.Y - eyes, -at.Z);
        void Draw(Vector3 at, Vector3 size, Color color, Quaternion turned) => world.Draw(id++, new Box(at, size, color), turned, RenderLayer.Viewmodel);
    }

    /// <summary>Lays the strip of a blow on the floor, as far as it counted at that moment, and where you stood.</summary>
    internal static ulong Floor(BoxWorld world, Seen blow, Moment at, ulong id)
    {
        Vector3 foe = new(at.Foe.X, .012f, at.Foe.Y), ahead = Facing.Forward(at.Yaw);
        if (at.Reaches > 0) world.Draw(id++, new Box(foe + ahead * (at.Reaches / 2), new(blow.Curve.ToSide * 2, .01f, at.Reaches), Strip), at.Yaw);
        world.Draw(id++, new Box(new(at.You.X, .02f, at.You.Y), new(.16f, .02f, .16f), Yours));
        return id;
    }
}
