using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Interaction;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Trade;

/// <summary>Where on an island something is to be had from the land.</summary>
/// <param name="Name">What the place is called. No other island has the same.</param>
/// <param name="Bushes">Where the bushes with berries stand.</param>
/// <param name="Pasture">Where the deer graze.</param>
/// <param name="Chest">The chest in the shelter, as it stands there.</param>
/// <param name="Stands">Where on the ground an animal stands by this spot, or null where it can't: in water, on a steep slope, at a trunk or among houses.</param>
internal sealed record CountryPlaces(string Name, IReadOnlyList<Vector3> Bushes, Vector3 Pasture, Box Chest, Func<Vector3, Vector3?> Stands);

/// <summary>What a save has of it. What became of the deer is in the town's own ledger, along with how many there are.</summary>
/// <param name="Picked">Which bushes haven't grown back yet.</param>
/// <param name="Deer">Where the deer were that weren't where they usually graze.</param>
internal sealed record CountrySave(IReadOnlyList<Picked> Picked, IReadOnlyList<Strayed> Deer);

/// <summary>A deer somewhere else than usual, or one that is afraid: until when, and of what was where.</summary>
internal sealed record Strayed(string Herd, ulong Number, Vector3 Feet, float Yaw, double CalmAt, Vector3 From);

/// <summary>
/// What the land gives: berries that grow back, deer whose meat and hide lie there with them, and what somebody has left in the chest
/// of the shelter. It is told where all that is and never asks which island it is on.
/// </summary>
internal sealed class Countryside
{
    internal const string Bush = "bush", Chest = "chest", Deer = "deer";

    /// <summary>How many deer there are, how long it is until one is born for one that was shot, and how long a body lies there, in hours.</summary>
    internal const int Herd = 4;
    internal const double Recovers = 5 * TownDay.Hours, Lies = 3 * TownDay.Hours;

    /// <summary>How far one can shoot, how near one may come before they run, and how near on tiptoe, in metres.</summary>
    internal const float Range = 38, Shy = 22, ShyOfQuiet = 10;

    /// <summary>So near they see the player at all, so far they hear a shot, and so far they run from what has frightened them.</summary>
    private const float Near = 120, Hears = 150, Runs = 60;
    private const float Fast = 7.5f, Slow = 1.1f;

    /// <summary>How long they are afraid, and how often they look where they are going, in seconds.</summary>
    private const double Afraid = 9, Looks = .2;

    internal static readonly BodySize Body = new(.4f, 1.4f);

    /// <summary>What a bush has on it: all of it is back a week after it was picked.</summary>
    internal static readonly Crop Berries = new(TradeGoods.Berries.Id, 6, 28);

    /// <summary>What a deer yields, and what somebody may have left in the chest.</summary>
    internal static readonly Chances Yields = new(new(TradeGoods.Meat.Id, 1, 3, 5), new(TradeGoods.Hide.Id), new(TradeGoods.Antlers.Id, .4)),
        Left = new(new(TradeGoods.Copper.Id, .8, 2, 9), new(TradeGoods.Silver.Id, .15), new(Containers.Goods.Torch.Id, .7, 1, 3), new(Containers.Goods.Apple.Id, .5, 1, 4), new(TradeGoods.Hide.Id, .25), new(TradeGoods.Knife.Id, .1));

    private static readonly Verb Look = new("search", "Looks what is there, or who has what."), Picks = new("pick", "Picks what grows there, as much of it as you can carry.");
    private static readonly Use InChest = new(Look, "Look into the chest"), Empty = new(Look, "Look into the chest (empty)"), OnBody = new(Look, "See what it yields"), Bare = new(Look, "See what it yields (nothing left)"), Pick = new(Picks, "Pick berries");

    /// <summary>One of the deer, as it goes about here.</summary>
    private sealed class Animal(ActorId who, ulong number, Vector3 grazes)
    {
        internal ActorId Who => who;
        internal ulong Number => number;

        /// <summary>Where it stands when nothing has frightened it.</summary>
        internal Vector3 Grazes => grazes;
        internal double CalmAt, LooksAt;
        internal Vector3 From, Way;
    }

    private readonly VillageTrade trade;
    private readonly TownLife life;
    private readonly Things things;
    private readonly Growing growing;
    private readonly List<Animal> deer = [];
    private readonly List<Strayed> strayed = [];
    // When each body that lies here was shot.
    private readonly List<(ActorId Who, double Since)> bodies = [];
    private readonly Dictionary<ActorId, string> names = [];
    private Herd? herd;

    internal Countryside(VillageTrade trade, TownLife life, Things things, CountrySave? saved)
    {
        (this.trade, this.life, this.things) = (trade, life, things);
        growing = new Growing(trade.Contents, what => what.StartsWith(Bush, StringComparison.Ordinal) ? Berries : null) { Given = trade.Goods.Fresh };
        if (saved is null) return;
        growing.Restore(saved.Picked);
        strayed.AddRange(saved.Deer);
    }

    /// <summary>Where all of it is, or null while there is none.</summary>
    internal CountryPlaces? Places { get; private set; }

    /// <summary>The place that the deer and the things here belong to.</summary>
    internal string? Place => Places?.Name;

    internal Growing Growing => growing;
    internal IEnumerable<string> Bushes => Places is null ? [] : Enumerable.Range(1, Places.Bushes.Count).Select(number => BushOf(Places, number));
    internal static string BushOf(CountryPlaces at, int number) => $"{Bush}.{at.Name}/{number}";
    internal static string ChestOf(CountryPlaces at) => $"{Chest}.{at.Name}/{Chest}";

    /// <summary>Whether a thing is one of the land's, on whichever island.</summary>
    internal static bool Has(string thing) => thing.StartsWith($"{Chest}.", StringComparison.Ordinal);

    /// <summary>The deer that are alive.</summary>
    internal IEnumerable<ActorId> Alive => deer.Select(one => one.Who);

    /// <summary>The bodies that lie here.</summary>
    internal IEnumerable<ActorId> Dead => bodies.Select(one => one.Who);

    internal CountrySave Save()
    {
        List<Strayed> all = [.. strayed];
        foreach (Animal one in deer)
            if (life.Roster.PresenceOf(one.Who) != Presence.Away && life.Roster.StandingOf(one.Who) is var at && (at.Feet != one.Grazes || one.CalmAt > life.Clock.Now))
                all.Add(new(herd!.Key, one.Number, at.Feet, at.Yaw, one.CalmAt, one.From));
        return new(growing.Read(), all);
    }

    /// <summary>All of it to the last digit.</summary>
    internal string Everything() => $"{string.Join(' ', growing.Read())} {string.Join(' ', deer.Select(one => life.Roster.PresenceOf(one.Who) == Presence.Away ? "away" : $"{life.Roster.StandingOf(one.Who).Feet} {one.CalmAt:R}"))} {string.Join(' ', bodies)}";

    // Which island it is.

    /// <summary>This is the land about the player now, or none is.</summary>
    internal void Stand(CountryPlaces? now)
    {
        if (Places is CountryPlaces was)
        {
            strayed.AddRange(Save().Deer.Except(strayed));
            things.LeaveAll(was.Name);
            life.Roster.LeaveAll(was.Name);
            deer.Clear();
            bodies.Clear();
            herd = null;
        }
        Places = now;
        if (now is null) return;
        life.Joins(now.Name);
        herd = life.Ledger.KnowHerd($"{Deer}.{now.Name}", Herd);
        foreach (var entry in life.Ledger.Read().Entries)
            if (entry.Fate == Fate.Dead && entry.Origin.Kind == OriginKind.Born && entry.Origin.Name == herd.Key) bodies.Add((entry.Id, entry.FateSince));
        // While nobody was on this island its days went by as well.
        while (NextAt is double at && at <= life.Clock.Now) SettleAt(at);
        Graze();
        for (int i = 0; i < now.Bushes.Count; i++)
        {
            string bush = BushOf(now, i + 1);
            things.Add(bush, new Spot(now.Name, now.Bushes[i], 0), new Shape(new Extent(new(-.8f, 0, -.8f), new(.8f, 1.3f, .8f))), thing => thing.Give(new OneUse(Pick, asking => Picked(asking, bush)) { WhyNot = () => WhyNoBerries(bush) }).Give(new Called(Sort: Bush)));
        }
        Vector3 half = now.Chest.Size / 2 + new Vector3(.04f);
        string chest = ChestOf(now);
        things.Add(chest, new Spot(now.Name, now.Chest.Centre, 0), new Shape(new Extent(-half, half)), thing => thing.Give(new HoldsThings(trade.Contents)
        {
            Look = InChest, LookEmpty = Empty,
            Fills = filling => { foreach ((ItemDefinitionId item, ulong many) in Left.Of(chest)) trade.Goods.Put(filling.Edit, filling.Container, TradeGoods.Of(item), many); },
        }).Give(new Called(Sort: Chest)));
    }

    /// <summary>Whoever is alive grazes here, and whoever was elsewhere when it was saved is there again.</summary>
    private void Graze()
    {
        CountryPlaces at = Places!;
        foreach (ActorOrigin one in herd!.Members)
        {
            ActorId who = life.Ledger.Know(one);
            if (deer.Exists(its => its.Who == who)) continue;
            Animal animal = new(who, one.Seed, Usual(one.Seed));
            deer.Add(animal);
            Strayed? was = strayed.Find(its => its.Herd == herd.Key && its.Number == one.Seed);
            if (was is not null) strayed.Remove(was);
            // Whoever is no longer afraid has gone back by now.
            bool isThere = was is not null && life.Clock.Now - was.CalmAt < 1;
            if (isThere) (animal.CalmAt, animal.From) = (was!.CalmAt, was.From);
            life.Roster.Belong(at.Name, [new Placing(one, isThere ? new Spot(at.Name, was!.Feet, was.Yaw) : new Spot(at.Name, animal.Grazes, one.Seed * 1.7f))]);
        }
        // And whatever lies here.
        life.Roster.Belong(at.Name, []);
    }

    /// <summary>Where one of them grazes when nothing has frightened it.</summary>
    private Vector3 Usual(ulong number)
    {
        (float sin, float cos) = MathF.SinCos(number * 2.4f);
        Vector3 spot = Places!.Pasture + new Vector3(sin, 0, cos) * (2.5f + number % 3 * 2);
        return Places.Stands(spot) ?? Places.Pasture;
    }

    // What the days bring.

    /// <summary>When the next is born, or the next body is gone, or null when neither is to be expected.</summary>
    internal double? NextAt
    {
        get
        {
            if (herd is null) return null;
            double? next = herd.Lost > 0 && herd.Since is double since ? since + Recovers : null;
            foreach ((_, double shot) in bodies) if (!(next <= shot + Lies)) next = shot + Lies;
            return next;
        }
    }

    /// <summary>Does what is to be done at that moment.</summary>
    internal void SettleAt(double at)
    {
        for (int i = bodies.Count - 1; i >= 0; i--)
            if (bodies[i].Since + Lies <= at) Clear(bodies[i].Who);
        if (herd is { Lost: > 0, Since: double since } && since + Recovers <= at)
        {
            herd.Bear(since + Recovers);
            if (deer.Count > 0 || Places is not null) Graze();
        }
    }

    /// <summary>A body is gone, with whatever was still on it. That leaves the world with it.</summary>
    private void Clear(ActorId who)
    {
        bodies.RemoveAll(one => one.Who == who);
        trade.Contents.Do(new Deal(new Goes(who, Party.Nobody, Portion.Everything)), out _);
        life.Roster.ClearBody(who);
        trade.Forget(who);
    }

    // The deer.

    /// <summary>Whether somebody is one of the deer, on whichever island.</summary>
    internal bool IsDeer(ActorId who) => life.Ledger.Knows(who) && IsDeer(life.Ledger.OriginOf(who));

    /// <summary>The people from the farms are born into a herd as well, but into another.</summary>
    internal static bool IsDeer(in ActorOrigin origin) => origin.Kind == OriginKind.Born && IsOfDeer(origin.Name);
    internal static bool IsOfDeer(string herd) => herd.StartsWith($"{Deer}.", StringComparison.Ordinal);

    internal string? NameOf(ActorId who)
    {
        if (names.TryGetValue(who, out string? name)) return name;
        if (!IsDeer(who)) return null;
        ActorOrigin origin = life.Ledger.OriginOf(who);
        return names[who] = $"{origin.Name}/{origin.Seed + 1}";
    }

    /// <summary>A shot has killed one. What it yields lies there with it from that moment, and goes by which one it was.</summary>
    internal void Died(ActorId who)
    {
        deer.RemoveAll(one => one.Who == who);
        bodies.Add((who, life.Ledger.FateSince(who)));
        trade.Contents.Do(new Deal([.. Yields.Of(NameOf(who)!).Select(one => new Goes(Party.Nobody, who, one.Item, one.Many) { Given = trade.Goods.Fresh(one.Item) })]), out _);
    }

    /// <summary>The player shoots, at one of them or straight ahead.</summary>
    /// <param name="eyes">From where.</param>
    /// <param name="forward">Which way, if no one is meant.</param>
    /// <param name="meant">Whom they mean, by what it is called, or null for whoever is in the way.</param>
    /// <param name="barriers">What stands in the way.</param>
    internal void Shoot(Vector3 eyes, Vector3 forward, string? meant, Barriers barriers)
    {
        ActorId? hit = null;
        float nearest = Range;
        foreach (Animal one in deer)
        {
            if (life.Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Vector3 middle = MiddleOf(one), to = middle - eyes;
            float far = to.Length();
            if (far > nearest || (meant is null ? Vector3.Cross(to, Vector3.Normalize(forward)).Length() > .5f || Vector3.Dot(to, forward) <= 0 : NameOf(one.Who) != meant) || Hidden(barriers, eyes, middle)) continue;
            (hit, nearest) = (one.Who, far);
        }
        if (hit is ActorId down) life.Answers.Harm.Hurt(down, Blow.Everything("a shot", life.Player));
        foreach (Animal one in deer)
            if (life.Roster.PresenceOf(one.Who) != Presence.Away && Vector3.Distance(life.Roster.StandingOf(one.Who).Feet, eyes) < Hears) Frighten(one, eyes);
        trade.Tells("shoot", hit is null ? "You shoot, and hit nothing." : "You shoot a deer. It lies there, with its meat and its hide.");
    }

    /// <summary>The player strikes one of them that is within reach, and before them if no one is meant. False when there is none.</summary>
    internal bool Strike(Vector3 eyes, Vector3 forward, string? meant, Barriers barriers)
    {
        ActorId? hit = null;
        float nearest = Arm;
        foreach (Animal one in deer)
        {
            if (life.Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Vector3 middle = MiddleOf(one), to = middle - eyes;
            float far = to.Length();
            if (far > nearest || (meant is null ? Vector3.Dot(to, forward) < far * .7f : NameOf(one.Who) != meant) || Hidden(barriers, eyes, middle)) continue;
            (hit, nearest) = (one.Who, far);
        }
        if (hit is not ActorId down) return false;
        life.Answers.Harm.Hurt(down, Blow.Everything("a blow", life.Player));
        foreach (Animal one in deer)
            if (life.Roster.PresenceOf(one.Who) != Presence.Away) Frighten(one, eyes);
        return true;
    }

    /// <summary>How far one reaches with a sword, from the eyes to the middle of an animal, in metres.</summary>
    internal const float Arm = 2.6f;

    private Vector3 MiddleOf(Animal one) => life.Roster.StandingOf(one.Who).Feet + Vector3.UnitY * (Body.Height * .65f);
    private static bool Hidden(Barriers barriers, Vector3 eyes, Vector3 middle) => barriers.Stops(Reaching.Look, eyes, middle) || barriers.Stops(Reaching.Blow, eyes, middle);

    internal bool IsAlive(string name) => deer.Exists(one => NameOf(one.Who) == name);

    /// <summary>Those that could be shot from where the player looks, for the help with the view.</summary>
    internal void InSight(Gaze from, float beside, Barriers barriers, List<InteractionCandidate> into)
    {
        float least = MathF.Cos(MathF.Min(beside, MathF.PI));
        foreach (Animal one in deer)
        {
            if (life.Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Vector3 at = MiddleOf(one), there = at - from.Eyes;
            if (there.Length() <= Range && Vector3.Dot(there, from.Forward) >= least * there.Length() && !Hidden(barriers, from.Eyes, at))
                into.Add(new(new(one.Who.Value, 0), "", at, float.MaxValue, InteractionVisibility.Visible, InteractionAvailability.Available));
        }
    }

    private void Frighten(Animal one, Vector3 from) => (one.From, one.CalmAt, one.LooksAt) = (from, life.Clock.Now + Afraid * TownLife.Pace, 0);

    /// <summary>One step of the world. As long as nobody is near they graze, and whoever had run is back by then.</summary>
    internal void Step(float seconds, Vector3 player, bool quiet)
    {
        if (Places is null) return;
        for (int i = bodies.Count - 1; i >= 0; i--)
            if (life.Roster.TryGet(bodies[i].Who, out Actor? its) && Contents.PackOf(its) is { IsEmpty: true }) Clear(bodies[i].Who);
        double now = life.Clock.Now;
        bool all = false;
        foreach (Animal one in deer)
            if (now >= one.CalmAt && life.Roster.PresenceOf(one.Who) == Presence.Awake && Vector3.Distance(life.Roster.StandingOf(one.Who).Feet, player) < (quiet ? ShyOfQuiet : Shy)) all = true;
        foreach (Animal one in deer)
        {
            if (life.Roster.PresenceOf(one.Who) != Presence.Awake) continue;
            Standing at = life.Roster.StandingOf(one.Who);
            if (Vector3.Distance(at.Feet, player) > Near)
            {
                if (now >= one.CalmAt && at.Feet != one.Grazes) life.Roster.Walk(one.Who, one.Grazes, at.Yaw);
                continue;
            }
            // When one takes fright all do.
            if (all) Frighten(one, player);
            bool afraid = now < one.CalmAt;
            Vector3 way = afraid ? Flat(at.Feet - one.From) : Flat(one.Grazes - at.Feet);
            float far = way.Length();
            if (afraid ? far > Runs : far < .3f) continue;
            if (life.Clock.Played >= one.LooksAt)
            {
                one.LooksAt = life.Clock.Played + Looks;
                one.Way = Free(at.Feet, far < .01f ? Facing.Forward(at.Yaw) : way / far, afraid ? 2 : MathF.Min(1, far));
            }
            if (one.Way == default) continue;
            Vector3 next = at.Feet + one.Way * MathF.Min(far + (afraid ? 1 : 0), (afraid ? Fast : Slow) * seconds);
            if (Places.Stands(next) is Vector3 feet) life.Roster.Walk(one.Who, feet, Facing.Yaw(one.Way, at.Yaw));
            else one.LooksAt = 0;
        }
    }

    /// <summary>The way that is nearest to the one it wants and goes on for so many metres, or none.</summary>
    private Vector3 Free(Vector3 feet, Vector3 way, float ahead)
    {
        for (int i = 0; i < 9; i++)
        {
            (float sin, float cos) = MathF.SinCos((i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * .6f);
            Vector3 turned = new(way.X * cos - way.Z * sin, 0, way.X * sin + way.Z * cos);
            if (Places!.Stands(feet + turned * ahead) is not null && Places.Stands(feet + turned * ahead / 2) is not null) return turned;
        }
        return default;
    }

    private static Vector3 Flat(Vector3 of) => of with { Y = 0 };

    // The bushes.

    private string? WhyNoBerries(string bush) => growing.On(bush) == 0 ? "There is nothing on it now. It grows back." : null;

    private string? Picked(in Asking asking, string bush)
    {
        ulong had = growing.On(bush);
        if (growing.Pick(bush, asking.Who, out Refused? why) is not Handover done) return growing.On(bush) == 0 ? WhyNoBerries(bush) : trade.Contents.Say(asking, why!.Value);
        ulong went = 0;
        foreach (Handed one in done.Went)
        {
            went += one.Count;
            asking.Hands?.Add(one);
        }
        if (asking.Who == life.Player) trade.Tells("pick", $"You pick {went} berries.{(went < had ? " You can't carry any more." : "")}");
        return null;
    }

    // What one sees.

    /// <summary>The deer, for whoever can't see them. The bushes and the chest are things like any other.</summary>
    internal void About(List<Thing> into, string place)
    {
        if (Places is null) return;
        into.Add(new Thing("meadow", ThingKind.Place, Places.Pasture, new(.5f, .5f)) { Place = place, OnMap = true });
        foreach (Animal one in deer) Add(one.Who, Body);
        foreach ((ActorId who, _) in bodies) Add(who, TownLife.Lying);

        void Add(ActorId who, BodySize body)
        {
            if (life.Roster.PresenceOf(who) != Presence.Away) into.Add(new Thing(NameOf(who)!, ThingKind.Someone, life.Roster.StandingOf(who).Feet, body) { Place = place, Sort = Deer });
        }
    }

    /// <summary>What one can tell of something here by looking at it.</summary>
    internal void Describe(string id, List<Fact> facts)
    {
        if (id.StartsWith($"{Bush}.", StringComparison.Ordinal)) facts.Add(new("berries", growing.On(id), growing.On(id) is > 0 and ulong many ? $"{many} berries on it" : "nothing on it now"));
        foreach (Animal one in deer) if (NameOf(one.Who) == id) facts.Add(new("does", life.Clock.Now < one.CalmAt ? "runs" : "grazes", life.Clock.Now < one.CalmAt ? "runs" : "grazes"));
        foreach ((ActorId who, _) in bodies) if (NameOf(who) == id) facts.Add(new("does", "dead", "dead"));
    }

    /// <summary>Where the berries hang on a bush, on every side of it.</summary>
    private static readonly Vector3[] Hangs = [new(.2f, .6f, .57f), new(-.67f, .5f, -.2f), new(.67f, .7f, .1f), new(-.15f, .55f, -.57f), new(-.25f, 1.05f, .42f), new(.2f, 1.1f, -.42f)];

    internal ulong Draw(BoxWorld world, ulong id)
    {
        if (Places is null) return id;
        Color leaves = Color.FromSrgb(.31f, .45f, .20f), red = Color.FromSrgb(.70f, .10f, .16f), coat = Color.FromSrgb(.56f, .37f, .21f), pale = Color.FromSrgb(.80f, .71f, .57f), dark = Color.FromSrgb(.25f, .18f, .12f);
        for (int i = 0; i < Places.Bushes.Count; i++)
        {
            Vector3 foot = Places.Bushes[i];
            float turned = .4f + i;
            world.Draw(id++, new Box(foot + new Vector3(0, .45f, 0), new(1.3f, .9f, 1.1f), leaves), turned);
            world.Draw(id++, new Box(foot + new Vector3(0, .95f, 0), new(.9f, .6f, .8f), leaves), turned);
            ulong many = growing.On(BushOf(Places, i + 1));
            Vector3 ahead = Facing.Forward(turned), aside = new(-ahead.Z, 0, ahead.X);
            for (int j = 0; j < Hangs.Length; j++, id++)
                if (j < (int)many) world.Draw(id, new Box(foot + aside * Hangs[j].X + ahead * Hangs[j].Z + Vector3.UnitY * Hangs[j].Y, new(.1f, .1f, .1f), red), turned);
        }
        foreach (Animal one in deer)
        {
            if (life.Roster.PresenceOf(one.Who) == Presence.Away) continue;
            Standing at = life.Roster.StandingOf(one.Who);
            Vector3 ahead = Facing.Forward(at.Yaw), aside = new(ahead.Z, 0, -ahead.X);
            // Whoever runs holds its head up.
            float head = life.Clock.Now < one.CalmAt ? 1.45f : .55f;
            Put(0, 0, .95f, new(.36f, .42f, 1.05f), coat);
            Put(0, .62f, (head + .95f) / 2, new(.2f, MathF.Abs(head - .95f) + .2f, .2f), coat);
            Put(0, .8f, head, new(.18f, .2f, .38f), coat);
            Put(0, -.55f, 1.02f, new(.14f, .16f, .08f), pale);
            foreach (float side in (float[])[-.12f, .12f]) foreach (float end in (float[])[-.42f, .42f]) Put(side, end, .38f, new(.08f, .76f, .09f), dark);

            void Put(float right, float front, float up, Vector3 size, Color color) => world.Draw(id++, new Box(at.Feet + aside * right + ahead * front + Vector3.UnitY * up, size, color), at.Yaw);
        }
        foreach ((ActorId who, _) in bodies)
        {
            if (life.Roster.PresenceOf(who) == Presence.Away) continue;
            Standing at = life.Roster.StandingOf(who);
            Vector3 ahead = Facing.Forward(at.Yaw), aside = new(ahead.Z, 0, -ahead.X);
            world.Draw(id++, new Box(at.Feet + Vector3.UnitY * .19f, new(.42f, .36f, 1.05f), coat), at.Yaw);
            world.Draw(id++, new Box(at.Feet + Vector3.UnitY * .12f + ahead * .8f, new(.2f, .2f, .5f), coat), at.Yaw);
            foreach (float end in (float[])[-.4f, .4f]) world.Draw(id++, new Box(at.Feet + Vector3.UnitY * .08f + ahead * end + aside * .5f, new(.7f, .08f, .09f), dark), at.Yaw);
        }
        return id;
    }

    // What the developer menu says.

    internal void Page(PageLines page)
    {
        if (Places is null) return;
        page.Under("What the land gives");
        page.Button("Go to the bushes", "land.go bush", "They stand by the trail, and what is picked grows back within a week.");
        page.Button("Go to the deer", "land.go deer", "You are set down as near as one can shoot from. Come nearer and they run.");
        page.Button("Go to the shelter", "land.go chest", "A chest stands in it.");
        foreach (string bush in Bushes) page.Says($"{bush}: {growing.On(bush)} of {Berries.Many} berries{(growing.NextAt(bush) is double next ? $", the next at {life.SaysDay(next)}" : "")}.");
        page.Says($"{deer.Count} of {Herd} deer{(herd is { Lost: > 0, Since: double since } ? $", and one is born at {life.SaysDay(since + Recovers)}" : "")}.{string.Concat(bodies.Select(one => $"\n{NameOf(one.Who)} was shot at {life.SaysDay(one.Since)}, and lies there until {life.SaysDay(one.Since + Lies)}."))}");
    }
}
