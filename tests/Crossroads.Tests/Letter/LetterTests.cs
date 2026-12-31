using System.Numerics;
using System.Text.Json;
using Crossroads.Houses;
using Crossroads.Letter;
using Crossroads.Saving;
using RustyWorlds.Conversing;
using RustyWorlds.Questing;

namespace Crossroads.Tests.Letter;

/// <summary>The letter for somebody who has left, played without a picture: every way it can go, and what becomes of it when something that it needs is lost.</summary>
public sealed class LetterTests
{
    [Fact]
    public void Everything_in_it_can_come() => Assert.Empty(new Player().Day.Faults());

    /// <summary>From everywhere where somebody of them stands to everywhere else, by the road.</summary>
    [Fact]
    public void Nobody_walks_through_a_hedge_or_a_wall()
    {
        Vector3[] all = [.. LetterMap.Places.Values.Select(static spot => spot.Feet), LetterMap.BeforeHerDoor.Feet, LetterMap.BeforeTheFarm.Feet, LetterMap.Away.Feet];
        foreach (Vector3 from in all)
            foreach (Vector3 to in all)
            {
                RustyWorlds.Roads.Road way = LetterMap.Way(from, to);
                for (double along = 0; along <= way.Length; along += .1)
                {
                    Vector3 at = way.At(along).Feet;
                    Assert.DoesNotContain(LetterMap.Boxes, box => !box.IsHidden && box.Centre.Y + box.Size.Y / 2 > .2f && Math.Abs(at.X - box.Centre.X) < box.Size.X / 2 + .2f && Math.Abs(at.Z - box.Centre.Z) < box.Size.Z / 2 + .2f);
                }
            }
    }

    [Fact]
    public void Whoever_brings_it_before_she_moves_has_kept_their_word()
    {
        Player player = new();
        player.Promises();
        Assert.Equal(LetterIs.WithYou, player.Game.Letter);
        player.Goes(LetterMap.AtHerHouse.Feet).Says(LetterMap.Sister, LetterAsking.Hand);
        Assert.Null(player.Quest.End);
        player.Goes(LetterMap.AtTheSmithy).Says(LetterMap.Smith, LetterAsking.SheHasIt);
        Assert.Equal(LetterDay.Kept, player.Quest.End);
        player.Says(LetterMap.Smith, LetterAsking.Pay);
        Assert.Equal(LetterDay.Pays, player.Day.Coins);
        Assert.False(player.Offers(LetterMap.Smith, LetterAsking.Pay));
    }

    [Fact]
    public void After_she_has_moved_the_weaver_knows_where_she_is()
    {
        Player player = new();
        player.Promises().Hours(3).Goes(LetterMap.AtHerHouse.Feet);
        Assert.Equal(LetterDay.Farm, player.Quest[LetterDay.Home]);
        Assert.Contains("farm", player.Says(LetterMap.Weaver, LetterAsking.WhereIsShe));
        Assert.Equal(LetterDay.Farm, player.Day.What(LetterMap.You, LetterDay.LivesAt));
        player.Goes(LetterMap.AtTheFarm.Feet).Says(LetterMap.Sister, LetterAsking.Hand);
        player.Hours(4);
        // He has heard of it by then without you, and your word stands.
        Assert.Equal(LetterDay.Kept, player.Quest.End);
        Assert.Equal(LetterDay.Pays, player.Day.Owes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_your_word_somebody_else_brings_it(bool refuses)
    {
        Player player = new();
        if (refuses) player.Says(LetterMap.Smith, LetterAsking.Wrong, LetterAsking.No);
        player.Hours(1);
        Assert.Equal(refuses ? LetterMap.Carter : null, player.Quest[LetterDay.Messenger]);
        player.Hours(12);
        Assert.Equal(LetterDay.WithoutYou, player.Quest.End);
        Assert.True(player.Game.TheLetter.WasWith(LetterMap.Sister));
        Assert.Equal(0, player.Day.Owes);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void In_a_drawer_she_finds_it(int house, bool hasMoved)
    {
        Player player = new();
        player.Promises();
        if (hasMoved) player.Hours(1.5);
        player.Goes(HouseMap.Middle(house, HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z)).Puts(house);
        Assert.Equal(LetterIs.InItsDrawer, player.Game.Letter);
        player.Hours(5);
        Assert.Equal(LetterMap.Sister, player.Game.TheLetter.With);
        player.Hours(4);
        Assert.Equal(LetterDay.Kept, player.Quest.End);
    }

    [Fact]
    public void What_is_burnt_is_written_once_more_and_not_twice()
    {
        Player player = new();
        player.Promises();
        player.Day.Burns();
        Assert.Contains("again", player.Says(LetterMap.Smith, LetterAsking.IsGone));
        Assert.Equal(("letter 2", LetterMap.Smith), (player.Game.TheLetter.Latest, player.Game.TheLetter.With));
        Assert.Equal((QuestAnswer.None, false), (player.Quest.Answer, player.Day.IsAsked));
        player.Promises();
        player.Day.Burns();
        player.Says(LetterMap.Smith, LetterAsking.IsGone);
        Assert.Equal(LetterDay.GoneForGood, player.Quest.End);
    }

    [Fact]
    public void What_is_sold_can_be_had_back_until_he_goes()
    {
        Player player = new();
        player.Promises().Says(LetterMap.Pedlar, LetterAsking.Sell);
        Assert.Equal(LetterDay.Price, player.Day.Coins);
        Assert.Contains("get it back", player.Says(LetterMap.Smith, LetterAsking.IsGone));
        player.Says(LetterMap.Pedlar, LetterAsking.Buy);
        Assert.Equal((0, LetterIs.WithYou), (player.Day.Coins, player.Game.Letter));
        player.Says(LetterMap.Pedlar, LetterAsking.Sell);
        player.Hours(7.5);
        Assert.Equal(LetterDay.WentAway, player.Game.TheLetter.HistoryOf("letter").Last.What);
        Assert.Contains("You have sold it", player.Says(LetterMap.Smith, LetterAsking.IsGone));
        Assert.Equal("letter 2", player.Quest[LetterDay.TheLetterItself]);
    }

    [Fact]
    public void His_wife_takes_it_up_and_what_you_said_stands()
    {
        Player player = new();
        player.Promises();
        player.Day.Kills(LetterMap.Smith, "a test");
        player.Runs(1);
        Assert.Equal((LetterMap.Wife, QuestAnswer.Yes), (player.Quest.Asker, player.Quest.Answer));
        player.Goes(LetterMap.AtHerHouse.Feet).Says(LetterMap.Sister, LetterAsking.Hand);
        player.Goes(LetterMap.AtTheSmithy).Says(LetterMap.Wife, LetterAsking.SheHasIt, LetterAsking.Pay);
        Assert.Equal((LetterDay.Kept, LetterDay.Pays), (player.Quest.End, player.Day.Coins));
    }

    [Fact]
    public void His_wife_finds_the_letter_that_he_had_and_asks_you()
    {
        Player player = new();
        player.Day.Kills(LetterMap.Smith, "a test");
        player.Runs(1);
        Assert.Equal((LetterMap.Wife, LetterMap.Wife), (player.Quest.Asker, player.Game.TheLetter.With));
        Assert.Contains("My husband is dead", player.Says(LetterMap.Wife, LetterAsking.Wrong));
        player.Says(LetterMap.Wife, LetterAsking.Yes);
        player.Day.Kills(LetterMap.Wife, "a test");
        player.Runs(1);
        Assert.Equal(LetterDay.NobodyAsks, player.Quest.End);
    }

    [Fact]
    public void What_you_dropped_there_you_can_ask_her_for_again()
    {
        Player player = new();
        player.Promises().Puts(null);
        player.Day.Kills(LetterMap.Smith, "a test");
        player.Runs(1);
        Assert.Equal((LetterMap.Wife, LetterMap.Wife), (player.Quest.Asker, player.Game.TheLetter.With));
        player.Says(LetterMap.Wife, LetterAsking.Yes);
        Assert.Equal((LetterMap.You, QuestAnswer.Yes), (player.Game.TheLetter.With, player.Quest.Answer));
    }

    [Fact]
    public void It_is_for_her_daughter_then_and_goes_back_when_nobody_is_left()
    {
        Player player = new();
        player.Promises();
        player.Day.Kills(LetterMap.Sister, "a test");
        player.Runs(1);
        Assert.Equal((LetterMap.Daughter, LetterDay.Farm), (player.Quest[LetterDay.Receiver], player.Quest[LetterDay.Home]));
        player.Goes(LetterMap.AtHerHouse.Feet);
        Assert.Contains("daughter lives at the farm", player.Says(LetterMap.Weaver, LetterAsking.WhereIsShe));
        player.Day.Kills(LetterMap.Daughter, "a test");
        player.Runs(1);
        Assert.Contains("nobody left", player.Says(LetterMap.Weaver, LetterAsking.WhereIsShe));
        player.Goes(LetterMap.AtTheSmithy).Says(LetterMap.Smith, LetterAsking.BringBack);
        Assert.Equal(LetterDay.BroughtBack, player.Quest.End);
    }

    /// <summary>He hears of his sister's death from the player who brings the letter back, and of her daughter's only if the player has heard of that too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void He_hears_of_his_sisters_death_from_whoever_brings_the_letter_back(bool knowsBoth)
    {
        Player player = new();
        player.Promises();
        player.Day.Kills(LetterMap.Sister, "a test");
        player.Runs(1).Goes(LetterMap.AtHerHouse.Feet);
        if (!knowsBoth) player.Says(LetterMap.Weaver, LetterAsking.WhereIsShe);
        player.Day.Kills(LetterMap.Daughter, "a test");
        player.Runs(1);
        if (knowsBoth) player.Says(LetterMap.Weaver, LetterAsking.WhereIsShe);
        player.Goes(LetterMap.AtTheSmithy);
        Assert.Null(player.Day.What(LetterMap.Smith, LetterMap.Sister));
        string says = player.Says(LetterMap.Smith, LetterAsking.BringBack);
        Assert.Contains("Thank you for telling me yourself.", says);
        Assert.Equal(knowsBoth, says.Contains("nobody will read it"));
        Assert.Equal((LetterDay.IsDead, knowsBoth ? LetterDay.IsDead : null), (player.Day.What(LetterMap.Smith, LetterMap.Sister), player.Day.What(LetterMap.Smith, LetterMap.Daughter)));
        Assert.Equal(LetterDay.BroughtBack, player.Quest.End);
    }

    [Fact]
    public void When_whoever_was_sent_dies_somebody_else_goes_for_it()
    {
        Player player = new();
        player.Says(LetterMap.Smith, LetterAsking.Wrong, LetterAsking.No);
        player.Hours(20 / 3600d);
        Assert.Equal(LetterMap.Carter, player.Game.TheLetter.With);
        player.Day.Kills(LetterMap.Carter, "a test");
        Assert.Equal(LetterIs.OnTheGround, player.Game.Letter);
        player.Runs(1);
        Assert.Equal(LetterMap.Wife, player.Quest[LetterDay.Messenger]);
        player.Hours(5);
        Assert.Equal(LetterDay.WithoutYou, player.Quest.End);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_her_house_burns_she_goes_to_the_farm_at_once(bool help)
    {
        Player player = new();
        player.Game.Neighbours.Help = help;
        player.Promises().Goes(HouseMap.Middle(0, HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z)).Puts(0);
        LetterWords.Befalls(player.Game, "her-house-burns");
        player.Runs(1);
        Assert.Equal((LetterDay.Farm, LetterDay.Moving), (player.Quest[LetterDay.Home], player.Day.ErrandOf(LetterMap.Sister)));
        player.Goes(LetterMap.AtTheSmithy).Hours(.9);
        Assert.Equal(!help, player.Game.Letter == LetterIs.Burnt);
        player.Hours(10);
        // Saved it gets to her by itself. Burnt he hears of it, writes another, and sends somebody when nobody says a word.
        Assert.Equal(help ? LetterDay.Kept : LetterDay.WithoutYou, player.Quest.End);
        Assert.Equal(help ? "letter" : "letter 2", player.Game.TheLetter.Latest);
    }

    /// <summary>Whoever stands at her door with a bomb can do it all without the developer menu.</summary>
    [Fact]
    public void A_bomb_kills_who_stands_by_it()
    {
        Player player = new();
        player.Game.Bomb(player.Game.SiteOf(0).Part(HouseMap.Front));
        player.Runs(5);
        Assert.False(player.Day.IsUp(LetterMap.Sister));
        Assert.All([LetterMap.Smith, LetterMap.Wife, LetterMap.Carter, LetterMap.Daughter], who => Assert.True(player.Day.IsUp(who)));
    }

    /// <summary>
    /// The heart of it. Along several ways of playing, in every state the quest comes to, each thing that it needs is lost once, and whoever plays goes on: idly, or as somebody who
    /// means well. It always comes to an end that has a name, and has given everything back, once.
    /// </summary>
    [Fact]
    public void Whatever_it_needs_can_be_lost_in_every_state_and_it_ends()
    {
        Dictionary<string, HousesSave> states = [];
        foreach (Action<Player>[] way in Ways)
        {
            Player player = new();
            Keep(player);
            foreach (Action<Player> next in way)
            {
                next(player);
                Keep(player);
            }
        }
        Assert.True(states.Count > 30, $"{states.Count} states");

        HashSet<string> lost = [], ends = [];
        List<string> wrong = [];
        foreach ((string state, HousesSave saved) in states)
            foreach (string? part in (string?[])[null, .. new Player(saved).Quest.Kind.Parts.Select(one => one.Name)])
                foreach (bool idle in (bool[])[true, false])
                {
                    Player player = new(saved);
                    if (part is not null && !player.Loses(part)) continue;
                    if (part is not null) lost.Add($"{part} in {state}");
                    player.Runs(1);
                    for (int hour = 0; hour < 60 && player.Quest.IsOpen; hour++)
                    {
                        if (!idle) player.MeansWell();
                        player.Hours(1);
                    }
                    string how = $"{part ?? "nothing"} lost, {(idle ? "idle" : "means well")}, in {state}";
                    if (player.Quest.Fault is string fault) wrong.Add($"{how}: {fault}");
                    // Whoever has it and does nothing keeps it: there is no hurry, and he waits.
                    else if (player.Quest.IsOpen && !(idle && player.Game.Letter == LetterIs.WithYou)) wrong.Add($"{how}: open, {string.Join(", ", player.Quest.Waits)}, letter {player.Game.TheLetter.With ?? player.Game.Letter.ToString()}");
                    if (player.Quest.End is string end) ends.Add(end);
                    if (!player.Quest.IsOpen && player.Quest.Parts.FirstOrDefault(held => held.What is not null && held.GivenBack is null || held.StillToDo is not null) is { } still) wrong.Add($"{how}: {still.Part} isn't given back");
                    if (player.Day.Warned.Count > 0) wrong.Add($"{how}: {player.Day.Warned[0]}");
                }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {lost.Count}:\n{string.Join('\n', wrong.Take(25))}");
        Assert.Equal(new Player().Quest.Kind.Ends.Order(), ends.Order());
        Assert.Equal(new Player().Quest.Kind.Parts.Select(part => part.Name).Order(), lost.Select(one => one.Split(" in ")[0]).Distinct().Order());

        void Keep(Player player) => states.TryAdd(player.State, player.Saved());
    }

    private static readonly Action<Player>[][] Ways =
    [
        [p => p.Says(LetterMap.Smith, LetterAsking.Wrong), p => p.Says(LetterMap.Smith, LetterAsking.Yes), p => p.Hours(.5), p => p.Hours(1), p => p.Hours(2), p => p.Goes(LetterMap.AtTheFarm.Feet).Says(LetterMap.Sister, LetterAsking.Hand), p => p.Hours(1)],
        [p => p.Says(LetterMap.Smith, LetterAsking.Wrong, LetterAsking.No), p => p.Hours(20 / 3600d), p => p.Hours(60 / 3600d), p => p.Hours(1), p => p.Hours(1), p => p.Hours(4)],
        [p => p.Says(LetterMap.Smith, LetterAsking.Wrong, LetterAsking.Later), p => p.Hours(1.5), p => p.Hours(2.51), p => p.Hours(.01), p => p.Hours(.02), p => p.Hours(.1), p => p.Hours(2)],
        [p => p.Promises(), p => p.Says(LetterMap.Pedlar, LetterAsking.Sell), p => p.Hours(5), p => p.Hours(2.5), p => p.Hours(1), p => p.Hours(3), p => p.Hours(3.1), p => p.Hours(3)],
        [p => p.Promises(), p => p.Puts(null), p => p.Hours(9), p => p.Hours(1.5), p => p.Hours(3)],
        [p => p.Promises(), p => p.Hours(1.2), p => p.Goes(HouseMap.Middle(1, HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z)).Puts(1), p => p.Hours(1), p => p.Hours(1)],
        [p => p.Promises(), p => p.Day.Burns(), p => p.Says(LetterMap.Smith, LetterAsking.IsGone), p => p.Promises(), p => p.Day.Burns(), p => p.Hours(2)],
        [p => p.Promises(), p => p.Says(LetterMap.Smith, LetterAsking.BringBack), p => p.Runs(1), p => p.Hours(.02), p => p.Hours(1)],
        [p => p.Loses(LetterDay.Asker), p => p.Runs(1), p => p.Says(LetterMap.Wife, LetterAsking.Wrong), p => p.Says(LetterMap.Wife, LetterAsking.No), p => p.Hours(.02), p => p.Hours(3)],
        [p => p.Promises(), p => p.Loses(LetterDay.Receiver), p => p.Runs(1), p => p.Hours(1), p => p.Loses(LetterDay.Receiver), p => p.Runs(1), p => p.Hours(2)],
        [p => p.Loses(LetterDay.Receiver), p => p.Runs(1), p => p.Hours(4.02), p => p.Loses(LetterDay.Receiver), p => p.Runs(1), p => p.Hours(1)],
    ];

    /// <summary>However it is cut and saved it comes to the same.</summary>
    [Fact]
    public void A_save_at_any_moment_changes_nothing()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            Assert.Equal(Play(seed, false), Play(seed, true));
        }

        static string Play(int seed, bool saves)
        {
            Random random = new(seed);
            Player player = new();
            player.Says(LetterMap.Smith, LetterAsking.Wrong, seed % 3 == 0 ? LetterAsking.No : LetterAsking.Yes);
            for (int i = 0; i < 40; i++)
            {
                player.Hours(random.NextDouble());
                if (random.Next(12) == 0) player.Loses(player.Quest.Kind.Parts[random.Next(player.Quest.Kind.Parts.Count)].Name);
                if (random.Next(3) == 0) player.MeansWell();
                if (saves) player = new(player.Saved());
            }
            return $"{player.State} {player.Quest.EndedAt:0.000} {string.Join("; ", player.Game.TheLetter.History.Lines.Select(line => $"{line.What} {line.At:0.000}"))}";
        }
    }

    /// <summary>The page of the journal says only what the player has seen or been told.</summary>
    [Fact]
    public void The_journal_says_what_the_player_knows_and_from_whom()
    {
        Player player = new();
        Assert.Null(player.Page);
        player.Promises().Hours(2.2);
        Assert.DoesNotContain("farm", player.Page);
        player.Goes(LetterMap.AtHerHouse.Feet).Says(LetterMap.Weaver, LetterAsking.WhereIsShe);
        Assert.Contains("moved to the farm, at 11:00, says the weaver", player.Page);
        player.Goes(LetterMap.AtTheSmithy);
        player.Day.Kills(LetterMap.Daughter, "a test");
        player.Runs(1);
        Assert.DoesNotContain("dead", player.Page);
        player.Goes(LetterMap.AtTheFarm.Feet).Runs(1);
        Assert.Contains("Her daughter is dead", player.Page);
        player.Says(LetterMap.Sister, LetterAsking.Hand);
        player.Goes(LetterMap.AtTheSmithy).Says(LetterMap.Smith, LetterAsking.SheHasIt);
        player.Runs(1);
        Assert.Contains("The smith knows that she has it, and I kept my word", player.Page);
    }

    /// <summary>When nobody is left whom it is for, nobody writes a second one. One that is still whole can be brought back.</summary>
    [Theory]
    [InlineData(true, LetterDay.GoneForGood)]
    [InlineData(false, LetterDay.BroughtBack)]
    public void With_nobody_left_whom_it_is_for_no_second_letter_is_written(bool burnt, string end)
    {
        Player player = new();
        player.Promises();
        player.Day.Kills(LetterMap.Sister, "a test");
        player.Runs(1);
        player.Day.Kills(LetterMap.Daughter, "a test");
        player.Runs(1);
        if (burnt) player.Day.Burns();
        player.Says(LetterMap.Smith, burnt ? LetterAsking.IsGone : LetterAsking.BringBack);
        Assert.Equal((end, TheLetter.Name, burnt), (player.Quest.End, player.Day.Paper.Latest, player.Day.Paper.History.IsOver));
    }

    /// <summary>It was he who asked, also once she has taken it up. The page says so, and what the player did with the letter.</summary>
    [Fact]
    public void The_journal_says_who_asked_and_what_was_done_with_the_letter()
    {
        Player player = new();
        player.Promises().Says(LetterMap.Pedlar, LetterAsking.Sell);
        Assert.Contains("I sold the letter to the pedlar, who stays until 17:00.", player.Page);
        player.Says(LetterMap.Pedlar, LetterAsking.Buy);
        Assert.Contains("I bought the letter back.", player.Page);
        player.Day.Kills(LetterMap.Smith, "a test");
        player.Runs(1);
        Assert.Contains("The smith wants a letter taken to his sister.", player.Page);
        Assert.Contains("The smith is dead. It is the smith's wife now who wants to hear of it.", player.Page);
        player.Day.Burns();
        Assert.Contains("I burnt the letter.", player.Page);
    }

    /// <summary>A step in which nothing happens makes no new memory, whether somebody is on the way or not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_step_makes_no_new_memory(bool walks)
    {
        Player player = new();
        if (walks) player.Hours(1.003);
        Assert.Equal(walks, player.Day.IsWalking(LetterMap.Sister));
        long least = long.MaxValue;
        for (int i = 0; i < 200; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            player.Game.Step(1 / 60d, LetterMap.AtTheSmithy);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }

    private sealed class Player
    {
        internal Player(HousesSave? saved = null)
        {
            Game = new(saved: saved, helpers: LetterMap.Neighbours, letter: true);
            feet = saved?.Feet ?? LetterMap.AtTheSmithy;
            if (saved is null) Runs(1 / 60d);
        }

        private Vector3 feet;
        internal HousesGame Game { get; }
        internal LetterDay Day => Game.Day!;
        internal Quest Quest => Day.Quest!;
        internal string? Page => new LetterPages(Day).Find(LetterPages.OfTheLetter)?.Words;
        internal HousesSave Saved() => JsonSerializer.Deserialize<HousesSave>(JsonSerializer.Serialize(Game.Save(feet, 0), AsJson.Whole), AsJson.Whole)!;

        /// <summary>What it waits for, what it has, where the letter is and what everybody is about.</summary>
        internal string State => $"[{Quest.End ?? string.Join(", ", Quest.Waits.Concat(Quest.Limits))}] {string.Join(", ", Quest.Kind.Parts.Select(part => $"{part.Name}: {(Quest.Holds(part.Name) ? Quest[part.Name] : "-")}"))}, answer {Quest.Answer}, letter {Game.TheLetter.With ?? Game.Letter.ToString()}, {string.Join(", ", LetterMap.Places.Keys.Select(who => Day.IsUp(who) ? Day.ErrandOf(who) is string errand ? $"{who} {errand}" : null : $"{who} dead").OfType<string>())}";

        internal Player Goes(Vector3 to)
        {
            feet = to;
            return Runs(1 / 60d);
        }

        internal Player Runs(double seconds)
        {
            for (double gone = 0; gone < seconds - 1e-9; gone += .5) Game.Step((float)Math.Min(.5, seconds - gone), feet);
            return this;
        }

        internal Player Hours(double hours)
        {
            Game.Pass(hours * LetterMap.Hour);
            return Runs(1 / 60d);
        }

        internal bool Offers(string who, string topic) => Day.Asking.Offers(who, topic);

        internal string Says(string who, params string[] topics)
        {
            string words = "";
            foreach (string topic in topics)
            {
                Said? said = Offers(who, topic) ? Day.Asking.Ask(who, topic) : null;
                Assert.True(said is not null, $"{topic} can't be said to the {who} in {State}: {Day.Asking.WhyNot(who)}");
                words = said.Words;
            }
            Runs(1 / 60d);
            return words;
        }

        internal Player Promises()
        {
            Says(Quest.Asker!, LetterAsking.Wrong, LetterAsking.Yes);
            return this;
        }

        internal Player Puts(int? drawer)
        {
            Day.PutsDown(drawer);
            return Runs(1 / 60d);
        }

        /// <summary>What the quest has for a part is lost in the world, if it can be now.</summary>
        internal bool Loses(string part)
        {
            if (!Quest.IsOpen || !Quest.Holds(part)) return false;
            string has = Quest[part]!;
            switch (part)
            {
                case LetterDay.Home:
                    return Day.MovesNow() is null;
                case LetterDay.TheLetterItself:
                    if (Game.TheLetter.History.IsOver) return false;
                    Game.TheLetter.Ends(RustyWorlds.Containers.Became.Lost, Game.Clock.Now);
                    return true;
                default:
                    if (!Day.IsUp(has)) return false;
                    Day.Kills(has, "a test");
                    return true;
            }
        }

        /// <summary>Goes about it as somebody would who wants to help, and says and does whatever can be done next.</summary>
        internal void MeansWell()
        {
            if (Quest.Asker is string asker && Day.IsUp(asker))
            {
                if (Quest.Answer == QuestAnswer.None && Day.IsAsked && Offers(asker, LetterAsking.Yes)) Says(asker, LetterAsking.Yes);
                else if (Offers(asker, LetterAsking.Wrong) && !Day.IsAsked) Says(asker, LetterAsking.Wrong);
                foreach (string topic in (string[])[LetterAsking.SheHasIt, LetterAsking.IsGone]) if (Offers(asker, topic)) Says(asker, topic);
            }
            foreach (string who in (string[])[LetterMap.Weaver, LetterMap.Daughter])
                foreach (string topic in (string[])[LetterAsking.WhereIsShe, LetterAsking.WhereIsIt]) if (Offers(who, topic)) Says(who, topic);
            if (Game.Letter is LetterIs.OnTheGround or LetterIs.WithANeighbour && Quest.Answer == QuestAnswer.Yes) Game.TakeLetter(feet);
            if (Offers(LetterMap.Pedlar, LetterAsking.Buy) && Day.Coins >= LetterDay.Price) Says(LetterMap.Pedlar, LetterAsking.Buy);
            if (Day.For is string she && Offers(she, LetterAsking.Hand)) Says(she, LetterAsking.Hand);
            else if (Day.For is null && Quest.Asker is string back && Day.IsUp(back) && Offers(back, LetterAsking.BringBack)) Says(back, LetterAsking.BringBack);
        }
    }
}
