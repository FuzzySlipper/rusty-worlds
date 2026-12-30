using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Questing;

/// <summary>
/// Quests among other things that are due at the same moments: in one go, by the hour, and cut at random with a save and a load on the
/// way. The same comes about at the same moments and in the same order.
/// </summary>
public sealed class CutQuestsTests
{
    [Fact]
    public void However_the_days_are_cut_the_same_comes_about_in_the_same_order()
    {
        List<string> whole = Live(_ => double.PositiveInfinity, _ => false);
        // Six o'clock: the bell is due before what quests wait for, and the shop after it. All three come before anybody looks.
        Assert.Equal(["6 bell", "6 bread, 1: six", "6 bread, 3: six", "6 shop", "6 bread, 1: bell rung 1", "6 word, 2: the shop", "6 bread, 3: bell rung 1"], whole.Where(line => line.StartsWith("6 ")));
        // The next bell. What is told then is asked of whoever waits for it, and a limit that begins and is past at one moment comes at once.
        Assert.Contains("30 bread, 1: bell rung 2", whole);
        Assert.True(whole.Count(line => line.Contains("word, 2")) == 3, string.Join('\n', whole));
        Assert.Equal(whole, Live(_ => 1, _ => false));
        Assert.Equal(whole, Live(_ => 1, _ => true));
        for (int seed = 0; seed < 60; seed++)
        {
            Random dice = new(seed);
            double most = Math.Pow(10, 1.3 - dice.NextDouble() * 2.5);
            Assert.Equal(whole, Live(_ => dice.NextDouble() * most, _ => dice.Next(3) == 0));
        }
    }

    private static List<string> Live(Func<double, double> piece, Func<double, bool> saves)
    {
        List<string> told = [];
        World world = new(told, null, new ClockState(0));
        world.Clock.Begin("sleep", 80);
        for (Passing came = Passing.GoesOn; came != Passing.Over;)
        {
            if (saves(world.Clock.Now)) world = new World(told, world.Save(), world.Clock.Read());
            came = world.Clock.Pass(piece(world.Clock.Now));
        }
        Assert.Equal(80, world.Clock.Now, 6);
        return told;
    }

    /// <summary>A bell and a shop at six every day, and three quests that go by them and by their own limits.</summary>
    private sealed class World : ITimeRules
    {
        private readonly List<string> told;
        private readonly Quests quests;
        private int rung;

        internal World(List<string> told, (QuestsState Quests, int Rung)? saved, ClockState clock)
        {
            this.told = told;
            quests = new Quests(
            [
                // At six it is past, and each bell after that is waited for in turn.
                new("bread", ["baked"],
                [
                    new("begins", _ => true) { Starts = ["six"] },
                    new("bell rung 1", _ => rung >= 1, Says("bell rung 1")) { AtFirst = false, Opens = ["bell rung 2"] },
                    new("bell rung 2", _ => rung >= 2, Says("bell rung 2")) { AtFirst = false, Starts = ["later"], On = ["bell"] },
                ]) { Limits = [new("six", quest => quest.Began + 6, "it is hot then") { Opens = ["bell rung 1"], Then = Says("six") }, new("later", _ => (rung * 24) + 6 + .5, "it is cold then") { Ends = "baked", Then = Says("later") }] },
                new("word", ["heard"], [new("the shop", _ => told.Any(line => line.EndsWith("shop")), Says("the shop")) { On = ["shop"], Starts = ["soon"] }])
                {
                    Limits = [new("soon", _ => 54, "they leave then") { Then = Says("soon"), Starts = ["at last"] }, new("at last", _ => 54, "they leave then") { Then = Says("at last"), Ends = "heard" }],
                },
            ], why => throw new InvalidOperationException(why));
            Clock = new Clock(this,
            [
                new Every("bell", 24, at => { rung++; Told("bell", at); quests.Tell("bell"); }, 6),
                new Due("what quests wait for", () => quests.NextAt, quests.SettleAt),
                new Every("shop", 24, at => { Told("shop", at); quests.Tell("shop"); }, 6),
                new LooksAgain("quests", quests.Look),
            ], clock);
            if (saved is var (state, bells))
            {
                rung = bells;
                quests.Restore(state);
            }
            else
            {
                foreach (string kind in (string[])["bread", "word", "bread"]) quests.Take(kind, 0);
                Clock.Look();
            }
        }

        internal Clock Clock { get; }
        internal (QuestsState, int) Save() => (quests.Read(), rung);
        private Action<Quest> Says(string what) => quest => told.Add($"{Clock.Now:0.###} {quest.Name}: {what}");
        private void Told(string what, double at) => told.Add($"{at:0.###} {what}");
    }
}
