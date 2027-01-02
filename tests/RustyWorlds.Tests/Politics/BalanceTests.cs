
using RustyWorlds.Politics;

namespace RustyWorlds.Tests.Politics;

public sealed class BalanceTests
{
    /// <summary>The two crowns and a guild that keeps the balance, whose Force arrives through the march; its coin comes regardless.</summary>
    private static BoardSetup Arbitrated(string? marchAllegiance = "west") => TestBoards.TwoCrowns(marchAllegiance: marchAllegiance)
        .WithGuild([new SeatGrant(Resource.Force, 1, 1), new SeatGrant(Resource.Coin, 1, 1)]) is var setup
            ? setup with { Seats = [.. setup.Seats.Select(seat => seat.Id == "guild" ? seat with { Reserves = "march", Arbiter = true } : seat)] }
            : setup;

    [Fact]
    public void Deliveries_stop_once_the_reserves_point_has_been_contested_four_weeks_running_and_resume_when_it_lifts()
    {
        Board board = TestBoards.Create(Arbitrated());
        Assert.True(Paid(BoardTurn.Play(board), Resource.Force));
        board.AddCondition(board.Region("march"), new RegionCondition(ConditionKind.Raiders, null, 1, null, board.Turn, board.Turn + 100));

        TurnTrace[] contested = [.. Enumerable.Range(0, Balance.ReservesBite - 1).Select(_ => BoardTurn.Play(board))];
        board.AdjustResource(board.Seat("guild"), Resource.Coin, -Board.ResourceLimit);
        contested = [.. contested, BoardTurn.Play(board)];

        Assert.All(contested[..^1], turn => Assert.True(Paid(turn, Resource.Force)));
        Assert.False(Paid(contested[^1], Resource.Force));
        Assert.True(Paid(contested[^1], Resource.Coin));
        Assert.Contains(new BoardChange("guild", "reserves", "open", "cut"), contested[^1].Upkeep);

        board.RemoveConditions(board.Region("march"), ConditionKind.Raiders);
        TurnTrace lifted = BoardTurn.Play(board);

        Assert.True(Paid(lifted, Resource.Force));
        Assert.Contains(new BoardChange("guild", "reserves", "cut", "open"), lifted.Upkeep);
    }

    /// <summary>
    /// A crown whose Force arrives through its march: its capital's Force income stops in the same week as everything
    /// else once the march has been contested four weeks running, and comes back in the week the contest lifts.
    /// </summary>
    [Fact]
    public void A_cut_stops_and_a_reopening_restores_the_Force_of_held_land_in_the_same_week_as_the_rest()
    {
        BoardSetup setup = TestBoards.TwoCrowns();
        Board board = TestBoards.Create(setup with { Seats = [.. setup.Seats.Select(seat => seat.Id == "west" ? seat with { Reserves = "march" } : seat)] });
        Assert.True(Paid(BoardTurn.Play(board), Resource.Force, "west"));
        board.AddCondition(board.Region("march"), new RegionCondition(ConditionKind.Raiders, null, 1, null, board.Turn, board.Turn + 100));

        TurnTrace[] contested = [.. Enumerable.Range(0, Balance.ReservesBite).Select(_ => BoardTurn.Play(board))];

        Assert.All(contested[..^1], turn => Assert.True(Paid(turn, Resource.Force, "west")));
        Assert.False(Paid(contested[^1], Resource.Force, "west"));
        Assert.Contains(new BoardChange("west", "reserves", "open", "cut"), contested[^1].Upkeep);

        board.RemoveConditions(board.Region("march"), ConditionKind.Raiders);
        board.AdjustResource(board.Seat("west"), Resource.Force, -Board.ResourceLimit);
        TurnTrace lifted = BoardTurn.Play(board);

        Assert.Contains(new BoardChange("west", "reserves", "cut", "open"), lifted.Upkeep);
        Assert.True(Paid(lifted, Resource.Force, "west"));
    }

    [Fact]
    public void A_hostile_seat_out_influencing_the_receiver_contests_its_reserves_point()
    {
        Board board = TestBoards.Create(Arbitrated());
        Seat guild = board.Seat("guild");
        Assert.False(Balance.Contested(board, guild));

        board.AdjustInfluence(board.Region("march"), board.Seat("east"), 1);
        Assert.False(Balance.Contested(board, guild));

        board.AdjustRelation(guild, board.Seat("east"), Supply.Hostile);
        Assert.True(Balance.Contested(board, guild));

        board.AdjustInfluence(board.Region("march"), guild, 1);
        Assert.False(Balance.Contested(board, guild));
    }

    [Fact]
    public void A_seat_leads_only_once_it_has_pulled_ahead_and_an_arbiter_never_leads()
    {
        Board even = TestBoards.Create(Arbitrated(marchAllegiance: null));
        Board ahead = TestBoards.Create(Arbitrated());

        Assert.Null(Balance.FindLeader(even));
        Assert.Equal("west", Balance.FindLeader(ahead)?.Id);
        Assert.True(Prestige.Total(ahead, ahead.Seat("west")) - Prestige.Total(ahead, ahead.Seat("east")) >= Balance.LeadMargin);
    }

    [Fact]
    public void Each_season_every_relation_with_the_leader_drifts_towards_coolness()
    {
        Board board = TestBoards.Create(TestBoards.TwoCrowns().WithGuild());
        board.AdjustRelation(board.Seat("guild"), board.Seat("east"), 1);
        board.Turn = BoardTurn.SeasonWeeks - 1;

        IReadOnlyList<BoardChange> upkeep = BoardTurn.Play(board).Upkeep;

        Assert.Equal("west", board.Leader);
        Assert.Contains(new BoardChange("east", "relation:west", "0", "-1"), upkeep);
        Assert.Contains(new BoardChange("guild", "relation:west", "0", "-1"), upkeep);
        Assert.Contains(new BoardChange("east", "relation:guild", "1", "0"), upkeep);
    }

    [Fact]
    public void Trouble_that_may_fall_anywhere_falls_twice_as_often_on_the_leaders_regions()
    {
        WorldCard plague = new("plague", "Plague", ConditionKind.Plague, 1, 1, WorldTarget.AnyRegion);
        Board board = Board.Create(TestBoards.TwoCrowns(), new CardSet([.. TestBoards.Cards.Cards.Where(card => card.Seat is null)], [plague]), seed: 3);
        board.SetLeader(board.Seat("west"));

        int west = 0;
        const int Turns = 600;
        for (int turn = 0; turn < Turns; turn++)
            if (board.TurnWorldCard() is (_, Region region) && region.Allegiance == "west") west++;

        Assert.InRange((double)west / Turns, 0.75, 0.85);
    }

    [Fact]
    public void An_arbiter_loses_for_each_war_and_brokers_a_truce_with_any_principal_it_is_not_hostile_to()
    {
        Board board = TestBoards.Create(TestBoards.Frontier(relation: -3).WithGuild().Rich("guild") is var setup
            ? setup with { Seats = [.. setup.Seats.Select(seat => seat.Id == "guild" ? seat with { Arbiter = true } : seat)] }
            : setup);
        Seat guild = board.Seat("guild");
        int before = Prestige.Bearing(board, guild);
        board.Turn = 1;
        Wars.Check(board);
        War war = Assert.Single(board.Wars);

        Assert.Equal(before - Balance.WarCost, Prestige.Bearing(board, guild));
        board.AddWeariness(war, "west", Wars.BrokerWeariness);
        board.AddWeariness(war, "east", Wars.BrokerWeariness);
        Assert.True(Wars.MayBroker(board, board.War(war.Id), guild));
        board.AdjustRelation(guild, board.Seat("east"), Supply.Hostile);
        Assert.False(Wars.MayBroker(board, board.War(war.Id), guild));
    }

    [Fact]
    public void An_arbiter_loses_half_the_gap_between_the_strongest_crown_and_the_weakest()
    {
        Board board = TestBoards.Create(Arbitrated());
        int gap = Prestige.Total(board, board.Seat("west")) - Prestige.Total(board, board.Seat("east"));

        Assert.True(gap > 0);
        Assert.Equal(-gap / 2, Balance.Arbitration(board, board.Seat("guild")));
        Assert.Equal(0, Balance.Arbitration(board, board.Seat("west")));
    }

    [Fact]
    public void Sowing_discord_cools_a_friend_of_the_leader_towards_it()
    {
        Board board = TestBoards.Create(Arbitrated().Rich("guild"));
        Seat guild = board.Seat("guild");
        board.SetLeader(board.Seat("west"));
        board.AdjustRelation(board.Seat("east"), board.Seat("west"), 2);

        Assert.False(SowDiscord.Playable(board, guild, ["guild"]));
        Assert.True(SowDiscord.Playable(board, guild, ["east"]));
        SowDiscord.Play(board, guild, ["east"]);

        Assert.Equal(0, board.Relation("east", "west"));
        Assert.False(SowDiscord.Playable(board, guild, ["east"]));
    }

    [Fact]
    public void An_arbiter_backs_the_weakest_crown_and_whoever_opposes_an_outsider()
    {
        BoardSetup arbitrated = Arbitrated().Rich("guild");
        BoardSetup setup = arbitrated with
        {
            Seats = [.. arbitrated.Seats, new SeatSetup("cult", "Cult", SeatKind.Power, "cult-holder", null, 4, 4, 4, [CardFamily.Shadow, CardFamily.Arcane], Outsider: true)],
            Personas = new Dictionary<string, Persona>(arbitrated.Personas) { ["cult-holder"] = new(new Dictionary<GoalKind, int>(), Risk: Persona.RiskLimit) },
        };
        Board board = TestBoards.Create(setup);
        Seat guild = board.Seat("guild");

        Assert.Equal(["east"], Balance.Underdogs(board, guild).Select(seat => seat.Id));

        board.AdjustRelation(board.Seat("west"), board.Seat("cult"), Supply.Hostile);
        Assert.Equal(["west", "east"], Balance.Underdogs(board, guild).Select(seat => seat.Id));

        int coin = board.Seat("east").Coin;
        QuietBacking.Play(board, guild, ["east"]);
        Assert.Equal(coin + 3, board.Seat("east").Coin);
        Assert.False(QuietBacking.Playable(board, guild, ["cult"]));
        Assert.False(QuietBacking.Playable(board, board.Seat("west"), ["east"]));
    }

    private static readonly Card SowDiscord = new("sow-discord", "Sow Discord", CardFamily.Arbitration, 0, 1, 2, CardTarget.LeaderFriend, Visibility.Secret,
        [new(CardEffectKind.Estrange, 2)]);

    private static readonly Card QuietBacking = new("quiet-backing", "Quiet Backing", CardFamily.Arbitration, 0, 0, 2, CardTarget.Underdog, Visibility.Secret,
        [new(CardEffectKind.Fund, 3, Resource.Coin)]);

    /// <summary>
    /// Raiders kept on the roads around the arbiter's reserves point: its Force runs dry and its countermoves fall off.
    /// </summary>
    [Fact]
    public void When_the_arbiters_reserves_point_is_kept_contested_its_interventions_fall_off()
    {
        (int freeInterventions, _) = Play(contest: false);
        (int starvedInterventions, int cutWeeks) = Play(contest: true);

        Assert.True(cutWeeks > TurnTrace.TurnsIn(Years) - Balance.ReservesBite - 1);
        Assert.True(starvedInterventions < freeInterventions, $"{starvedInterventions} interventions starved, {freeInterventions} free");
    }

    private const int Years = 6;

    /// <summary>The valley table for <see cref="Years"/> years, with raiders laid every week at the reserves point if <paramref name="contest"/>.</summary>
    private static (int Interventions, int CutWeeks) Play(bool contest)
    {
        BoardSetup table = TestBoards.ValleyTable();
        CardSet cards = TestBoards.ValleyCards();
        Board board = Board.Create(table, cards);
        Seat arbiter = board.Seat("warden");
        Dictionary<string, Card> byId = cards.Cards.ToDictionary(card => card.Id);
        int interventions = 0, cut = 0;
        for (int turn = 0; turn < TurnTrace.TurnsIn(Years); turn++)
        {
            if (contest) board.AddCondition(board.Region("north-keep"), new RegionCondition(ConditionKind.Raiders, null, 1, null, board.Turn, board.Turn + 2));
            TurnTrace trace = BoardTurn.Play(board);
            interventions += trace.Moves.Count(move => move.Seat == "warden" && byId.TryGetValue(move.Card, out Card? card)
                && card.Family == CardFamily.Arbitration);
            if (Balance.ReservesCut(arbiter)) cut++;
        }
        return (interventions, cut);
    }

    private static bool Paid(TurnTrace turn, Resource resource, string seat = "guild") =>
        turn.Upkeep.Any(change => change.Subject == seat && change.Field == resource.ToString().ToLowerInvariant()
            && int.Parse(change.To, System.Globalization.CultureInfo.InvariantCulture) > int.Parse(change.From, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Disabling_rubber_banding_clears_leader_skips_leader_drift_and_prevents_leader_penalties()
    {
        Board board = TestBoards.Create(TestBoards.TwoCrowns().WithGuild());
        board.SetLeader(board.Seat("west"));
        board.AdjustRelation(board.Seat("guild"), board.Seat("east"), 1);
        board.Turn = BoardTurn.SeasonWeeks - 1;

        IReadOnlyList<BoardChange> upkeep = BoardTurn.Play(board, BoardTurnOptions.NoRubberBanding).Upkeep;

        // Pre-existing leader is cleared and no seat is re-tagged as leader despite west's prestige margin.
        Assert.Null(board.Leader);
        Assert.Contains(new BoardChange("west", "leader", "west", "none"), upkeep);
        Assert.Equal("west", Balance.FindLeader(board)?.Id);

        // Seasonal drift still pulls non-zero relations toward 0, but LeaderDrift (-1) never runs on west.
        Assert.DoesNotContain(upkeep, change => change is { Subject: "east", Field: "relation:west" });
        Assert.DoesNotContain(upkeep, change => change is { Subject: "guild", Field: "relation:west" });
        Assert.Contains(new BoardChange("east", "relation:guild", "1", "0"), upkeep);

        // Leader-targeting cards have no legal targets while Board.Leader is null.
        board.AdjustRelation(board.Seat("east"), board.Seat("west"), 2);
        Assert.Empty(Balance.LeadersFriends(board));
        Assert.False(SowDiscord.Playable(board, board.Seat("guild"), ["east"]));

        Card strikeLeader = new("strike-leader", "Strike Leader", CardFamily.Arbitration, 0, 0, 1, CardTarget.Leader, Visibility.Public,
            [new(CardEffectKind.Take, 1, Resource.Coin)]);
        Assert.Empty(strikeLeader.Candidates(board, board.Seat("guild")));
        Assert.False(strikeLeader.Playable(board, board.Seat("guild"), ["west"]));
    }

    [Fact]
    public void Without_a_leader_harmful_world_cards_fall_uniformly_without_leader_double_weighting()
    {
        WorldCard plague = new("plague", "Plague", ConditionKind.Plague, 1, 1, WorldTarget.AnyRegion);
        Board board = Board.Create(TestBoards.TwoCrowns(), new CardSet([.. TestBoards.Cards.Cards.Where(card => card.Seat is null)], [plague]), seed: 3);
        Assert.Null(board.Leader);

        // West holds 2 of 3 regions (west-capital, march), so uniform weighting gives ~2/3 (~0.67) rather than 4/5 (0.80).
        int west = 0;
        const int Turns = 600;
        for (int turn = 0; turn < Turns; turn++)
            if (board.TurnWorldCard() is (_, Region region) && region.Allegiance == "west") west++;

        Assert.InRange((double)west / Turns, 0.60, 0.73);
    }

    [Fact]
    public void Without_a_leader_an_arbiter_does_not_treat_the_leading_seat_as_a_rival_in_MoveChooser()
    {
        Card tax = new("tax-leader", "Tax Leader", CardFamily.Trade, 0, 0, 0, CardTarget.OtherSeat, Visibility.Public,
            [new(CardEffectKind.Take, 1, Resource.Coin)]);
        CardSet cards = new([.. TestBoards.Cards.Cards, tax], []);

        Board withLeader = Board.Create(Arbitrated().Rich("guild"), cards);
        withLeader.AdjustRelation(withLeader.Seat("guild"), withLeader.Seat("west"), 2);
        withLeader.SetLeader(withLeader.Seat("west"));
        withLeader.Deck(withLeader.Seat("guild")).SetHand([tax]);

        Board withoutLeader = Board.Create(Arbitrated().Rich("guild"), cards);
        withoutLeader.AdjustRelation(withoutLeader.Seat("guild"), withoutLeader.Seat("west"), 2);
        withoutLeader.SetLeader(null);
        withoutLeader.Deck(withoutLeader.Seat("guild")).SetHand([tax]);

        int scoreWithLeader = MoveChooser.Options(withLeader, withLeader.Seat("guild"))
            .Single(option => option.Card == "tax-leader" && option.Targets.SequenceEqual(["west"])).Score;
        int scoreWithoutLeader = MoveChooser.Options(withoutLeader, withoutLeader.Seat("guild"))
            .Single(option => option.Card == "tax-leader" && option.Targets.SequenceEqual(["west"])).Score;

        // With leader set, the arbiter weights west's loss as a rival's (+2 per point lost); without leader, west is friendly (0).
        Assert.True(scoreWithLeader > scoreWithoutLeader, $"expected leader bias ({scoreWithLeader}) > no leader ({scoreWithoutLeader})");
    }

    [Fact]
    public void Disabling_rubber_banding_lets_a_leading_seat_snowball_over_a_multi_turn_run()
    {
        WorldCard plague = new("plague", "Plague", ConditionKind.Plague, 1, 4, WorldTarget.AnyRegion);
        CardSet cards = new(TestBoards.Cards.Cards, [plague]);
        BoardSetup setup = TestBoards.TwoCrowns().WithGuild();
        const int RunYears = 3;

        Board noRubber = Board.Create(setup, cards, seed: 11);
        int startLead = Prestige.Total(noRubber, noRubber.Seat("west")) - Prestige.Total(noRubber, noRubber.Seat("east"));
        Assert.True(startLead >= Balance.LeadMargin);

        for (int turn = 0; turn < TurnTrace.TurnsIn(RunYears); turn++)
        {
            BoardTurn.Play(noRubber, BoardTurnOptions.NoRubberBanding);
            Assert.Null(noRubber.Leader);
        }

        GameBalance reportNoRubber = BalanceReport.Play(setup, cards, seed: 11, years: RunYears, BoardTurnOptions.NoRubberBanding);
        GameBalance reportDefault = BalanceReport.Play(setup, cards, seed: 11, years: RunYears, BoardTurnOptions.Default);

        // Zero weeks tagged as leader when rubber-banding is off; leader was tagged under default rules.
        Assert.All(reportNoRubber.WeeksLeading.Values, weeks => Assert.Equal(0, weeks));
        Assert.True(reportDefault.WeeksLeading["west"] > 0);

        // West stays decisively ahead without rubber-banding and holds a stronger lead than with rubber-banding.
        int endLeadNoRubber = reportNoRubber.Prestige["west"] - reportNoRubber.Prestige["east"];
        int endLeadDefault = reportDefault.Prestige["west"] - reportDefault.Prestige["east"];
        Assert.True(endLeadNoRubber > 0, $"expected west to stay ahead without rubber-banding, got lead {endLeadNoRubber}");
        Assert.True(endLeadNoRubber > endLeadDefault,
            $"expected larger lead without rubber-banding ({endLeadNoRubber}) than with rubber-banding ({endLeadDefault})");
    }
}

/// <summary>The generic valley table played from fixed seeds for ten years, once for every balance report check here.</summary>
public sealed class ValleyBalanceRuns
{
    public IReadOnlyList<GameBalance> Games { get; } = BalanceReport.Run(TestBoards.ValleyTable(), TestBoards.ValleyCards(), [1, 2], years: 10);
}

public sealed class BalanceBandTests(ValleyBalanceRuns run) : IClassFixture<ValleyBalanceRuns>
{
    [Fact]
    public void Balance_report_measures_multi_year_politics_without_throwing_and_formats_output()
    {
        Assert.Equal(2, run.Games.Count);
        Assert.All(run.Games, game =>
        {
            Assert.Equal(10, game.Years);
            Assert.Equal(TestBoards.ValleyTable().Seats.Count, game.Prestige.Count);
            Assert.Single(game.IndependentsByDecade);
            Assert.True(game.Wars > 0 || game.Feuds > 0, "expected wars or feuds over ten years");
            Assert.True(game.AllegianceChanges > 0, "expected allegiance changes over ten years");
            Assert.True(game.Interventions > 0, "expected arbiter interventions over ten years");
        });

        using StringWriter writer = new();
        BalanceReport.Write(writer, TestBoards.ValleyTable(), run.Games);
        string text = writer.ToString();
        Assert.Contains("politics balance: 2 seeds x 10 years", text, StringComparison.Ordinal);
        Assert.Contains("warden: interventions a year", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_seat_plays_cards_of_more_than_one_family()
    {
        Assert.All(run.Games, game => Assert.All(game.Families, seat => Assert.True(seat.Value.Count > 1, seat.Key)));
    }
}
