using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;
using Stopwatch = System.Diagnostics.Stopwatch;
using Watching = RustyWorlds.Noticing.Noticing;

namespace RustyWorlds.Tests.Noticing;

/// <summary>A floor with somebody on watch in its middle, who looks north, and whoever passes before them.</summary>
internal sealed class Watch : INoticingRules
{
    internal static readonly JsonSerializerOptions Plain = new() { IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    internal const string Guard = "guard", Thief = "thief";

    internal Watch(Barriers barriers, Taking? by = null)
    {
        (this.barriers, By) = (barriers, by ?? new Taking { Chance = 0 });
        (Knows, Notices) = Anew();
    }

    private readonly Barriers barriers;
    internal Taking By { get; set; }
    internal List<Watcher> Watching { get; } = [new(Guard, new(new(0, 1.65f, 0), -Vector3.UnitZ))];
    internal List<Subject> There { get; } = [];
    internal Knowledge Knows { get; private set; }
    internal Watching Notices { get; private set; }
    internal float Rain { get; set; } = 1;
    internal float? RoundIt { get; set; } = float.PositiveInfinity;
    internal double Now { get; private set; }
    internal List<string> Told { get; } = [];
    internal bool Everybody { get; set; }

    public void Watchers(List<Watcher> watchers) => watchers.AddRange(Watching);
    public void Subjects(List<Subject> subjects) => subjects.AddRange(There);
    /// <summary>What matters to them, where a test has a rule of its own for it.</summary>
    internal Func<Subject, bool>? Cares { get; set; }
    public bool Minds(in Watcher watcher, in Subject subject) => Cares?.Invoke(subject) ?? (Everybody || subject.Thing.Id == Thief || subject.Thing.Kind != ThingKind.Someone);
    public void Hears(in Watcher watcher, in Sound sound, float metres, Influences influences)
    {
        influences.Add("rain", Rain);
        if (Outside?.Invoke() is var (hides, air)) hides.Hear(air, influences);
    }

    public void Sees(in Watcher watcher, in Subject subject, float metres, Influences influences)
    {
        Influencing.Sight(watcher, subject, metres, influences);
        if (Outside?.Invoke() is var (hides, air)) hides.See(air, metres, influences);
    }

    /// <summary>The weather they are out in, where a test has any.</summary>
    internal Func<(RustyWorlds.Weather.WeatherHides Hides, Rusty.Engine.WeatherAir Air)>? Outside { get; set; }

    /// <summary>What there is to say of what they see. Two that differ in it are two things to know.</summary>
    internal string Says { get; set; } = "seen";

    /// <summary>Whom they can tell by their face, by their id.</summary>
    internal string? Known { get; set; }
    public Spot? SpotOf(in Thing thing) => new Spot("street", thing.Feet);
    Account INoticingRules.Knows(in Watcher watcher, in Subject subject, double at) => new(subject.Thing.Id, Says) { At = at, Where = SpotOf(subject.Thing), By = subject.Thing.Id == Known ? Known : null };
    Taking INoticingRules.By(string watcher) => By;
    public float? Round(Vector3 from, Vector3 to, float within) => RoundIt;

    private (Knowledge, Watching) Anew()
    {
        Knowledge knowledge = new(new Memory());
        return (knowledge, new Watching(this, barriers, knowledge));
    }

    /// <summary>Puts somebody so far before the guard, walking unless it is said otherwise.</summary>
    internal void Put(float metres, float speed = 1.5f, float light = 1, bool crouched = false, string id = Thief) => At(new(0, 0, -metres), speed, light, crouched, id);

    internal void At(Vector3 feet, float speed = 1.5f, float light = 1, bool crouched = false, string id = Thief)
    {
        There.RemoveAll(one => one.Thing.Id == id);
        There.Add(new(new(id, ThingKind.Someone, feet, new(.3f, crouched ? 1.1f : 1.75f))) { Speed = speed, Light = light, Crouched = crouched });
    }

    internal void Step(double seconds)
    {
        Now += seconds;
        Notices.Step(Now);
        Hear();
    }

    /// <summary>Notes what has changed, in the order in which it did.</summary>
    internal void Hear()
    {
        foreach (Change change in Notices.Changes) Told.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{change.At:0.000} {change.Watcher} {change.Of} {change.Is}{(change.Learned is Learned known ? $" {known.How} {known.Account.What}" : "")}"));
    }

    /// <summary>Goes on in sixtieths of a second until the guard has got as far as this, and says how long it took. Endless after five minutes.</summary>
    internal double Until(Awareness how)
    {
        double from = Now;
        while (Now - from < 300)
        {
            Step(1 / 60.0);
            if (Notices.HowMuch(Guard, Thief) >= how) return Now - from;
        }
        return double.PositiveInfinity;
    }

    internal void SaveAndLoad()
    {
        string save = JsonSerializer.Serialize((Knows.Read(Now), Notices.Read()), Plain);
        (Knows, Notices) = Anew();
        (KnowledgeState known, IReadOnlyList<Noticer> noticed) = JsonSerializer.Deserialize<(KnowledgeState, IReadOnlyList<Noticer>)>(save, Plain);
        Knows.Restore(known);
        Notices.Restore(noticed);
    }

    /// <summary>Whatever burns here. With nothing, everything is as light as it is said to be.</summary>
    internal LightDescriptor[] Burning { get; set; } = [];
    public ReadOnlyMemory<LightDescriptor> Lights => Burning;

    internal Barriers Barriers => barriers;

    internal static void Run(Action<Watch> test, Solid[]? walls = null, Taking? by = null, IDoors? doors = null) =>
        Bed.Run(walls ?? [], bed => test(new(new Barriers(bed.Engine.Spatial, bed.Session, doors is null ? null : new ShutDoors(doors), audio: bed.Engine.Audio), by)));
}

public sealed class NoticingTests
{
    // A wall 4 metres before the guard with a doorway in it, 2 metres wide.
    private static readonly Solid[] Doorway = [new(new(-8, 0, -4.2f), new(-1, 3, -4)), new(new(1, 0, -4.2f), new(8, 3, -4))];
    private static readonly Vector3 InIt = new(0, 0, -5), BesideIt = new(3, 0, -5);

    /// <summary>The table of the page, but that somebody begins to look up to half a second later.</summary>
    [Theory]
    [InlineData("walking", .5, .5, 2, 11)]
    [InlineData("running", .5, .5, .6, 2.7)]
    [InlineData("crouched", .5, 1.6, 8, double.PositiveInfinity)]
    [InlineData("night", 1.2, 5.7, 160, double.PositiveInfinity)]
    [InlineData("night crouched", 4.5, 57, double.PositiveInfinity, double.PositiveInfinity)]
    [InlineData("lantern", .5, .6, 2.5, 16)]
    public void It_takes_as_long_as_the_page_says(string how, double at5, double at10, double at20, double at40) => Watch.Run(watch =>
    {
        float[] metres = [5, 10, 20, 40];
        double[] seconds = [at5, at10, at20, at40];
        for (int i = 0; i < 4; i++)
        {
            watch.Put(metres[i], how == "running" ? 4.5f : 1.5f, how.StartsWith("night", StringComparison.Ordinal) ? .1f : how == "lantern" ? .8f : 1, how.Contains("crouched", StringComparison.Ordinal));
            double took = watch.Until(Awareness.Knows);
            if (double.IsPositiveInfinity(seconds[i])) Assert.Equal(seconds[i], took);
            else Assert.InRange(took, seconds[i] * .85 - .05, seconds[i] * 1.15 + .55);
            watch.Notices.Forget(Watch.Guard);
        }
    });

    [Fact]
    public void Whoever_works_on_the_game_sees_and_is_told_how_far_somebody_has_got() => Watch.Run(watch =>
    {
        Developing.Seen seen = new(new NoticingOverlay(watch.Notices, id => id == Watch.Thief ? "you" : id));
        seen.Overlays.Switch("noticing", true);
        Hamlet hamlet = new();
        ActorId guard = hamlet.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, default));
        hamlet.Roster.Step(hamlet.Roster.Now);
        Inspector inspector = new(hamlet.Roster, hamlet.Ledger, _ => "guard", at => $"{at:0}", () => guard, new WhatTheySense(watch.Notices, _ => Watch.Guard, Watch.Thief));

        seen.Draw();
        Assert.Equal(["guard: nothing"], seen.Words("noticing"));
        Assert.Equal(["thief as things are now: nothing that they mind"], Told());

        watch.Put(20);
        watch.Until(Awareness.Uneasy);
        seen.Draw();
        Aware aware = watch.Notices.Of(Watch.Guard, Watch.Thief)!;
        Assert.Equal([$"guard: you, uneasy, {aware.Share * 100:0} %"], seen.Words("noticing"));
        Assert.NotEmpty(seen.Of("noticing", Ink.Coming));
        Assert.StartsWith($"thief: uneasy, {aware.Share * 100:0} % since {aware.Since:0}, last at 0.0 0.0 -20.0. It was seen from 20 m", Told()[0]);
        // What it says of how long it will take comes true.
        string now = Told()[1];
        Assert.StartsWith("thief as things are now: 20 m", now);
        double said = double.Parse(now.Split("they know in ")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        Assert.InRange(watch.Until(Awareness.Knows), said - .3, said + .3);

        seen.Draw();
        Assert.Equal(["guard: you, knows"], seen.Words("noticing"));
        Assert.NotEmpty(seen.Of("noticing", Ink.Refused));
        Assert.Equal(2, Told().Length);
        Assert.EndsWith(". They see them", Told()[^1]);

        // Behind them they are noticed no more, however long they stand there.
        watch.Put(-20);
        watch.Step(200);
        Assert.EndsWith("so they never know", Told()[^1]);
        // Asleep, one sees nothing.
        watch.Watching[0] = watch.Watching[0] with { Looks = false };
        watch.Step(1);
        seen.Draw();
        Assert.Equal(["guard: nothing, eyes shut"], seen.Words("noticing"));

        string[] Told() => [.. inspector.Of(guard).Lines.Where(line => line.About == About.Senses).Select(line => line.Line)];
    });

    /// <summary>The guard holds on to somebody for a while whom he has lost sight of. Whether he still sees them is another question.</summary>
    [Fact]
    public void Whoever_has_just_slipped_behind_a_wall_is_known_and_not_seen() => Watch.Run(watch =>
    {
        Func<string> told = Sensing(watch);
        watch.Put(5);
        watch.Until(Awareness.Knows);
        Assert.EndsWith(". They see them", told());
        watch.Put(-5);
        watch.Step(.5);
        Assert.Equal(Awareness.Knows, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        Assert.Contains("behind their back × 0", told());
        Assert.EndsWith(". They don't see them", told());
    });

    /// <summary>However much of it is over, and at whatever distance.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(15)]
    [InlineData(25)]
    public void How_long_it_will_take_is_right_at_every_moment_before_they_know(float metres) => Watch.Run(watch =>
    {
        watch.Put(metres);
        List<(double At, double Said)> all = [];
        while (watch.Notices.HowMuch(Watch.Guard, Watch.Thief) != Awareness.Knows)
        {
            all.Add((watch.Now, watch.Notices.KnowsIn(Watch.Guard, Watch.Thief, watch.Notices.Explain(Watch.Guard, Watch.Thief)!)));
            watch.Step(.05);
        }
        Assert.True(all.Count > 20);
        // Before their first look they are up to half a second late.
        foreach ((double at, double said) in all) Assert.InRange(watch.Now - at - said, -.2, watch.Notices.Of(Watch.Guard, Watch.Thief)!.Since > at ? .7 : .3);
        Assert.Equal(0, watch.Notices.KnowsIn(Watch.Guard, Watch.Thief, watch.Notices.Explain(Watch.Guard, Watch.Thief)!));
    }, by: new Taking { Chance = 0, Warns = 1.2f });

    private static Func<string> Sensing(Watch watch)
    {
        Hamlet hamlet = new();
        ActorId guard = hamlet.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, default));
        hamlet.Roster.Step(hamlet.Roster.Now);
        Inspector inspector = new(hamlet.Roster, hamlet.Ledger, _ => "guard", at => $"{at:0}", () => guard, new WhatTheySense(watch.Notices, _ => Watch.Guard, Watch.Thief));
        return () => inspector.Of(guard).Lines.Last(line => line.About == About.Senses).Line;
    }

    [Fact]
    public void Nothing_counts_from_behind_and_a_third_from_the_side() => Watch.Run(watch =>
    {
        watch.At(new(0, 0, 3), light: .1f);
        Assert.Equal(double.PositiveInfinity, watch.Until(Awareness.Uneasy));
        Assert.Contains("behind their back × 0", watch.Notices.Explain(Watch.Guard, Watch.Thief)!.ToString(), StringComparison.Ordinal);
        watch.Put(20);
        double ahead = watch.Until(Awareness.Knows);
        watch.Notices.Forget(Watch.Guard);
        watch.At(new(20, 0, 0));
        Assert.InRange(watch.Until(Awareness.Knows) / ahead, 2.5, 4.5);
    });

    [Fact]
    public void Whoever_steps_back_out_of_the_doorway_was_felt_and_not_known() => Watch.Run(watch =>
    {
        watch.At(InIt);
        double uneasy = watch.Until(Awareness.Uneasy);
        Assert.InRange(uneasy, 0, .52);
        while (watch.Now < uneasy + .3) watch.Step(1 / 60.0);
        watch.At(BesideIt);
        for (int i = 0; i < 60 * 21; i++) watch.Step(1 / 60.0);
        Assert.Empty(watch.Knows.Of(Watch.Guard, watch.Now));
        Assert.Equal(Awareness.Unaware, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        // Whoever stays is known half a second after.
        watch.At(InIt);
        watch.Until(Awareness.Uneasy);
        Assert.InRange(watch.Until(Awareness.Knows), .48, .52);
    }, Doorway);

    [Fact]
    public void Nobody_ever_knows_without_being_uneasy_for_half_a_second_however_somebody_steps_in_and_out_and_however_late_the_looks() => Watch.Run(watch =>
    {
        Random random = new(5);
        int known = 0, felt = 0;
        for (int night = 0; night < 1000; night++)
        {
            double since = double.NaN;
            bool inIt = false;
            for (double ends = watch.Now + 3; watch.Now < ends;)
            {
                if (random.Next(12) == 0) inIt = !inIt;
                watch.At(inIt ? InIt : BesideIt);
                // Now and then a machine stands still for a while.
                watch.Step(random.Next(20) == 0 ? random.NextDouble() * .9 : 1 / 60.0);
                foreach (Change change in watch.Notices.Changes)
                {
                    if (change.Is == Awareness.Uneasy && change.Was != Awareness.Uneasy) (since, felt) = (change.At, felt + 1);
                    if (change.Is != Awareness.Knows) continue;
                    known++;
                    Assert.True(change.At - since >= .5 - 1e-6, $"{change.At - since}");
                    Assert.True(inIt);
                }
            }
            watch.Notices.Forget(Watch.Guard);
        }
        Assert.True(known > 200 && felt > known * 1.5, $"{known} of {felt}");
    }, Doorway);

    [Fact]
    public void The_same_night_comes_out_the_same_in_pieces_cut_at_random_and_with_a_save_after_each()
    {
        string whole = Night(null, save: false);
        Assert.Contains("Knows", whole, StringComparison.Ordinal);
        for (int seed = 1; seed <= 3; seed++) Assert.Equal(whole, Night(new(seed), save: seed == 3));

        // A thief who stands somewhere else every few seconds, before three who look, with a sound now and then.
        static string Night(Random? cuts, bool save)
        {
            List<string> told = [];
            Watch.Run(watch =>
            {
                Random events = new(11);
                watch.Watching.Add(new("sleeper", new(new(6, 1.65f, -9), Vector3.UnitZ)) { Looks = false });
                watch.Watching.Add(new("dog", new(new(-9, .5f, -12), Vector3.UnitX)));
                for (int i = 0; i < 120; i++)
                {
                    double next = watch.Now + 1 + events.NextDouble() * 4;
                    // The looks fall on moments of the clock, so a place in the night has to begin between two steps in each run.
                    watch.At(new(events.Next(-12, 12), 0, events.Next(-18, -6)), events.Next(2) == 0 ? 0 : 1.5f, events.Next(3) == 0 ? .8f : .1f, events.Next(2) == 0);
                    if (events.Next(4) == 0) watch.Notices.Sounds(new(Watch.Thief, watch.There[0].Thing.Feet, 12, new("steps", "steps") { At = watch.Now }), watch.Now);
                    while (watch.Now < next)
                    {
                        watch.Step(Math.Min(next - watch.Now, cuts is null ? 5 : cuts.NextDouble() * .4));
                        if (save) watch.SaveAndLoad();
                    }
                }
                told = [.. watch.Told.OrderBy(one => double.Parse(one[..one.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture)).ThenBy(one => one, StringComparer.Ordinal)];
                foreach (string who in (string[])[Watch.Guard, "sleeper", "dog"]) told.AddRange(watch.Knows.Tell(who, watch.Now));
            }, Doorway, new Taking());
            return string.Join('\n', told);
        }
    }

    [Fact]
    public void One_long_step_makes_every_look_that_was_due_and_hours_that_pass_at_once_make_none() => Watch.Run(watch =>
    {
        void Anew()
        {
            watch.Notices.Forget(Watch.Guard);
            watch.Told.Clear();
            watch.Put(20);
            watch.Step(0);
        }
        Anew();
        double began = watch.Now;
        watch.Step(4);
        Assert.Equal(Awareness.Knows, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        double known = watch.Knows.Of(Watch.Guard, watch.Now)[0].Since - began;
        watch.Knows.Forget(Watch.Guard);
        Anew();
        began = watch.Now;
        for (int i = 0; i < 4; i++) watch.Step(1);
        Assert.Equal(known, watch.Knows.Of(Watch.Guard, watch.Now)[0].Since - began, 6);

        // They lose sight of him, and nobody can say where he was all night.
        watch.Told.Clear();
        watch.Notices.Passes(watch.Now + 8 * 3600);
        watch.Hear();
        Assert.Contains("Unaware", Assert.Single(watch.Told));
        watch.Step(8 * 3600);
        Assert.Equal(Awareness.Unaware, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
    });

    [Fact]
    public void Whoever_was_away_has_seen_nothing_meanwhile_and_still_knows_what_they_heard_as_they_left() => Watch.Run(watch =>
    {
        watch.Put(10);
        watch.Until(Awareness.Knows);
        watch.Knows.Forget(Watch.Guard);
        Watcher guard = watch.Watching[0];
        watch.Notices.Sounds(new("bell", new(0, 0, 3), 40, new("bell", "a bell") { At = watch.Now }), watch.Now);
        watch.Watching.Clear();
        for (int i = 0; i < 60; i++) watch.Step(1);
        Assert.Equal(Awareness.Unaware, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        Assert.Equal("a bell", Assert.Single(watch.Knows.Of(Watch.Guard, watch.Now)).Account.What);
        // He comes back, and there is somebody: he needs his moment like the first time.
        watch.Watching.Add(guard);
        watch.Step(1 / 60.0);
        Assert.NotEqual(Awareness.Knows, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
    });

    /// <summary>He is still sure of them for a moment, but knows nothing of where they went behind the wall, and neither does anybody he tells.</summary>
    [Fact]
    public void Whoever_slips_behind_a_wall_was_last_seen_in_the_doorway() => Watch.Run(watch =>
    {
        watch.At(InIt);
        watch.Until(Awareness.Knows);
        watch.Step(1);
        double seen = watch.Notices.Of(Watch.Guard, Watch.Thief)!.Seen;
        foreach (double later in (double[])[.25, 1, 2])
        {
            watch.At(BesideIt + new Vector3((float)later, 0, 0));
            watch.Step(later);
            Aware aware = watch.Notices.Of(Watch.Guard, Watch.Thief)!;
            Account his = watch.Knows.Of(Watch.Guard, watch.Now)[0].Account;
            Assert.Equal((InIt, InIt, seen), (aware.Where, his.Where!.Value.Feet, his.At));
            if (later == .25) Assert.Equal(Awareness.Knows, aware.How);
        }
        Assert.Equal(Awareness.Uneasy, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        Assert.Equal((InIt, seen), watch.Knows.Hears("dog", Watch.Guard, watch.Knows.Of(Watch.Guard, watch.Now)[0].Account, How.Told, watch.Now)!.Account is var told ? (told.Where!.Value.Feet, told.At) : default);
        // A step behind the wall does give them away.
        watch.Notices.Sounds(new(Watch.Thief, BesideIt, 40, new("steps", "steps") { At = watch.Now }), watch.Now);
        Assert.Equal(BesideIt, watch.Notices.Of(Watch.Guard, Watch.Thief)!.Where);
    }, Doorway);

    [Fact]
    public void Where_somebody_was_last_seen_is_as_new_in_the_record_as_when() => Watch.Run(watch =>
    {
        watch.At(new(-3, 0, -8));
        watch.Until(Awareness.Knows);
        watch.At(new(3, 0, -6));
        watch.Step(1);
        Account seen = watch.Knows.Of(Watch.Guard, watch.Now)[0].Account;
        Assert.Equal(new Vector3(3, 0, -6), seen.Where!.Value.Feet);
        Assert.InRange(watch.Now - seen.At, 0, .13);
        Assert.Equal(seen.Where, watch.Knows.Hears("dog", Watch.Guard, seen, How.Told, watch.Now)!.Account.Where);
    });

    /// <summary>
    /// Somebody walks past a guard at a distance, a thousand times. Near him it is looked at eight times a second, and far away it is worked out from how long
    /// each second of the way brings how much. Both let as many by.
    /// </summary>
    [Fact]
    public void In_a_thousand_nights_as_many_get_past_near_as_far()
    {
        List<string> table = [];
        Watch.Run(watch =>
        {
            foreach ((string how, float light, bool crouched, float speed) in ((string, float, bool, float)[])[("day", 1, false, 1.5f), ("day crouched", 1, true, 1.2f), ("night", .1f, false, 1.5f), ("night crouched", .1f, true, 1.2f)])
                foreach (float past in (float[])[4, 8, 12, 16])
                {
                    int near = 0, far = 0;
                    const int Nights = 60;
                    for (int night = 0; night < Nights; night++)
                    {
                        watch.Notices.Forget(Watch.Guard);
                        double from = watch.Now;
                        bool caught = false;
                        List<(double, float)> way = [];
                        for (int i = 0; i * .125 * speed < 24; i++)
                        {
                            watch.At(new(i * .125f * speed - 12, 0, -past), speed, light, crouched);
                            Influences all = new();
                            Influencing.Sight(watch.Watching[0], watch.There[0], Vector3.Distance(watch.Watching[0].From.Eyes, watch.There[0].Thing.Middle), all);
                            way.Add((.125, all.All));
                            watch.Step(.125);
                            caught |= watch.Notices.HowMuch(Watch.Guard, Watch.Thief) == Awareness.Knows;
                        }
                        near += caught ? 1 : 0;
                        far += double.IsPositiveInfinity(Aware.Ahead(way, Watching.Enough(Watch.Guard, Watch.Thief, from, watch.By), watch.By).Knows) ? 0 : 1;
                        watch.Notices.Passes(watch.Now + 30.7);
                        watch.Step(30.7);
                    }
                    table.Add($"{how} {past} m: {near * 100 / Nights} near, {far * 100 / Nights} far");
                    Assert.True(Math.Abs(near - far) <= Nights * .05 + 1, table[^1]);
                }
        }, by: new Taking());
        Assert.Contains("day 4 m: 100 near, 100 far", table);
        Assert.Contains("night crouched 16 m: 0 near, 0 far", table);
        if (Environment.GetEnvironmentVariable("NOTICING_FIGURES") is string file) File.WriteAllLines(file, table);
    }

    [Fact]
    public void Without_chance_it_is_the_same_distance_every_time()
    {
        double[] distances = [Nearest(0), Nearest(1000), Nearest(5000)];
        Assert.InRange(distances.Max() - distances.Min(), 0, .01);

        // How near somebody may walk by at night until the guard knows, found by halving.
        static double Nearest(double later)
        {
            (float near, float far) = (2, 25);
            Watch.Run(watch =>
            {
                watch.Step(later);
                while (far - near > .005f)
                {
                    float past = (near + far) / 2;
                    bool caught = false;
                    for (int i = 0; i < 128; i++)
                    {
                        watch.At(new(i * .1875f - 12, 0, -past), light: .1f);
                        watch.Step(.125);
                        caught |= watch.Notices.HowMuch(Watch.Guard, Watch.Thief) == Awareness.Knows;
                    }
                    (near, far) = caught ? (past, far) : (near, past);
                    watch.Notices.Forget(Watch.Guard);
                    watch.Step(16);
                }
            });
            return near;
        }
    }

    [Fact]
    public void One_sound_is_enough_from_nearby_and_several_from_further_off_and_rain_drowns_them() => Watch.Run(watch =>
    {
        void Step_(float metres) => watch.Notices.Sounds(new(Watch.Thief, new(0, 0, metres), 12, new("steps", "steps") { At = watch.Now }), watch.Now);
        // Behind their back, where nobody sees anything.
        Step_(5);
        Assert.Equal(Awareness.Uneasy, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        watch.Step(.4);
        Assert.Empty(watch.Knows.Of(Watch.Guard, watch.Now));
        watch.Step(.2);
        Assert.Equal((How.Heard, "steps"), (watch.Knows.Of(Watch.Guard, watch.Now)[0].How, watch.Knows.Of(Watch.Guard, watch.Now)[0].Account.What));
        watch.Knows.Forget(Watch.Guard);
        watch.Notices.Forget(Watch.Guard);

        Step_(10);
        watch.Step(1);
        Assert.Equal(Awareness.Unaware, watch.Notices.HowMuch(Watch.Guard, Watch.Thief));
        for (int i = 0; i < 4; i++) { Step_(10); watch.Step(.5); }
        Assert.Single(watch.Knows.Of(Watch.Guard, watch.Now));
        watch.Knows.Forget(Watch.Guard);
        watch.Notices.Forget(Watch.Guard);

        watch.Rain = .4f;
        for (int i = 0; i < 20; i++) { Step_(5); watch.Step(.5); }
        Assert.Empty(watch.Knows.Of(Watch.Guard, watch.Now));
        // Loading while it dawns on them loses nothing.
        watch.Rain = 1;
        Step_(3);
        watch.Step(.2);
        watch.SaveAndLoad();
        watch.Step(.4);
        Assert.Single(watch.Knows.Of(Watch.Guard, watch.Now));
    });

    [Fact]
    public void Whoever_hears_a_cry_has_it_from_whoever_cried_also_when_loaded_before_it_dawned_on_them() => Watch.Run(watch =>
    {
        const string crier = "crier";
        watch.Knows.Learns(crier, new("theft", "theft") { Who = Watch.Thief, At = watch.Now }, How.Saw, watch.Now);
        watch.Notices.Sounds(new(crier, new(0, 0, 4), 12, watch.Knows.Of(crier, watch.Now)[0].Account) { Tells = true }, watch.Now);
        watch.Step(.2);
        watch.SaveAndLoad();
        watch.Step(.4);
        Learned told = Assert.Single(watch.Knows.Of(Watch.Guard, watch.Now));
        Assert.Equal((How.Told, crier, Watch.Thief), (told.How, told.From, told.Account.Who));
    });

    [Fact]
    public void A_sound_and_a_shape_count_together() => Watch.Run(watch =>
    {
        watch.Put(10, light: .1f);
        double alone = watch.Until(Awareness.Uneasy);
        watch.Notices.Forget(Watch.Guard);
        watch.Notices.Sounds(new(Watch.Thief, new(0, 0, -10), 12, new("steps", "steps") { At = watch.Now }), watch.Now);
        Assert.True(watch.Until(Awareness.Uneasy) < alone * .6);
    });

    [Fact]
    public void A_wall_deadens_a_sound_unless_there_is_a_way_round_it() => Watch.Run(watch =>
    {
        float Heard()
        {
            watch.Notices.Forget(Watch.Guard);
            watch.Notices.Sounds(new(Watch.Thief, new(0, 0, -4), 12, new("steps", "steps") { At = watch.Now }), watch.Now);
            return watch.Notices.Of(Watch.Guard, Watch.Thief)?.Share ?? 0;
        }
        float through = Heard();
        watch.RoundIt = 5;
        Assert.True(through is > 0 and < 1 && Heard() == 1, $"{through}");
        Assert.Contains("round the corner", watch.Notices.Of(Watch.Guard, Watch.Thief)!.Why!.ToString(), StringComparison.Ordinal);
    }, [new(new(-8, 0, -2.2f), new(8, 3, -2))]);

    private static LightDescriptor Lamp(Vector3 at, bool throwsShadows = true) => new(LightKind.Point, Vector3.One, 6, true, at, Vector3.Zero, true, 9, 2, 0, 0, throwsShadows ? LightShadowIntent.Requested : LightShadowIntent.Disabled);

    /// <summary>What makes somebody easy to see are the lights that are drawn, up to a wall and a shut door.</summary>
    [Fact]
    public void Whoever_stands_in_the_light_of_a_lamp_is_seen_and_not_behind_a_wall_or_a_shut_door_from_it()
    {
        // One door of two leaves, which so have the same key.
        TestDoors doors = new(new Door(7, new(-1, 0, -4.15f), new(0, 3, -4.05f), Shut: false), new Door(7, new(0, 0, -4.15f), new(1, 3, -4.05f), Shut: false));
        Watch.Run(watch =>
        {
            // The lamp is beyond the wall, in line with the doorway, and they stand on the guard's side of it.
            watch.Burning = [LightDescriptor.Hemisphere(Vector3.One, Vector3.One, .26f), Lamp(new(0, 1.5f, -7))];
            float inTheDoorway = Dark(new(0, 0, -3)), besideIt = Dark(new(3, 0, -3));
            Assert.Equal(.1f, besideIt, .001f);
            // Four metres from it, a sixteenth of it is left, and a little less near the end of its reach.
            Assert.InRange(inTheDoorway, .1f + 6 / 16f / Influencing.Daylight * .85f, .1f + 6 / 16f / Influencing.Daylight);
            doors.Set(7, shut: true);
            Assert.Equal(.1f, Dark(new(0, 0, -3)), .001f);
            Assert.Equal(.1f, Dark(new(-.4f, 0, -3)), .001f);
            Assert.Equal(.1f, Dark(new(.4f, 0, -3)), .001f);
            watch.Burning[1] = Lamp(new(0, 1.5f, -7), throwsShadows: false);
            Assert.Equal(inTheDoorway, Dark(new(0, 0, -3)), .001f);
            // With no lights it is what the game says.
            watch.Burning = [];
            Assert.Equal(.5f, Dark(new(0, 0, -3)));

            float Dark(Vector3 feet)
            {
                watch.At(feet, light: .5f);
                return watch.Notices.Explain(Watch.Guard, Watch.Thief)!.Each.Single(one => one.Name == "dark").Factor;
            }
        }, Doorway, doors: doors);
    }

    /// <summary>Whether something matters to somebody is asked before it is known how light it is, so it is the same light for all of them, whoever looks first.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(.2f, false)]
    public void What_matters_to_them_goes_by_the_light_the_game_gave_whoever_looks_first(float given, bool matters)
    {
        foreach (bool turned in new[] { false, true }) Watch.Run(watch =>
        {
            watch.Watching.Add(new("second", new(new(.5f, 1.65f, 0), new(0, 0, -1))));
            if (turned) watch.Watching.Reverse();
            // Almost dark, by the lamps that burn.
            watch.Burning = [LightDescriptor.Hemisphere(Vector3.One, Vector3.One, .26f)];
            List<float> asked = [];
            watch.Cares = subject =>
            {
                asked.Add(subject.Light);
                return subject.Light > .5f;
            };
            watch.Put(2, light: given);
            for (int i = 0; i < 120; i++) watch.Step(1 / 60.0);
            Assert.All(watch.Watching, one => Assert.Equal(matters, watch.Notices.HowMuch(one.Id, Watch.Thief) != Awareness.Unaware));
            watch.Notices.Shows(Watch.Thief, new("bread", "taken") { By = Watch.Thief, At = watch.Now, Happening = 9 }, 1, watch.Now);
            Assert.Equal(matters ? 2 : 0, watch.Notices.Changes.Count(change => change.Learned?.Account.Happening == 9));
            foreach (Watcher one in watch.Watching)
            {
                Reason? why = watch.Notices.Explain(one.Id, Watch.Thief);
                Assert.Equal(matters, why is not null);
                if (why is not null) Assert.Equal(.1f, why.Each.Single(each => each.Name == "dark").Factor, .001f);
            }
            Assert.True(asked.Count > 4);
            Assert.All(asked, light => Assert.Equal(given, light));
        });
    }

    // Behind the wall of the doorway. Its noise carries so far that nobody on the other side hears it whole through the wall.
    private static readonly Sound Crash = new("crash", new(3, 0, -5.5f), 14, new("noise", "a crash") { At = 1 });

    /// <summary>So many stand before the doorway.</summary>
    private static void Crowd(Watch watch, int many)
    {
        watch.RoundIt = null;
        watch.Watching.Clear();
        for (int i = 0; i < many; i++) watch.Watching.Add(new($"p{i}", new(new(-4 + i % 20 * .25f, 1.65f, -2.5f + i / 20 * .5f), Vector3.UnitZ)));
    }

    private static string Heard(Watch watch, string? maker = null) => string.Join('\n', from one in watch.Watching
                                                                   let aware = watch.Notices.Of(one.Id, maker ?? Crash.By)
                                                                   select aware is null ? $"{one.Id} -" : $"{one.Id} {aware.Sum:0.0000} {aware.How} {aware.Since:0.000}");

    /// <summary>
    /// The Engine is asked for a few of them in each step, those nearest first, and it comes out for each as if they were alone. It begins a third of a second
    /// after the sound, when the Engine has the air of a door that moved with it.
    /// </summary>
    [Fact]
    public void A_sound_goes_round_a_corner_to_any_number_of_people_a_few_in_each_step() => Watch.Run(watch =>
    {
        Crowd(watch, 100);
        watch.Step(1);
        watch.Notices.Sounds(Crash, watch.Now);
        Assert.Equal(100, watch.Watching.Count(Waits) + watch.Watching.Count(Knows));
        List<float> metres = [];
        int steps = 0;
        for (int before = watch.Watching.Count(Waits); before > 0; steps++)
        {
            Watcher[] waited = [.. watch.Watching.Where(Waits)];
            watch.Step(1 / 60.0);
            Watcher[] asked = [.. waited.Where(one => !Waits(one))];
            if (steps < 19) Assert.Empty(asked);
            else Assert.InRange(asked.Length, 1, watch.Notices.MostAround);
            metres.AddRange(asked.Select(one => Vector3.Distance(one.From.Eyes, Crash.Where)).Order());
            before -= asked.Length;
        }
        Assert.InRange(steps, 39, 44);
        Assert.Equal(metres.Order(), metres);
        int round = watch.Watching.Count(one => watch.Notices.Of(one.Id, Crash.By)?.Why?.Each.Any(why => why.Name == "round the corner") == true);
        Assert.True(round > 20, $"{round} of a hundred grew uneasy by the way round the corner");
        // However long they waited, it counts from when it sounded.
        Assert.All(watch.Watching.Select(one => watch.Notices.Of(one.Id, Crash.By)).OfType<Aware>().Where(aware => aware.How != Awareness.Unaware), aware => Assert.Equal(1, aware.Since, 1e-9));

        // Each hears as much alone. The clock stands still for this, or what the first of them heard would have faded a little by the time the last are asked.
        Watcher[] everybody = [.. watch.Watching];
        foreach (Watcher one in everybody) watch.Notices.Forget(one.Id);
        watch.Notices.Sounds(Crash, watch.Now);
        for (int i = 0; i < 60; i++) watch.Notices.Step(watch.Now);
        Dictionary<string, double?> together = everybody.ToDictionary(one => one.Id, one => watch.Notices.Of(one.Id, Crash.By)?.Sum);
        foreach (Watcher one in everybody)
        {
            watch.Watching.Clear();
            watch.Watching.Add(one);
            watch.Notices.Forget(one.Id);
            watch.Notices.Sounds(Crash, watch.Now);
            for (int i = 0; i < 20; i++) watch.Notices.Step(watch.Now);
            double? alone = watch.Notices.Of(one.Id, Crash.By)?.Sum;
            Assert.True(together[one.Id] == alone, $"{one.Id} at {one.From.Eyes} takes in {alone} alone and {together[one.Id]} among a hundred");
        }
        // A way the game knows goes before what the Engine finds, and needs no turn.
        Watcher last = watch.Watching[0];
        watch.Notices.Forget(last.Id);
        watch.RoundIt = Vector3.Distance(last.From.Eyes, Crash.Where) + .1f;
        watch.Notices.Sounds(Crash, watch.Now);
        Assert.False(Waits(last));
        Assert.True(Knows(last));

        bool Waits(Watcher one) => watch.Notices.Read().Any(each => each.Who == one.Id && each.Unheard.Count > 0);
        bool Knows(Watcher one) => watch.Notices.Of(one.Id, Crash.By) is not null;
    }, Doorway);

    /// <summary>A save made while a sound is still on its way to some of them goes on where it was.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(24)]
    [InlineData(48)]
    public void Who_waits_to_hear_a_sound_round_a_corner_hears_it_after_a_save_as_well(int steps) => Watch.Run(watch =>
    {
        Crowd(watch, 100);
        watch.Step(1);
        string[] whole = Go(saves: false), parts = Go(saves: true);
        Assert.Equal(whole, parts);
        Assert.Contains("Uneasy", whole[^1]);
        Assert.NotEqual(whole[0], whole[^1]);
        Assert.Contains("Uneasy", Heard(watch, "again"));

        string[] Go(bool saves)
        {
            foreach (Watcher one in watch.Watching) watch.Notices.Forget(one.Id);
            List<string> each = [];
            watch.Notices.Sounds(Crash, 1);
            // A second one before the first has come to everybody.
            watch.Notices.Sounds(Crash with { By = "again", Where = Crash.Where - Vector3.UnitX }, 1);
            for (int i = 0; i < 80; i++)
            {
                if (saves && i == steps) watch.SaveAndLoad();
                watch.Notices.Step(1);
                each.Add(Heard(watch) + '\n' + Heard(watch, "again"));
            }
            return [.. each];
        }
    }, Doorway);

    /// <summary>
    /// What a sound comes to is settled when it is made. Rain that begins while they wait for the way round the corner drowns only what sounds after it, and so
    /// it is with everything else the game says of them.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rain_that_begins_after_a_sound_takes_nothing_from_it(bool saves) => Watch.Run(watch =>
    {
        Crowd(watch, 100);
        watch.Step(1);
        string dry = Go(before: 1, after: 1), wet = Go(before: .45f, after: .45f);
        Assert.Contains("Uneasy", dry);
        Assert.NotEqual(dry, wet);
        Assert.Equal(dry, Go(before: 1, after: .45f));
        Assert.Equal(wet, Go(before: .45f, after: 1));

        string Go(float before, float after)
        {
            foreach (Watcher one in watch.Watching) watch.Notices.Forget(one.Id);
            (watch.Rain, watch.By) = (before, new Taking { Chance = 0, Warns = 100 });
            watch.Notices.Sounds(Crash, 1);
            (watch.Rain, watch.By) = (after, new Taking { Chance = .5f, Warns = 0 });
            for (int i = 0; i < 80; i++)
            {
                if (saves && i == 24) watch.SaveAndLoad();
                watch.Notices.Step(1);
            }
            return string.Join('\n', from one in watch.Watching
                                     let aware = watch.Notices.Of(one.Id, Crash.By)
                                     select $"{one.Id} {aware?.Sum:0.0000} {aware?.Enough:0.0000} {aware?.How} {(aware?.Why is { } why ? string.Join(", ", why.Each) : "")}");
        }
    }, Doorway);

    /// <summary>Nobody waits for longer than a second or so, whoever is dead hears nothing, and hours that go by leave nobody waiting.</summary>
    [Fact]
    public void Nobody_waits_long_to_hear_a_sound_round_a_corner() => Watch.Run(watch =>
    {
        Crowd(watch, 100);
        watch.Step(1);
        for (int i = 0; i < 10; i++) watch.Notices.Sounds(Crash with { By = $"crash {i}" }, watch.Now);
        IReadOnlyList<Noticer> state = watch.Notices.Read();
        Unheard[] waits = [.. state.SelectMany(one => one.Unheard)];
        Assert.InRange(waits.Length, 100, 31 * watch.Notices.MostAround);
        Assert.Equal((20, 50), (waits.Min(one => one.Turn), waits.Max(one => one.Turn)));
        Assert.All(waits.GroupBy(one => one.Turn), turn => Assert.Single(turn.Select(one => one.Sound.By).Distinct()));
        // The last of them has come through the wall already, to whoever hears it so.
        Assert.Contains(watch.Watching, one => watch.Notices.Of(one.Id, "crash 9") is not null);

        watch.Notices.MoveOrigin(new(16, 0, 0));
        Assert.Equal(waits.Select(one => one.Sound.Where + new Vector3(16, 0, 0)), watch.Notices.Read().SelectMany(one => one.Unheard).Select(one => one.Sound.Where));
        watch.Notices.MoveOrigin(new(-16, 0, 0));
        string dead = waits[0].Watcher.Id;
        watch.Watching.RemoveAll(one => one.Id == dead);
        watch.Notices.Forget(dead);
        watch.Notices.Passes(watch.Now);
        Assert.DoesNotContain(watch.Notices.Read(), one => one.Who == dead || one.Unheard.Count > 0);
        Assert.Contains(watch.Watching, one => watch.Notices.Of(one.Id, "crash 0")?.How == Awareness.Uneasy);
    }, Doorway);

    [Fact]
    public void Somebody_struck_knows_at_once_and_what_somebody_does_is_seen_by_those_who_know_them_there() => Watch.Run(watch =>
    {
        watch.At(new(0, 0, 1));
        watch.Notices.Touches(Watch.Guard, Watch.Thief, 0);
        Assert.Equal((Awareness.Knows, How.Felt), (watch.Notices.HowMuch(Watch.Guard, Watch.Thief), watch.Knows.Of(Watch.Guard, 0)[0].How));

        watch.Knows.Forget(Watch.Guard);
        watch.Notices.Forget(Watch.Guard);
        watch.Put(10);
        watch.Until(Awareness.Knows);
        watch.Notices.Shows(Watch.Thief, new("bread", "taken") { By = Watch.Thief, At = watch.Now, Happening = 9 }, 1, watch.Now);
        // He sees somebody take it, and can't tell who that is.
        Assert.Equal((How.Saw, null), (watch.Knows.GoesBy(Watch.Guard, "bread", watch.Now).Goes!.How, watch.Knows.GoesBy(Watch.Guard, "bread", watch.Now).Goes!.Account.By));
        watch.Known = Watch.Thief;
        watch.Notices.Shows(Watch.Thief, new("bread", "taken") { By = Watch.Thief, At = watch.Now, Happening = 9 }, 1, watch.Now);
        Assert.Equal(Watch.Thief, watch.Knows.GoesBy(Watch.Guard, "bread", watch.Now).Goes!.Account.By);

        // In the dark there is a flash, and a moment later they know of a shot and not whose.
        watch.Notices.Forget(Watch.Guard);
        watch.Put(18, 0, .1f);
        watch.Notices.Shows(Watch.Thief, new("shot", "shot") { By = Watch.Thief, At = watch.Now, Happening = 10 }, 60, watch.Now);
        Assert.Null(watch.Knows.GoesBy(Watch.Guard, "shot", watch.Now).Goes);
        watch.Step(.6);
        Assert.Null(watch.Knows.GoesBy(Watch.Guard, "shot", watch.Now).Goes!.Account.By);
    });

    /// <summary>In a street by day somebody walking is never noticed beyond 67 metres. The open country has more to it than that.</summary>
    [Fact]
    public void In_the_open_and_against_the_sky_and_together_they_are_seen_from_much_further_and_by_a_sentry_twice_as_far()
    {
        Watcher anybody = new("guard", new(default, -Vector3.UnitZ)), sentry = anybody with { Keen = true };
        Subject one = new(new("thief", ThingKind.Someone, new(0, 0, -15), new(.3f, 1.75f))) { Speed = 1.5f };
        Assert.Equal(["67 134", "201 402", "402 805", "636 1273", "2012 4025"],
            ((Subject[])[one, one with { Against = Backdrop.Bare }, one with { Against = Backdrop.Sky }, one with { Against = Backdrop.Bare, Many = 10 }, one with { Against = Backdrop.Bare, Many = 100 }])
                .Select(subject => $"{Never(anybody, subject):0} {Never(sentry, subject):0}"));

        static float Never(in Watcher watcher, in Subject subject)
        {
            Influences all = new();
            Influencing.Sight(watcher, subject, Influencing.ASecond, all);
            return Influencing.Never(all.All, new());
        }
    }

    [Fact]
    public void Everything_that_anybody_knows_can_be_followed_back_to_somebodys_senses() => Watch.Run(watch =>
    {
        Random random = new(3);
        for (int i = 1; i < 12; i++) watch.Watching.Add(new($"p{i}", new(new(random.Next(-15, 15), 1.65f, random.Next(-15, 15)), new(random.Next(-3, 4), 0, 1))));
        // Who took in what by themselves, by its number, and where he really was at each time.
        Dictionary<long, (string Who, string What)> first = [];
        List<(double Until, Vector3 Feet)> was = [];
        for (int i = 0; i < 400; i++)
        {
            Vector3 feet = new(random.Next(-15, 15), 0, random.Next(-15, 15));
            watch.At(feet, light: random.Next(2) == 0 ? .1f : 1);
            watch.Says = $"seen for the {i}th time";
            watch.Step(.5);
            was.Add((watch.Now, feet));
            foreach (Change change in watch.Notices.Changes) if (change.Learned is Learned its) first.Add(its.Account.Number, (change.Watcher, its.Account.What));
            string who = watch.Watching[random.Next(12)].Id, other = watch.Watching[random.Next(12)].Id;
            if (watch.Knows.Of(who, watch.Now) is { Count: > 0 } knows) watch.Knows.Hears(other, who, knows[random.Next(knows.Count)].Account, How.Told, watch.Now);
        }
        Account[] told = [.. watch.Watching.SelectMany(one => watch.Knows.Of(one.Id, watch.Now)).Where(one => one.From is not null).Select(one => one.Account)];
        Assert.True(told.DistinctBy(one => one.Number).Count() > 10);
        Assert.All(told, one => Assert.True(IsSo(one), $"{one}"));
        // And that would find out one that is made up, or has been mistaken for another.
        Account some = told[0], another = told.First(one => one.Number != some.Number);
        Assert.False(IsSo(some with { Number = 9999 }));
        Assert.False(IsSo(some with { Number = another.Number }));
        Assert.False(IsSo(some with { Where = new("street", new(99, 0, 0)) }));

        // Began with somebody who took in just this, and he was there then.
        bool IsSo(Account one) => first.TryGetValue(one.Number, out (string Who, string What) began) && began == (one.Began, one.What) && one.Where!.Value.Feet == was.First(then => then.Until >= one.At).Feet;
    });

    [Fact]
    public void Of_two_carts_with_a_downpour_between_them_only_the_later_marks_are_left_however_late_and_after_a_save()
    {
        // It rained from 100 to 200. A mark lasts a day at best.
        static float Left(Trace trace, double now) => trace.At < 200 && now > 100 ? Math.Clamp((float)(1 - (Math.Min(now, 200) - Math.Max(trace.At, 100)) / 50), 0, 1) : now - trace.At < 86400 ? 1 : 0;
        Traces road = new(Left);
        road.Leaves("wheels", 50, new("road", default), happening: 1);
        road.Leaves("wheels", 250, new("road", default), happening: 2);
        List<(Trace Trace, float Left)> found = [];
        Traces loaded = new(Left);
        loaded.Restore(JsonSerializer.Deserialize<TracesState>(JsonSerializer.Serialize(road.Read(), Watch.Plain), Watch.Plain)!);
        foreach (Traces one in (Traces[])[road, loaded])
        {
            found.Clear();
            one.Find(5000, found);
            Assert.Equal(2, Assert.Single(found).Trace.Happening);
        }
        found.Clear();
        road.Find(100000, found);
        Assert.Empty(found);
    }

    [Fact]
    public void A_save_lets_go_of_old_traces_without_asking_what_wore_them_away()
    {
        int asked = 0;
        Traces road = new((_, _) => ++asked);
        foreach (double at in (double[])[50, 100, 250]) road.Leaves("wheels", at, new("road", default));
        road.Forget(100);
        Assert.Equal([100, 250], road.Read().Each.Select(one => one.At));
        Assert.Equal(0, asked);
        // Looking doesn't show in a save, and one that is gone isn't asked about again.
        Traces gone = new((_, _) => ++asked * 0);
        gone.Restore(road.Read());
        List<(Trace Trace, float Left)> found = [];
        for (int i = 0; i < 3; i++) gone.Find(400, found);
        Assert.Empty(found);
        Assert.Equal(2, asked);
        Assert.Equal(road.Read().Each, gone.Read().Each);
        // Numbers that were given out aren't given again.
        Assert.Equal(4, road.Leaves("wheels", 300, new("road", default)).Number);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hundred_in_the_street_cost_no_new_memory_and_no_more_lines_than_allowed(bool lamps) => Watch.Run(watch =>
    {
        Random random = new(4);
        watch.Everybody = true;
        watch.Watching.Clear();
        for (int i = 0; i < 100; i++)
        {
            Vector3 at = new(random.Next(-19, 19), 0, random.Next(-19, 19));
            watch.Watching.Add(new($"p{i}", new(at + new Vector3(0, 1.65f, 0), new(random.Next(-3, 4), 0, 1))));
            watch.At(at, 0, .02f, id: $"p{i}");
        }
        // Dark, but for two lamps that hardly light anybody. Light sampling answers into reusable memory, so quiet steps allocate nothing.
        watch.Burning = lamps ? [LightDescriptor.Hemisphere(Vector3.One, Vector3.One, .05f), Lamp(new(-19, 2, -19)) with { Range = 1 }, Lamp(new(19, 2, 19)) with { Range = 1 }] : [];
        for (int i = 0; i < 600; i++) watch.Notices.Step(i / 60.0);
        int most = 0, quiet = 0, none = 0;
        for (int i = 600; i < 1200; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            watch.Notices.Step(i / 60.0);
            most = Math.Max(most, watch.Notices.Lines);
            if (watch.Notices.Changes.Count > 0) continue;
            quiet++;
            if (GC.GetAllocatedBytesForCurrentThread() - before == 0) none++;
        }
        Assert.True(quiet > 100, $"{quiet} of 600 steps in which nobody learned anything");
        // The count for a thread is out now and then, when the collector works during a step for the tests beside this one.
        Assert.True(none >= quiet * .95, $"{none} of {quiet} quiet steps made nothing");
        // One who has begun to look looks at everybody.
        Assert.InRange(most, 1, 300);
    });

    [Fact]
    public void Asking_for_light_and_sound_into_reusable_memory_matches_and_allocates_nothing() => Watch.Run(watch =>
    {
        SpatialLightPoint[] points = [new(new(0, 1, -2)), new(new(3, 1, -5)), new(new(-3, 1, -5)), new(new(0, 1, -6))];
        LightDescriptor[] lights = [LightDescriptor.Hemisphere(Vector3.One, Vector3.One, .1f), Lamp(new(0, 2.2f, -3)) with { Range = 10 }];
        SpatialLightSample[] expected = watch.Barriers.Lit(points, lights).ToArray();
        SpatialLightSample[] buffer = new SpatialLightSample[points.Length];
        // Warm up once, then verify identical answers with zero allocations.
        Assert.Equal(expected, watch.Barriers.Lit(points, lights, buffer).ToArray());
        int zeroLit = 0;
        for (int i = 0; i < 50; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            ReadOnlySpan<SpatialLightSample> got = watch.Barriers.Lit(points, lights, buffer).Span;
            if (GC.GetAllocatedBytesForCurrentThread() - before == 0) zeroLit++;
            for (int j = 0; j < expected.Length; j++) Assert.Equal(expected[j], got[j]);
        }
        Assert.True(zeroLit >= 45, $"Only {zeroLit} of 50 light samples allocated nothing.");

        Vector3 from = new(0, .3f, -1);
        Vector3[] ears = [new(3, 1.65f, -5), new(-3, 1.65f, -5), new(0, 1.65f, -5), new(5, 1.65f, -6)];
        float[] metres = new float[ears.Length];
        watch.Barriers.Readies(from);
        watch.Barriers.Around(from, ears, 25, metres);
        float[] first = [.. metres];
        Assert.True(first[0] > 4 && first[0] < 25, $"Expected a way round the doorway, got {first[0]}.");

        int zeroSound = 0;
        for (int i = 0; i < 30; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            watch.Barriers.Readies(from);
            watch.Barriers.Around(from, ears, 25, metres);
            if (GC.GetAllocatedBytesForCurrentThread() - before == 0) zeroSound++;
            for (int j = 0; j < first.Length; j++) Assert.Equal(first[j], metres[j]);
        }
        Assert.True(zeroSound >= 27, $"Only {zeroSound} of 30 sound queries allocated nothing.");
    }, Doorway);

    /// <summary>
    /// How long it takes. By default it only sees that this runs. To time it, on a machine that does nothing else, give
    /// RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_a_hundred_take_can_be_measured() => Watch.Run(watch =>
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        List<string> lines = [];
        double now = 0;
        foreach ((string what, int people, bool everybody, int lamps) in ((string, int, bool, int)[])[("four who look for one", 4, false, 0), ("a hundred who look for one", 100, false, 0), ("a hundred who look for one, 3 lamps", 100, false, 3), ("a hundred who look for one, 8 lamps", 100, false, 8),
            ("a hundred who look for each other", 100, true, 0), ("a hundred who look for each other, 3 lamps", 100, true, 3), ("a hundred who look for each other, 8 lamps", 100, true, 8)])
        {
            Random burns = new(7);
            watch.Burning = [.. Enumerable.Range(0, lamps).Select(_ => Lamp(new(burns.Next(-15, 15), 2.2f, burns.Next(-15, 15))) with { Range = 7 })];
            if (lamps > 0) watch.Burning = [LightDescriptor.Hemisphere(Vector3.One, Vector3.One, .2f), .. watch.Burning];
            Random random = new(4);
            watch.Watching.Clear();
            watch.There.Clear();
            watch.Everybody = everybody;
            for (int i = 0; i < people; i++)
            {
                Vector3 at = new(random.Next(-19, 19), 0, random.Next(-19, 19));
                watch.Watching.Add(new($"p{i}", new(at + new Vector3(0, 1.65f, 0), new(random.Next(-3, 4), 0, 1))));
                if (everybody) watch.At(at, 1.5f, .1f, id: $"p{i}");
            }
            if (!everybody) watch.At(new(1, 0, 1), 1.5f, .1f);
            int warm = file is null ? 0 : 3000, steps = file is null ? 60 : 12000, looked = 0;
            double[] took = new double[steps];
            for (int i = -warm; i < steps; i++)
            {
                long from = Stopwatch.GetTimestamp();
                watch.Notices.Step(now += 1 / 60.0);
                if (i < 0) continue;
                took[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
                looked += watch.Notices.Lines;
            }
            Assert.True(looked > 0, what);
            Array.Sort(took);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"a step, {what}: median {took[steps / 2]:0.0} us, one in a hundred over {took[steps * 99 / 100]:0.0} us, {looked / (double)steps:0.0} lines"));
        }
        // One sound that a hundred hear through a wall: the straight way alone, and with the way round as the Engine finds it, a few in each step.
        watch.There.Clear();
        watch.Burning = [];
        Crowd(watch, 100);
        foreach (bool engine in (bool[])[false, true])
        {
            watch.RoundIt = engine ? null : float.PositiveInfinity;
            int times = file is null ? 5 : 300;
            List<double> sounds = [], follow = [], each = [];
            for (int i = -times / 2; i < times; i++)
            {
                Sound crash = Crash with { Says = Crash.Says with { At = now += 1 } };
                long from = Stopwatch.GetTimestamp();
                watch.Notices.Sounds(crash, now);
                if (i >= 0) sounds.Add(Stopwatch.GetElapsedTime(from).TotalMicroseconds);
                double all = 0;
                bool waits = true;
                while (waits)
                {
                    from = Stopwatch.GetTimestamp();
                    watch.Notices.Step(now += 1 / 60.0);
                    double one = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
                    all += one;
                    waits = engine && watch.Notices.Read().Any(who => who.Unheard.Count > 0);
                    if (i >= 0) follow.Add(one);
                }
                if (i >= 0) each.Add(all);
            }
            sounds.Sort();
            follow.Sort();
            each.Sort();
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"a sound that a hundred hear, {(engine ? "round corners as well" : "straight")}: median {sounds[times / 2]:0.0} us, one in a hundred over {sounds[times * 99 / 100]:0.0} us; then {follow.Count / (double)times:0.0} steps of {follow[follow.Count / 2]:0.0} us, one in a hundred over {follow[follow.Count * 99 / 100]:0.0} us, the longest {follow[^1]:0.0} us, together {each[times / 2]:0.0} us"));
        }
        if (file is not null) File.WriteAllLines(file, lines);
    }, Doorway);
}
