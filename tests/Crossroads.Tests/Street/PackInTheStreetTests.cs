using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Street;

/// <summary>What docs/actions.md wants to see in Crossroads of using what is in your pack.</summary>
public sealed partial class StreetTests
{
    /// <summary>
    /// "Let me pause and drink a bunch of health potions" shouldn't pay off. A fox bites the player all the while. Whether they
    /// pause and drink three, look into a pack behind which the world waits, or drink one after the other in play, each takes its
    /// time before the next, they are bitten just as often meanwhile, and end with the same health.
    /// </summary>
    [Fact]
    public void Pausing_to_drink_a_row_of_potions_does_not_pay_off() => Play(stage =>
    {
        Dictionary<string, (double Left, int Steps)> came = [];
        foreach (string how in (string[])["in play", "paused", "behind a pack for which the world waits", "both", "paused, and it takes no time"])
        {
            Crossroads.Street.Street street = Fresh(stage);
            bool pauses = how.StartsWith("paused", StringComparison.Ordinal) || how == "both";
            stage.BehindLooking = how is "both" or "behind a pack for which the world waits" ? Behind.Waits : Behind.GoesOn;
            Biter fox = new(street, takes: how.EndsWith("no time", StringComparison.Ordinal) ? 0 : 1.5f);
            Has(street, Wares.Apple, 4);
            Stand(stage, "lever");
            street.Roster.Walk(fox.Who, stage.Player.Feet + Vector3.UnitZ, 0);
            int steps = 0;
            if (pauses) Assert.Null(stage.Ask(new("pause")));
            if (how != "in play") Assert.Null(stage.Ask(new("pack")));
            for (int i = 0; i < 3; i++)
            {
                Assert.Null(stage.Ask(new("drink", "apple")));
                if (how.EndsWith("no time", StringComparison.Ordinal)) continue;
                Assert.Equal(RefusalKind.NotReady, stage.Ask(new("drink", "apple"))?.Kind);
                Assert.Equal(pauses ? RefusalKind.QuestionWaiting : RefusalKind.NotReady, stage.Ask(new("jump"))?.Kind);
                for (; stage.Play.BusyWith is not null; steps++)
                {
                    Assert.True(stage.Step(default, Step));
                    fox.Step(Step);
                }
                // The fox hangs in mid-leap for as long as they go through their pack.
                if (how != "in play") for (int update = 0; update < 30; update++) Assert.False(stage.Step(default, Step));
            }
            stage.Hands!.Search!.Close();
            if (stage.Paused) Assert.Null(stage.Ask(new("pause")));
            Assert.Null(stage.Ask(new("pull", "lever")));
            Assert.Equal("1 apple", street.Carries(street.Player));
            Assert.Empty(street.Warned);
            came[how] = (fox.Health, steps);
        }
        Assert.Equal(270, came["in play"].Steps);
        Assert.True(came["in play"].Left < 20 + 3 * Biter.Heals - 10, $"The fox did too little: {came["in play"].Left}.");
        // That is what it would be worth if a game said that it takes no time.
        Assert.Equal((20 + 3 * Biter.Heals, 0), came["paused, and it takes no time"]);
        came.Remove("paused, and it takes no time");
        Assert.All(came.Values, one => Assert.Equal(came["in play"], one));
    });

    /// <summary>
    /// Wandering #11784: while the game is paused they can still sort, put down and use what is in their pack. Putting it down takes
    /// no time, and eating takes as long as ever. Anything else is refused and says so.
    /// </summary>
    [Fact]
    public void While_it_is_paused_they_have_their_pack_and_nothing_else() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Has(street, Wares.Apple, 3);
        Has(street, StreetGoods.Bread, 2);
        Assert.Null(Do(street, "chest", "open"));
        Stand(stage, "chest");
        for (int i = 0; i < 2; i++) Assert.Null(stage.Ask(new("search", "chest")));
        Assert.Null(stage.Ask(new("pause")));
        double played = stage.Played;
        Refused();
        Assert.Null(stage.Ask(new("drop", "apple", 2)));
        Assert.False(stage.Step(default, Step));
        Assert.Equal(played, stage.Played);
        Assert.Null(stage.Ask(new("eat", "bread")));
        Assert.Equal("The world is paused, but for what your hands are at.", stage.TimeInWords);
        Assert.Contains("Still at it: 2.0 s", stage.Hands!.Shown);
        // A second one has to wait for the first, by key as in words. All else stays refused by the pause.
        stage.Hands.Search!.Turn();
        while (stage.Hands.Search.Offered[stage.Hands.Search.Doing].Verb.Name != "eat") stage.Hands.Search.Another();
        Assert.Equal(RefusalKind.NotReady, Tap(stage.Hands)?.Kind);
        Assert.Equal("The world is held by the pause key.", stage.Ask(new("jump"))?.Why);
        Vector3 feet = stage.Player.Feet;
        Assert.Equal(120, UntilReady(stage));
        Assert.Equal((false, "The world is held by the pause key."), (stage.Step(default, Step), stage.TimeInWords));
        Assert.Null(Tap(stage.Hands));
        Assert.Equal("1 bread", street.Carries(street.Player));
        // The pause key in the midst of it stops that as well, and another goes on in play.
        for (int i = 0; i < 30; i++) Assert.True(stage.Step(default, Step));
        Assert.Null(stage.Ask(new("pause")));
        Assert.Equal((true, false), (stage.Paused, stage.Step(default, Step)));
        Assert.Null(stage.Ask(new("pause")));
        Assert.Equal("You are still at something else.", stage.Ask(new("take", "coin"))?.Why);
        Assert.Equal(30, UntilReady(stage));
        // Nothing they were refused comes after all.
        Assert.Equal((feet, false, false), (stage.Player.Feet, stage.Player.Crouched, stage.Player.InTheAir));
        Assert.Null(stage.Ask(new("take", "coin")));
        Assert.Empty(street.Warned);

        void Refused()
        {
            foreach (Asked asked in (Asked[])[new("take", "coin"), new("put", "bread"), new("shut", "chest"), new("jump"), new("crouch"), new("go", "chest"), new("go", "south", 1), new("hold", "back", 1)])
                Assert.Equal((asked, "The world is held by the pause key."), (asked, stage.Ask(asked)?.Why));
        }
    });

    /// <summary>
    /// Whoever has eaten stands still for as long as it takes, whatever they hold down, and can look about. That is so with their
    /// pack open or shut, and after a load what was left of it is still to come.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_eats_stands_still_until_it_is_down(bool waits) => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Has(street, StreetGoods.Bread, 2);
        Stand(stage, "board");
        Wait(stage, .5f);
        stage.Play.Waits = waits;
        stage.BehindLooking = Behind.Waits;
        Assert.Null(stage.Ask(new("pack")));
        Assert.False(stage.Step(default, Step));
        Assert.Null(stage.Ask(new("eat", "bread")));
        Assert.Equal(("You eat 1 bread.", "1 bread"), (street.Outcome, street.Carries(street.Player)));
        Vector3 stood = stage.Player.Feet;
        for (int i = 0; i < 40; i++) Assert.True(stage.Step(new() { Movement = -Vector2.UnitY }, Step));
        stage.Hands!.Search!.Close();
        for (int i = 0; i < 20; i++) Assert.True(stage.Step(new() { Movement = -Vector2.UnitY }, Step));
        Assert.Equal((stood, "Still at it: 1.0 s"), (stage.Player.Feet, stage.Hands.Shown));
        Assert.Null(stage.Ask(new("turn", Much: 30)));

        stage.Reload();
        Assert.Contains("Nothing that you know of was under way", ((ITypedGame)stage).Outcome);
        street = Still(stage);
        Assert.Equal((1f, Verb.AtIt), (MathF.Round(street.Uses.Owed(street.Player), 3), stage.Play.BusyWith));
        Assert.Equal(60, UntilReady(stage));
        for (int i = 0; i < 30; i++) stage.Step(new() { Movement = -Vector2.UnitY }, Step);
        Assert.True(Vector3.Distance(stood, stage.Player.Feet) > .5f);
        Assert.Empty(street.Warned);
    });

    private static int UntilReady(Stage stage)
    {
        int steps = 0;
        for (; stage.Play.BusyWith is not null; steps++) Assert.True(stage.Step(default, Step));
        return steps;
    }

    private static void Has(Crossroads.Street.Street street, ItemDefinition item, ulong count) =>
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, item, count)));

    /// <summary>
    /// The fox, gone wild for the length of a test: it bites the player as often as it can. The street itself has nobody hostile and
    /// nobody's health, so the test brings both, and has an apple be a potion.
    /// </summary>
    private sealed class Biter : IHarmRules, IStrikeRules, IPackUseRules
    {
        internal const double Heals = 15;
        private static readonly Verb Drinks = new("drink", "Drinks it.") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
        private static readonly Attack Snap = new("teeth", 1.5f, .3f, .4f);

        private readonly Crossroads.Street.Street street;
        private readonly Harm harm;
        private readonly Strikes strikes;
        private readonly float takes;
        private readonly Track health;

        internal Biter(Crossroads.Street.Street street, float takes)
        {
            (this.street, this.takes, Who) = (street, takes, street.Of("fox"));
            harm = new Harm(street.Ledger, street.Roster, this);
            strikes = new Strikes(street.Ledger, street.Roster, harm, street.Ground.Barriers, this);
            Assert.True(street.Roster.TryGet(street.Player, out Actor? player));
            StatsComponent numbers = new();
            numbers.AddTrack(Life, health = new Track(new Stat(100)));
            health.SetCurrent(20);
            player.Add(numbers);
            // One of a kind is all that anybody has, so this one takes the place of eating.
            player.Take<PackUses>();
            player.Give(new PackUses(street.Contents, this));
        }

        private static readonly TrackId Life = TrackId.Parse("health");
        internal ActorId Who { get; }
        internal double Health => health.Current;

        internal void Step(float seconds)
        {
            strikes.Begin(Who, "bite", at: street.Player);
            strikes.Step(seconds);
        }

        public IReadOnlyList<Verb> Verbs { get; } = [Drinks];
        public void Offer(in Asking asking, in Lot lot, List<Use> uses) => uses.Add(new(Drinks, "Drink") { Keeps = takes });
        public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
        {
            harm.Heal(asking.Who, Heals * many, "a potion");
            return null;
        }

        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
        {
            refusal = null;
            return deed == "bite" ? Snap : null;
        }

        public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
        {
            why = null;
            return new(5, "teeth", who);
        }

        public bool Spares(ActorId who, ActorId met) => met != street.Player;
        TrackId IHarmRules.Health => Life;
        public bool Protects(ActorId who, ActorOrigin origin) => true;
        public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Down;
        public void FateChanged(in FateChange change, Actor actor) { }
    }
}
