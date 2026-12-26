using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Border;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Border;

/// <summary>How a case is played: with a save after every step, with ground that takes its time, and with everybody asked in the opposite order.</summary>
internal readonly record struct Way(bool Saves = false, bool Slow = false, bool Turned = false)
{
    internal static readonly Way[] All = [new(), new(Saves: true), new(Slow: true), new(Turned: true), new(true, true, true)];
}

/// <summary>The fight at the border over the real Engine, with the player put where a case wants them.</summary>
internal sealed class BorderPlay
{
    internal const double Seconds = 1d / 30;

    /// <summary>How many updates slow ground takes: a second and a half.</summary>
    private const int Loading = 45;

    /// <summary>Beside the fighting, and so far away that nothing of it is near.</summary>
    internal static readonly Vector3 There = new(0, 0, 3), Away = new(0, 0, 60);
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly IReadOnlyList<Fighter> cast;
    private readonly BorderRules rules;
    private readonly Way way;

    private BorderPlay(IEngineContext engine, SpatialSession session, IReadOnlyList<Fighter> cast, BorderRules rules, Way way)
    {
        (this.engine, this.session, this.way) = (engine, session, way);
        this.cast = way.Turned ? [.. cast.Reverse()] : cast;
        this.rules = rules with { Loads = way.Slow ? Loading : 0 };
        Fight = new BorderFight(engine, session, this.cast, this.rules, Feet);
    }

    internal BorderFight Fight { get; private set; }

    /// <summary>Where the player is.</summary>
    internal Vector3 Feet { get; set; } = Away;
    internal int Steps { get; private set; }

    /// <summary>In seconds of play.</summary>
    internal double Now => Fight.Clock.Now / BorderFight.Pace;

    /// <summary>Plays a case in every way there is, and in each the same has to have happened at the same moments. It answers what that was.</summary>
    internal static string[] Run(IReadOnlyList<Fighter> cast, BorderRules rules, Action<BorderPlay> play, string[]? @as = null, Way[]? ways = null)
    {
        string[]? first = @as;
        OnAField((engine, session) =>
        {
            foreach (Way way in ways ?? Way.All)
            {
                BorderPlay one = new(engine, session, cast, rules, way);
                play(one);
                one.Accounts();
                string[] all = one.Trace();
                first ??= all;
                Assert.True(first.SequenceEqual(all), $"{way}: something else has happened.\n{string.Join('\n', all)}\n\nand not\n\n{string.Join('\n', first)}");
            }
        });
        return first!;
    }

    internal static void OnAField(Action<IEngineContext, SpatialSession> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, [new Box(new(0, -.5f, 0), new(200, 1, 200), new Color(.4f, .5f, .3f, 1))]);
            play(engine, world.Session);
        });
    }

    /// <summary>What happened, in seconds of play. What is of one moment has no order.</summary>
    internal string[] Trace() => [.. Fight.Facts.OrderBy(one => one.At).ThenBy(one => one.Who, StringComparer.Ordinal).ThenBy(one => one.What, StringComparer.Ordinal).ThenBy(one => one.With, StringComparer.Ordinal).Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.At / BorderFight.Pace:0.0000} {one.Who} {one.What}{(one.With is null ? "" : " " + one.With)}"))];

    /// <summary>One step of play. If the world is held for the ground, it goes on once that is there.</summary>
    internal void Step()
    {
        for (int i = 0; !Fight.Step(Seconds, Feet); i++) Assert.True(i < 3 * Loading, "The ground never comes.");
        Steps++;
        Check();
        if (way.Saves) SaveAndLoad();
    }

    internal void To(double now)
    {
        while (Now < now - .0001) Step();
    }

    /// <summary>Hours pass, in one go or in pieces.</summary>
    internal void Rest(double seconds, double pieces = double.PositiveInfinity)
    {
        Fight.Rest(seconds, Seconds, Feet);
        while (!Fight.Pass(pieces)) if (way.Saves) SaveAndLoad();
        Check();
    }

    internal void SaveAndLoad()
    {
        string text = JsonSerializer.Serialize(Fight.Save(), Plain);
        Fight = new BorderFight(engine, session, cast, rules, Feet, JsonSerializer.Deserialize<BorderSave>(text, Plain));
        Assert.Equal(text, JsonSerializer.Serialize(Fight.Save(), Plain));
    }

    /// <summary>What has to be so between any two steps.</summary>
    private void Check()
    {
        foreach (ActorId who in Fight.Roster.Here) Assert.True(Fight.Roster.PresenceOf(who) == Presence.Awake || !Fight.IsUp(who), $"{Fight.NameOf(who)} is here and asleep.");
        Assert.True(Fight.Roster.Here.Count(who => who != Fight.Player) <= rules.Room, $"There are more here than there is room for, at {Now}: {string.Join(", ", Fight.Roster.Here.Select(Fight.NameOf))}.");
        foreach (Bout bout in Fight.Bouts)
        {
            if (!Fight.IsUp(bout.Who) || BorderFight.Attacks[bout.Attack].Speed > 0) continue;
            Together(bout.Who, bout.Stroke?.At);
            if (Fight.Bouts.Any(one => one.Who == bout.Against && one.Against == bout.Who)) Together(bout.Who, bout.Against);
        }

        void Together(ActorId one, ActorId? other) =>
            Assert.True(other is not ActorId at || !Fight.IsUp(at) || Fight.IsNear(one) == Fight.IsNear(at), $"The border runs between {Fight.NameOf(one)} and {(other is ActorId who ? Fight.NameOf(who) : null)} at {Now}.");
    }

    /// <summary>Every blow has fallen once and at its moment, nobody has begun one before they might, and every ball has come to something.</summary>
    private void Accounts()
    {
        foreach (Bout bout in Fight.Bouts)
        {
            string name = Fight.NameOf(bout.Who);
            Attack attack = BorderFight.Attacks[bout.Attack];
            double[] Of(params string[] what) => [.. Fight.Facts.Where(one => one.Who == name && what.Contains(one.What)).Select(one => one.At / BorderFight.Pace)];
            double[] begins = Of("begins"), falls = Of("falls", "is lost");
            Assert.Equal(begins.Length, falls.Length + (bout.Stroke is { Blade: null } ? 1 : 0));
            for (int i = 0; i < falls.Length; i++) Assert.Equal(begins[i] + attack.WindUp, falls[i], 1e-6);
            for (int i = 1; i < begins.Length; i++) Assert.True(begins[i] >= begins[i - 1] + attack.Whole - 1e-6, $"{name} strikes too soon, at {begins[i]}.");
            if (attack.Speed > 0) Assert.Equal(Of("falls").Length, Of("hits").Length + Of("goes wide").Length + Fight.Balls.Count(ball => ball.By == bout.Who));
            if (attack.Speed <= 0) Assert.True(Of("hits").Length <= Of("falls").Length * attack.Most, $"{name} has hit more than they struck.");
        }
    }
}
