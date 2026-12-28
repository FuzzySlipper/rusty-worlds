using System.Globalization;
using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// Thousands of deals that nobody has thought of, between two people, a shop, a till, a wagon and a barn, of which some are here
/// and some aren't, with saves in between. Nothing doubles and nothing vanishes: what there is equals what came in less what went out.
/// </summary>
public sealed class DealsAtRandomTests
{
    private const int Often = 10_000, SavedEvery = 250;
    private static readonly string[] Stores = ["shelf", "till", "wagon", "barn"];
    private static readonly ItemDefinition[] Amounts = [Larder.Apple, Larder.Coin, Larder.Torch], Singles = [Larder.Hammer, Larder.Book];
    private static readonly string[] Makers = ["Ada", "Ben"];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void What_there_is_is_what_came_in_less_what_went_out(int seed)
    {
        Random dice = new(seed);
        World world = new([], "", "");
        Dictionary<string, long> expected = [];
        int done = 0, refused = 0;
        for (int i = 0; i < Often / 2; i++)
        {
            if (i % SavedEvery == SavedEvery - 1) world = world.Reloaded();
            if (dice.Next(5) == 0) world.ComeOrGo(Stores[dice.Next(Stores.Length)]);
            Deal deal = world.Any(dice);
            string before = world.All();
            Dictionary<string, long> made = world.ByMaker();
            bool asks = dice.Next(3) == 0;
            Refused? said = asks ? world.Game.Contents.WhyNot(deal) : null;
            Handover? went = world.Game.Contents.Do(deal, out Refused? why);
            if (went is null)
            {
                refused++;
                Assert.NotNull(why);
                if (asks) Assert.Equal((why.Value.Stop, why.Value.At), (said!.Value.Stop, said.Value.At));
                Assert.Equal(before, world.All());
                continue;
            }
            done++;
            Assert.Null(said);
            foreach (Goes part in deal.Parts.Distinct())
                foreach (Handed one in went.Went.Where(one => one.For == part))
                {
                    if (part.From.IsNobody) expected[one.Item.Value] = expected.GetValueOrDefault(one.Item.Value) + (long)one.Count;
                    if (part.To.IsNobody) expected[one.Item.Value] = expected.GetValueOrDefault(one.Item.Value) - (long)one.Count;
                }
            Assert.Equal(Said(expected), Said(world.ByKind()));
            Assert.Equal(Said(expected), Said(world.Tallied()));
            // Who made it goes with it.
            if (deal.Parts.All(part => !part.From.IsNobody && !part.To.IsNobody)) Assert.Equal(Said(made), Said(world.ByMaker()));
            Assert.All(world.Loads(), load => Assert.True(load.Weighs <= load.Most, $"{load.Of} holds {load.Weighs} of {load.Most} after deal {i}"));
        }
        // Enough of both came about for this to say anything.
        Assert.True(done > Often / 10 && refused > Often / 10, $"{done} done and {refused} refused");
        Assert.Empty(world.Game.Warned);
    }

    private static string Said(Dictionary<string, long> counts) => string.Join(", ", counts.Where(one => one.Value != 0).OrderBy(one => one.Key, StringComparer.Ordinal).Select(one => $"{one.Key} {one.Value}"));

    private sealed class World
    {
        private readonly Larder larder;
        private readonly ActorId[] people;
        private readonly Larder.Pack[] packs;
        private readonly HashSet<string> here = [];

        internal World(IReadOnlyList<ThingState> saved, string yours, string maras, TallyState? counted = null, long day = 0)
        {
            Game = new Cottage(owners: new Everyone(), counts: true);
            larder = Game.Larder;
            (larder.Most["shelf"], larder.Most["wagon"], larder.Most["barn"]) = (30, 60, 120);
            people = [Game.Player, Game.Put("keeper", new(4, 0, 0), "Mara")];
            packs = [larder.PackFor(people[0], 25, places: 6, written: yours), larder.PackFor(people[1], 40, written: maras)];
            Game.Things.Restore(new(0, saved));
            larder.Tally.Restore(counted);
            larder.Day = day;
        }

        internal Cottage Game { get; }

        internal World Reloaded() => new(Game.Changed, larder.Write(packs[0]), larder.Write(packs[1]), larder.Tally.State, larder.Day + 1);

        /// <summary>What there should be, by those who counted what came and what went.</summary>
        internal Dictionary<string, long> Tallied() => larder.Tally.All.ToDictionary(one => one.Item.Value, one => (long)one.Came - (long)one.Went);

        /// <summary>The place of a store is loaded, or isn't any more.</summary>
        internal void ComeOrGo(string store)
        {
            if (here.Remove(store)) Game.Things.Leave(store);
            else if (here.Add(store)) Game.Add(store, new(Array.IndexOf(Stores, store), 0, -1), new HoldsThings(Game.Contents) { Look = Larder.Look });
        }

        private Holder One(Random dice) => dice.Next(3) == 0 ? new(null, people[dice.Next(2)]) : new(Stores[dice.Next(Stores.Length)], null);

        private Holder Other(Random dice, Party than)
        {
            for (; ; ) if (One(dice) is Holder one && !than.Holders.Contains(one)) return one;
        }

        internal Deal Any(Random dice)
        {
            Goes[] parts = [.. Enumerable.Range(0, dice.Next(1, 4)).Select(_ => Part(dice))];
            // The same part twice is so much twice.
            return new Deal(dice.Next(8) == 0 && parts[0].Made is null ? [.. parts, parts[0]] : parts);
        }

        private Goes Part(Random dice)
        {
            ItemDefinition amount = Amounts[dice.Next(Amounts.Length)], single = Singles[dice.Next(Singles.Length)];
            ulong many = (ulong)dice.Next(1, 16);
            Party to = One(dice), from = Other(dice, to);
            if (dice.Next(3) == 0) to = Party.Of(to.Holders[0], Other(dice, Party.Of(from.Holders[0], to.Holders[0])));
            else if (dice.Next(3) == 0) from = Party.Of(from.Holders[0], Other(dice, Party.Of(from.Holders[0], to.Holders[0])));
            bool far = dice.Next(3) == 0, stays = dice.Next(4) == 0;
            switch (dice.Next(9))
            {
                case 0: return new(Party.Nobody, to, amount.Id, many) { Given = dice.Next(2) == 0 ? Makers[dice.Next(2)] : null, AsFarAsItFits = far };
                case 2: return new(to, larder.New(single)) { AsFarAsItFits = far };
                // As much goes out as comes in, or it takes longer and longer to count.
                case 1: return new(from, Party.Nobody, Portion.Everything) { AsFarAsItFits = true };
                case 3: return new(from, Party.Nobody, dice.Next(4) == 0 ? single.Id : amount.Id, many) { AsFarAsItFits = far };
                case 4: return new(from, to, single.Id, (ulong)dice.Next(1, 3)) { AsFarAsItFits = far, StaysTheirs = stays };
                case 5: return new(from, to, Portion.Everything) { AsFarAsItFits = dice.Next(4) > 0, StaysTheirs = stays };
                case 6 when Lots(from) is { Count: > 0 } lots:
                    Lot lot = lots[dice.Next(lots.Count)];
                    return new(from, to, new Portion(lot, (ulong)dice.Next(1, (int)lot.Count + 2))) { AsFarAsItFits = far, StaysTheirs = stays };
                default: return new(from, to, amount.Id, many) { AsFarAsItFits = far, StaysTheirs = stays };
            }
        }

        private IReadOnlyList<Lot> Lots(Party from) => from.Holders[0] switch
        {
            { Person: ActorId who } => packs[Array.IndexOf(people, who)].Its!.Lines,
            { Thing: string thing } when Game.Contents.TryGet(thing, out HoldsThings? its) => its.Lots,
            _ => [],
        };

        /// <summary>Everything there is, by the words of a save, which is where it would double.</summary>
        internal string All() => string.Join('\n', Rows().Select(row => $"{row.Of}: {row.Row}").Order(StringComparer.Ordinal));

        private IEnumerable<(string Of, string Row)> Rows()
        {
            foreach (ThingState state in Game.Changed)
                if (state.Parts.TryGetValue("holds", out string? holds))
                    foreach (string row in holds[(holds.IndexOf(' ') + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries)) yield return (state.Id, row);
            for (int i = 0; i < packs.Length; i++)
                foreach (string row in larder.Write(packs[i]).Split(';', StringSplitOptions.RemoveEmptyEntries)) yield return ($"pack {i}", row);
        }

        internal Dictionary<string, long> ByKind() => Sum(row => row[1]);
        internal Dictionary<string, long> ByMaker() => Sum(row => row[0] == "*" ? row[1] : $"{row[1]} by {row[3]}");

        private Dictionary<string, long> Sum(Func<string[], string> by)
        {
            Dictionary<string, long> all = [];
            foreach ((_, string written) in Rows())
            {
                string[] row = written.Split(',');
                string key = by(row);
                all[key] = all.GetValueOrDefault(key) + Count(row);
            }
            return all;
        }

        private static long Count(string[] row) => row[0] == "*" ? 1 : long.Parse(row[2], CultureInfo.InvariantCulture);

        internal IEnumerable<(string Of, long Weighs, long Most)> Loads() => Rows().GroupBy(row => row.Of).Select(its => (its.Key,
            its.Select(row => row.Row.Split(',')).Sum(row => Count(row) * (row[1] switch { "hammer" => 4, "coin" or "book" => 0, _ => 1 })),
            its.Key switch { "pack 0" => 25L, "pack 1" => 40, _ => larder.Most.TryGetValue(its.Key, out ulong most) ? (long)most : long.MaxValue }));
    }

    /// <summary>Every store belongs to somebody of its own, here or not.</summary>
    private sealed class Everyone : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Of(thing);
        public Owner Away(string thing) => Owner.Of(thing);
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.No;
        public bool IsOf(ActorId who, string group) => false;
        public bool IsGone(string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => owner.ToString();
    }
}
