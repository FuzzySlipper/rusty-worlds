using System.Numerics;
using Crossroads.Bodily;
using Rusty.Engine;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>How people strike outside the ring, over the real Engine and with the files that are shipped.</summary>
public sealed class WeaponTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;

    public static TheoryData<string> Weapons => new("cudgel", "sword", "knife", "hammer", "fists");

    /// <summary>Whatever body they have, the arm is back before the blow and out ahead when it falls, the weapon is in the fist that strikes all the time, the feet stay where they are, and nothing jumps before or after.</summary>
    [Theory, MemberData(nameof(Weapons))]
    public void TheHandIsOutAheadWhenTheBlowFalls(string with)
    {
        (Weapon weapon, float falls, float recovers) = with switch
        {
            "cudgel" => (Weapon.Cudgel, .5f, .8f), "sword" => (Weapon.Sword, .25f, .35f), "knife" => (Weapon.Knife, .3f, .8f), "hammer" => (Weapon.Hammer, .35f, .45f), _ => (Weapon.Fists, .2f, .3f),
        };
        WaterTests.Each((bodies, world, who, id, where, fist) =>
        {
            (float back, float ahead, float off, float calm, float strikes, float slides, float held) = (9, 0, 0, 0, 0, 0, 0);
            Vector3[]? before = null;
            string when = "";
            for (int step = 0; step < 60 * 5; step++)
            {
                // One blow after another for two seconds and a half, as in a fight.
                float now = step * Second, since = now - 1, lasts = falls + recovers;
                Blowing? blow = since >= 0 && since < 2.5f ? new(weapon.After((uint)(since / lasts)), since % lasts, falls, recovers) : null;
                bodies.Show(id, who, blow?.Move ?? Move.Stand, default, 0, now, null, 0, blow?.Along);
                bodies.Wields(100, id, weapon, blow);
                world.Publish();
                if (weapon.Parts.Length == 0) Assert.Null(world.HangsOn(100));
                for (int i = 0; i < weapon.Parts.Length; i++)
                {
                    // Where the weapon is held, from where this piece of it is and where in the weapon it belongs.
                    Transform part = WaterTests.OnRightHand(world, id, 100 + (ulong)i);
                    Assert.Equal(weapon.Parts[i].Size, part.Scale);
                    held = MathF.Max(held, Vector3.Distance(part.Translation - Vector3.Transform(weapon.Parts[i].Centre, part.Rotation), fist()));
                }
                Vector3[] all = where();
                float reaches = Vector3.Dot(all[WaterTests.RightHand], Facing.Forward(0));
                (float moved, float slid) = (0, 0);
                WaterTests.Moved(all, before, ref moved, ref slid);
                if (blow is { Now.Part: 1 }) strikes = MathF.Max(strikes, moved);
                else if (moved > calm) (calm, when) = (moved, $"{since:0.00} {blow?.Move} {blow?.Now.Part}");
                slides = MathF.Max(slides, slid);
                if (blow is { } at)
                {
                    back = MathF.Min(back, reaches);
                    if (MathF.Abs(at.Into - falls) < Second / 2)
                    {
                        ahead = reaches;
                        Grip wants = weapon.Hands(at, bodies.ReachOf(id)).Right;
                        off = MathF.Max(off, Vector3.Distance(all[WaterTests.RightHand], new(wants.At.X, wants.At.Y, -wants.At.Z)));
                    }
                }
                before = all;
            }
            says.WriteLine($"cost {who,-8} {with}: reach {bodies.ReachOf(id):0.00}, wrist from {back * 100:0} to {ahead * 100:0} cm ahead, {off * 100:0} cm from the handle, that {held * 1000:0} mm from the fist, jumps {calm * 1000:0} mm at {when} and {strikes * 1000:0} in the strike, feet slide {slides * 1000:0.0} mm");
            return ahead > .3f && ahead - back > .2f && off < .12f && held < .03f && calm < .19f && slides < .012f;
        });
    }
}
