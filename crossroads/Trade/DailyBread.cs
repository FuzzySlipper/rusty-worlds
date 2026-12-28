using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Towns;
using RustyWorlds.Trading;
using RustyWorlds.Walking;

namespace Crossroads.Trade;

/// <summary>What a save has of the bread in the villages, besides the goods themselves.</summary>
/// <param name="Flows">How far everything has come that happens each day.</param>
/// <param name="Hungry">How many had no bread the last evening, by town.</param>
/// <param name="NoWagon">Whether the wagon stays away.</param>
internal sealed record BreadSave(IReadOnlyList<FlowState> Flows, SortedDictionary<string, ulong> Hungry, bool NoWagon);

/// <summary>
/// What the days bring and take in a village: in the morning a wagon comes with flour and is unloaded at every bakery, the baker bakes, and in the evening everybody eats. It happens where people live, whether the
/// player is there, sleeps or is far away. Like the shops it asks a town for its houses and never for its name.
/// </summary>
internal sealed class DailyBread
{
    internal const string Bin = "flour", Wagon = "wagon";

    /// <summary>When the wagon comes, is unloaded and leaves, when the bread is baked and when it is eaten, by the clock.</summary>
    internal const double Comes = 6, Unloads = 7.5, Bakes = 8.5, Leaves = 10, Eats = 18;

    /// <summary>How many sacks a bakery has at the most, how many are in it on the first day, how many loaves come of one, and up to how many of those are baked.</summary>
    internal const ulong Full = 6, AtFirst = 3, OfASack = 4, Loaves = 24;

    /// <summary>What a village of twelve needs in a day, in sacks. With less than that bread gets dearer.</summary>
    private const ulong ADay = 3;

    private const string Left = "the wagon leaves";

    private readonly VillageTrade trade;
    private readonly TownLife life;
    private readonly Dictionary<string, FlowState> saved = [];
    private readonly Dictionary<LaidTown, (string[] Flows, string Wagon, Spot? At, Shop[] Bakeries)> towns = [];
    private readonly SortedDictionary<string, ulong> hungry = new(StringComparer.Ordinal);

    internal DailyBread(VillageTrade trade, TownLife life, BreadSave? had)
    {
        (this.trade, this.life) = (trade, life);
        Flows = new Flows(trade.Contents);
        if (had is null) return;
        NoWagon = had.NoWagon;
        foreach (FlowState one in had.Flows) saved[one.Name] = one;
        foreach ((string town, ulong many) in had.Hungry) hungry[town] = many;
    }

    /// <summary>Everything that happens each day. The clock's list has it.</summary>
    internal Flows Flows { get; }

    /// <summary>Whether the wagon stays away. Whoever wants to see what comes of that says so in the developer menu.</summary>
    internal bool NoWagon { get; set; }

    internal BreadSave Save() => new(Flows.Read(), new(hungry, StringComparer.Ordinal), NoWagon);

    internal static bool IsBakery(Shop shop) => TradeGoods.StockOf(shop.House.Kind).Any(one => one.Item == TradeGoods.Bread);
    internal static string WagonOf(LaidTown town) => $"{Wagon}.{town.Name}/{Wagon}";

    /// <summary>The flour bin stands on the floor, at the end of the counter that hasn't the till.</summary>
    internal static Box BinBox(Shop shop)
    {
        Vector3 along = new(MathF.Cos(shop.House.Yaw), 0, MathF.Sin(shop.House.Yaw));
        return new(shop.Stands.Centre - along * (shop.Stands.Size.X / 2 + .36f) - Vector3.UnitY * (shop.Stands.Size.Y / 2 - .3f), new(.6f, .6f, .56f), Color.FromSrgb(.60f, .52f, .38f)) { Turned = -shop.House.Yaw };
    }

    // The towns.

    /// <summary>A town stands here now, and its days go on.</summary>
    internal void Stand(LaidTown town, bool isAnother)
    {
        Shop[] bakeries = [.. trade.Shops.Where(shop => shop.In == town && IsBakery(shop))];
        if (isAnother) hungry.Remove(town.Name);
        if (bakeries.Length == 0) return;
        string wagon = WagonOf(town);
        List<Flow> all =
        [
            new($"{town.Name}: the wagon comes", Each(Comes), _ => Full * (ulong)bakeries.Length, sacks => new Deal(new Goes(Party.Nobody, wagon, TradeGoods.Flour.Id, sacks))) { WhyNot = _ => NoneLives(town) ?? NoneComes() },
        ];
        foreach (Shop shop in bakeries)
        {
            string bin = shop.Bin, counter = shop.Counter;
            all.Add(new($"{shop.Key}: flour comes in", Each(Unloads), _ => UpTo(Full, bin, TradeGoods.Flour), sacks => new Deal(new Goes(wagon, bin, TradeGoods.Flour.Id, sacks))) { WhyNot = _ => NoneLives(town) ?? NoneComes() ?? HasBurnt(shop) });
            // A baker who couldn't come in the morning bakes as soon as they can.
            all.Add(new($"{shop.Key}: bread is baked", Each(Bakes), _ => UpTo(Loaves, counter, TradeGoods.Bread) / OfASack,
                sacks => new Deal(new Goes(bin, Party.Nobody, TradeGoods.Flour.Id, sacks), new Goes(Party.Nobody, counter, TradeGoods.Bread.Id, sacks * OfASack))) { WhyNot = _ => NoneLives(town) ?? HasBurnt(shop) ?? NoneBakes(shop), Waits = true });
        }
        all.Add(new($"{town.Name}: {Left}", Each(Leaves), _ => 1, _ => new Deal(new Goes(wagon, Party.Nobody, Portion.Everything))));
        all.Add(new($"{town.Name}: everybody eats", Each(Eats), _ => (ulong)TownLife.Names.Count,
            loaves => new Deal(new Goes(Party.Of([.. bakeries.Where(shop => HasBurnt(shop) is null).Select(shop => new Holder(shop.Counter, null))]), Party.Nobody, TradeGoods.Bread.Id, loaves)))
        {
            WhyNot = _ => NoneLives(town) ?? (Array.TrueForAll(bakeries, shop => HasBurnt(shop) is not null) ? "no bakery stands" : null), Told = Eaten,
        });
        double now = life.Clock.Now;
        foreach (Flow flow in all)
            // What a town has missed while it didn't stand here is over.
            Flows.Add(flow, now, !isAnother && saved.Remove(flow.Name, out FlowState? had) && had.Reached <= now && now - had.Reached <= TownDay.Hours ? had : null);
        towns.Add(town, ([.. all.Select(flow => flow.Name)], wagon, PlaceOfTheWagon(town), bakeries));

        static Func<double, double?> Each(double hour) => Flow.EachDay(hour, TownDay.Hours);

        void Eaten(Flowed its)
        {
            ulong had = hungry.GetValueOrDefault(town.Name);
            if (its.Why is not null && life.Laid != town) return;
            hungry[town.Name] = its.Missing;
            // It is told when it changes, and not every evening anew.
            if (its.Missing > 0 && had == 0) trade.Tells("hungry", $"There isn't enough bread in {town.Name}: {its.Missing} go to bed without any.", town);
            else if (its.Missing == 0 && had > 0) trade.Tells("hungry", $"There is bread for everybody in {town.Name} again.", town);
        }
    }

    /// <summary>A town doesn't stand here any more.</summary>
    internal void Leave(LaidTown town)
    {
        if (!towns.Remove(town, out var its)) return;
        foreach (string name in its.Flows) if (Flows.Remove(name) is FlowState state) saved[name] = state;
        trade.Leaves(its.Wagon);
    }

    /// <summary>One step of the world: the wagon is there in the morning.</summary>
    internal void Step()
    {
        foreach ((LaidTown town, (_, string wagon, Spot? spot, _)) in towns)
        {
            if (spot is not Spot at) continue;
            bool comes = !NoWagon && life.Laid == town && life.Hour is >= Comes and < Leaves;
            if (comes == trade.IsHere(wagon)) continue;
            if (comes) trade.Puts(wagon, at);
            else trade.Leaves(wagon);
        }
    }

    // Why something isn't done.

    private string? NoneLives(LaidTown town) => life.Laid == town ? null : "nobody lives there now";
    private string? NoneComes() => NoWagon ? "the wagon stays away" : null;
    private string? HasBurnt(Shop shop) => trade.IsRuin(shop) ? "the bakery has burnt down" : null;

    private string? NoneBakes(Shop shop)
    {
        IReadOnlyList<ActorId> all = life.People;
        for (int i = 0; i < all.Count; i++) if (trade.WorksAt(all[i], shop) && life.Answers.IsUp(all[i])) return null;
        return "nobody is there to bake";
    }

    private ulong UpTo(ulong most, string thing, ItemDefinition item) => trade.Has(thing, item) is var there && there < most ? most - there : 0;

    // What bread costs.

    /// <summary>How many times its worth bread has in a town, by the flour that is left in it.</summary>
    internal decimal Dearth(LaidTown town)
    {
        if (life.Laid != town || !towns.TryGetValue(town, out var its)) return 1;
        int stand = 0;
        foreach (Shop shop in its.Bakeries) if (!trade.IsRuin(shop) && trade.IsHere(shop.Bin)) stand++;
        // It is asked at every frame while somebody looks at bread, and the flour is counted again only when something has gone anywhere.
        if (dear.Town == town && dear.Then == trade.Contents.Revision && dear.Stand == stand) return dear.Times;
        ulong flour = 0;
        foreach (Shop shop in its.Bakeries) if (!trade.IsRuin(shop)) flour += trade.Has(shop.Bin, TradeGoods.Flour);
        dear = (town, trade.Contents.Revision, stand, flour == 0 ? 2 : flour < ADay ? 1.5m : 1);
        return dear.Times;
    }

    private (LaidTown? Town, (ulong, ulong) Then, int Stand, decimal Times) dear;

    // What one sees.

    internal ulong Draw(BoxWorld world, ulong id)
    {
        foreach ((_, string wagon, Spot? spot, _) in towns.Values)
        {
            if (spot is not Spot at || !trade.IsHere(wagon)) continue;
            Color wood = Color.FromSrgb(.46f, .34f, .22f), dark = Color.FromSrgb(.24f, .18f, .13f), sack = Color.FromSrgb(.80f, .74f, .60f);
            Vector3 along = Facing.Forward(at.Yaw), aside = new(MathF.Cos(at.Yaw), 0, MathF.Sin(at.Yaw));
            Put(0, 0, .75f, new(1.3f, .12f, 2.4f), wood);
            foreach (float side in (float[])[-1, 1])
            {
                Put(side * .62f, 0, 1, new(.08f, .4f, 2.4f), wood);
                foreach (float end in (float[])[-.8f, .8f]) Put(side * .74f, end, .4f, new(.1f, .8f, .8f), dark);
                Put(side * .4f, 1.8f, .6f, new(.08f, .08f, 1.3f), dark);
            }
            ulong many = Math.Min(trade.Has(wagon, TradeGoods.Flour), 12);
            for (int i = 0; i < (int)many; i++) Put(i % 2 == 0 ? -.3f : .3f, -.9f + i / 2 % 3 * .75f, .98f + i / 6 * .34f, new(.5f, .32f, .68f), sack);

            void Put(float right, float ahead, float up, Vector3 size, Color color) => world.Draw(id++, new Box(at.Feet + aside * right + along * ahead + Vector3.UnitY * up, size, color), at.Yaw);
        }
        return id;
    }

    /// <summary>
    /// The first place inside of the way in where a wagon stands in nobody's way, or null where there is none. The people don't walk round it, so it is off the street, or at least at its edge and before no door
    /// where the houses stand close.
    /// </summary>
    internal static Spot? PlaceOfTheWagon(LaidTown town)
    {
        const float half = .8f, front = 1.9f, back = 1.3f, edge = 1.75f, nearest = 4, farthest = 18;
        if (town.WaysIn.Count == 0) return null;
        Spot gate = town.WaysIn[0].At;
        Vector3 along = Facing.Forward(gate.Yaw), aside = new(MathF.Cos(gate.Yaw), 0, MathF.Sin(gate.Yaw));
        Vector3[] doors = [.. town.Plan.Sites.SelectMany(site => site.Doors).Select(door => door.Step.Feet)];
        foreach (bool clear in (bool[])[true, false])
            for (float ahead = nearest; ahead <= farthest; ahead += .5f)
                for (float off = edge; off <= 7; off += .25f)
                    foreach (float side in (float[])[1, -1])
                    {
                        Vector3 at = gate.Feet + along * ahead + aside * off * side;
                        at.Y = Top(at);
                        if (town.Streets.All(street => FromLine(at, street.Line) >= (clear ? street.Width / 2 + half : edge)) && Under(at).All(IsFree)) return new(town.Name, at, gate.Yaw);
                    }
        return null;

        // On what is laid there, or on the land.
        float Top(Vector3 at) => town.Outside.Where(box => box.Centre.Y + box.Size.Y / 2 <= at.Y + .3f && Off(at, box.Centre, box.Size, -box.Turned) == 0).Select(box => box.Centre.Y + box.Size.Y / 2).DefaultIfEmpty(at.Y).Max();

        IEnumerable<Vector3> Under(Vector3 at)
        {
            for (float right = -half; right <= half; right += half)
                for (float ahead = -back; ahead <= front; ahead += (front + back) / 4) yield return at + aside * right + along * ahead;
        }

        bool IsFree(Vector3 at) =>
            town.Houses.All(house => Off(at, house.Foot, new(HouseKind.Of(house.Kind).Wide, 0, HouseKind.Of(house.Kind).Deep), house.Yaw) > .1f)
            // It stands level: whatever lies under it or beside it is neither higher nor lower.
            && MathF.Abs(Top(at) - at.Y) < .1f && town.Outside.All(box => box.Centre.Y + box.Size.Y / 2 < at.Y + .1f || box.Centre.Y - box.Size.Y / 2 > at.Y + 3 || Off(at, box.Centre, box.Size, -box.Turned) > .1f)
            && town.InTheOpen.All(spot => Flat(spot.At.Feet - at).Length() > .7f) && doors.All(door => Flat(door - at).Length() > 1.1f)
            && town.Plan.Walls.All(wall => FromLine(at, wall.Line) > wall.Thick / 2 + .3f);

        static Vector3 Flat(Vector3 of) => of with { Y = 0 };

        // How far a point lies outside of something that is turned so far with the clock, from above.
        static float Off(Vector3 at, Vector3 middle, Vector3 size, float yaw)
        {
            Vector3 to = at - middle, right = new(MathF.Cos(yaw), 0, MathF.Sin(yaw)), front = Facing.Forward(yaw);
            float x = MathF.Max(0, MathF.Abs(Vector3.Dot(to, right)) - size.X / 2), z = MathF.Max(0, MathF.Abs(Vector3.Dot(to, front)) - size.Z / 2);
            return MathF.Sqrt(x * x + z * z);
        }

        static float FromLine(Vector3 at, IReadOnlyList<Vector3> line)
        {
            float least = float.PositiveInfinity;
            for (int i = 1; i < line.Count; i++)
            {
                (Vector3 from, Vector3 to) = (Flat(line[i - 1]), Flat(line[i]));
                float length = Vector3.DistanceSquared(from, to);
                least = MathF.Min(least, Vector3.Distance(Flat(at), length == 0 ? from : Vector3.Lerp(from, to, Math.Clamp(Vector3.Dot(Flat(at) - from, to - from) / length, 0, 1))));
            }
            return least;
        }
    }

    // What the developer menu says.

    internal void Page(PageLines page)
    {
        page.Switch("The wagon with flour comes", !NoWagon, "town.wagon true", "town.wagon false", $"It stands inside the gate from {TownLife.Says(Comes)} to {TownLife.Says(Leaves)}, and is unloaded at {TownLife.Says(Unloads)}.");
        foreach (LaidTown town in towns.Keys)
        {
            if (life.Laid != town) continue;
            foreach (Shop shop in trade.Shops)
                if (shop.In == town && IsBakery(shop)) page.Says(HasBurnt(shop) is string burnt ? $"{shop.House.Name}: {burnt}." : $"{shop.House.Name}: {trade.Has(shop.Bin, TradeGoods.Flour)} flour, {trade.Has(shop.Counter, TradeGoods.Bread)} bread.");
            foreach (string name in towns[town].Flows)
                if (Flows.Last(name) is Flowed last) page.Says($"{life.SaysDay(last.At)} {name}: {Says(name, last)}{(last.Waits ? ", and it waits" : "")}.");
            if (hungry.GetValueOrDefault(town.Name) is > 0 and ulong many) page.Says($"{many} had no bread last evening.");
        }

        // Everything that is on the wagon leaves at once, so there is no number of it.
        static string Says(string name, in Flowed its) => its.Why ?? (name.EndsWith(Left, StringComparison.Ordinal) ? its.Went > 0 ? "with what was left on it" : "empty" : $"{its.Went}{(its.Missing > 0 ? $", and {its.Missing} missing" : "")}");
    }
}
