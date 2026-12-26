using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>
/// The lights of the night: the moon, the lamp at the inn, the watchman's lantern, and the keeper's candle when she is up. In the morning it gets light.
/// They are drawn, and the same ones say how easy somebody is to see. So all but the sky throw shadows.
/// </summary>
internal sealed class NightLights : IDisposable
{
    private static readonly Vector3 Flame = new(1, .72f, .42f);
    private readonly IEngineContext engine;
    private readonly (ulong Id, Light Light)[] lights;

    internal NightLights(IEngineContext engine)
    {
        this.engine = engine;
        lights = new (ulong, Light)[Count];
        for (int i = 0; i < lights.Length; i++)
        {
            ulong id = BoxWorld.NextLight();
            lights[i] = (id, engine.Graphics.CreateLight(new LightRequest(id, false, 0, Of(i, default, .1f, false))));
        }
    }

    internal const int Count = 5;

    internal void Show(Night night)
    {
        for (int i = 0; i < lights.Length; i++) engine.Graphics.UpdateLight(new(lights[i].Light, new LightRequest(lights[i].Id, false, 0, Of(i, night.Lantern, night.Sky, night.Candle))));
    }

    /// <summary>All of them as they are now, written into the room given for them.</summary>
    internal static ReadOnlyMemory<LightDescriptor> Now(LightDescriptor[] into, Night night)
    {
        Vector3 lantern = night.Lantern;
        for (int i = 0; i < Count; i++) into[i] = Of(i, lantern, night.Sky, night.Candle);
        return into;
    }

    private static LightDescriptor Of(int which, Vector3 lantern, float sky, bool candle) => which switch
    {
        // Blue by moonlight, and as the sun has it by day.
        0 => new(LightKind.Directional, Vector3.Lerp(new(.55f, .68f, 1), new(1, .95f, .85f), sky), .16f + 2 * sky * sky, true, Vector3.Zero, Vector3.Normalize(new Vector3(-.5f, -1, -.35f)), true, 40, 0, 0, 0, LightShadowIntent.Requested),
        1 => LightDescriptor.Hemisphere(new Vector3(.45f, .55f, .85f), new Vector3(.2f, .2f, .26f), .22f + 1.2f * sky * sky),
        2 => Lamp(StreetMap.InnLamp, 5, 5),
        3 => Lamp(lantern, 4, 7),
        _ => Lamp(StreetMap.Window - new Vector3(.7f, 0, 0), candle ? 5 : 0, 4),
    };

    private static LightDescriptor Lamp(Vector3 at, float bright, float reach) => new(LightKind.Point, Flame, bright, bright > 0, at, Vector3.Zero, true, reach, 2, 0, 0, LightShadowIntent.Requested);

    public void Dispose()
    {
        foreach ((_, Light light) in lights) light.Dispose();
    }
}

/// <summary>What the page shows of the night beside its words: the mark at the edge of the picture, and lines to read.</summary>
internal sealed class NightPanel
{
    private (string, string) shown = ("-", "");
    private string panel = "";

    /// <summary>Whether it is shown why they noticed something, and what everybody knows.</summary>
    internal bool Why { get; set; }
    internal bool Follows { get; set; }

    internal string Write(Night night, Vector3 eyes, Vector3 looking)
    {
        string marks = night.Marks ? MarksOf(night, eyes, looking) : "";
        string lines = string.Join('\n', new[] { Why ? $"{night.LastWhy}\n{string.Join('\n', Night.People[..3].Select(night.WhyNot))}" : "", Follows ? night.Followed() : "" }.Where(one => one.Length > 0));
        if ((marks, lines) == shown) return panel;
        shown = (marks, lines);
        return panel = new JsonObject { ["scene"] = "night", ["marks"] = marks, ["lines"] = lines }.ToJsonString();
    }

    private static string Stands(Awareness how) => how switch { Awareness.Knows => "knows", Awareness.Uneasy => "uneasy", _ => "unaware" };

    /// <summary>From which side somebody is getting uneasy about the player, in degrees to the right, and how far they have got, in percent.</summary>
    private static string MarksOf(Night night, Vector3 eyes, Vector3 looking)
    {
        string all = "";
        foreach (string who in Night.People[..3])
        {
            if (night.Notices.Of(who, Night.Player) is not Aware aware || aware.Share < .15f && aware.How == Awareness.Unaware || night.Standing(who) is not Standing one) continue;
            float off = MathF.IEEERemainder(Facing.Yaw(one.Feet - eyes) - Facing.Yaw(looking), MathF.Tau) * 180 / MathF.PI;
            all += string.Create(CultureInfo.InvariantCulture, $"{(all.Length > 0 ? "|" : "")}{MathF.Round(off / 3) * 3:0} {MathF.Round(aware.Share * 20) * 5:0} {Stands(aware.How)}");
        }
        return all;
    }
}
