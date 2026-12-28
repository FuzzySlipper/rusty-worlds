using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>What there is to be seen of something that has gone off, for as long as it is.</summary>
/// <param name="At">Its middle.</param>
/// <param name="Reach">How far it went, in metres.</param>
/// <param name="Since">When that was, by the time of whoever keeps it.</param>
/// <param name="Cold">Whether it is a spark of magic, which leaves no smoke.</param>
internal readonly record struct Flash(Vector3 At, float Reach, double Since, bool Cold = false)
{
    private static readonly Color Spark = new(1, .75f, .2f, 1), Fire = new(1, .5f, .1f, 1), Smoke = new(.25f, .24f, .23f, 1), Pale = new(.75f, .9f, 1, 1), Blue = new(.35f, .6f, 1, 1);

    /// <summary>Draws it, and returns the next number that is free.</summary>
    /// <param name="world">What draws it.</param>
    /// <param name="id">The first number that is free.</param>
    /// <param name="along">How much of it is over, from 0 to 1.</param>
    internal ulong Draw(BoxWorld world, ulong id, float along)
    {
        float burns = 1 - along * (Cold ? 1.6f : 4), large = MathF.Min(1, Reach / 3), bits = Cold ? large : large * large;
        if (Cold && burns <= 0) return id;
        for (int i = 0; i < 9; i++)
        {
            // Bits that fly out and up, each its own way, and always the same for the same one.
            float turn = i * 2.4f, up = .35f + i % 3 * .3f, far = Reach * .45f * MathF.Sqrt(along) * (.6f + i % 4 * .15f);
            Vector3 to = At + new Vector3(MathF.Cos(turn) * far, up * far + along * .8f * large, MathF.Sin(turn) * far);
            world.Draw(id++, new Box(to, new Vector3((.55f * (1 - along) + .05f) * bits), Cold ? Blue : burns > 0 ? Fire : Smoke) { Shines = burns > 0 }, Quaternion.CreateFromYawPitchRoll(turn, up, along));
        }
        if (burns > 0) world.Draw(id++, new Box(At, new Vector3((1.6f * burns + .2f) * large), Cold ? Pale : Spark) { Shines = true }, Quaternion.CreateFromYawPitchRoll(.6f, .6f, 0));
        return id;
    }
}
