using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Presentation;
using RustyWorlds.Weather;

namespace Crossroads.Causeway;

/// <summary>
/// What there is to see and hear of the lightning over the downpour: the flash and its bolt at once, and the thunder when it gets here. The sounds are made by
/// <c>thunder-sounds.py</c>, out of noise. Nothing goes by any of this: what a strike does is the morning's own (<see cref="Downpour"/>).
/// </summary>
internal sealed class DownpourThunder : IDisposable
{
    /// <summary>How far thunder is heard here, how far off a bolt is still drawn, and for how long it stands, in metres and seconds.</summary>
    internal const double Heard = 15_000;

    /// <summary>How far off somebody can ask for a strike, so that its thunder is still clearly heard.</summary>
    internal const double TrialsTo = 12_000;
    private const double BoltsTo = 11_000, Stands = .22;

    /// <summary>Up to here it cracks, and from there on it only rumbles, in metres.</summary>
    private const double Cracks = 900, Rumbles = 4500;

    /// <summary>If the clock goes on by more seconds than this in one step, the player has lain down meanwhile.</summary>
    private const double Skips = 5;

    /// <summary>After so many seconds of play every one of them is over, and more than so many at once are only noise.</summary>
    private const double Longest = 15;
    private const int AtOnce = 8;

    /// <summary>The Engine lights so many places in the clouds at once.</summary>
    private const int InCloudsAtOnce = 8;

    private static readonly string[] Sounds = ["thunder-near.ogg", "thunder-between.ogg", "thunder-far.ogg"];
    private static readonly LightningFlash Flash = new() { Brightest = 1 };
    private static readonly Color White = new(.93f, .96f, 1, 1);

    private readonly IEngineContext engine;
    private readonly ulong lightId = BoxWorld.NextLight();
    private readonly Light light;
    private readonly AudioClip[] clips;
    private readonly List<Strike> flashes = [];
    private readonly List<Clap> claps = [];

    // Those whose light is still to be seen, with where each came down and how long ago.
    private readonly List<(Strike Strike, Vector3 Meets, double Metres, double Ago)> seen = [];

    // The sounds that may still be heard, and for how long each has been. The Engine lets go of no clip that is still playing.
    private readonly List<(AudioSignalHandle Sound, double Ago)> playing = [];
    private Thunder? thunder;
    private Strike? asked;
    private Vector3 ears;
    private float lit;

    private static long signals;

    internal DownpourThunder(IEngineContext engine)
    {
        this.engine = engine;
        light = engine.Graphics.CreateLight(new LightRequest(lightId, false, 0, Shines(-Vector3.UnitY, 0)));
        clips = [.. Sounds.Select(Open)];
    }

    private AudioClip Open(string name)
    {
        using Stream from = typeof(DownpourThunder).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"There is no sound {name}.");
        byte[] bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        using ContentReference sound = engine.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
        return engine.Audio.OpenClipFromContent(new(sound));
    }

    /// <summary>How bright it is just now where the player stands, from 0 to 1.</summary>
    internal float Bright { get; private set; }

    /// <summary>Over which places a cloud is lit from within just now, and how bright it is there, from 0 to 1. How far off that is, the picture shows by itself.</summary>
    internal IReadOnlyList<(Vector2 At, float Bright)> InClouds => inClouds;
    private readonly List<(Vector2 At, float Bright)> inClouds = [];

    /// <summary>Goes on by a step of play. The clock may have gone faster.</summary>
    internal void Step(Downpour rain, double now, float seconds, Vector3 ears)
    {
        this.ears = ears;
        thunder ??= new Thunder(rain.Lightning, Skips) { Heard = Heard };
        for (int i = seen.Count - 1; i >= 0; i--)
        {
            seen[i] = seen[i] with { Ago = seen[i].Ago + seconds };
            if (seen[i].Ago >= Flash.Lasts) seen.RemoveAt(i);
        }
        for (int i = playing.Count - 1; i >= 0; i--)
        {
            playing[i] = playing[i] with { Ago = playing[i].Ago + seconds };
            if (playing[i].Ago >= Longest) playing.RemoveAt(i);
        }
        if (asked is Strike trial) thunder.Add(trial);
        asked = null;
        thunder.Step(now, seconds, ears.X, ears.Z, flashes, claps);
        foreach (Strike strike in flashes) seen.Add((strike, rain.Meets(strike), strike.From(ears.X, ears.Z), 0));
        foreach (Clap clap in claps) Play(clap, ears);
    }

    /// <summary>Lightning that somebody asks for, so many metres ahead.</summary>
    internal string Trial(double now, Vector3 feet, Vector3 looking, double metres)
    {
        Vector2 way = new(looking.X, looking.Z);
        way = way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : -Vector2.UnitY;
        asked = new Strike(Nothing, now, feet.X + way.X * metres, feet.Z + way.Y * metres, now % 1);
        return DownpourWords.Flash(DownpourWords.Way(way.X, way.Y), metres);
    }

    /// <summary>What it comes from if it comes from no storm.</summary>
    private static readonly Front Nothing = new("trial", DownpourSkies.Fine, 0, 1, [new(0, 0, 0), new(0, 0, 0)], 1);

    private void Play(in Clap clap, Vector3 ears)
    {
        if (playing.Count >= AtOnce) return;
        AudioClip clip = clips[clap.Metres < Cracks ? 0 : clap.Metres < Rumbles ? 1 : 2];
        Vector3 way = Vector3.Normalize(new Vector3((float)(clap.Strike.X - ears.X), 0, (float)(clap.Strike.Z - ears.Z)) + Vector3.UnitY * 200);
        // It comes from that side, and how loud it is after so many kilometres is worked out here.
        playing.Add((engine.Audio.Emit(new($"thunder-{Interlocked.Increment(ref signals)}", new AudioSourceDescriptor(clip, AudioBus.Sfx, Loud(clap.Metres), (float)(.92 + .16 * clap.Strike.Draw), false, .7f, 1000,
            AudioRolloff.Linear, 0, AudioEmitterKind.World3d, ears + way * 20, 0, Vector3.Zero))), 0));
    }

    /// <summary>How loud thunder is after so many metres, from 1 to 0. Over the last four kilometres it fades to nothing.</summary>
    internal static float Loud(double metres) => (float)(1 / (1 + metres / 3500) * Math.Clamp((Heard - metres) / 4000, 0, 1));

    /// <summary>Lights the land for this moment, or not at all.</summary>
    internal void Light(bool goes)
    {
        (float strong, Vector3 from) = (0, Vector3.UnitY);
        inClouds.Clear();
        if (goes)
            foreach ((Strike strike, Vector3 meets, double metres, double ago) in seen)
            {
                if (Flash.Of(ago, metres, strike.Draw) is var one && one > strong) (strong, from) = (one, meets - ears);
                if (inClouds.Count < InCloudsAtOnce) inClouds.Add((new((float)strike.X, (float)strike.Z), Flash.Of(ago, 0, strike.Draw)));
            }
        Bright = strong;
        if (strong == lit) return;
        lit = strong;
        engine.Graphics.UpdateLight(new(light, new LightRequest(lightId, false, 0, Shines(-Vector3.Normalize(new Vector3(from.X, MathF.Max(400, new Vector2(from.X, from.Z).Length() * .5f), from.Z)), strong))));
    }

    private static LightDescriptor Shines(Vector3 way, float strong) =>
        new(LightKind.Directional, DownpourSky.Flashes, 7 * strong, strong > 0, Vector3.Zero, way, false, 0, 0, 0, 0, LightShadowIntent.Disabled);

    /// <summary>Draws every bolt that still stands, from the clouds to where it met something.</summary>
    internal void Draw(Action<Box, Quaternion> draw)
    {
        foreach ((Strike strike, Vector3 meets, double metres, double ago) in seen)
        {
            if (ago >= Stands || metres > BoltsTo) continue;
            Random dice = new((int)(strike.Draw * int.MaxValue));
            float cloud = strike.Front.Kind.Brings.Base, wide = (float)Math.Max(.3, metres * .0025);
            Vector3 last = meets;
            const int pieces = 16;
            for (int i = 1; i <= pieces; i++)
            {
                // The lowest pieces are the shortest, so that one who stands near it sees it bend.
                float part = MathF.Pow(i / (float)pieces, 1.7f), off = cloud * .035f * MathF.Sqrt(part);
                Vector3 next = meets + new Vector3(Aside(off * 3), (cloud - meets.Y) * part, Aside(off * 3));
                Piece(last, next, wide);
                if (i % 4 == 2) Piece(next, next + new Vector3(Aside(cloud * .16f * part + 6), -(cloud * .1f * part + 3), Aside(cloud * .16f * part + 6)), wide * .5f);
                last = next;
            }

            float Aside(float most) => ((float)dice.NextDouble() - .5f) * most;
        }

        void Piece(Vector3 from, Vector3 to, float wide)
        {
            Vector3 way = to - from;
            float length = way.Length();
            if (length < .01f) return;
            way /= length;
            Vector3 axis = Vector3.Cross(Vector3.UnitY, way);
            Quaternion turn = axis.LengthSquared() < 1e-8f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(way.Y, -1, 1)));
            draw(new Box((from + to) / 2, new(wide, length + wide * .5f, wide), White) { Shines = true }, turn);
        }
    }

    /// <summary>Ends whatever is still rolling, when the player goes to another scene.</summary>
    internal void Hush()
    {
        foreach ((AudioSignalHandle sound, _) in playing) engine.Audio.RetireOneShot(sound);
        playing.Clear();
    }

    public void Dispose()
    {
        Hush();
        foreach (AudioClip clip in clips) clip.Dispose();
        light.Dispose();
    }
}
