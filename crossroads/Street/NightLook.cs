using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>The lights of the night: the moon, the lamp at the inn, the watchman's lantern, and the keeper's candle when she is up. In the morning it gets light.</summary>
internal sealed class NightLights : IDisposable
{
    private static readonly Vector3 Flame = new(1, .72f, .42f);
    private readonly IEngineContext engine;
    private readonly (ulong Id, Light Light)[] lights;

    internal NightLights(IEngineContext engine)
    {
        this.engine = engine;
        lights = new (ulong, Light)[5];
        for (int i = 0; i < lights.Length; i++)
        {
            ulong id = BoxWorld.NextLight();
            lights[i] = (id, engine.Graphics.CreateLight(new LightRequest(id, false, 0, Of(i, default, .1f, false))));
        }
    }

    internal void Show(Vector3 lantern, float sky, bool candle)
    {
        for (int i = 0; i < lights.Length; i++) engine.Graphics.UpdateLight(new(lights[i].Light, new LightRequest(lights[i].Id, false, 0, Of(i, lantern, sky, candle))));
    }

    private static LightDescriptor Of(int which, Vector3 lantern, float sky, bool candle) => which switch
    {
        // Blue by moonlight, and as the sun has it by day.
        0 => new(LightKind.Directional, Vector3.Lerp(new(.55f, .68f, 1), new(1, .95f, .85f), sky), .16f + 2 * sky * sky, true, Vector3.Zero, Vector3.Normalize(new Vector3(-.5f, -1, -.35f)), false, 0, 0, 0, 0, LightShadowIntent.Disabled),
        1 => LightDescriptor.Hemisphere(new Vector3(.45f, .55f, .85f), new Vector3(.2f, .2f, .26f), .22f + 1.2f * sky * sky),
        2 => Lamp(StreetMap.InnLamp + new Vector3(.25f, 0, 0), 5, 5),
        3 => Lamp(lantern, 9, 6.5f),
        _ => Lamp(StreetMap.Window - new Vector3(.7f, 0, 0), candle ? 5 : 0, 4),
    };

    private static LightDescriptor Lamp(Vector3 at, float bright, float reach) => new(LightKind.Point, Flame, bright, bright > 0, at, Vector3.Zero, true, reach, 2, 0, 0, LightShadowIntent.Disabled);

    public void Dispose()
    {
        foreach ((_, Light light) in lights) light.Dispose();
    }
}

/// <summary>What the page shows of the night beside its words: the mark at the edge of the picture, how much each has taken in over their heads, and lines to read.</summary>
internal sealed class NightPanel
{
    private (string, string, string) shown = ("-", "", "");
    private string panel = "";

    /// <summary>Whether it is shown over each head how much they have taken in, why, and what everybody knows.</summary>
    internal bool Heads { get; set; }
    internal bool Why { get; set; }
    internal bool Follows { get; set; }

    internal string Write(Night night, Vector3 eyes, Vector3 looking, float fieldOfView)
    {
        string marks = night.Marks ? MarksOf(night, eyes, looking) : "", heads = Heads ? HeadsOf(night, eyes, looking, fieldOfView) : "";
        string lines = string.Join('\n', new[] { Why ? $"{night.LastWhy}\n{string.Join('\n', Night.People[..3].Select(night.WhyNot))}" : "", Follows ? night.Followed() : "" }.Where(one => one.Length > 0));
        if ((marks, heads, lines) == shown) return panel;
        shown = (marks, heads, lines);
        return panel = new JsonObject { ["scene"] = "night", ["marks"] = marks, ["heads"] = heads, ["lines"] = lines }.ToJsonString();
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

    /// <summary>For each of them their name, how much they have taken in, how it stands, and where that goes: from the middle to the right and up, in half heights of the picture.</summary>
    private static string HeadsOf(Night night, Vector3 eyes, Vector3 looking, float fieldOfView)
    {
        Vector3 ahead = Vector3.Normalize(looking), right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), up = Vector3.Cross(right, ahead);
        float half = MathF.Tan(fieldOfView * MathF.PI / 360);
        List<string> all = [];
        foreach (string who in Night.People[..3])
        {
            if (night.Standing(who) is not Standing one) continue;
            Vector3 to = one.Feet + Vector3.UnitY * (one.Body.Height + .3f) - eyes;
            float far = Vector3.Dot(to, ahead);
            if (far < .1f) continue;
            Aware? aware = night.Notices.Of(who, Night.Player);
            all.Add(string.Create(CultureInfo.InvariantCulture, $"{who} {(aware?.Share ?? 0) * 100:0} {Stands(aware?.How ?? Awareness.Unaware)} {Vector3.Dot(to, right) / far / half:0.###} {Vector3.Dot(to, up) / far / half:0.###}"));
        }
        return string.Join('|', all);
    }
}
