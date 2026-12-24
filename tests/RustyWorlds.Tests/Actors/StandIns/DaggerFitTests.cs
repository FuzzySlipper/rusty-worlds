using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors.StandIns;

/// <summary>Whether Rusty Dagger's person and creature fit, fact by fact, through a save as text.</summary>
public sealed class DaggerFitTests
{
    private const string Tavern = "Daggerfall/The Rusty Ogre", Dungeon = "Daggerfall/Castle Necromoghan";
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly ActorOrigin Barkeep = ActorOrigin.Seeded(Tavern, "fixed:12"), Lady = ActorOrigin.Named("Lady Brisienna"), Sellsword = ActorOrigin.Named("Aldric");

    [Fact]
    public void A_persons_number_fits_the_games_own_and_is_the_same_in_every_game()
    {
        ActorId one = new DaggerStandIn().Ledger.Know(Barkeep), two = new DaggerStandIn().Ledger.Know(Barkeep);
        Assert.Equal(one, two);
        Assert.True((long)one.Value > 0);
    }

    [Theory]
    [InlineData("at site")]
    [InlineData("with party")]
    [InlineData("on overland band")]
    [InlineData("off stage")]
    [InlineData("dead")]
    [InlineData("removed")]
    public void Each_place_a_person_can_be_is_said_and_saved(string where)
    {
        DaggerStandIn game = Tended(out ActorId barkeep, out ActorId lady);
        switch (where)
        {
            case "at site": game.Roster.Send(barkeep, Whereabouts.At(new Spot(Dungeon, new(5, -20, 5), 1))); break;
            case "with party": game.Roster.Send(barkeep, Whereabouts.InCompanyOf(lady)); break;
            case "on overland band": game.Roster.Send(barkeep, Whereabouts.DirectedBy("band 7")); break;
            case "off stage": game.Roster.Send(barkeep, Whereabouts.Nowhere("off stage")); break;
            case "dead": game.Harm.KillOnPurpose(barkeep, "a quest"); break;
            default: game.Roster.Remove(barkeep, "a quest"); break;
        }
        game.Roster.Step(1);
        game = Loaded(game);
        Belong(game);
        (string? place, Fate fate, Presence presence) = where switch
        {
            "at site" => (Dungeon, Fate.Alive, Presence.Away),
            "with party" => (Tavern, Fate.Alive, Presence.Awake),
            "on overland band" => ("the road", Fate.Alive, Presence.Away),
            "off stage" => ((string?)null, Fate.Alive, Presence.Away),
            // The body lies where it fell.
            "dead" => (Tavern, Fate.Dead, Presence.Asleep),
            _ => (null, Fate.Removed, Presence.Away),
        };
        Assert.Equal((place, fate, presence), (game.Roster.Where(barkeep)?.Place, game.Ledger.FateOf(barkeep), game.Roster.PresenceOf(barkeep)));
    }

    [Fact]
    public void Someone_never_met_can_be_vouched_for_and_is_not_made_for_it()
    {
        DaggerStandIn game = new();
        ActorId stranger = game.Ledger.Know(ActorOrigin.Named("Medora"));
        game.Ledger.Note(stranger, new DaggerNotes(Referrals: ["the Archmagister sent you"], Disposition: 10));
        game = Loaded(game);
        Assert.Equal(["the Archmagister sent you"], game.Ledger.NotesOf(stranger)!.Referrals!);
        Assert.Equal(10, game.Ledger.NotesOf(stranger)!.Disposition);
        Assert.Empty(game.Store.Query(EngineComponentTypes.Transform));
        LedgerEntry<DaggerChanges, DaggerNotes> entry = Assert.Single(game.Ledger.Read().Entries);
        Assert.Equal((null, null, Fate.Alive), (entry.Kept, entry.Where, entry.Fate));
    }

    [Fact]
    public void The_law_keeps_a_civilian_from_harm_and_the_story_keeps_someone_from_death()
    {
        DaggerStandIn game = Tended(out ActorId barkeep, out ActorId lady);
        Assert.Equal(0, game.Harm.Hurt(barkeep, Blow.Everything("sword")).Amount);
        Assert.True(game.Harm.Hurt(lady, Blow.Everything("sword")).WentDown);
        game.Outlaw = true;
        Assert.True(game.Harm.Hurt(barkeep, Blow.Everything("sword")).Died);
        Assert.Equal((Fate.Down, Fate.Dead), (game.Ledger.FateOf(lady), game.Ledger.FateOf(barkeep)));
    }

    [Fact]
    public void A_contract_and_the_betrayal_of_it_go_with_the_person()
    {
        DaggerStandIn game = Tended(out _, out ActorId lady);
        ActorId sellsword = game.Ledger.Know(Sellsword);
        game.Written[Sellsword] = (HarmPolicy.Combatant, "fighters guild");
        game.Roster.Belong(Tavern, [new(Sellsword, new Spot(Tavern, new(3, 0, 3)))]);
        game.Roster.Step(1);
        game.Ledger.Note(sellsword, new DaggerNotes(Level: 6, Contract: new PartyContract(DailyWage: 40, PaidThroughDay: 3)));
        game.Roster.TryGet(sellsword, out Actor? actor);
        actor!.Replace(new Side("party"));
        game.Roster.Send(sellsword, Whereabouts.InCompanyOf(lady));
        game.Roster.Step(2);
        game = Loaded(game);
        Belong(game);
        Assert.Equal((Presence.Awake, "party", 40), (game.Roster.PresenceOf(sellsword), Part<Side>(game, sellsword).Name, game.Ledger.NotesOf(sellsword)!.Contract!.DailyWage));

        // Unpaid, he turns on her.
        DaggerNotes notes = game.Ledger.NotesOf(sellsword)!;
        game.Ledger.Note(sellsword, notes with { Contract = notes.Contract! with { Betrayed = true } });
        game.Ledger.Hold(sellsword, lady, Attitude.Hostile);
        game.Roster.Send(sellsword, Whereabouts.At(game.Roster.Where(sellsword)!.Value));
        game.Roster.Step(3);
        game = Loaded(game);
        Belong(game);
        Assert.Equal((Attitude.Hostile, true), (game.Sides.Of(sellsword, lady), game.Ledger.NotesOf(sellsword)!.Contract!.Betrayed));
    }

    [Fact]
    public void A_person_stands_where_they_stood_when_the_engine_has_moved_the_origin()
    {
        DaggerStandIn game = Tended(out ActorId barkeep, out _);
        Spot stood = game.Roster.Where(barkeep)!.Value;
        // As the Engine's rebaser does it: every transform, and then the game's origin.
        Vector3 by = new(2048, 0, -1024);
        foreach (ActorId who in game.Roster.Here)
        {
            game.Roster.TryGet(who, out Actor? actor);
            Transform transform = game.Store.Get(actor!.Entity, EngineComponentTypes.Transform);
            game.Store.Set(actor.Entity, EngineComponentTypes.Transform, transform with { Translation = transform.Translation - by });
        }
        game.Origin += by;
        game.Roster.OriginMoved();
        Assert.Equal(stood, game.Roster.Where(barkeep)!.Value);
        Assert.Equal(stood.Feet - by, game.Roster.StandingOf(barkeep).Feet);
    }

    [Fact]
    public void A_creature_is_made_with_a_level_a_seed_and_a_gender_and_is_the_same_one_after_a_save()
    {
        DaggerStandIn game = new() { Site = Dungeon };
        ActorOrigin imp = ActorOrigin.Made("imp", Dungeon, seed: 8812);
        ActorId who = game.Roster.Make(imp, new Spot(Dungeon, new(1, -20, 1)));
        // Its number is known at once, so what it is made with is noted before it comes.
        game.Ledger.Note(who, new DaggerNotes(Level: 4, Gender: "female"));
        game.Roster.Step(1);
        Assert.Equal(14, HitsOf(game, who));
        game = Loaded(game, Dungeon);
        game.Roster.Belong(Dungeon, []);
        game.Roster.Step(1);
        Assert.Equal((imp, "female", 14.0), (game.Ledger.OriginOf(who), game.Ledger.NotesOf(who)!.Gender, HitsOf(game, who)));
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(who));
    }

    /// <summary>The Wabbajack: another creature with other numbers, but the same one, as badly hurt as before.</summary>
    [Fact]
    public void A_creature_turned_into_another_keeps_its_number_and_the_hits_it_had_lost()
    {
        DaggerStandIn game = new() { Site = Dungeon };
        ActorId who = game.Roster.Make(ActorOrigin.Made("imp", Dungeon, 8812), new Spot(Dungeon, new(1, -20, 1)));
        game.Roster.Step(1);
        game.Harm.Hurt(who, new Blow(3, "sword"));
        game.Roster.TryGet(who, out Actor? actor);
        actor!.Replace(new Definition("imp", TurnedInto: "daedra"));
        game.Roster.Reshape(who, new Body(new(.35f, 1.8f)));
        game.Harm.Renew(who, DaggerStandIn.Numbers("daedra", 1), Renewal.Kept, "wabbajack");
        Assert.Equal(42 - 3, HitsOf(game, who));
        game = Loaded(game, Dungeon);
        game.Roster.Belong(Dungeon, []);
        game.Roster.Step(1);
        Assert.Equal(("daedra", Moves.Walks, 39.0), (Part<Definition>(game, who).Now, Part<Body>(game, who).Moves, HitsOf(game, who)));
    }

    [Fact]
    public void A_quests_foe_can_be_killed_away_from_the_player_and_dies_once()
    {
        DaggerStandIn game = new() { Site = Dungeon };
        ActorId foe = game.Roster.Make(ActorOrigin.Made("daedra", Dungeon, 1), new Spot(Dungeon, new(1, -20, 1)));
        game.Roster.Step(1);
        game.Roster.LeaveAll(Dungeon);
        game.Roster.Step(2);
        game.Site = Tavern;
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(foe));
        Assert.True(game.Harm.Hurt(foe, Blow.Everything("the quest's own")).Died);
        Assert.False(game.Harm.Hurt(foe, Blow.Everything("the quest's own")).Died);
        Assert.Single(game.Changes);

        game = Loaded(game, Dungeon);
        game.Roster.Belong(Dungeon, []);
        game.Roster.Step(3);
        Assert.Equal(Fate.Dead, game.Roster.StandingOf(foe).Fate);
    }

    [Fact]
    public void A_poison_waits_for_a_creature_left_behind_and_runs_while_the_player_rests_beside_it()
    {
        DaggerStandIn game = new() { Site = Dungeon };
        ActorId rat = game.Roster.Make(ActorOrigin.Made("rat", Dungeon, 1), new Spot(Dungeon, new(1, -20, 1)));
        game.Roster.Step(0);
        Part<Poison>(game, rat).Left = 40;
        game.Roster.Jump(10);
        Assert.Equal((5.0, 30.0), (HitsOf(game, rat), Part<Poison>(game, rat).Left));
        game.Roster.LeaveAll(Dungeon);
        game.Roster.Step(10);
        game = Loaded(game, Dungeon);
        game.Roster.Step(10_000);
        game.Roster.Belong(Dungeon, []);
        game.Roster.Step(10_000);
        Assert.Equal((5.0, 30.0), (HitsOf(game, rat), Part<Poison>(game, rat).Left));
        game.Roster.Jump(10_020);
        Assert.Equal((3.0, 10.0), (HitsOf(game, rat), Part<Poison>(game, rat).Left));
    }

    private static DaggerStandIn Tended(out ActorId barkeep, out ActorId lady)
    {
        DaggerStandIn game = new();
        Belong(game);
        (barkeep, lady) = (game.Ledger.Know(Barkeep), game.Ledger.Know(Lady));
        return game;
    }

    private static void Belong(DaggerStandIn game)
    {
        (game.Written[Barkeep], game.Written[Lady]) = ((HarmPolicy.LawProtectedCivilian, "people"), (HarmPolicy.Protected, "people"));
        game.Roster.Belong(Tavern, [new(Lady, new Spot(Tavern, new(4, 0, 1))), new(Barkeep, new Spot(Tavern, new(1, 0, 1), 1))]);
        game.Roster.Step(game.Roster.Now);
    }

    private static DaggerStandIn Loaded(DaggerStandIn game, string? site = null)
    {
        string text = JsonSerializer.Serialize(game.Ledger.Read(), Plain);
        DaggerStandIn loaded = new(JsonSerializer.Deserialize<LedgerState<DaggerChanges, DaggerNotes>>(text, Plain), game.Roster.Now);
        if (site is not null) loaded.Site = site;
        return loaded;
    }

    private static T Part<T>(DaggerStandIn game, ActorId who) where T : class => game.Roster.TryGet(who, out Actor? actor) ? actor.Get<T>() : throw new InvalidOperationException($"{who} isn't here.");

    private static double HitsOf(DaggerStandIn game, ActorId who)
    {
        using Visit visit = game.Roster.Visit(who);
        return visit.Actor.Get<Rusty.Engine.Mechanics.StatsComponent>().GetTrack(DaggerStandIn.Hits).Current;
    }
}
