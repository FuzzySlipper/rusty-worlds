using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Settling;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using RustyWorlds.Walking;
using AllTowns = RustyWorlds.Towns.Towns;

namespace Crossroads.Towns;

/// <summary>
/// Twelve people who live in whichever town they are given, and the town as they see it. Other towns may stand beside it with nobody in them. Where each of them would be says <see cref="TownDay"/>, which place that is says the town, and here they walk there.
/// They look at the player only while they are being talked to.
/// </summary>
internal sealed class TownLife : IRosterRules, IActorMaker<object, object>, ITownRules, IUseRules, ITimeRules, IDisposable
{
    /// <summary>Everything about the town that is no part of it.</summary>
    internal const string Country = "country";

    /// <summary>How many hours pass in a second of play, and at which hour it begins.</summary>
    internal const double Pace = 30 / 3600.0, Begins = 9;

    /// <summary>How fast they walk, in metres a second, and how fast they turn: to whoever speaks to them, and back to what they were doing, in radians a second.</summary>
    private const float Walks = 1.4f, TurnsTo = 9, TurnsBack = 1.8f, TurnsHauling = 3, Near = 12;

    /// <summary>How near the player stays who is talking to somebody, in metres, and for how long that lasts at the most, in seconds.</summary>
    private const float Hears = 3.5f;
    internal const float TalkRange = Hears + 1.5f;
    private const double TalksFor = 9;

    /// <summary>For so long somebody who has set out for something lets themselves be held up, in seconds. It is longer than the guard waits for word after a bang.</summary>
    private const double HeldUpFor = 60;

    /// <summary>Whoever gets no further on their way for so long squeezes past those who stand at their places and those who get no further either, and for how long they do, in seconds. A guard at the wall of a house would hold them until noon, and two who come to a door together would tread before it.</summary>
    private const double Patience = 2, Squeezes = 3;

    /// <summary>This near to their place they step onto it, in metres, and one cell of the grid.</summary>
    private const float Last = .45f, Cell = .25f;

    /// <summary>Who draws a real body. Without them everybody is made of boxes, and where nothing is drawn they need not be there.</summary>
    internal Bodies? Bodies { get; set; }

    /// <summary>Whether they have real bodies. Without, everybody is made of boxes. Chosen on the developer menu.</summary>
    internal bool Bodied { get; set; } = true;

    /// <summary>How far somebody who sits reaches over the seat, in metres.</summary>
    private const float SitsHigh = 1;

    /// <summary>How long it takes to sit down and to get up again, and the same for one who has set out for something.</summary>
    private static readonly RustyWorlds.Settling.Passage chair = new(1.4f, 1.3f), inHaste = chair with { Out = .8f };

    /// <summary>The same for a bed. One can think better of it for as long as one hasn't let oneself down on it.</summary>
    private static readonly RustyWorlds.Settling.Passage bed = new(4, 3.9f, .3f), outOfBed = bed with { Out = 2.6f };

    /// <summary>For how long somebody speaks who answers the player: so many seconds for each letter, and no less and no more than this.</summary>
    private const double Letter = .06, SpeaksLeast = 1.5, SpeaksMost = 6;

    /// <summary>A way through the whole town, in cells looked at.</summary>
    private const uint MostVisited = 1 << 18;

    internal static readonly BodySize Person = new(.3f, 1.75f), Lying = new(.9f, .3f);
    private static readonly string[] names = ["Ada", "Bram", "Cora", "Dell", "Edda", "Finn", "Greta", "Holm", "Ines", "Joss", "Kaya", "Lorn"];

    /// <summary>The twelve who live there.</summary>
    internal static IReadOnlyList<string> Names => names;

    /// <summary>One of them, with what they are at now.</summary>
    private sealed class Villager(ActorId who, string name, int number)
    {
        internal ActorId Who => who;
        internal string Name => name;
        internal int Number => number;
        internal Being? Being { get; set; }

        /// <summary>The place they are on their way to, or on.</summary>
        internal Spot? Goal { get; set; }
        internal bool IsThere { get; set; }

        /// <summary>The chair, bench or bed at their place, once they have come there, and what one points at who means them on it.</summary>
        internal Rest? Rest { get; set; }
        internal Shape? Resting { get; set; }
        internal double TalksUntil { get; set; }

        /// <summary>The seat they are on, or about to be or getting up from, how far they have got with it, and for how long they have stood before it, turned as one sits there.</summary>
        internal Rest? Seat { get; set; }
        internal Settled Sits;
        internal float Stood { get; set; }

        /// <summary>What there is to do at their place, and how far they are with it.</summary>
        internal Station? Station { get; set; }
        internal AtWork Works;

        /// <summary>For how long they have stood at their place without going on with it, in seconds.</summary>
        internal float Stopped { get; set; }
        // The spot they work at. They may have been called to another since, and still have to get out of this one.
        internal Spot WorksAt;

        /// <summary>What they carry or are about to, from which yard, which of the crates there it is and which way it goes, and for how long they have stood where they take it up or put it down.</summary>
        internal Hauling Hauls;
        internal Yard? Yard { get; set; }
        internal (int Which, bool GoesThere) Load { get; set; }
        internal float Before { get; set; }

        /// <summary>Whether they put it down right here, because they are wanted elsewhere.</summary>
        internal bool PutsBy { get; set; }

        /// <summary>Whether they have just come to be seen, and so are where they would be without having to get there.</summary>
        internal bool Comes { get; set; }

        /// <summary>With whom they are at their place, and until when they speak to the player.</summary>
        internal string? Company { get; set; }
        internal double SpeaksUntil { get; set; }

        /// <summary>Where they sit or lie now. Whoever is talked to stays seated, and gets out of bed.</summary>
        internal Rest? RestsAt() => !IsThere ? null : Sits.Stage is Settles.In or Settles.GetsIn ? Rest : null;

        /// <summary>They are on their feet at once.</summary>
        internal void IsOnTheirFeet() => (Seat, Sits, Stood) = (null, default, 0);

        /// <summary>They are somewhere else from one moment to the next, and so neither on their seat nor at their work any more. Even where that is the place they had, they have yet to arrive there.</summary>
        internal void IsMoved()
        {
            IsOnTheirFeet();
            Rises = null;
            (IsThere, Rest, Station, Works) = (false, null, null, default);
            (Hauls, Yard, Before, PutsBy) = (default, null, 0, false);
        }
        internal WalkRoute? Route { get; set; }

        /// <summary>That they get up from the ground, or pull somebody up from it. They go nowhere until that is done.</summary>
        internal GetsUpNow? Rises { get; set; }

        /// <summary>Until when they squeeze past others on their way.</summary>
        internal double SqueezesUntil { get; set; }
    }

    /// <summary>Somebody is getting up from the ground, or pulls somebody up.</summary>
    /// <param name="Pulls">Whether they are the one who pulls.</param>
    /// <param name="Other">Who the other one is, or null for whoever gets up alone.</param>
    /// <param name="For">For how long, in seconds.</param>
    private readonly record struct GetsUpNow(bool Pulls, ActorId? Other, float For);

    /// <summary>A place where crates are carried from one side to the other, and where each of them is. The first <see cref="There"/> are on the far side.</summary>
    private sealed class Yard(string place, Spot at, Haulage what)
    {
        internal string Place => place;
        internal Spot At => at;
        internal Haulage What => what;
        internal int There { get; set; }
        internal LiesBy? By { get; set; }

        /// <summary>Where one of them lies while nobody has it.</summary>
        internal Spot Lies(int which) => By is LiesBy by && by.Which == which ? by.At : Haulage.Lies(at, which, which < There);

        /// <summary>Which one is to be carried next, and whether to the far side. One that lies about comes first.</summary>
        internal (int Which, bool GoesThere) Next(int due) => By is LiesBy by ? (by.Which, by.Which < due) : due > There ? (There, true) : (There - 1, false);

        /// <summary>Somebody has put one down: here, or where it was to go.</summary>
        internal void IsPut((int Which, bool GoesThere) load, Spot? here)
        {
            if (here is Spot spot) By = new(load.Which, spot);
            else There = load.GoesThere ? Math.Max(There, load.Which + 1) : Math.Min(There, load.Which);
        }
    }

    private Yard[] yards = [];

    /// <summary>What one of them brings another at noon, and what a shopkeeper hands a buyer across the counter in the morning.</summary>
    private readonly Bringing loaf = new(Present.Loaf);
    private readonly Bringing parcel = new(Present.Parcel, "hands a parcel across the counter", "buys a parcel at the counter", "they have it");
    internal Bringing Loaf => loaf;
    internal Bringing Parcel => parcel;

    /// <summary>When the afternoon shop-counter handoff runs, in hours of the day.</summary>
    internal const double CounterFrom = 14.25, CounterUntil = 14.55;

    // Brief over-the-counter handoff animation when the player buys from a keeper behind a counter.
    private (ActorId Keeper, float Into)? counterGive;
    private const float CounterGiveSeconds = 2.4f;

    /// <summary>Current forge heat of the smith's iron on the anvil, from 0 (cold dark iron) to 1 (glowing orange).</summary>
    private float anvilHeat;
    internal float AnvilHeat => anvilHeat;

    /// <summary>A small prop box (bean bed, chopping block, straw pile, stool, bench, bed, table, counter) that actors must not be placed atop after a time jump.</summary>
    private readonly record struct SmallProp(Vector3 Centre, Vector3 HalfSize, float Cos, float Sin, float BottomY, float TopY);
    private SmallProp[] smallProps = [];
    private (string? Town, int Ruins) smallPropsOf;

    private readonly BoxWorld world;
    private readonly WalkGround ground;
    private readonly ShutDoors shut;
    internal WalkGround Ground => ground;
    private readonly PlayTime? play;
    private readonly EntityStore store = new();
    private readonly Atlas atlas = new();
    private readonly RustyWorlds.Places.Place country;
    private readonly LaidTowns laid = new();
    private readonly AllTowns towns;
    private readonly TownDay day;
    // The twelve, and after them whoever has come from the farms.
    private readonly List<Villager> people;
    private readonly List<Walker> about = [];
    private readonly ClearSpots spots;
    private readonly Things things;
    internal Things Things => things;
    private readonly Happenings happenings = new(kept: 20);
    private readonly Dictionary<string, (LaidTown Town, BuiltTown Boxes, RustyWorlds.Places.Place Place)> standing = [];
    // The boxes of the town they live in.
    private BuiltTown? built;
    private WalkGrid? grid;
    private ulong[] grids = [];
    private Wayfinder? ways;
    private Vector3 entrance;
    // When the next part of the day begins, or null while nobody lives anywhere.
    private double? next;
    private ulong step;
    // Whether the people are to be asked anew where they would be, and whether the ground carries them.
    private bool asks, isHere;
    // Whether something solid has come up since everybody was last seen to have room.
    private bool cameUp;
    // Who was moved out of something, until the ways are known from where they came to stand.
    private readonly List<ActorId> gotOut = [];

    /// <param name="world">Where the town is built.</param>
    /// <param name="ground">What they walk on.</param>
    /// <param name="play">What time goes by in play, or none in a test.</param>
    /// <param name="closed">The ways that doors close there, as the ground knows them.</param>
    /// <param name="saved">What a save has of them, or null at the beginning. Their life goes on with <see cref="GoOn"/>, once the towns stand.</param>
    internal TownLife(BoxWorld world, WalkGround ground, PlayTime? play = null, TownSave? saved = null, GoodsSave? goods = null, ClosedWays? closed = null, IEnumerable<Timed>? extraTimed = null)
    {
        (this.world, this.ground, this.play) = (world, ground, play);
        shut = new ShutDoors(closed ??= new ClosedWays());
        store.Register(EngineComponentTypes.Transform);
        country = atlas.Outermost(Country);
        Ledger = new Ledger<object, object>(this);
        if ((saved?.Life?.People ?? saved?.Wild) is { } before) Ledger.Restore(before);
        Roster = new Roster(store, Ledger, this, saved?.Clock.Now ?? Begins);
        if (saved is not null) happenings.Restore(saved.Happened, saved.Happenings);
        Player = Ledger.Know(ActorOrigin.Named("player"));
        people = [.. names.Select((name, i) => new Villager(Ledger.Know(ActorOrigin.Named(name)), name, i))];
        spots = new ClearSpots(atlas, Roster, ground) { Accepts = (_, at) => IsReached(at) && IsClearOfSmallProps(at.Feet) };
        towns = new AllTowns(laid, this, new SpotCheck(Roster, spots, ground)) { OnFoot = Person };
        foreach (TownState town in saved?.Life?.Towns ?? [])
            foreach (BuildingChange house in town.Buildings) if (house.Kind == HouseKind.Ruin) laid.Burn(town.Name, house.Number, true);
        towns.Restore(saved?.Life?.Towns ?? []);
        day = new TownDay(() => Town);
        Answers = new TownAnswers(this, day, ground.Barriers);
        things = new Things(store, this, static what => throw new InvalidOperationException(what)) { Makes = (kind, thing) => Trade!.Gear.Makes(kind, thing) };
        Talk = new TownTalk(this, day, Answers, things);
        Feelings = new TownFeelings(this, day, Answers);
        Trade = new VillageTrade(this, day, store, things, laid.IsRuin, goods);
        Asking = new TownAsking(this);
        Folk = new TownFolk(this, Answers.Knows);
        Reasons = new Reasons(towns, day.Lines(Ledger, Answers.SetOut, Folk.Stays, (who, at) => loaf.Of(who, at) ?? parcel.Of(who, at)));
        Clock = new Clock(this, [new Due("the next part of the day", () => next, _ => BeginPart()), .. Answers.Timed, new Due("what the days bring", () => Trade.Bread.Flows.NextAt, at => Trade.Bread.Flows.SettleAt(at)), new Due("what the land brings", () => Trade.Country.NextAt, at => Trade.Country.SettleAt(at)), new Due("what burns down", () => Trade.Gear.Lights.NextAt, at => Trade.Gear.Lights.SettleAt(at, Trade.Contents)), new Due("what is promised", () => Trade.Promised.Promises.NextAt, at => Trade.Promised.Promises.SettleAt(at)), new LooksAgain("what still waits to be done", at => Trade.Bread.Flows.Look(at)), .. extraTimed ?? [], new Steady("whoever is here", stretch =>
        {
            if (stretch.Doing is null) Roster.Lived(stretch.To);
            else Roster.Pass(stretch.To);
        })], saved?.Clock ?? new ClockState(Begins)) { Pace = Pace };
        People bodies = new(Roster, Lying, NameOf);
        Doorways = new Doorways(closed, things, bodies, ground.Barriers, Country);
        Uses = new Uses(Ledger, Roster, ground.Barriers, this, things, bodies) { Ownership = Trade.Whose, Play = play };
        // The player looks about before the first step is taken.
        Roster.Send(Player, Whereabouts.At(new Spot(Country, default, 0)));
        Roster.Step(Roster.Now);
    }

    internal Ledger<object, object> Ledger { get; }
    internal Roster Roster { get; }
    internal ActorId Player { get; }
    internal Reasons Reasons { get; }

    /// <summary>What they do about something that happens.</summary>
    internal TownAnswers Answers { get; }
    internal TownTalk Talk { get; }

    /// <summary>What they feel about whoever fired, and why.</summary>
    internal TownFeelings Feelings { get; }

    /// <summary>What one can ask them and say to them.</summary>
    internal TownAsking Asking { get; }

    /// <summary>Those from the farms round about, of whom one or another comes here.</summary>
    internal TownFolk Folk { get; }

    /// <summary>The shops, and what everybody has with them.</summary>
    internal VillageTrade Trade { get; }
    internal Clock Clock { get; }
    internal Uses Uses { get; }

    /// <summary>What opens and shuts in the towns.</summary>
    internal Doorways Doorways { get; }
    internal Happenings Happened => happenings;

    /// <summary>The town they live in, as it is laid out and as it is now, or null while there is none.</summary>
    internal LaidTown? Laid { get; private set; }
    internal Town? Town => Laid is null ? null : towns[Laid.Name];

    /// <summary>The grid they walk by, or null while nobody is near enough to see them.</summary>
    internal WalkGrid? Grid => grid;

    /// <summary>Whether the player is near enough to see them, or was when the game was saved and hasn't been asked for since (<see cref="BeNear"/>).</summary>
    internal bool IsNear => grid is not null || wasNear;
    private bool wasNear;

    /// <summary>Whether they are to be seen: the player is near, and their ground is there.</summary>
    internal bool IsHere => isHere;

    /// <summary>Everybody who is in town: the twelve in the order of their names, and after them whoever has come from the farms.</summary>
    internal IReadOnlyList<ActorId> People => all ??= [.. people.Select(one => one.Who)];
    private IReadOnlyList<ActorId>? all;
    internal string NameOf(ActorId who) => who == Player ? "player" : Of(who)?.Name ?? Folk.NameOf(who) ?? Trade.Country.NameOf(who) ?? $"{who}";
    internal double Hour => Clock.Now % TownDay.Hours;
    internal static string Says(double at) => $"{(int)(at % 24):00}:{(int)(at % 1 * 60):00}";
    internal Inspector Inspector => field ??= new(Roster, Ledger, NameOf, SaysDay, () => Player, Reasons, Answers.Responses, Answers.WhatTheyKnow, Talk.Talk, Feelings.Feelings, Asking.Conversations, Folk.Rumours, towns);
    internal string SaysDay(double at) => (int)(at / TownDay.Hours) is var its && its == (int)(Clock.Now / TownDay.Hours) ? Says(at) : $"day {its + 1}, {Says(at)}";

    /// <summary>These towns stand here, and no others. Each is built at once, and those that stood here already are left as they are. They live in none of them until they are told to (<see cref="LiveIn"/>).</summary>
    internal void Stand(params IReadOnlyList<LaidTown> towns)
    {
        MoveOut();
        foreach ((string name, (LaidTown town, BuiltTown boxes, RustyWorlds.Places.Place where)) in standing.ToArray())
        {
            if (towns.Contains(town)) continue;
            boxes.Dispose();
            atlas.Remove(where);
            standing.Remove(name);
        }
        foreach (LaidTown town in towns)
        {
            if (standing.ContainsKey(town.Name)) continue;
            if (laid.Add(town)) AsLaidOut(town);
            Vector3 reach = new(town.Radius + 1, 40, town.Radius + 1);
            BuiltTown boxes = new(world, town, () => cameUp = true);
            boxes.Build(this.towns[town.Name].Plan!, number => laid.IsRuin(town.Name, number));
            standing.Add(town.Name, (town, boxes, atlas.Joined(town.Name, country, new Bounds(town.Middle - reach, town.Middle + reach))));
        }
        Trade.Stand(Standing);
    }

    /// <summary>The towns that stand here.</summary>
    internal IEnumerable<LaidTown> Standing => standing.Values.Select(one => one.Town);

    /// <summary>They move into one of the towns that stand here, out of the one they lived in. They come when the player is near.</summary>
    internal void LiveIn(string name)
    {
        Settle(name);
        BeginPart();
    }

    private void Settle(string name)
    {
        MoveOut();
        (Laid, built, _) = standing[name];
        TownPlan plan = Town!.Plan!;
        // Just inside of the first way in. Whatever can't be reached from there isn't part of the town's life.
        entrance = plan.WaysIn.Count == 0 ? Laid.Middle : plan.WaysIn[0].At.Feet + Facing.Forward(plan.WaysIn[0].At.Yaw) * 2;
        day.MoveIn([.. People.Take(names.Length)], Laid.Buildings);
        yards = [.. Laid.InTheOpen.Where(spot => Haulage.Of(spot.Name) is not null).Select(spot => new Yard(spot.Name, spot.At, Haulage.Of(spot.Name)!))];
        foreach (Yard yard in yards) yard.There = yard.What.Due(Hour);
    }

    /// <summary>They live where they did when the game was saved, and are in the middle of whatever they were at. That town has to stand here (<see cref="Stand"/>).</summary>
    internal void GoOn(TownLifeSave saved)
    {
        Settle(saved.In);
        if (saved.Folk is FolkSave folk) Folk.GoOn(folk);
        Answers.GoOn(saved.Answers);
        foreach (YardSave one in saved.Yards ?? [])
            if (Array.Find(yards, yard => yard.Place == one.Place) is Yard yard) (yard.There, yard.By) = (Math.Clamp(one.There, 0, yard.What.Many), one.By?.Which < yard.What.Many ? one.By : null);
        if (saved.Loaf is BringingSave brings) loaf.GoOn(brings, name => Named(name)?.Who);
        double now = Clock.Now;
        Reasons.Resume(Laid!.Name, People, TownDay.Began(now), (long)(now / TownDay.Hours));
        next = TownDay.At(now).Until;
        asks = true;
        (stood, wasNear) = ((now, saved.Stand), saved.IsNear);
        foreach (StandsThere one in saved.Stand) if (Named(one.Who) is Villager villager) villager.TalksUntil = one.TalksUntil;
        if (saved.Heard is var (name, words) && Named(name) is Villager said) heard = (said, words);
    }

    /// <summary>What a save needs. Nothing changes by it.</summary>
    /// <param name="stay">Whether they go on living where they do. Otherwise the save has the hour, and they begin anew there.</param>
    internal TownSave Save(bool stay = true) => new(Clock.Read(), happenings.Count, [.. happenings.Last], !stay || Laid is null ? null : new(Laid.Name, OfThem(), towns.Read(), IsNear,
        // Between loading and the first step they stand where they did.
        !isHere ? stood?.All ?? [] : [.. people.Where(one => Roster.PresenceOf(one.Who) != Presence.Away).Select(Stands)],
        heard is var (who, words) && who.TalksUntil > Clock.Played ? new(who.Name, words) : null, Answers.Save(), Folk.Save(), [.. yards.Select(yard => new YardSave(yard.Place, yard.There, yard.By))], loaf.Save(who => Of(who)?.Name ?? "")), !stay || Laid is null ? OfTheWild() : null);

    // Where the player is, the scene knows.
    private LedgerState<object, object> OfThem()
    {
        LedgerState<object, object> all = Ledger.Read();
        return all with { Entries = [.. all.Entries.Where(one => one.Id != Player)] };
    }

    /// <summary>What has become of the animals, or null when nothing has.</summary>
    private LedgerState<object, object>? OfTheWild()
    {
        LedgerState<object, object> all = Ledger.Read();
        HerdEntry[] deer = [.. all.Herds.Where(one => Countryside.IsOfDeer(one.Key))];
        return deer.Length == 0 ? null : all with { Entries = [.. all.Entries.Where(one => Countryside.IsDeer(one.Origin))], Herds = deer };
    }

    /// <summary>A piece of the country has a name of its own, so that what belongs there comes and goes with it.</summary>
    internal void Joins(string name)
    {
        if (atlas.Find(name) is null) atlas.Joined(name, country, new Bounds(new(-1e5f), new(1e5f)), comesFirst: -1);
    }

    private StandsThere Stands(Villager one) => new(one.Name, new Spot(Laid!.Name, Roster.StandingOf(one.Who).Feet, Roster.StandingOf(one.Who).Yaw), one.TalksUntil,
        one.Seat is Rest seat && (one.Sits.IsAt || one.Stood > 0) ? new(seat, one.Sits.Stage, one.Sits.Into, one.Stood) : null,
        one.Yard is Yard yard ? new(yard.Place, one.Hauls.Stage, one.Hauls.Into, one.Load.Which, one.Load.GoesThere, one.PutsBy) : null);
    private Villager? Named(string name) => people.Find(one => one.Name == name);

    // Where they stood when the game was saved. It holds until they are to be seen again, or until time has passed.
    private (double At, IReadOnlyList<StandsThere> All)? stood;

    /// <summary>This town stands here and no other, and they live in it.</summary>
    internal void MoveInto(LaidTown town)
    {
        Stand(town);
        LiveIn(town.Name);
    }

    private void MoveOut()
    {
        GoAway();
        if (Laid is not null)
        {
            Folk.MoveOut();
            Answers.MoveOut();
        }
        if (Laid is LaidTown was) towns.LetGo(was.Name);
        (Laid, built, next, stood, wasNear) = (null, null, null, null, false);
        yards = [];
        loaf.IsNew();
        parcel.IsNew();
        counterGive = null;
        anvilHeat = 0f;
        smallProps = [];
        smallPropsOf = default;
    }

    /// <summary>Nothing has burnt down, been shut or been opened in a town, and nobody has looked at its spots.</summary>
    private void AsLaidOut(LaidTown of)
    {
        Town town = towns[of.Name];
        foreach (LaidHouse house in of.Houses)
            if (laid.IsRuin(of.Name, house.Number)) town.Say(laid.Burn(of.Name, house.Number, false));
        foreach (WayIn way in of.WaysIn) town.Say(new WayInChange(way.Name));
        town.Say(new WayInChange(LaidTown.Gap));
        town.Say(new MadeAnew());
    }

    private void BeginPart()
    {
        double now = Clock.Now;
        Folk.BeginPart();
        Reasons.Begin(Laid!.Name, People, TownDay.Began(now), (long)(now / TownDay.Hours));
        next = TownDay.At(now).Until;
        asks = true;
        Answers.LookAround();
        Answers.StandAnew();
    }

    /// <summary>Somebody from the farms comes to town. Whoever can see it sees them come in by the first way in.</summary>
    internal void Comes(ActorId who, string name)
    {
        int slot = names.Length;
        while (people.Exists(one => one.Number == slot)) slot++;
        people.Add(new Villager(who, name, slot));
        all = null;
        if (Answers.IsBodily) Roster.Send(who, Whereabouts.At(WayOut));
    }

    /// <summary>They have left, and are at home again.</summary>
    internal void Goes(ActorId who)
    {
        people.RemoveAll(one => one.Who == who);
        all = null;
        Roster.Send(who, null);
        if (heard?.Who.Who == who) heard = null;
        if (Laid is not null) Reasons.Settle(Clock.Now, who);
    }

    /// <summary>Just inside of the first way in, where whoever comes from the farms is first and last to be seen.</summary>
    internal Spot WayOut => new(Laid!.Name, entrance);

    /// <summary>Whether somebody has come to the way out, and to nothing else that they have set out for.</summary>
    internal bool IsAtWayOut(ActorId who) => Of(who) is { IsThere: true, Goal: Spot goal } && Vector3.Distance(goal.Feet, WayOut.Feet) < .5f;

    /// <summary>These have another reason to be somewhere than a moment ago, and no longer stand and talk.</summary>
    internal void Settle(IEnumerable<ActorId> who)
    {
        if (Laid is null) return;
        ActorId[] these = [.. who];
        Reasons.Settle(Clock.Now, these);
        foreach (ActorId one in these) if (Of(one) is Villager villager) villager.TalksUntil = 0;
        asks = true;
    }

    /// <summary>The player is near enough to see them, or no longer. Until the grid is derived nobody comes.</summary>
    /// <param name="near">Whether they are.</param>
    /// <param name="deferred">Whether it may be derived over some updates.</param>
    internal void BeNear(bool near, bool deferred)
    {
        wasNear = false;
        if (!near) GoAway();
        else if (Laid is LaidTown town && grid is null)
        {
            // A roof alone is five boxes, and under it lie a floor or two and the ground.
            grid = world.WaysOf(2, Cell, above: 10, [built!, shut]);
            grids = [grid.Id];
            ways = new Wayfinder(ground, new WalkRules { KeepApart = new BodiesApart(about, new(), KeepsClear), Footing = new Footing(ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64), StuckAfter = (float)Patience });
            Derive(town, deferred);
        }
    }

    /// <summary>Whether they can come, or nobody is near enough to see them.</summary>
    internal bool IsReady()
    {
        if (grid is null || grid.Usable) return true;
        if (grid.Update()) TakeUp();
        return grid.Usable;
    }

    private void Derive(LaidTown town, bool deferred)
    {
        Vector3 reach = new(town.Radius + 2, 8, town.Radius + 2);
        grid!.Derive(town.Middle - reach, town.Middle + reach, deferred);
    }

    private void GoAway()
    {
        Answers.GoAway();
        isHere = false;
        if (grid is null) return;
        grid.Clear();
        gotOut.Clear();
        (grid, ways) = (null, null);
        // The player doesn't live here, and stays where they are.
        Roster.Enter(Player, Country);
        if (Laid is not null) Roster.LeaveAll(Laid.Name);
        foreach (Villager one in people)
        {
            (one.Route, one.Goal) = (null, null);
            one.IsOnTheirFeet();
        }
    }

    /// <summary>One step of the world.</summary>
    internal void Step(float seconds, Vector3 playerFeet, float playerYaw)
    {
        step++;
        if (!Clock.Step(seconds)) return;
        Doorways.Step(seconds);
        Roster.Enter(Player, PlaceAt(playerFeet));
        Roster.Walk(Player, playerFeet, playerYaw);
        if (grid is not null && Laid is not null)
        {
            if (grid.Update()) TakeUp();
            if (gotOut.Count > 0 && grid is { Usable: true, Pending: false }) SetDown();
            towns.Step();
            if (grid.Usable && !isHere) Come();
        }
        Roster.Step(Clock.Now);
        Uses.Step(seconds);
        if (isHere)
        {
            Go(seconds, playerFeet);
            Folk.Step();
        }
        Trade.Step();
        Answers.Step();
    }

    /// <summary>The ways about the town aren't what they were, so each spot is looked at again.</summary>
    private void TakeUp()
    {
        Town!.LookAgain(static _ => true);
        foreach (Villager one in people) one.Route = null;
        asks = true;
    }

    /// <summary>
    /// Whoever stands where something solid of the town has come up gets out of it: a house that stands again, a gate that shuts, a wall that is mended or a whole town.
    /// Ask before the player moves, for the Engine moves nobody who is in a wall. As long as nothing comes up this costs nothing.
    /// </summary>
    /// <returns>Whether something has come up. The player's own body is moved by whoever asks (<see cref="OutOfWalls"/>).</returns>
    internal bool MakeRoom()
    {
        if (!cameUp) return false;
        cameUp = false;
        if (!isHere) return true;
        foreach (Villager one in people)
        {
            if (Roster.PresenceOf(one.Who) == Presence.Away || OutOfWalls.For(ground, Person, Roster.StandingOf(one.Who).Feet, Laid!.Middle) is not Vector3 free) continue;
            Roster.Walk(one.Who, free, Roster.StandingOf(one.Who).Yaw);
            one.Route = null;
            one.IsMoved();
            gotOut.Add(one.Who);
        }
        return true;
    }

    /// <summary>
    /// Whoever got out of something may stand on a bed or a table now, and from there no way leads down. They are set on the nearest floor that has one, as soon as
    /// the ways are those about what came up.
    /// </summary>
    private void SetDown()
    {
        foreach (ActorId who in gotOut)
        {
            if (Roster.PresenceOf(who) == Presence.Away) continue;
            Vector3 feet = Roster.StandingOf(who).Feet;
            if (Leads(feet) || grid!.StandIn(feet, new(6, 1), at => Leads(at) && !ground.Walled(Person, feet, at)) is not Vector3 floor) continue;
            Roster.Walk(who, floor, Roster.StandingOf(who).Yaw);
        }
        gotOut.Clear();

        bool Leads(Vector3 at) => grid!.Joined(at, entrance, MostVisited);
    }

    /// <summary>They are to be seen from here on, each where they would be by now.</summary>
    private void Come()
    {
        isHere = true;
        // The first step after loading may have passed.
        IReadOnlyList<StandsThere> before = stood is var (at, all) && Clock.Now - at < Pace ? all : [];
        stood = null;
        // Whatever was to be carried while nobody looked has been.
        if (before.Count == 0)
        {
            foreach (Yard yard in yards) (yard.There, yard.By) = (yard.What.Due(Hour), null);
            loaf.Passes();
            parcel.Passes();
            counterGive = null;
            anvilHeat = TownDay.At(Clock.Now).Part == DayPart.Work ? .85f : 0f;
        }
        RefreshSmallProps();
        foreach (Villager one in people)
        {
            Ask(one);
            Spot? first = Answers.SeenFirst(one.Who);
            StandsThere? stands = before.FirstOrDefault(its => its.Who == one.Name);
            Roster.Send(one.Who, Whereabouts.At(stands?.At ?? first ?? one.Goal ?? new Spot(Laid!.Name, entrance)));
            one.IsMoved();
            one.Comes = stands is null;
            // Whoever stood at their place is at work there, if there is any. They arrive in the next step, and that says so.
            if (stands is not null && one.Goal is Spot its && IsAt(stands.At.Feet, its) && !loaf.Wants(one.Who) && !parcel.Wants(one.Who)) one.Works.Put(true);
            if (stands?.Hauls is HaulsThere hauls && Array.Find(yards, yard => yard.Place == hauls.Place) is Yard hers)
            {
                (one.Yard, one.Load, one.PutsBy) = (hers, (hauls.Which, hauls.GoesThere), hauls.PutsBy);
                one.Hauls.Put(hauls.Stage, hauls.Into);
            }
            if (stands?.Sits is not SitsThere sits) continue;
            (one.Seat, one.Stood) = (sits.On, sits.Stood);
            one.Sits.Put(sits.Stage, sits.Into);
        }
        Answers.Come(goesOn: before.Count > 0);
    }

    /// <summary>Where somebody would be now. It is asked when something has changed, and not in every step.</summary>
    private void Ask(Villager one)
    {
        one.Being = Reasons.Now(one.Who, Clock.Now);
        // Where two meet has been looked up already, and how far apart they stand matters. So it does for whoever pulls another up, if there is room for them.
        Spot? goal = one.Being?.Stay.Where?.Spot is Spot set ? loaf.Wants(one.Who) || parcel.Wants(one.Who) ? set : grid?.StandIn(set.Feet, new(2, 1), at => grid.Joined(at, entrance, MostVisited) && IsClearOfSmallProps(at)) is Vector3 free && !(Answers.StandsAtTheFeet(set) && Vector3.Distance(free, set.Feet) < Cell) ? set with { Feet = free } : set : one.Being?.Seat is null ? null : Town!.SpotOf(one.Who);
        if (goal == one.Goal) return;
        (one.Goal, one.IsThere, one.Rest, one.Company) = (goal, false, null, null);
        Talk.Stands(one.Who, there: false);
    }

    private void Go(float seconds, Vector3 playerFeet)
    {
        if (asks || Town!.Waits)
        {
            asks = false;
            foreach (Villager one in people) Ask(one);
        }
        playerAt = playerFeet;
        BringsTheLoaf(seconds, playerFeet);
        TradesAcrossCounter(seconds, playerFeet);
        StepCounterGive(seconds);
        StepAnvilHeat(seconds);
        about.Clear();
        foreach (ActorId who in Roster.Awake) about.Add(Roster.WalkerOf(who));
        foreach (Villager one in people)
        {
            if (Roster.PresenceOf(one.Who) != Presence.Awake) continue;
            Point(one);
            if (IsGettingUp(one, seconds)) continue;
            Walker walker = Roster.WalkerOf(one.Who);
            // Whose hand is out for something stands and looks there.
            if ((loaf.IsBusy(one.Who) || parcel.IsBusy(one.Who)) && one.Goal is Spot meets)
            {
                Turn(one, walker, meets.Yaw, TurnsBack * seconds);
                continue;
            }
            // Whoever goes on from a save on their seat has to be known to be there before anything is asked of the seat.
            if (one.Goal is Spot its && !one.IsThere && IsAt(walker, its)) Arrive(one);
            if (HaulsThings(one, walker, seconds, playerFeet)) continue;
            SitsOrGetsUp(one, walker, seconds);
            bool reaches = one.Works.Stage is Settles.GetsIn or Settles.GetsOut;
            DoesTheirWork(one, walker, seconds);
            // Nobody turns round in the middle of a blow, or while they take up their things or put them down, whoever may have spoken to them. They face what they reach for.
            if (reaches || one.Works.Stage is Settles.GetsIn or Settles.GetsOut)
            {
                Turn(one, walker, one.WorksAt.Yaw, TurnsBack * seconds);
                continue;
            }
            // Whoever stops with a tool in their hands takes it away from what they are at first, and turns round only then.
            one.Stopped = one.Works is { Stage: Settles.In, Pauses: true } ? one.Stopped + seconds : 0;
            if (one.Works.Stage == Settles.In && (!one.Works.Pauses || one.Station is { HasTheirHandsFull: true } && one.Stopped < Station.Reaches)) continue;
            if (one.TalksUntil > Clock.Played)
            {
                if (Vector3.Distance(playerFeet, walker.Feet) <= Hears)
                {
                    // Whoever sits looks up.
                    if (!one.Sits.IsAt) Turn(one, walker, Facing.Yaw(playerFeet - walker.Feet, walker.Yaw), TurnsTo * seconds);
                    continue;
                }
                one.TalksUntil = 0;
            }
            // Whoever has somewhere to go gets up first.
            if (one.Goal is not Spot goal || (one.Sits.IsAt || one.Works.IsAt) && !one.IsThere) continue;
            if (one.IsThere && !IsAt(walker, goal)) (one.IsThere, one.Rest, one.Company) = (false, null, null);
            Vector3 left = goal.Feet - walker.Feet;
            float far = new Vector2(left.X, left.Z).Length();
            if (one.IsThere)
            {
                Turn(one, walker, goal.Yaw, TurnsBack * seconds);
                continue;
            }
            one.Comes = false;
            GoTo(one, walker, goal, Answers.HasSetOut(one.Who) ? TownAnswers.Runs : Walks, seconds);
        }
    }

    /// <summary>Whoever lay there gets up to where their feet are. If one of those who help stands there, that one pulls them up.</summary>
    internal void GetsUp(ActorId who, IEnumerable<ActorId> helps)
    {
        if (!isHere || Of(who) is not Villager one || Roster.PresenceOf(who) != Presence.Awake) return;
        // They lay with the head where they had looked, and so they look the other way once they are up.
        Standing at = Roster.StandingOf(who);
        Spot pulls = TownAnswers.AtTheFeet(new(Laid!.Name, at.Feet, at.Yaw));
        Villager? helper = null;
        foreach (ActorId other in helps)
            if (Of(other) is Villager its && Answers.IsUp(other) && Roster.PresenceOf(other) == Presence.Awake && Roster.StandingOf(other) is var stands && Vector3.Distance(stands.Feet, pulls.Feet) < .1f && MathF.Abs(MathF.IEEERemainder(stands.Yaw - pulls.Yaw, MathF.Tau)) < .1f) helper = its;
        Roster.Walk(who, at.Feet, at.Yaw + MathF.PI);
        one.Rises = new(false, helper?.Who, 0);
        if (helper is not null) helper.Rises = new(true, who, 0);
    }

    /// <summary>One more step of getting up or of pulling somebody up, and whether they are still at it.</summary>
    private bool IsGettingUp(Villager one, float seconds)
    {
        if (one.Rises is not GetsUpNow rises) return false;
        rises = rises with { For = rises.For + seconds };
        // If one of them falls again the other lets go.
        bool goesOn = rises.For < (rises.Pulls ? Raising.Over : Raising.Up) && Answers.IsUp(one.Who) && (!rises.Pulls || Answers.IsUp(rises.Other!.Value));
        one.Rises = goesOn ? rises : null;
        return goesOn;
    }

    /// <summary>One more step on the way to a spot.</summary>
    private void GoTo(Villager one, in Walker walker, in Spot goal, float fast, float seconds)
    {
        Vector3 left = goal.Feet - walker.Feet;
        float far = new Vector2(left.X, left.Z).Length();
        if (far <= Last && !ground.Walled(Person, walker.Feet, goal.Feet))
        {
            // The last bit is no longer a matter of cells.
            Roster.Walk(one.Who, Vector3.Lerp(walker.Feet, goal.Feet, MathF.Min(1, fast * seconds / far)), walker.Yaw);
            return;
        }
        WalkStep next = ways!.Step(walker, new WalkRequest(goal.Feet, fast * seconds, seconds, grids, MostVisited, step) { Route = one.Route ??= new WalkRoute(grid!, Cell), ToSpot = true });
        if (next.Kind != WalkKind.Straight) Roster.Walk(one.Who, next.Feet, next.Yaw);
        if (next.Stuck) one.SqueezesUntil = Clock.Played + Squeezes;
    }

    /// <summary>
    /// One more step of whoever has crates to carry at their place of work, and whether it has all of them. They go for the next one when its time has come. Whoever speaks to them keeps them, but
    /// not in the middle of lifting. Whoever is wanted for something puts it down where they stand, and whoever falls lets go of it.
    /// </summary>
    private bool HaulsThings(Villager one, in Walker walker, float seconds, Vector3 playerFeet)
    {
        if (yards.Length == 0) return false;
        if (!Answers.IsUp(one.Who))
        {
            // What they had in their hands lies before them. What they had let go of lies where they put it.
            if (one.Yard is Yard its && one.Hauls.Stage is Hauls.TakesUp or Hauls.Carries or Hauls.PutsDown && (one.Hauls.Has(its.What.Load) || one.Hauls.Stage == Hauls.PutsDown))
                its.IsPut(one.Load, one.PutsBy || one.Hauls.Has(its.What.Load) ? Haulage.PutBy(new(Laid!.Name, walker.Feet, walker.Yaw)) : null);
            (one.Hauls, one.Yard, one.PutsBy) = (default, null, false);
            return false;
        }
        bool isWanted = Answers.HasSetOut(one.Who);
        Yard? yard = one.Yard;
        if (yard is null && !isWanted && one.Being?.Seat is not null && one.Goal is Spot goal)
            foreach (Yard here in yards) if (here.At == goal && Vector3.Distance(walker.Feet, goal.Feet) < Near && !IsTaken(here)) yard = here;
        if (yard is null) return false;
        int due = yard.What.Due(Hour);
        if (!one.Hauls.IsBusy) one.Load = yard.Next(due);
        bool wants = !isWanted && one.Goal == yard.At && one.Being?.Seat is not null && (due != yard.There || yard.By is not null), kept = !isWanted && one.TalksUntil > Clock.Played && Vector3.Distance(playerFeet, walker.Feet) <= Hears;
        // Whoever is there already puts it where it belongs.
        if (isWanted && one.Hauls.Stage == Hauls.Carries && !IsAt(walker, Haulage.StandsAt(Haulage.Lies(yard.At, one.Load.Which, one.Load.GoesThere)))) one.PutsBy = true;
        Spot at = one.Hauls.Stage != Hauls.Carries ? Haulage.StandsAt(yard.Lies(one.Load.Which)) : one.PutsBy ? new(Laid!.Name, walker.Feet, walker.Yaw) : Haulage.StandsAt(Haulage.Lies(yard.At, one.Load.Which, one.Load.GoesThere));
        bool isAt = IsAt(walker, at), had = one.Hauls.Has(yard.What.Load);
        one.Before = isAt && !kept && MathF.Abs(MathF.IEEERemainder(at.Yaw - walker.Yaw, MathF.Tau)) <= .05f ? one.Before + seconds : 0;
        bool isDown = one.Hauls.Step(yard.What.Load, wants, one.Before >= Haulage.Stands || one.PutsBy, kept, seconds);
        if (one.Hauls.Stage == Hauls.Nothing) one.Yard = null;
        else if (one.Yard is null)
        {
            // They are on their way again, and at their place (or tending station) no more.
            (one.Yard, one.IsThere, one.Rest, one.Company, one.Comes) = (yard, false, null, null, false);
            (one.Station, one.Works) = (null, default);
            Talk.Stands(one.Who, there: false);
        }
        // It lies where it was until they have it, and where they have put it from when they let go.
        if (!had && one.Hauls.Has(yard.What.Load) && yard.By?.Which == one.Load.Which) yard.By = null;
        if (isDown)
        {
            yard.IsPut(one.Load, one.PutsBy ? Haulage.PutBy(new(Laid!.Name, walker.Feet, walker.Yaw)) : null);
            one.PutsBy = false;
        }
        if (one.Hauls.Stage == Hauls.Nothing) return false;
        if (!one.Hauls.Walks) return true;
        if (kept) return false;
        if (isAt) Turn(one, walker, at.Yaw, TurnsHauling * seconds);
        else GoTo(one, walker, at, one.Hauls.Stage == Hauls.Carries ? Haulage.Walks : Walks, seconds);
        return true;
    }

    /// <summary>One more step of what one of them brings another. They set out when noon begins, if both are up and about, and there is room for them to meet half way.</summary>
    private void BringsTheLoaf(float seconds, Vector3 playerFeet)
    {
        if (Hour < Bringing.From && loaf.Stage != Brings.Waits) loaf.IsNew();
        if (loaf.Stage == Brings.Waits)
        {
            if (Hour is < Bringing.From or >= Bringing.Until || FindsBoth() is not var (from, to, lies, meet)) return;
            loaf.Begins(from.Who, to.Who, lies, meet);
            Settle([from.Who, to.Who]);
            return;
        }
        if (Of(loaf.Giver) is not Villager giver || Of(loaf.Taker) is not Villager taker) return;
        Villager? has = loaf.Has == giver.Who ? giver : loaf.Has == taker.Who ? taker : null;
        if (has is not null && !Answers.IsUp(has.Who)) loaf.Falls(new(Laid!.Name, Roster.StandingOf(has.Who).Feet, Roster.StandingOf(has.Who).Yaw));
        bool sits = has is { Sits.Stage: Settles.In };
        // There is nothing to fetch where the counter has burnt.
        (bool Can, bool IsThere, bool Kept) gives = About(giver, loaf.Stage == Brings.Fetches ? loaf.Lies : loaf.Meet.Giver);
        if (loaf is { Stage: Brings.Fetches, Takes: 0 } && LoafLies() is null) gives.Can = false;
        if (loaf.Step(gives, About(taker, loaf.Meet.Taker), sits, seconds)) Settle([giver.Who, taker.Who]);

        (bool, bool, bool) About(Villager one, in Spot at)
        {
            if (Roster.PresenceOf(one.Who) != Presence.Awake) return default;
            Walker walker = Roster.WalkerOf(one.Who);
            return (Answers.IsUp(one.Who) && !Answers.HasSetOut(one.Who), !one.Works.IsAt && !one.Sits.IsAt && one.Goal is Spot goal && IsAt(walker, goal) && Vector3.Distance(goal.Feet, at.Feet) < .3f && MathF.Abs(MathF.IEEERemainder(goal.Yaw - walker.Yaw, MathF.Tau)) <= .05f,
                one.TalksUntil > Clock.Played && Vector3.Distance(playerFeet, walker.Feet) <= Hears);
        }
    }

    /// <summary>Who brings whom something, from where, and where they meet, or null while that can't be. The town says whose house is a bakery and whose is a smithy.</summary>
    private (Villager From, Villager To, Spot Lies, (Spot, Spot) Meet)? FindsBoth()
    {
        if (grid is not { Usable: true } || Who("bakery") is not var (from, bakery) || Who("smithy") is not var (to, smithy)) return null;
        TownSpot? counter = laid.Spots(Laid!.Name, bakery.Number)?.FirstOrDefault(spot => spot.Name == "counter");
        if (counter is null) return null;
        Vector3 way = (smithy.Foot - bakery.Foot) with { Y = 0 };
        float yaw = Facing.Yaw(way);
        // Both have to have room, and neither may have a wall between them and the other.
        if (grid.StandIn((smithy.Foot + bakery.Foot) / 2, new(6, 1), at => MeetsAt(at) is var (one, other) && IsReached(one) && IsReached(other) && !ground.Walled(Person, one.Feet, other.Feet)) is not Vector3 middle) return null;
        return (from, to, counter.At, MeetsAt(middle));

        (Spot, Spot) MeetsAt(Vector3 middle) => loaf.What.Gift.Stand(Laid!.Name, middle, yaw);
        (Villager, LaidHouse)? Who(string kind)
        {
            foreach (LaidHouse house in Laid!.Houses)
            {
                if (house.Kind != kind || laid.IsRuin(Laid.Name, house.Number)) continue;
                foreach (Villager one in people)
                    if (day.PostOf(one.Who) == house.Number && Answers.IsUp(one.Who) && !Answers.HasSetOut(one.Who) && Roster.PresenceOf(one.Who) == Presence.Awake) return (one, house);
            }
            return null;
        }
    }

    /// <summary>Starts a brief over-the-counter handoff animation on a keeper when the player buys from them.</summary>
    internal void HandsAcrossCounter(ActorId keeper)
    {
        if (!isHere || !Answers.IsUp(keeper)) return;
        counterGive = (keeper, 0f);
    }

    /// <summary>For tests: whether <paramref name="who"/> is currently reaching across a counter to hand an item over.</summary>
    internal bool IsHandingAcrossCounter(ActorId who) =>
        counterGive is var (keeper, _) && keeper == who || parcel.IsBusy(who);

    private void StepCounterGive(float seconds)
    {
        if (counterGive is not var (keeper, into)) return;
        if (!Answers.IsUp(keeper) || Roster.PresenceOf(keeper) != Presence.Awake)
        {
            counterGive = null;
            return;
        }
        into += seconds / CounterGiveSeconds;
        counterGive = into >= 1f ? null : (keeper, into);
    }

    /// <summary>
    /// Mid-morning over-the-counter handoff in the shop: a villager walks up to the customer side of the counter,
    /// the shopkeeper behind the counter hands a wrapped parcel across the counter top, and the buyer carries it away.
    /// </summary>
    private void TradesAcrossCounter(float seconds, Vector3 playerFeet)
    {
        if (Hour < CounterFrom && parcel.Stage != Brings.Waits) parcel.IsNew();
        if (parcel.Stage == Brings.Waits)
        {
            if (Hour is < CounterFrom or >= CounterUntil || FindsShopCounterTrade() is not var (seller, buyer, sellerSpot, buyerSpot)) return;
            parcel.BeginsOverCounter(seller.Who, buyer.Who, sellerSpot, buyerSpot);
            Settle([seller.Who, buyer.Who]);
            return;
        }
        if (Of(parcel.Giver) is not Villager giver || Of(parcel.Taker) is not Villager taker) return;
        Villager? has = parcel.Has == giver.Who ? giver : parcel.Has == taker.Who ? taker : null;
        if (has is not null && !Answers.IsUp(has.Who)) parcel.Falls(new(Laid!.Name, Roster.StandingOf(has.Who).Feet, Roster.StandingOf(has.Who).Yaw));
        bool doneCarrying = parcel.Has == taker.Who && taker.IsThere && !parcel.Wants(taker.Who);
        if (parcel.Step(About(giver, parcel.Meet.Giver), About(taker, parcel.Meet.Taker), doneCarrying, seconds)) Settle([giver.Who, taker.Who]);

        (bool, bool, bool) About(Villager one, in Spot at)
        {
            if (Roster.PresenceOf(one.Who) != Presence.Awake) return default;
            Walker walker = Roster.WalkerOf(one.Who);
            return (Answers.IsUp(one.Who) && !Answers.HasSetOut(one.Who), !one.Works.IsAt && !one.Sits.IsAt && one.Goal is Spot goal && IsAt(walker, goal) && Vector3.Distance(goal.Feet, at.Feet) < .3f && MathF.Abs(MathF.IEEERemainder(goal.Yaw - walker.Yaw, MathF.Tau)) <= .05f,
                one.TalksUntil > Clock.Played && Vector3.Distance(playerFeet, walker.Feet) <= Hears);
        }
    }

    /// <summary>Finds the standing shopkeeper behind the shop counter and a villager buyer to meet on the front side of the counter.</summary>
    private (Villager Seller, Villager Buyer, Spot SellerSpot, Spot BuyerSpot)? FindsShopCounterTrade()
    {
        if (grid is not { Usable: true } || Laid is not LaidTown town) return null;
        LaidHouse? shop = null;
        foreach (LaidHouse house in town.Houses)
            if (house.Kind is "shop" or "corner shop" && !laid.IsRuin(town.Name, house.Number)) { shop = house; break; }
        if (shop is null) return null;
        TownSpot? counterSpot = laid.Spots(town.Name, shop.Number)?.FirstOrDefault(spot => spot.Name == "counter");
        if (counterSpot is null || VillageTrade.CounterOf(HouseKind.Of(shop.Kind), VillageTrade.Counter) is not Part counterPart) return null;

        Villager? seller = null;
        foreach (Villager one in people)
            if (day.PostOf(one.Who) == shop.Number && Answers.IsUp(one.Who) && !Answers.HasSetOut(one.Who) && Roster.PresenceOf(one.Who) == Presence.Awake) { seller = one; break; }
        if (seller is null) return null;

        // Pick the nearest non-hauling villager without a stationary tool station (e.g. beans 29 or barn) to walk in and buy across the counter.
        Villager? buyer = null;
        float bestDist = float.PositiveInfinity;
        foreach (Villager one in people)
        {
            if (one == seller || !Answers.IsUp(one.Who) || Answers.HasSetOut(one.Who) || Roster.PresenceOf(one.Who) != Presence.Awake || one.Yard is not null) continue;
            string? spotName = Town?.NameOf(one.Who);
            if (Haulage.Of(spotName) is not null) continue;
            bool eligible = spotName is not null && (spotName.StartsWith("beans", StringComparison.Ordinal) || spotName.StartsWith("floor", StringComparison.Ordinal));
            if (!eligible) continue;
            float d = Vector3.Distance(Roster.StandingOf(one.Who).Feet, shop.Foot);
            if (d < bestDist) (bestDist, buyer) = (d, one);
        }
        if (buyer is null) return null;

        Vector3 ahead = Facing.Forward(counterSpot.At.Yaw);
        Vector3 counterMid = shop.At(counterPart.Middle) with { Y = counterSpot.At.Feet.Y };
        float halfApart = parcel.What.Gift.Apart * .5f;
        Spot sellerAt = new(town.Name, counterMid - ahead * halfApart, counterSpot.At.Yaw);
        Spot buyerAt = new(town.Name, counterMid + ahead * halfApart, LaidTown.Turned(counterSpot.At.Yaw, 180));
        if (!IsReached(buyerAt)) return null;
        return (seller, buyer, sellerAt, buyerAt);
    }

    /// <summary>Warms the smith's iron while hammering at the anvil and cools it smoothly whenever idle, paused, or unattended.</summary>
    private void StepAnvilHeat(float seconds)
    {
        bool hammering = false;
        for (int i = 0; i < people.Count; i++)
        {
            Villager one = people[i];
            if (one.Station is { IsAnvil: true } && one.Works is { Stage: Settles.In, Pauses: false } && (Move)one.Works.Does == Move.Hammers && Roster.PresenceOf(one.Who) == Presence.Awake)
            {
                hammering = true;
                break;
            }
        }
        anvilHeat = hammering
            ? MathF.Min(1f, anvilHeat + seconds * .45f)
            : MathF.Max(0f, anvilHeat - seconds * .08f);
    }

    /// <summary>For tests: how far split the log on <paramref name="who"/>'s chopping block is (0 = whole, 1 = split halves).</summary>
    internal float ChopSplitOf(ActorId who) => Of(who) is { Station.IsChopping: true } one ? Station.ChopSplitOf(one.Works) : 0f;

    /// <summary>Rebuilds the cached list of small props in the active town when the town or its burnt houses change.</summary>
    private void RefreshSmallProps()
    {
        if (Laid is not LaidTown town) { smallProps = []; smallPropsOf = default; return; }
        int ruins = 0;
        foreach (LaidHouse house in town.Houses) if (laid.IsRuin(town.Name, house.Number)) ruins++;
        if (smallPropsOf == (town.Name, ruins)) return;
        smallPropsOf = (town.Name, ruins);

        List<SmallProp> props = [];
        foreach (LaidHouse house in town.Houses)
        {
            if (laid.IsRuin(town.Name, house.Number)) continue;
            HouseKind kind = HouseKind.Of(house.Kind);
            foreach (Part part in kind.Parts) AddIfSmallProp(house.Box(part), house.Foot.Y + HouseKind.Floor);
            foreach (Place place in kind.Places)
            {
                if (place.Rest is not { How: Posture.Sits } rest) continue;
                AddIfSmallProp(house.Box(new(rest.At - Vector3.UnitY * (HouseKind.Seat / 2), new(.42f, HouseKind.Seat, .42f), default)), house.Foot.Y + HouseKind.Floor);
            }
        }
        foreach (Box box in town.Outside)
            AddIfSmallProp(box, box.Centre.Y - box.Size.Y / 2 < town.Middle.Y - .05f ? float.PositiveInfinity : town.Middle.Y);
        smallProps = [.. props];

        void AddIfSmallProp(in Box box, float floorY)
        {
            if (box.Size.Y is < .22f or > 1.25f || box.Size.X > 3.3f || box.Size.Z > 3.3f) return;
            float bottom = box.Centre.Y - box.Size.Y * .5f, top = box.Centre.Y + box.Size.Y * .5f;
            if (bottom < floorY - .06f || top - floorY < .20f) return;
            (float sin, float cos) = MathF.SinCos(box.Turned);
            props.Add(new SmallProp(box.Centre, box.Size * .5f, cos, sin, bottom, top));
        }
    }

    /// <summary>True when <paramref name="feet"/> is not perched atop or inside a small prop (bean bed, straw pile, chopping block, stool, bench, bed, or lying crate).</summary>
    internal bool IsClearOfSmallProps(Vector3 feet)
    {
        RefreshSmallProps();
        for (int i = 0; i < smallProps.Length; i++)
        {
            SmallProp p = smallProps[i];
            float dx = feet.X - p.Centre.X, dz = feet.Z - p.Centre.Z;
            float lx = dx * p.Cos - dz * p.Sin, lz = dx * p.Sin + dz * p.Cos;
            bool overFootprint = MathF.Abs(lx) < p.HalfSize.X + .05f && MathF.Abs(lz) < p.HalfSize.Z + .05f;
            if (overFootprint && feet.Y > p.BottomY + .12f && feet.Y <= p.TopY + .25f) return false;
            bool insideFootprint = MathF.Abs(lx) < p.HalfSize.X && MathF.Abs(lz) < p.HalfSize.Z;
            if (insideFootprint && feet.Y >= p.BottomY - .15f && feet.Y <= p.TopY + .15f) return false;
        }
        for (int y = 0; y < yards.Length; y++)
        {
            Yard yard = yards[y];
            float hx = yard.What.Size.X * .5f + .10f, hz = yard.What.Size.Z * .5f + .10f;
            for (int i = 0; i < yard.What.Many; i++)
            {
                if (Lies(yard, i) is not Spot crate) continue;
                float dx = feet.X - crate.Feet.X, dz = feet.Z - crate.Feet.Z;
                if (MathF.Abs(feet.Y - crate.Feet.Y) > .6f) continue;
                (float sin, float cos) = MathF.SinCos(crate.Yaw);
                float lx = dx * cos - dz * sin, lz = dx * sin + dz * cos;
                if (MathF.Abs(lx) < hx && MathF.Abs(lz) < hz) return false;
            }
        }
        return true;
    }

    private static bool IsAt(in Walker walker, in Spot spot) => IsAt(walker.Feet, spot);
    private static bool IsAt(Vector3 feet, in Spot spot) => Vector2.Distance(new(spot.Feet.X, spot.Feet.Z), new(feet.X, feet.Z)) < .02f;

    /// <summary>Whether somebody keeps clear of another on their way. Whoever sits is on their seat, and not where their feet were before it.</summary>
    private bool KeepsClear(Walker walker, Walker of) => Of(of) is not { Sits.Stage: Settles.In } && !(Of(walker) is { } one && one.SqueezesUntil > Clock.Played && Of(of) is { } other && (other.IsThere || other.SqueezesUntil > Clock.Played));

    private Villager? Of(in Walker walker) => Of(new ActorId(walker.Id));
    private Villager? Of(ActorId who)
    {
        foreach (Villager one in people)
            if (one.Who == who) return one;
        return null;
    }

    /// <summary>One more step of sitting down, being seated or getting up. They sit down once they have stood before the seat for as long as it takes to back up to it.</summary>
    private void SitsOrGetsUp(Villager one, in Walker walker, float seconds)
    {
        if (!Answers.IsUp(one.Who))
        {
            one.IsOnTheirFeet();
            return;
        }
        // Whoever is spoken to stays on their seat, and gets out of bed.
        bool lies = (one.Seat ?? one.Rest) is { How: Posture.Lies }, wants = one.IsThere && one.Rest is not null && !(lies && one.TalksUntil > Clock.Played), hastes = Answers.HasSetOut(one.Who);
        if (one.Sits.IsAt)
        {
            one.Sits.Step(wants && one.Rest == one.Seat, true, lies ? hastes ? outOfBed : bed : hastes ? inHaste : chair, seconds);
            if (!one.Sits.IsAt) one.IsOnTheirFeet();
            return;
        }
        if (!wants || one.Goal is not Spot spot || one.TalksUntil > Clock.Played || MathF.Abs(MathF.IEEERemainder(spot.Yaw - walker.Yaw, MathF.Tau)) > .05f)
        {
            one.IsOnTheirFeet();
            return;
        }
        one.Seat = one.Rest;
        one.Stood += seconds;
        Vector3 off = (one.Rest!.Value.At - spot.Feet) with { Y = 0 };
        one.Sits.Step(true, one.Stood >= (lies ? Bodies.StandsByTheBed : off.Length() / Bodies.BacksUp), lies ? bed : chair, seconds);
    }

    /// <summary>One more step of what they do at their place. They stop for whoever speaks to them, and go on afterwards.</summary>
    private void DoesTheirWork(Villager one, in Walker walker, float seconds)
    {
        if (one.Station is not Station station) return;
        if (!Answers.IsUp(one.Who))
        {
            (one.Station, one.Works) = (null, default);
            return;
        }
        bool turned = one.Goal is Spot spot && MathF.Abs(MathF.IEEERemainder(spot.Yaw - walker.Yaw, MathF.Tau)) <= .05f, talks = one.TalksUntil > Clock.Played;
        // Whoever has turned round to somebody has to turn back before they can go on, and also before they put down what they have in their hands.
        bool isAway = station.HasTheirHandsFull && one.Works is { Stage: Settles.In, Pauses: true } && MathF.Abs(MathF.IEEERemainder(one.WorksAt.Yaw - walker.Yaw, MathF.Tau)) > .05f;
        if (isAway && !one.IsThere && !talks) Turn(one, walker, one.WorksAt.Yaw, TurnsBack * seconds);
        one.Works.Step(station.Work, one.IsThere && !loaf.Wants(one.Who) && !parcel.Wants(one.Who) || isAway, turned && !talks, talks || !turned || counterGive is { } cg && cg.Keeper == one.Who, one.Who.Value, seconds);
        if ((!one.IsThere || loaf.Wants(one.Who) || parcel.Wants(one.Who)) && !one.Works.IsAt) one.Station = null;
    }

    private void Arrive(Villager one)
    {
        (bool comes, one.Comes) = (one.Comes, false);
        one.IsThere = true;
        one.Company = Talk.CompanyOf(one.Who);
        Talk.Stands(one.Who, there: true);
        // Whoever has set out for something keeps their place in town, and isn't in it.
        one.Rest = one.Being?.Seat is null ? null : Town!.RestOf(one.Who);
        one.Station = one.Being?.Seat is null ? null : Station.Of(Town!.NameOf(one.Who));
        if (one.Station is not null && one.Goal is Spot workplace) one.WorksAt = workplace;
        if (one.Station is null || comes) one.Works.Put(comes && one.Station is not null);
        if (one.Rest is not Rest rest || one.Goal is not Spot spot) return;
        // By the directions of whoever stands at the spot, since a shape turns with them.
        (Vector3 off, Vector3 ahead) = (rest.At - spot.Feet, Facing.Forward(spot.Yaw));
        Vector3 middle = new(-Vector3.Dot(off, new(ahead.Z, 0, -ahead.X)), off.Y, -Vector3.Dot(off, ahead));
        (float across, float along, float high) = rest.How == Posture.Lies ? (.5f, 1f, .35f) : (.3f, .3f, SitsHigh);
        (float sin, float cos) = MathF.SinCos(rest.Yaw - spot.Yaw);
        Vector3 half = new(MathF.Abs(cos) * across + MathF.Abs(sin) * along, 0, MathF.Abs(sin) * across + MathF.Abs(cos) * along);
        one.Resting = new Shape(new Extent(middle - half, middle + half + Vector3.UnitY * high));
        if (!comes) return;
        one.Seat = rest;
        one.Sits.Put(Settles.In);
    }

    /// <summary>Whoever sits or lies is pointed at there, and not where their feet are.</summary>
    private void Point(Villager one)
    {
        if (!Roster.TryGet(one.Who, out Actor? actor)) return;
        Shape? now = one.RestsAt() is null ? null : one.Resting;
        actor.TryGet(out Shape? was);
        if (was == now) return;
        if (was is not null) actor.Remove<Shape>();
        if (now is not null) actor.Add(now);
    }

    private void Turn(Villager one, in Walker walker, float to, float most)
    {
        float by = MathF.IEEERemainder(to - walker.Yaw, MathF.Tau);
        if (by != 0) Roster.Walk(one.Who, walker.Feet, MathF.Abs(by) <= most ? to : LaidTown.Turned(walker.Yaw + MathF.Sign(by) * most, 0));
    }

    /// <summary>Whether one can walk to a spot from where one comes into the town. That it is so beside the spot isn't enough, for nobody would ever get to the spot itself.</summary>
    private bool IsReached(in Spot at) => grid is { Usable: true } && grid.Joined(at.Feet, entrance, MostVisited);

    // What can be done to the town.

    /// <summary>A house burns down, or is built again.</summary>
    internal void Burn(int house, bool burnt)
    {
        Town!.Say(laid.Burn(Laid!.Name, house, burnt));
        built!.House(house, burnt);
        Changed();
    }

    internal bool IsBurnt(int house) => Laid is not null && laid.IsRuin(Laid.Name, house);

    /// <summary>All gates are shut, or opened.</summary>
    internal void Shut(bool shut)
    {
        foreach (WayIn way in Laid!.WaysIn) Town!.Say(new WayInChange(way.Name) { Open = shut ? false : null });
        built!.Gates(Town!.Plan!);
        Changed();
    }

    internal bool IsShut => Town?.Plan!.WaysIn.Any(way => !way.Open) == true;

    /// <summary>A hole is made in the wall, or mended.</summary>
    /// <param name="near">Where it is made, or null to mend it.</param>
    /// <returns>False where there is no wall.</returns>
    internal bool Open(Vector3? near)
    {
        if (Laid?.GapNear(near ?? default) is not WayIn gap) return false;
        // Another one mends the first, and one that is there stays where it is.
        Town!.Say(new WayInChange(LaidTown.Gap));
        if (near is not null) Town.Say(new WayInChange(LaidTown.Gap) { At = gap.At, Width = gap.Width });
        built!.Walls(Town!.Plan!);
        Changed();
        return true;
    }

    internal bool IsOpened => Town?.Plan!.WaysIn.Any(way => way.Name == LaidTown.Gap) == true;

    private void Changed()
    {
        Reasons.SettleAll(Clock.Now);
        asks = true;
        loafLies = default;
        if (grid is not null) Derive(Laid!, deferred: play?.Waits == false);
    }

    /// <summary>It is a later hour at once, and everybody is where they would be by then.</summary>
    internal HourCame PassTo(double hour)
    {
        if (Laid is null) return HourCame.Refused("Nobody lives here.");
        double hours = ((hour - Hour) % TownDay.Hours + TownDay.Hours) % TownDay.Hours;
        if (hours > 1e-6)
        {
            Answers.GoAway();
            Clock.Begin("waits", hours);
            Clock.Pass();
        }
        Roster.Place();
        if (isHere) Come();
        Roster.Step(Clock.Now);
        return HourCame.Done;
    }

    /// <summary>What somebody says who is asked what they are doing.</summary>
    internal string Answer(ActorId who)
    {
        if (Reasons.Now(who, Clock.Now) is not Being being) return "They have nothing to do.";
        if (!Answers.IsUp(who)) return $"{NameOf(who)} lies there and doesn't answer.";
        if (being.Stay.Where is not null) return $"{NameOf(who)} {being.Stay.Does}.";
        string where = being.Seat is Seat seat && Town!.BuildingOf(seat.Building) is Building house ? house.Number == Building.OpenAir ? "out of doors" : $"at {house.Name}" : "nowhere in particular";
        string until = being.Stay.Until.At is double at ? $" until {Says(at)}" : "";
        string home = Folk.VisitorOf(who) is not null || day.HomeOf(who) is int number && Town!.BuildingOf(number)?.RoomFor(Good.Bed) > 0 ? "" : " They have no home any more.";
        return $"{NameOf(who)} {being.Stay.Does}, {where}{until}.{home}";
    }

    /// <summary>Everybody who is here, for whoever can't see them.</summary>
    internal void About(List<Thing> into, string place)
    {
        // They are kept under the town or the land about it, and whoever looks at them is somewhere on the island.
        int before = into.Count;
        things.About(into, Country);
        for (int i = before; i < into.Count; i++) into[i] = into[i] with { Place = place };
        Trade.Country.About(into, place);
        if (!isHere) return;
        foreach (Villager one in people)
            if (Roster.PresenceOf(one.Who) != Presence.Away) into.Add(new Thing(one.Name, ThingKind.Someone, Roster.StandingOf(one.Who).Feet, Person) { Place = place });
    }

    /// <summary>The hour, where everybody is and until when they talk, to the last digit.</summary>
    internal string Everything() => $"{Clock.Now:R} {Laid?.Name} {string.Join(' ', people.Select(one => Roster.PresenceOf(one.Who) == Presence.Away ? "away" : $"{Roster.StandingOf(one.Who).Feet} {Roster.StandingOf(one.Who).Yaw:R} {one.TalksUntil:R} {one.Sits.Stage} {one.Sits.Into:R} {one.Stood:R}"))} {Answers.Everything()}";

    /// <summary>Whether somebody has come to the place where they are to be.</summary>
    internal bool IsAtPlace(ActorId who) => Of(who) is { IsThere: true };

    /// <summary>How far somebody is with what they do at their place of work.</summary>
    internal AtWork WorkOf(ActorId who) => Of(who)?.Works ?? default;

    /// <summary>How far somebody is with carrying something,</summary>
    internal Hauling HaulsOf(ActorId who) => Of(who)?.Hauls ?? default;

    /// <summary>and where one of the things to carry at a place lies, or null while somebody has it.</summary>
    internal Spot? Lies(string place, int which) => Lies(yards.Single(yard => yard.Place == place), which);

    /// <summary>Whether somebody is at the crates of a place already.</summary>
    private bool IsTaken(Yard yard)
    {
        foreach (Villager one in people) if (one.Yard == yard) return true;
        return false;
    }

    private Spot? Lies(Yard yard, int which)
    {
        foreach (Villager one in people)
        {
            if (one.Yard != yard || one.Load.Which != which) continue;
            if (one.Hauls.Has(yard.What.Load)) return null;
            // From when it is let go of it lies where it was brought.
            if (one.Hauls.Stage != Hauls.PutsDown || Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Standing at = Roster.StandingOf(one.Who);
            return one.PutsBy ? Haulage.PutBy(new(Laid!.Name, at.Feet, at.Yaw)) : Haulage.Lies(yard.At, which, one.Load.GoesThere);
        }
        return yard.Lies(which);
    }

    /// <summary>The number under which somebody's body is drawn.</summary>
    internal ulong DrawnAs(ActorId who) => DrawnAs(Of(who)!);
    private static ulong DrawnAs(Villager one) => 100 + (ulong)one.Number * 5;

    /// <summary>Everybody with where they are, for the drawing from above.</summary>
    internal IEnumerable<TownMark> Marks()
    {
        if (isHere)
            foreach (Villager one in people)
                if (Roster.PresenceOf(one.Who) != Presence.Away) yield return new(one.Name, Roster.StandingOf(one.Who).Feet, "#5a2d82");
    }

    /// <summary>The chair, bench or bed that somebody is drawn on, or null. Whoever is hit there lies on the ground from that moment, also while the world waits.</summary>
    internal Rest? RestsOn(ActorId who) => Answers.IsUp(who) ? Of(who)?.RestsAt() : null;

    internal void Publish()
    {
        Trade.Draw(world, 1000);
        if (!isHere) return;
        Talk.Draw(world, 90);
        ShowManners();
        if (Bodied && Bodies is Bodies idle) ShowWhatLiesAtWork(idle);
        ShowChoppingLogs();
        ShowWhatIsToBeCarried();
        ShowTheLoaf();
        ShowTheParcel();
        foreach (Villager one in people)
        {
            if (Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Standing at = Roster.StandingOf(one.Who);
            ulong id = DrawnAs(one);
            float share = one.Number < names.Length ? one.Number / (float)names.Length : (one.Name.Length * 7 + one.Name[0] + one.Name[^1]) % 50 / 50f;
            Color coat = Color.FromSrgb(.30f + .35f * MathF.Abs(MathF.Sin(share * 7)), .28f + .30f * MathF.Abs(MathF.Sin(share * 11 + 1)), .25f + .35f * MathF.Abs(MathF.Sin(share * 5 + 2))), legs = Color.FromSrgb(.22f, .19f, .17f), skin = Color.FromSrgb(.85f, .66f, .52f);
            Rest? rests = RestsOn(one.Who);
            if (Bodied && Bodies is Bodies all)
            {
                double now = Clock.Played;
                // Whoever was hit lies with the head where they looked.
                if (!Answers.IsUp(one.Who) ? all.Show(id, one.Name, new Bedded(at.Feet, at.Yaw + MathF.PI, OnTheGround(null)) { IsGround = true }, at.Feet, now)
                    : ShowOnTheirFeetOrSeat(all, id, one, at, now)) continue;
            }
            if (rests is { How: Posture.Lies } bed)
            {
                // Under a blanket, with the head at the wall.
                Vector3 toHead = -Facing.Forward(bed.Yaw);
                world.Draw(id, new Box(bed.At + Vector3.UnitY * .14f - toHead * .25f, new(.7f, .28f, 1.35f), coat), bed.Yaw);
                world.Draw(id + 1, new Box(bed.At + Vector3.UnitY * .14f + toHead * .65f, new(.24f, .24f, .26f), skin), bed.Yaw);
                continue;
            }
            if (rests is Rest seat)
            {
                Vector3 ahead = Facing.Forward(seat.Yaw);
                float shins = seat.At.Y - at.Feet.Y;
                world.Draw(id, new Box(seat.At + Vector3.UnitY * .08f + ahead * .2f, new(.34f, .16f, .56f), legs), seat.Yaw);
                world.Draw(id + 1, new Box(seat.At + Vector3.UnitY * .4f, new(.46f, .62f, .28f), coat), seat.Yaw);
                world.Draw(id + 2, new Box(seat.At + Vector3.UnitY * .88f, new(.24f, .28f, .26f), skin), seat.Yaw);
                world.Draw(id + 3, new Box(seat.At + Vector3.UnitY * .86f + ahead * .14f, new(.06f, .07f, .06f), skin), seat.Yaw);
                world.Draw(id + 4, new Box(seat.At - Vector3.UnitY * (shins / 2) + ahead * .4f, new(.32f, shins, .16f), legs), seat.Yaw);
                continue;
            }
            Vector3 feet = at.Feet, before = Facing.Forward(at.Yaw);
            if (!Answers.IsUp(one.Who))
            {
                // Flat on their back.
                world.Draw(id, new Box(feet + Vector3.UnitY * .14f - before * .3f, new(.46f, .28f, 1.4f), coat), at.Yaw);
                world.Draw(id + 1, new Box(feet + Vector3.UnitY * .14f + before * .55f, new(.24f, .24f, .28f), skin), at.Yaw);
                continue;
            }
            world.Draw(id, new Box(feet + Vector3.UnitY * .4f, new(.34f, .8f, .24f), legs), at.Yaw);
            world.Draw(id + 1, new Box(feet + Vector3.UnitY * 1.1f, new(.46f, .62f, .28f), coat), at.Yaw);
            world.Draw(id + 2, new Box(feet + Vector3.UnitY * 1.58f, new(.24f, .28f, .26f), skin), at.Yaw);
            world.Draw(id + 3, new Box(feet + Vector3.UnitY * 1.56f + before * .14f, new(.06f, .07f, .06f), skin), at.Yaw);
        }
        // Both have to be drawn before their hands can meet.
        if (Bodied && Bodies is Bodies both)
            foreach (Villager one in people)
                if (one.Rises is { Pulls: true, Other: ActorId other } pulls && Of(other) is { Rises: { Pulls: false } } raised) both.Clasp(DrawnAs(one), DrawnAs(raised), pulls.For);
    }

    // Who does what with whom is only shown, and so it goes by what is seen.
    private readonly Manners manners = new();
    private Vector3 playerAt;

    private void ShowManners()
    {
        if (!Bodied || Bodies is null) return;
        manners.Begin();
        foreach (Villager one in people)
        {
            if (Roster.PresenceOf(one.Who) == Presence.Away || !Answers.IsUp(one.Who)) continue;
            Standing at = Roster.StandingOf(one.Who);
            manners.Sees(one.Who.Value, at.Feet, at.Yaw, one.IsThere && one.TalksUntil <= Clock.Played ? one.Company : null, Clock.Played);
        }
    }

    /// <summary>What there is to work with where nobody works. Whoever works somewhere has it.</summary>
    private void ShowWhatLiesAtWork(Bodies all)
    {
        ulong first = 1_000_000;
        foreach ((Station station, Spot at) in WorkplacesHere())
        {
            first += Station.Most;
            bool isTaken = Vector3.DistanceSquared(at.Feet, playerAt) > Seen * Seen;
            foreach (Villager one in people) isTaken |= one.Works.IsAt && Vector3.DistanceSquared(one.WorksAt.Feet, at.Feet) < .01f && Roster.PresenceOf(one.Who) != Presence.Away;
            if (!isTaken) all.Lies(first, station, at.Feet + Facing.Forward(at.Yaw) * station.Closer, at.Yaw, station.IsAnvil ? anvilHeat : 0f);
        }
    }

    // Dynamic logs on chopping blocks so each downward axe blow splits the log into two outward-leaning halves.
    private const ulong FirstChopLog = 1_300_000;

    private void ShowChoppingLogs()
    {
        ulong id = FirstChopLog;
        Span<(Box Box, Quaternion Turn)> parts = stackalloc (Box, Quaternion)[2];
        foreach ((Station station, Spot at) in WorkplacesHere())
        {
            if (!station.IsChopping) continue;
            float split = 0f;
            for (int i = 0; i < people.Count; i++)
            {
                Villager one = people[i];
                if (one.Works.IsAt && one.Station is { IsChopping: true } && Vector3.DistanceSquared(one.WorksAt.Feet, at.Feet) < .01f && Roster.PresenceOf(one.Who) != Presence.Away)
                {
                    split = Station.ChopSplitOf(one.Works);
                    break;
                }
            }
            int count = Station.WriteChopLog(at.Feet + Facing.Forward(at.Yaw) * station.Closer, at.Yaw, split, parts);
            for (int p = 0; p < count; p++) world.Draw(id++, parts[p].Box, parts[p].Turn);
            id += (ulong)(2 - count);
        }
    }

    // Nobody sees a jug from further away than this, in metres.
    private const float Seen = 40;

    // The places of work out of doors and in the houses that stand, for as long as those are the same.
    private (Station, Spot)[] workplaces = [];
    private (string? Town, int Ruins) workplacesOf;

    private (Station, Spot)[] WorkplacesHere()
    {
        LaidTown town = Laid!;
        int ruins = 0;
        foreach (LaidHouse house in town.Houses) if (laid.IsRuin(town.Name, house.Number)) ruins++;
        if (workplacesOf == (town.Name, ruins)) return workplaces;
        workplacesOf = (town.Name, ruins);
        return workplaces = [.. town.Houses.SelectMany(house => laid.Spots(town.Name, house.Number) ?? []).Concat(town.InTheOpen).Select(spot => (Station.Of(spot.Name), spot.At)).Where(one => one.Item1 is { Tools.Length: > 0 }).Select(one => (one.Item1!, one.At))];
    }

    /// <summary>The crates that lie somewhere. Whoever has one has it in their hands, and without a body before them.</summary>
    private void ShowWhatIsToBeCarried()
    {
        ulong first = 1_500_000;
        foreach (Yard yard in yards)
        {
            for (int i = 0; i < yard.What.Many; i++, first += 2)
            {
                (Spot at, float up) = Lies(yard, i) is Spot lies ? (lies, yard.What.Size.Y / 2) : default;
                if (up == 0)
                {
                    if (Bodied && Bodies is not null) continue;
                    foreach (Villager one in people)
                    {
                        if (one.Yard != yard || one.Load.Which != i) continue;
                        (Standing stands, Vector3 held) = (Roster.StandingOf(one.Who), yard.What.Held(Haulage.Along(one.Hauls), Bodily.Task.Tall));
                        (at, up) = (new(Laid!.Name, stands.Feet + Facing.Forward(stands.Yaw) * held.Z, stands.Yaw), held.Y);
                    }
                }
                for (int part = 0; part < yard.What.Parts.Length; part++)
                {
                    Box box = yard.What.Parts[part];
                    world.Draw(first + (ulong)part, box with { Centre = at.Feet + Vector3.UnitY * (box.Centre.Y + up) }, at.Yaw);
                }
            }
        }
    }

    // The number under which it is drawn.
    private const ulong AsLoaf = 1_900_000, AsParcel = 1_900_010, AsCounterGive = 1_900_020, FirstBedProp = 1_910_000;

    /// <summary>The parcel handed across the shop counter, when drawn without real bodies or dropped.</summary>
    private void ShowTheParcel()
    {
        if (parcel.Has is ActorId who)
        {
            if (Bodied && Bodies is not null || Of(who) is null) return;
            Standing at = Roster.StandingOf(who);
            world.Draw(AsParcel, parcel.What.Part with { Centre = at.Feet + Vector3.UnitY * 1.1f + Facing.Forward(at.Yaw) * .35f }, at.Yaw);
            return;
        }
        if (parcel.Fell is Spot fell)
            world.Draw(AsParcel, parcel.What.Part with { Centre = fell.Feet + Vector3.UnitY * (parcel.What.Size.Y / 2) }, fell.Yaw);
    }

    /// <summary>The loaf that is brought to somebody at noon, on the counter where it lies from the morning on, and before whoever has it if they have no body.</summary>
    private void ShowTheLoaf()
    {
        if (loaf.Has is ActorId who)
        {
            if (Bodied && Bodies is not null || Of(who) is null) return;
            Standing at = Roster.StandingOf(who);
            world.Draw(AsLoaf, loaf.What.Part with { Centre = at.Feet + Vector3.UnitY * 1.1f + Facing.Forward(at.Yaw) * .35f }, at.Yaw);
            return;
        }
        if (loaf.Fell is Spot fell)
        {
            world.Draw(AsLoaf, loaf.What.Part with { Centre = fell.Feet + Vector3.UnitY * (loaf.What.Size.Y / 2) }, fell.Yaw);
            return;
        }
        if (loaf.Stage is not (Brings.Waits or Brings.Fetches) || TownDay.At(Clock.Now).Part == DayPart.Night || Hour >= Bringing.Until && loaf.Stage == Brings.Waits || LoafLies() is not Spot lies) return;
        world.Draw(AsLoaf, loaf.What.Lies(lies.Feet, lies.Yaw), lies.Yaw);
    }

    // Where whoever takes it stands. It is asked for every picture, and only what is done to the town changes it (<see cref="Changed"/>).
    private (string? Town, Spot? At) loafLies;

    internal Spot? LoafLies()
    {
        LaidTown town = Laid!;
        if (loafLies.Town == town.Name) return loafLies.At;
        LaidHouse? bakery = town.Houses.FirstOrDefault(house => house.Kind == "bakery");
        loafLies = (town.Name, bakery is null ? null : laid.Spots(town.Name, bakery.Number)?.FirstOrDefault(spot => spot.Name == "counter")?.At);
        return loafLies.At;
    }

    private bool ShowOnTheirFeetOrSeat(Bodies all, ulong id, Villager one, in Standing at, double now)
    {
        if (loaf.By(one.Who) is Handles loafHandles)
        {
            if (loafHandles.Does is Move does ? !all.Show(id, one.Name, does, at.Feet, at.Yaw, now, null, 0, loafHandles.Into) : !ShowAsTheyAre(all, id, one, at, now)) return false;
            all.Handles(AsLoaf, id, loaf.What, loafHandles);
            return true;
        }
        if (parcel.By(one.Who) is Handles parcelHandles)
        {
            if (parcelHandles.Does is Move does ? !all.Show(id, one.Name, does, at.Feet, at.Yaw, now, null, 0, parcelHandles.Into) : !ShowAsTheyAre(all, id, one, at, now)) return false;
            all.Handles(AsParcel, id, parcel.What, parcelHandles);
            return true;
        }
        if (counterGive is var (keeper, into) && keeper == one.Who)
        {
            Vector3 feet = one.Station is Station st ? st.Feet(one.Works, at.Feet, one.WorksAt.Yaw) : at.Feet;
            float yaw = one.Station is not null ? one.WorksAt.Yaw : at.Yaw;
            if (!all.Show(id, one.Name, Move.Gives, feet, yaw, now, null, 0, into)) return false;
            all.Handles(AsCounterGive, id, Present.Parcel, new Handles(Move.Gives, into, Has: into < .55f));
            return true;
        }
        return ShowAsTheyAre(all, id, one, at, now);
    }

    private bool ShowAsTheyAre(Bodies all, ulong id, Villager one, in Standing at, double now)
    {
        bool talks = one.TalksUntil > now;
        (Move does, float? looks) = manners.Of(one.Who.Value, !talks ? WithPlayer.Nothing : one.SpeaksUntil > now ? WithPlayer.Speaks : WithPlayer.Listens, now);
        if (!Shows(all, id, one, at, now, talks, does, looks)) return false;
        if (Answers.Flees(one.Who)) all.Flees(id);
        // Their hands may be at a crate or at their work meanwhile.
        if (does == Move.Talk) all.Speaks(id);
        return true;
    }

    /// <summary>How far somebody has got up who lay on the ground, or that they lie there.</summary>
    private static Settled OnTheGround(float? rises)
    {
        Settled lies = default;
        lies.Put(rises is null ? Settles.In : Settles.GetsOut, (rises ?? 0) / Raising.Up);
        return lies;
    }

    private bool Shows(Bodies all, ulong id, Villager one, in Standing at, double now, bool talks, Move does, float? looks)
    {
        if (one.Rises is GetsUpNow rises)
            return rises.Pulls ? all.Show(id, one.Name, Move.PullsUp, at.Feet, at.Yaw, now, null, 0, rises.For / Raising.Over)
                : all.Show(id, one.Name, new Bedded(at.Feet, at.Yaw, OnTheGround(rises.For)) { IsGround = true }, at.Feet, now);
        if (one.Station is Station station && one.Works.IsAt)
        {
            (Move Does, float Into)? shows = station.Shows(one.Works);
            if (!all.Show(id, one.Name, shows?.Does ?? does, station.Feet(one.Works, at.Feet, one.WorksAt.Yaw), at.Yaw, now, shows is null ? looks : null, 0, shows?.Into)) return false;
            all.Works(20_000 + id * 2 * Station.Most, id, station, one.Works, one.WorksAt.Feet + Facing.Forward(one.WorksAt.Yaw) * station.Closer, one.WorksAt.Yaw, station.IsAnvil ? anvilHeat : 1f);
            return true;
        }
        if (one.Yard is Yard yard)
        {
            bool lifts = !one.Hauls.Walks;
            Spot to = one.Hauls.Stage == Hauls.Carries ? Haulage.Lies(yard.At, one.Load.Which, one.Load.GoesThere) : yard.Lies(one.Load.Which);
            float far = lifts || talks || one.PutsBy ? 0 : Vector3.Distance(Haulage.StandsAt(to).Feet, at.Feet);
            if (!all.Show(id, one.Name, lifts ? Move.Lifts : does, at.Feet, at.Yaw, now, lifts ? null : looks, far, lifts ? Haulage.Along(one.Hauls) : null)) return false;
            all.Hauls(40_000 + id, id, yard.What, one.Hauls);
            return true;
        }
        if (one.Seat is not Rest seat) return all.Show(id, one.Name, does, at.Feet, at.Yaw, now, looks, one.IsThere ? 0 : talks || one.Goal is not Spot goal ? null : Vector2.Distance(new(goal.Feet.X, goal.Feet.Z), new(at.Feet.X, at.Feet.Z)));
        if (seat.How == Posture.Lies)
        {
            bool shown = all.Show(id, one.Name, new Bedded(seat.At, seat.Yaw, one.Sits), at.Feet, now);
            if (shown) DrawBedBlanketAndBoots(one.Number, seat, one.Sits, at.Feet);
            return shown;
        }
        if (talks) looks = Facing.Yaw(playerAt - seat.At, seat.Yaw);
        return all.Show(id, one.Name, new Seated(seat.At, seat.Yaw, one.Sits), at.Feet, now, looks, does is Move.Idle ? Move.Sit : does);
    }

    private static readonly Color[] BlanketColors =
    [
        Color.FromSrgb(.30f, .40f, .52f),
        Color.FromSrgb(.56f, .28f, .25f),
        Color.FromSrgb(.34f, .46f, .33f),
        Color.FromSrgb(.58f, .46f, .28f),
    ];
    private static readonly Color PillowLinen = Color.FromSrgb(.88f, .85f, .78f), CuffLinen = Color.FromSrgb(.84f, .80f, .72f), BootLeather = Color.FromSrgb(.26f, .17f, .11f);

    /// <summary>
    /// Draws a lightweight draped bed blanket (covering legs and feet cleanly without duplicating merged body GLBs),
    /// pillow, and neatly set bedside boots on the entry side of the bed while a villager sleeps. Allocates 0 bytes.
    /// </summary>
    private void DrawBedBlanketAndBoots(int number, in Rest bed, in Settled sits, Vector3 entryFeet)
    {
        ulong propId = FirstBedProp + (ulong)number * 16;
        Vector3 toFoot = Facing.Forward(bed.Yaw);
        Vector3 right = new(-toFoot.Z, 0, toFoot.X);
        Color wool = BlanketColors[Math.Abs(number) % BlanketColors.Length];

        // Pillow at the head of the bed.
        world.Draw(propId++, new Box(bed.At - toFoot * .74f + Vector3.UnitY * .045f, new(.64f, .09f, .34f), PillowLinen), bed.Yaw);

        float cover = sits.Stage switch
        {
            Settles.In => 1f,
            Settles.GetsIn => SmoothStep((sits.Into - .78f) / .20f),
            Settles.GetsOut => 1f - SmoothStep((sits.Into - .02f) / .20f),
            _ => 0f,
        };

        if (cover <= .01f)
        {
            // Folded blanket resting neatly at the foot of the bed while getting in/out.
            world.Draw(propId++, new Box(bed.At + toFoot * .76f + Vector3.UnitY * .05f, new(1.03f, .10f, .42f), wool), bed.Yaw);
            return;
        }

        // Draped wool blanket rising from folded at the foot to full chest-to-foot coverage (clearing knees/feet at Top + 0.28 m).
        float headEdge = float.Lerp(.55f, -.16f, cover);
        const float footEdge = .97f;
        float length = footEdge - headEdge;
        float midAlong = (headEdge + footEdge) * .5f;
        float quiltTop = bed.At.Y + float.Lerp(.10f, .30f, cover);
        const float quiltThick = .055f;
        float bedFloor = entryFeet.Y;
        float skirtLow = bed.At.Y - .14f; // hangs 14 cm down the side of the mattress, 2.5 cm outside (zero z-fighting)
        float skirtHeight = MathF.Max(.06f, quiltTop - skirtLow);
        float skirtMidY = (quiltTop + skirtLow) * .5f;

        // Top quilt panel
        world.Draw(propId++, new Box(bed.At + toFoot * midAlong + Vector3.UnitY * (quiltTop - bed.At.Y - quiltThick * .5f), new(1.05f, quiltThick, length), wool), bed.Yaw);
        // Folded linen turn-down cuff at chest edge
        world.Draw(propId++, new Box(bed.At + toFoot * (headEdge + .07f) + Vector3.UnitY * (quiltTop - bed.At.Y - .015f), new(1.06f, .065f, .15f), CuffLinen), bed.Yaw);
        // Left & right side drapes + foot drape (tucking sleeper's legs and shoes completely out of sight with zero clipping)
        world.Draw(propId++, new Box(bed.At + toFoot * midAlong - right * .525f + Vector3.UnitY * (skirtMidY - bed.At.Y), new(.035f, skirtHeight, length), wool), bed.Yaw);
        world.Draw(propId++, new Box(bed.At + toFoot * midAlong + right * .525f + Vector3.UnitY * (skirtMidY - bed.At.Y), new(.035f, skirtHeight, length), wool), bed.Yaw);
        world.Draw(propId++, new Box(bed.At + toFoot * (footEdge + .015f) + Vector3.UnitY * (skirtMidY - bed.At.Y), new(1.07f, skirtHeight, .035f), wool), bed.Yaw);

        // Pair of bedside boots set neatly on the floor on the side the sleeper stepped in from.
        float sideSign = Vector3.Dot(entryFeet - bed.At, right) >= 0 ? 1f : -1f;
        Vector3 bootsBase = (bed.At + right * (sideSign * .72f) + toFoot * .22f) with { Y = bedFloor };
        float bootYaw = bed.Yaw + sideSign * MathF.PI * .5f;
        for (int b = -1; b <= 1; b += 2)
        {
            Vector3 at = bootsBase + toFoot * (b * .085f);
            world.Draw(propId++, new Box(at + Vector3.UnitY * .04f, new(.095f, .08f, .24f), BootLeather), bootYaw);
            world.Draw(propId++, new Box(at - Facing.Forward(bootYaw) * .055f + Vector3.UnitY * .115f, new(.09f, .11f, .10f), BootLeather), bootYaw);
        }

        static float SmoothStep(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
    }

    internal string PlaceAt(Vector3 feet) => Laid is LaidTown town && Vector2.Distance(new(feet.X, feet.Z), new(town.Middle.X, town.Middle.Z)) <= town.Radius ? town.Name : Country;

    // What a roster asks.
    public Ground GroundAt(in Spot spot) => spot.Place == Country || spot.Place == Trade.Country.Place || isHere && spot.Place == Laid?.Name ? RustyWorlds.Actors.Ground.Ready : RustyWorlds.Actors.Ground.Elsewhere;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => who == Player || Trade.Country.IsDeer(who) ? near : spots.Near(who, near, body);
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public bool Together(string place, string other) => atlas.Together(place, other);
    public bool Within(string place, string around) => atlas.Within(place, around);
    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes)
    {
        if (Countryside.IsDeer(origin))
        {
            actor.Add(new Body(Countryside.Body));
            Answers.Give(who, actor);
            Trade.Give(who, actor);
            return;
        }
        actor.Add(new Body(who == Player ? new BodySize(new PlayerTuning().Radius, new PlayerTuning().Height) : Person));
        if (who != Player)
        {
            actor.Give(Asking.With(who, Talks));
            Answers.Give(who, actor);
        }
        Trade.Give(who, actor);
    }

    public void Unmake(ActorId who, Actor actor) => Trade.PutAway(who, actor);

    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;

    /// <summary>What somebody has just answered the player, for as long as they talk.</summary>
    internal string? Heard => heard is var (one, words) && one.TalksUntil > Clock.Played ? words : shown.Until > Clock.Played ? shown.Words : null;
    private (double Until, string Words) shown;

    /// <summary>The player reads something, and has it before them for a while.</summary>
    internal void Shows(string words) => shown = (Clock.Played + TalksFor, words);

    /// <summary>The player reads the notice at the well, which also enters what happened so the lower-left text panel keeps it.</summary>
    internal void ReadsNotice(string words)
    {
        Shows(words);
        happenings.Add(new Happening(0, Clock.Now, "talk") { Who = TownTalk.Notice, Why = words });
    }

    /// <summary>Whether the player stands in the way of somebody who has set out for something.</summary>
    internal bool IsHeldUp(ActorId who) => Of(who) is Villager one && one.TalksUntil > Clock.Played && IsOnTheWay(one);

    /// <summary>Whether somebody is on the way to what they have set out for.</summary>
    internal bool IsRunning(ActorId who) => Of(who) is Villager one && IsOnTheWay(one);
    private bool IsOnTheWay(Villager one) => !one.IsThere && Answers.IsUp(one.Who) && Answers.HasSetOut(one.Who);
    private (Villager Who, string Words)? heard;

    /// <summary>Told when the player begins talking to someone upright so the window can show their conversation topics.</summary>
    internal Func<string, bool>? OpenTalk { get; set; }

    private string? Talks(ActorId who)
    {
        Villager one = Of(who)!;
        if (IsHeldUp(who))
        {
            // Whoever is talked to a second time is let go.
            one.TalksUntil = 0;
            heard = null;
            happenings.Add(new Happening(0, Clock.Now, "talk") { Who = one.Name, Why = $"You step aside, and {one.Name} runs on." });
            return null;
        }
        bool stops = IsOnTheWay(one);
        one.TalksUntil = Clock.Played + (stops ? HeldUpFor : TalksFor);
        string? turnsAway = stops ? null : Feelings.TurnsAway(who);
        Says(one, stops ? $"{one.Name} stops, and wants to get past you. \"Let me by!\"" : turnsAway ?? $"{Answer(who)} {Talk.Says(who)}".TrimEnd() + Feelings.Shrinks(who));
        if (!stops && Answers.IsUp(who)) OpenTalk?.Invoke(one.Name);
        return null;
    }

    /// <summary>Somebody turns to the player, and this comes of it.</summary>
    internal void Says(ActorId who, string words)
    {
        Villager one = Of(who)!;
        one.TalksUntil = Math.Max(one.TalksUntil, Clock.Played + TalksFor);
        Says(one, words);
    }

    private void Says(Villager one, string words)
    {
        one.SpeaksUntil = Clock.Played + Math.Clamp(words.Length * Letter, SpeaksLeast, SpeaksMost);
        heard = (one, words);
        happenings.Add(new Happening(0, Clock.Now, "talk") { Who = one.Name, Why = words });
    }

    // What a town tells.
    void ITownRules.Moved(ActorId who, Town town, Seat? was, Seat? now) => asks = true;
    void ITownRules.Shared(Town town) => asks = true;
    void IUseRules.Told(in Used used) => Trade.Told(used);
    void IUseRules.Warn(string what) => throw new InvalidOperationException(what);
    string? ITimeRules.HeldBy => play?.HeldBy;

    public void Dispose()
    {
        grid?.Clear();
        foreach ((_, BuiltTown boxes, _) in standing.Values) boxes.Dispose();
    }
}
