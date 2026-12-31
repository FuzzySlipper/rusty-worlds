using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Houses;

/// <summary>
/// The Engine's fire for whichever house is near. It burns in an empty place of its own in which each house stands as one body of cubes, so that a house can come and go by
/// itself, and what burns down is told to the game and to nobody else. It burns by the game's own steps alone: the same steps end the same, however fast they come.
/// </summary>
internal sealed class NearFire : INearFire, IDisposable
{
    /// <summary>How long a flame is held to what is lit, in seconds, and how much heat it gives. Less doesn't light a thick wall.</summary>
    private const double Held = 6;
    /// <summary>How long a part goes on counting as burning after the fire last named a cube of it. When cubes were changed it names none for a moment.</summary>
    private const double Lingers = 1.5;
    private const float Watts = 90_000, Joules = 150_000;
    /// <summary>How far one flare reaches that sets alight what burns already, in metres.</summary>
    private const float Flares = .4f;
    /// <summary>What is on fire already as a house comes near. It is timber or thatch that takes at the first touch: walls would need some seconds of heat, and meanwhile nothing would burn.</summary>
    private const uint AlightTimber = 90, AlightThatch = 91;

    private readonly IEngineContext engine;
    private readonly SpatialSession nowhere;
    private readonly Fire fire;
    private readonly FirePresentation flames;
    private readonly VoxelBody?[] bodies = new VoxelBody?[HouseMap.Houses.Length];
    private readonly List<VoxelBodyCellEdit>[] edits = [.. HouseMap.Houses.Select(_ => new List<VoxelBodyCellEdit>())];
    // What burns of the part that a bucket is thrown at, and where it could land.
    private readonly List<int> aims = [];
    private readonly HashSet<int> landed = [];
    private readonly List<int>[] burns = [.. HouseMap.Houses.Select(_ => new List<int>())];
    private readonly int[,] burning = new int[HouseMap.Houses.Length, HouseMap.Parts.Length];
    // How long a part still counts as burning, because it was lit and may yet take, or because it burnt a moment ago.
    private readonly double[,] kindled = new double[HouseMap.Houses.Length, HouseMap.Parts.Length];
    // How many cubes of a part may burn on when a house has come near, because somebody put some of it out while it was far. Nothing once that is done.
    private readonly int?[,] most = new int?[HouseMap.Houses.Length, HouseMap.Parts.Length];
    private readonly List<(ulong Id, int House, Vector3 At, double Left)> torches = [];
    private ulong lastTorch;
    // Which parts count as burning only because a torch is held to them, or was a moment ago. Nobody knows yet whether they take.
    private readonly bool[,] tried = new bool[HouseMap.Houses.Length, HouseMap.Parts.Length];
    private readonly FireMatter[] matters;
    private readonly ulong seed;
    private bool rains;
    /// <summary>The Engine's fire goes by tenths of a second. Between them nothing in it changes.</summary>
    private const double Tenth = .1;
    // How much of the next tenth has gone by, how long the game's last step was, whether it is in the midst of one, and whether a tenth has ended since the fire last told anything.
    private double owed, step;
    private bool stepping, burnt = true;
    private readonly Attempt?[] attempts = new Attempt?[HouseMap.Houses.Length];
    private bool soaked;

    /// <summary>What a house was at when a torch was first held to it, and what was held to it since.</summary>
    private sealed class Attempt(byte[]? kept)
    {
        internal byte[]? Kept => kept;

        /// <summary>How long the fire has burnt since, in seconds.</summary>
        internal double Gone { get; set; }

        /// <summary>Every torch, from when it was held, and until when if it has been put away since.</summary>
        internal List<(ulong Id, Vector3 At, double From, double? To)> Torches { get; } = [];
    }
    // How long a flame has to be held here.
    private readonly double held;

    /// <param name="drawn">What the flames go round: the cubes that the player sees.</param>
    /// <param name="seed">Where the fire's chances come from.</param>
    /// <param name="pace">How fast it burns, as far away (<see cref="HousesGame.Pace"/>).</param>
    internal NearFire(IEngineContext engine, SpatialSession drawn, ulong seed = 1, FirePace? pace = null)
    {
        (this.engine, this.seed) = (engine, seed);
        nowhere = engine.Spatial.CreateSession(new SpatialSessionConfig(HouseMap.Cube, 16, VoxelSurfaceMode.GreedyCubes));
        try
        {
            fire = Create();
        }
        catch
        {
            nowhere.Dispose();
            throw;
        }
        // These cubes are twice as wide as those that the Engine's numbers are for, and have four times the skin to be heated.
        FireMatter timber = FireMatters.Timber((uint)Of.Timber, (uint)Of.Char) with { Skin = 1_400, Sustains = 1.6f, Creeps = .015f };
        FireMatter thatch = FireMatters.Thatch((uint)Of.Thatch) with { Skin = 300, Creeps = .03f };
        matters = [timber, FireMatters.Char((uint)Of.Char) with { Skin = 1_400, Sustains = 1.6f, Creeps = .015f }, thatch, timber with { MaterialSlot = AlightTimber, Skin = 40 }, thatch with { MaterialSlot = AlightThatch, Skin = 40 }];
        // What takes ten times as much heat catches ten times as late, and what eats its way on at a tenth of the speed gets there ten times as late.
        float burns = (float)(pace?.Burns ?? 1), catches = (float)(pace?.Catches ?? 1);
        held = Held * catches;
        matters = [.. matters.Select(one => one with { Seconds = one.Seconds * burns, Skin = one.Skin * catches, Creeps = one.Creeps / catches })];
        engine.Fire.SetMatters(fire, matters);
        flames = new(engine, fire, new FireLook { Session = drawn, VoxelSize = HouseMap.Cube, Open = true });
    }

    private Fire Create() => engine.Fire.Create(new FireCreateRequest(nowhere) with { Seed = seed, Stepping = FireStepping.Product });

    /// <summary>Told of each cube of a house that has charred or burnt.</summary>
    internal Action<int, int, Of>? Became { get; set; }

    /// <summary>How the fire does, for a tool.</summary>
    internal FireReadout Read() => engine.Fire.Read(fire);

    /// <summary>It burns on for so long. This comes last in a step of the game, so that the fire has the time until the next one to do it in.</summary>
    internal void Goes(double seconds)
    {
        stepping = false;
        engine.Fire.Step(fire, Exactly(seconds));
        double burns = Ends(ref owed, seconds);
        if (burns == 0) return;
        burnt = true;
        foreach (Attempt? one in attempts) if (one is not null) one.Gone += burns;
    }

    /// <summary>
    /// The scene counts in floats, and a sixtieth is a little too long there. With exact ones each sixth step ends a tenth, here and in the Engine alike, however long somebody plays.
    /// With the others the tenths would creep into the middle of a step, and after some ninety hours they would end a step sooner. The game waits for the fire with neither.
    /// </summary>
    private static double Exactly(double seconds) => Math.Round(seconds * 60, 3) / 60;

    /// <summary>How long the tenths are that end in a step of the game.</summary>
    private static double Ends(ref double owed, double seconds)
    {
        owed += Exactly(seconds);
        double due = Math.Floor(owed / Tenth + 1e-3) * Tenth;
        owed -= due;
        return due;
    }

    /// <summary>What the fire has done since the last time. It comes before the game's step.</summary>
    internal void Tells(double seconds)
    {
        (stepping, step) = (true, seconds);
        if (burnt) Looks();
        for (int house = 0; house < bodies.Length; house++)
            for (int part = 0; part < HouseMap.Parts.Length; part++)
            {
                Damps(house, part);
                kindled[house, part] = Math.Max(burning[house, part] > 0 ? Lingers : 0, kindled[house, part] - seconds);
                if (kindled[house, part] == 0) most[house, part] = null;
                tried[house, part] &= kindled[house, part] > 0 && burning[house, part] == 0;
            }
        for (int house = 0; house < bodies.Length; house++) if (!Tries(house)) attempts[house] = null;
        for (int i = torches.Count - 1; i >= 0; i--)
        {
            torches[i] = torches[i] with { Left = torches[i].Left - seconds };
            if (torches[i].Left <= 0) PutAway(i);
        }
    }

    private void Looks()
    {
        burnt = false;
        TellsChanges();
        Array.Clear(burning);
        foreach (List<int> one in burns) one.Clear();
        foreach (FireSpot spot in engine.Fire.ReadBurning(fire).Span)
        {
            if (Whose(spot.Body) is not (>= 0 and var house) || CubeAt(house, spot) is not int cube) continue;
            burning[house, HouseMap.Built[cube].Part]++;
            burns[house].Add(cube);
        }
        // Water that somebody throws meanwhile is in the way of a torch too.
        for (int house = 0; house < bodies.Length; house++) if (soaked && attempts[house] is not null) attempts[house] = Begins(house);
        soaked = false;
    }

    private static int? CubeAt(int house, in FireSpot spot)
    {
        Vector3 at = spot.Position / HouseMap.Cube;
        int x = (int)MathF.Floor(at.X) - HouseMap.Houses[house].X, y = (int)MathF.Floor(at.Y), z = (int)MathF.Floor(at.Z) - HouseMap.Houses[house].Z;
        if (x is < 0 or >= HouseMap.Wide || y is < 0 or >= HouseMap.High || z is < 0 or >= HouseMap.Deep) return null;
        return HouseMap.Index(x, y, z) is var cube && HouseMap.Built[cube].Of != Of.Nothing ? cube : null;
    }

    public void Damps(House house, int part, int left) => most[house.Number, part] = left;

    /// <summary>What was put out while the house was far is wet, a cube at a time, as soon as the fire has said which of them burn. Water got to the lowest first.</summary>
    private void Damps(int house, int part)
    {
        if (most[house, part] is not int left || burning[house, part] == 0) return;
        most[house, part] = null;
        aims.Clear();
        foreach (int cube in burns[house]) if (HouseMap.Built[cube].Part == part) aims.Add(cube);
        aims.Sort((one, other) => (PlaceOf(one).Y, one).CompareTo((PlaceOf(other).Y, other)));
        for (int i = 0; i < aims.Count - left; i++) Wets(Middle(house, aims[i]), HouseMap.Cube / 3);
    }

    private void TellsChanges()
    {
        foreach (FireChange change in engine.Fire.ReadChanges(fire).Span)
        {
            if (change.Event is not (FireEvent.Charred or FireEvent.Burnt) || Whose(change.Body) is not (>= 0 and var house)) continue;
            Became?.Invoke(house, HouseMap.Index((int)change.BodyCell.X, (int)change.BodyCell.Y, (int)change.BodyCell.Z), change.Solid ? (Of)change.MaterialSlot : Of.Nothing);
        }
    }

    /// <summary>A cube is another now. The fire is told of all of them at once, by <see cref="Follows"/>.</summary>
    internal void Changes(int house, int cube, Of now) => Changes(house, cube, (uint)now);

    private void Changes(int house, int cube, uint now)
    {
        if (bodies[house] is not null) edits[house].Add(new(CellOf(cube), now, 0));
    }

    internal void Follows()
    {
        for (int house = 0; house < bodies.Length; house++)
        {
            if (edits[house].Count == 0) continue;
            if (bodies[house] is VoxelBody body && !engine.VoxelBodies.Edit(new VoxelBodyEditRequest(body, edits[house].ToArray()) with { Split = false }).After.Present)
            {
                body.Dispose();
                bodies[house] = null;
            }
            edits[house].Clear();
        }
    }

    /// <summary>How hard it rains in this place, in millimetres an hour.</summary>
    internal const float Rainfall = 10;

    public void Rains(bool falls) => engine.Fire.SetWeather(fire, default, (rains = falls) ? Rainfall : 0);

    internal void Draws(float seconds) => flames.Update(seconds);

    /// <summary>A flame is held to a point of a house for a while.</summary>
    internal void Holds(House house, int part, Vector3 at)
    {
        if (kindled[house.Number, part] == 0) tried[house.Number, part] = true;
        kindled[house.Number, part] = held + 2;
        torches.Add((++lastTorch, house.Number, at, held));
        Attempt attempt = attempts[house.Number] ??= Begins(house.Number);
        if (attempt.Torches.TrueForAll(one => one.Id != lastTorch)) attempt.Torches.Add((lastTorch, at, attempt.Gone, null));
        engine.Fire.SetTorch(fire, lastTorch, at, Watts);
    }

    /// <summary>The cubes of a house that burn, as the fire last named them.</summary>
    internal IReadOnlyList<int> Burning(House house) => burns[house.Number];

    /// <summary>Water over what is about a point: it puts out what burns there, and what is wet doesn't catch before it is dry.</summary>
    internal void Wets(Vector3 at, float reach)
    {
        engine.Fire.Wet(fire, at, new(reach), 2);
        soaked = true;
    }

    /// <summary>How far about it your own bucket wets, in metres.</summary>
    internal const float Splash = 1.1f;

    /// <summary>
    /// A bucket goes where it does most: of all burning cubes of the part they throw at the one that has the most fire about it. It lands on the first thing in its way, so a wall
    /// shields what is behind it, but not behind its windows.
    /// </summary>
    public void Pours(House house, int part, Vector3 from, float high, float wide)
    {
        if (Best(house, part, from, high, wide) is (> 0, var at)) Wets(at, wide);
    }

    public int Hits(House house, int part, Vector3 from, float high, float wide) => Best(house, part, from, high, wide).Hits;

    /// <summary>How many of the burning cubes of a part it tries to throw at, and how many ways to throw at each: flat, or high up so that it comes down behind something.</summary>
    private const int Aims = 60, Arcs = 3;

    private (int Hits, Vector3 At) Best(House house, int part, Vector3 from, float high, float wide)
    {
        (int Hits, float Away, Vector3 At) best = (0, 0, default);
        aims.Clear();
        landed.Clear();
        foreach (int cube in burns[house.Number]) if (HouseMap.Built[cube].Part == part) aims.Add(cube);
        int every = 1 + aims.Count / Aims;
        for (int i = 0; i < aims.Count; i += every)
            for (int arc = 0; arc < Arcs; arc++)
            {
                if (LandsOn(house, from, aims[i], high, arc / (float)(Arcs - 1)) is not int lands || !landed.Add(lands)) continue;
                Vector3 at = Middle(house.Number, lands);
                int hits = 0;
                foreach (int other in aims)
                    if (Vector3.Abs(Middle(house.Number, other) - at) is var off && MathF.Max(off.X, MathF.Max(off.Y, off.Z)) <= wide) hits++;
                float away = Vector3.Distance(from, at);
                if (hits > best.Hits || hits == best.Hits && away < best.Away) best = (hits, away, at);
            }
        return (best.Hits, best.At);
    }

    /// <summary>What water comes down on that somebody throws at a cube: the first that stands in its way, or that one. Nothing if it is higher than they can throw.</summary>
    /// <param name="high">How high they can throw, in metres above the ground.</param>
    /// <param name="arc">From 0, as flat as it goes, to 1, as high as they can.</param>
    private static int? LandsOn(House house, Vector3 from, int cube, float high, float arc)
    {
        Vector3 corner = Middle(house.Number, 0) - new Vector3(HouseMap.Cube / 2), to = Middle(house.Number, cube), way = to - from;
        float least = MathF.Max(from.Y, to.Y);
        if (least > high) return null;
        float top = float.Lerp(least, high, arc) + .05f, up = MathF.Sqrt(top - from.Y), down = MathF.Sqrt(top - to.Y), turns = up / (up + down);
        int steps = (int)(way.Length() / (HouseMap.Cube / 2)) + 2;
        for (int i = 1; i < steps; i++)
        {
            float gone = i / (float)steps, off = (gone - turns) * (up + down);
            Vector3 at = ((from + way * gone) with { Y = top - off * off } - corner) / HouseMap.Cube;
            if (at.X < 0 || at.Y < 0 || at.Z < 0 || at.X >= HouseMap.Wide || at.Y >= HouseMap.High || at.Z >= HouseMap.Deep) continue;
            int there = HouseMap.Index((int)at.X, (int)at.Y, (int)at.Z);
            if (house[there] != Of.Nothing) return there;
        }
        return cube;
    }

    public FireKept? Keeps(House house, Span<int> cubes)
    {
        cubes.Clear();
        if (bodies[house.Number] is not VoxelBody body) return null;
        Burning(house, cubes);
        if (!cubes.ContainsAnyExcept(0)) return null;
        FireCaptureResult captured = engine.Fire.CaptureBodies(fire, body);
        byte[]? bytes = captured.Parts.Length == 0 ? null : captured.BytesOf(captured.Parts.Span[0]).ToArray();
        TellsChanges();
        Takes(house, body, cubes);
        return bytes is null || !cubes.ContainsAnyExcept(0) ? null : new(bytes, cubes.ToArray());
    }

    private bool Tries(int house)
    {
        for (int part = 0; part < HouseMap.Parts.Length; part++) if (tried[house, part]) return true;
        return false;
    }

    /// <summary>From here on somebody tries to light a house, with whatever torches are held to it now.</summary>
    private Attempt Begins(int house)
    {
        FireCaptureResult captured = engine.Fire.CaptureBodies(fire, bodies[house]!);
        Attempt attempt = new(captured.Parts.Length == 0 ? null : captured.BytesOf(captured.Parts.Span[0]).ToArray());
        TellsChanges();
        foreach ((ulong id, int its, Vector3 at, _) in torches) if (its == house) attempt.Torches.Add((id, at, 0, null));
        return attempt;
    }

    /// <summary>
    /// What a torch lights that is still held to a house, or was until a moment ago. Whoever holds it goes away or saves, so the house burns once more in a fire of its own, from
    /// when the torch was first held to it until it is known, just as it would have here. What doesn't take doesn't burn.
    /// </summary>
    private void Takes(House house, VoxelBody body, Span<int> cubes)
    {
        if (attempts[house.Number] is not Attempt attempt) return;
        double until = 0, gone = 0;
        for (int part = 0; part < cubes.Length; part++) if (tried[house.Number, part]) until = Math.Max(until, kindled[house.Number, part]);
        Follows();
        using Fire trial = Create();
        engine.Fire.SetMatters(trial, matters);
        engine.Fire.SetWeather(trial, default, rains ? Rainfall : 0);
        // Chance goes by the body too, so it is the same one.
        engine.Fire.SetBodies(trial, body);
        if (attempt.Kept is not null) engine.Fire.RestoreBody(trial, body, attempt.Kept);
        List<(double When, ulong Id, Vector3? At)> moments = [];
        foreach ((ulong id, Vector3 at, double from, double? to) in attempt.Torches)
        {
            moments.Add((from, id, at));
            moments.Add((to ?? attempt.Gone + Burns(torches.Find(one => one.Id == id).Left), id, null));
        }
        foreach ((double when, ulong id, Vector3? at) in moments.OrderBy(static one => one.When))
        {
            Until(when);
            if (at is Vector3 here) engine.Fire.SetTorch(trial, id, here, Watts);
            else engine.Fire.RemoveTorch(trial, id);
        }
        double known = attempt.Gone + Burns(until);
        Span<bool> takes = stackalloc bool[HouseMap.Parts.Length];
        // As what burns turns black there is no flame for a moment, and then there is again.
        for (double after = 0; after <= Lingers; after += Tenth)
        {
            Until(known + after);
            foreach (FireSpot spot in engine.Fire.ReadBurning(trial).Span) if (CubeAt(house.Number, spot) is int cube) takes[HouseMap.Built[cube].Part] = true;
        }
        // It may have lit something beside what it was held to. Where the house burns anyway that would have come from the fire, and later. What something else has lit only a moment
        // ago, like a bomb, burns whatever the torch does.
        bool alone = true;
        for (int part = 0; part < cubes.Length; part++) alone &= burning[house.Number, part] == 0;
        for (int part = 0; part < cubes.Length; part++) if (tried[house.Number, part] || alone && cubes[part] == 0) cubes[part] = takes[part] ? 1 : 0;

        // How long the fire burns until a time has been counted down, as it would have been here: a step of the game at a time, by which it may be one more or less.
        double Burns(double left)
        {
            if (step <= 0) return Math.Floor(left / Tenth) * Tenth;
            double burns = 0, owes = owed;
            for (bool goes = stepping; left > 0; goes = true)
            {
                if (goes) burns += Ends(ref owes, step);
                left -= step;
            }
            return burns;
        }

        void Until(double end)
        {
            if (end - gone < 1e-6) return;
            engine.Fire.Step(trial, end - gone);
            gone = end;
        }
    }

    private VoxelBody Stands(House house, uint[] cells)
    {
        (_, int x, int z) = HouseMap.Houses[house.Number];
        VoxelBodyCell size = new(HouseMap.Wide, HouseMap.High, HouseMap.Deep);
        return engine.VoxelBodies.Create(new VoxelBodyCreateRequest(size, HouseMap.Cube, new Vector3(x, 0, z) * HouseMap.Cube, cells, new[] { new VoxelBodyRegion(default, size) }));
    }

    public void Comes(House house, IReadOnlyList<(int Part, double Much)> parts, FireKept? kept)
    {
        uint[] cells = new uint[HouseMap.Built.Length];
        bool any = false;
        for (int i = 0; i < cells.Length; i++) any |= (cells[i] = (uint)house[i]) != 0;
        if (!any) return;
        List<Vector3> flares = [];
        // What has caught since, or burns in far more places by now, is set alight beside what was kept.
        foreach ((int part, double much) in parts)
            if (kept is null || kept.Burning[part] < house.AlightAt(part, much) / 2) foreach (int cube in Alight(house, part, much, flares)) cells[cube] = house[cube] == Of.Thatch ? AlightThatch : AlightTimber;
        VoxelBody body = bodies[house.Number] = Stands(house, cells);
        engine.Fire.SetBodies(fire, body);
        if (kept is not null) engine.Fire.RestoreBody(fire, body, kept.Bytes);
        Flare(flares);
        foreach ((int part, _) in parts) kindled[house.Number, part] = held;
    }

    public void Lights(House house, int part, double much)
    {
        List<Vector3> flares = [];
        foreach (int cube in Alight(house, part, much, flares)) Changes(house.Number, cube, house[cube] == Of.Thatch ? AlightThatch : AlightTimber);
        Follows();
        Flare(flares);
        (kindled[house.Number, part], tried[house.Number, part]) = (held, false);
    }

    private void Flare(List<Vector3> flares)
    {
        if (flares.Count > 0) engine.Fire.Flare(new FireFlaresRequest(fire, flares.Select(at => new FireFlare(at, new(Flares), Joules)).ToArray()));
    }

    /// <summary>
    /// The cubes of a part that burn when it has burnt for so long: from the edge of what is black or gone, or from one place on its outside where nothing is, as far as it has come
    /// since. Inside a wall nothing burns, nor for long in what is black.
    /// </summary>
    /// <param name="flares">Gets the places at which these cubes are touched by a flame.</param>
    private static IEnumerable<int> Alight(House house, int part, double much, List<Vector3> flares)
    {
        List<int> edge = [], outside = [];
        for (int cube = 0; cube < HouseMap.Built.Length; cube++)
        {
            if (HouseMap.Built[cube].Part != part || house[cube] is Of.Nothing or Of.Char) continue;
            (int x, int y, int z) = PlaceOf(cube);
            bool open = false, burnt = false;
            Looks(x - 1, y, z);
            Looks(x + 1, y, z);
            Looks(x, y - 1, z);
            Looks(x, y + 1, z);
            Looks(x, y, z - 1);
            Looks(x, y, z + 1);
            if (!open) continue;
            outside.Add(cube);
            if (burnt) edge.Add(cube);

            void Looks(int i, int j, int k)
            {
                bool within = i is >= 0 and < HouseMap.Wide && j is >= 0 and < HouseMap.High && k is >= 0 and < HouseMap.Deep;
                Of there = within ? house[HouseMap.Index(i, j, k)] : Of.Nothing;
                open |= there == Of.Nothing;
                burnt |= there == Of.Char || there == Of.Nothing && within && HouseMap.Built[HouseMap.Index(i, j, k)].Of != Of.Nothing;
            }
        }
        if (outside.Count == 0) return [];
        if (edge.Count == 0) edge.Add(outside[(int)(Dice.Of((ulong)house.Number, (ulong)part, 77) * outside.Count)]);
        Vector3[] from = [.. edge.Select(cube => Middle(house.Number, cube))];
        int[] alight = [.. outside.OrderBy(cube => from.Min(at => Vector3.DistanceSquared(at, Middle(house.Number, cube)))).Take(Math.Max(4, house.AlightAt(part, much)))];
        int first = flares.Count;
        foreach (int cube in alight)
        {
            Vector3 at = Middle(house.Number, cube);
            if (!flares.Skip(first).Any(one => Vector3.Distance(one, at) < Flares * 1.4f)) flares.Add(at);
        }
        return alight;
    }

    public void Burning(House house, Span<int> cubes)
    {
        for (int part = 0; part < cubes.Length; part++) cubes[part] = Math.Max(burning[house.Number, part], kindled[house.Number, part] > 0 ? 1 : 0);
    }

    public void Leaves(House house)
    {
        for (int i = torches.Count - 1; i >= 0; i--) if (torches[i].House == house.Number) PutAway(i);
        for (int part = 0; part < HouseMap.Parts.Length; part++) burning[house.Number, part] = 0;
        for (int part = 0; part < HouseMap.Parts.Length; part++) (kindled[house.Number, part], most[house.Number, part], tried[house.Number, part]) = (0, null, false);
        attempts[house.Number] = null;
        edits[house.Number].Clear();
        burns[house.Number].Clear();
        if (bodies[house.Number] is not VoxelBody body) return;
        engine.Fire.SetBodies(new FireBodiesRequest(fire, default, new VoxelBodyReference[] { body }));
        body.Dispose();
        bodies[house.Number] = null;
    }

    private void PutAway(int torch)
    {
        (ulong id, int house, _, _) = torches[torch];
        engine.Fire.RemoveTorch(fire, id);
        torches.RemoveAt(torch);
        if (attempts[house] is Attempt attempt && attempt.Torches.FindIndex(one => one.Id == id) is >= 0 and var its) attempt.Torches[its] = attempt.Torches[its] with { To = attempt.Gone };
    }

    private int Whose(VoxelBodyReference body)
    {
        for (int i = 0; i < bodies.Length; i++) if (bodies[i] is VoxelBody one && (VoxelBodyReference)one == body) return i;
        return -1;
    }

    internal static (int X, int Y, int Z) PlaceOf(int cube) => (cube % HouseMap.Wide, cube / HouseMap.Wide % HouseMap.High, cube / (HouseMap.Wide * HouseMap.High));
    internal static Vector3 Middle(int house, int cube) => PlaceOf(cube) is var (x, y, z) ? HouseMap.Middle(house, x, y, z) : default;
    private static VoxelBodyCell CellOf(int cube) => PlaceOf(cube) is var (x, y, z) ? new((uint)x, (uint)y, (uint)z) : default;

    public void Dispose()
    {
        flames.Dispose();
        foreach (VoxelBody? body in bodies) body?.Dispose();
        fire.Dispose();
        nowhere.Dispose();
    }
}
