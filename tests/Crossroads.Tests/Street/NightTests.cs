using System.Numerics;
using System.Text;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Street;

/// <summary>What docs/noticing.md wants to see of getting past, in the street at night.</summary>
public sealed class NightTests
{
    private const float Step = 1f / 30;
    private static readonly BodySize Upright = new(.3f, 1.8f), Low = new(.3f, 1.1f);

    /// <summary>A way to the shop and back that keeps to the far side of the street, and the straight one.</summary>
    private static readonly Vector3[] Round = [StreetMap.AtHome, new(5, 0, 7.2f), new(5, 0, -4.9f), new(-2.4f, 0, -5), StreetMap.AtCounter], Straight = [StreetMap.AtHome, new(2, 0, 3), StreetMap.AtCounter];

    /// <summary>Somebody who wants a loaf, and goes about it in one way.</summary>
    /// <param name="Way">Where they go.</param>
    /// <param name="Crouched">Whether they go crouched as long as nobody has seen them.</param>
    private sealed record Thief(Vector3[] Way, bool Crouched)
    {
        /// <summary>Whether they stand still while somebody is uneasy about them, and run home once somebody comes after them.</summary>
        public bool Heeds { get; init; }

        /// <summary>Whether they shut the shutter again.</summary>
        public bool Tidy { get; init; }
    }

    private enum Came { Unnoticed, Uneasy, Seen, Caught }

    private static (Came Came, double Took, bool Loaf) Try(StreetScene scene, Thief thief, float begins, bool rain = false, StringBuilder? tells = null)
    {
        Crossroads.Street.Street street = scene.Street;
        Night night = street.Night!;
        night.Rain = rain;
        Vector3 at = StreetMap.AtHome;
        bool home = false, loaf = false, chased = false;
        int next = 0;
        Came came = Came.Unnoticed;
        double took = 0;
        scene.MovesPlayer(_ => { }, (to, _) => (at, home) = (to, true));
        night.Changed += change =>
        {
            tells?.AppendLine($"  {change.At:0.0} {change.Watcher} of {change.Of}: {change.Is}{(change.Learned is Learned one ? $" ({one.Account.What})" : "")}  at {at.X:0.0},{at.Z:0.0} guard {street.Roster.StandingOf(street.Of(Night.Guard)).Feet:0.0}{(change.Of == Night.Player ? " " + night.LastWhy : "")}");
            if (change.Of != Night.Player || change.Watcher != Night.Guard) return;
            if (change.Is > Awareness.Unaware && came == Came.Unnoticed) came = Came.Uneasy;
            if (change.Is == Awareness.Knows && came < Came.Seen) came = Came.Seen;
        };
        for (double time = 0; time < 150 && !home; time += Step)
        {
            bool uneasy = night.Upset(Night.Guard) is { Of: Night.Player };
            chased |= night.HasSeen(Night.Guard, Night.Player);
            bool low = thief.Crouched && !(thief.Heeds && chased);
            scene.Reshape(low ? Low : Upright);
            if (time >= begins && !(thief.Heeds && uneasy && !chased))
            {
                took += Step;
                if (thief.Heeds && chased && !loaf && next < thief.Way.Length) (loaf, next) = (false, Math.Max(next - 1, 0));
                bool back = loaf || thief.Heeds && chased;
                Vector3 to = thief.Way[Math.Clamp(next, 0, thief.Way.Length - 1)], left = (to - at) with { Y = 0 };
                float far = (low ? 1.5f : 3.2f) * Step;
                if (left.Length() > far) at += Vector3.Normalize(left) * far;
                else
                {
                    at = to;
                    if (!back && next == thief.Way.Length - 1)
                    {
                        if (street.Opening("shutter").Shut) _ = street.Uses.Begin(street.Player, "shutter", "open");
                        else if (street.Uses.Begin(street.Player, "shelf", "take", new Portion(street.Shelf.Lots.First(lot => lot.Item.Value.EndsWith("bread")), 1)) is null)
                        {
                            (loaf, next) = (true, next - 1);
                            if (thief.Tidy) _ = street.Uses.Begin(street.Player, "shutter", "shut");
                        }
                    }
                    else if (back) (next, home) = (next - 1, next == 0);
                    else next++;
                }
            }
            scene.Step(Step, at);
        }
        return (night.Caught > 0 ? Came.Caught : came, took, loaf);
    }

    [Fact]
    public void Figures()
    {
        StringBuilder all = new();
        (string, Thief)[] thieves = [("walks straight", new(Straight, false)), ("crouches straight", new(Straight, true) { Heeds = true }), ("walks round", new(Round, false) { Heeds = true }), ("crouches round", new(Round, true)), ("crouches round, heeds", new(Round, true) { Heeds = true })];
        foreach ((string name, Thief thief) in thieves)
            foreach (bool rain in new[] { false, true })
            {
                string line = "";
                double took = 0;
                int loaves = 0;
                for (int begins = 0; begins < 42; begins += 3)
                    OnANight(scene =>
                    {
                        (Came came, double t, bool loaf) = Try(scene, thief, begins, rain);
                        line += (loaf ? "" : "-") + came.ToString()[0..2] + " ";
                        took += t;
                        if (loaf && came != Came.Caught) loaves++;
                    });
                all.AppendLine($"{name,-24}{(rain ? "rain " : "dry  ")}{loaves,3}/14  {took / 14:0} s  {line}");
            }
        StringBuilder one = new();
        foreach ((int which, int begins, bool rain) in new[] { (3, 6, false), (3, 12, false), (3, 24, false) })
        {
            one.AppendLine($"{thieves[which].Item1}, begins {begins}, {(rain ? "rain" : "dry")}");
            OnANight(scene => Try(scene, thieves[which].Item2, begins, rain, one));
        }
        all.Append(one);
        if (Environment.GetEnvironmentVariable("NIGHT_FIGURES") is string file) File.WriteAllText(file, all.ToString());
    }

    [Fact]
    public void Morning() => OnANight(scene =>
    {
        Crossroads.Street.Street street = scene.Street;
        Night night = street.Night!;
        (Came came, _, bool loaf) = Try(scene, new(Round, true) { Tidy = true }, 3);
        StringBuilder all = new($"{came} {loaf}\n");
        night.Changed += change => { if (change.Watcher == Night.Keeper) all.AppendLine($"  {change.At:0.0} {change.Of} {change.Is} {change.Learned?.Account.What}"); };
        WalkGrid grid = street.Grid;
        for (float z = -4.375f; z < 1.5f; z += .25f)
        {
            all.Append($"{z:0.00}: ");
            for (float x = -10.875f; x < -8; x += .25f)
            {
                (long X, long Z) c = grid.ColumnAt(new(x, 0, z));
                string at = "";
                foreach (GridSupport one in grid.Column(c.X, c.Z)) at += $"{one.StandingY:0.0}/";
                all.Append($"{at,-9}");
            }
            all.AppendLine();
        }
        Assert.Null(night.Sleep());
        scene.Step(Step, StreetMap.AtHome);
        for (int i = 0; i < 3000; i++)
        {
            if (i % 60 == 0) { var one = street.Roster.StandingOf(street.Of("keeper")); all.AppendLine($"{street.Hours.Hour:0.0} {one.Feet:0.0} {one.Yaw:0.0} gaps {night.Traces.Read().Each.Count} up {night.Stirred} shutter {street.Opening("shutter").Shut} busy {street.Uses.Busy(street.Of("keeper"))} {string.Join(',', street.Warned)}"); }
            scene.Step(Step, StreetMap.AtHome);
        }
        File.WriteAllText(Environment.GetEnvironmentVariable("NIGHT_FIGURES")!, all.ToString());
    });

    private static void OnANight(Action<StreetScene> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using StreetScene scene = new(new Making(engine, new()), night: true);
            play(scene);
        });
    }
}
