using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Trading;

public sealed class RecipesTests
{
    private readonly Cottage game;
    private readonly Larder larder;
    private readonly Recipes recipes;
    private readonly ActorId crafter;
    private readonly Larder.Pack pack;

    public RecipesTests()
    {
        game = new();
        larder = game.Larder;
        recipes = new Recipes(game.Contents);
        crafter = game.Player;
        pack = larder.PackFor(crafter);
    }

    [Fact]
    public void Recipe_checks_station_tools_fuel_and_inputs_and_executes_atomically()
    {
        Recipe bakeTorch = new(
            "pitch-torch",
            Inputs: [new RecipeInput(Larder.Apple.Id, 2, "Need 2 apples.")],
            Outputs: [new RecipeOutput(Larder.Torch.Id, 3)])
        {
            Fuel = [new RecipeInput(Larder.Coin.Id, 1, "Need 1 coin for the hearth.")],
            Tools = [Larder.Hammer.Id],
            Station = "hearth",
            CraftTime = 4.5f,
        };

        RecipeContext noStation = new(crafter) { Crafter = crafter };
        RecipeRefusal? why = recipes.Check(bakeTorch, noStation);
        Assert.NotNull(why);
        Assert.Equal(RecipeStop.MissingStation, why!.Value.Stop);

        RecipeContext atHearth = noStation with { Station = "hearth" };
        why = recipes.Check(bakeTorch, atHearth);
        Assert.Equal(RecipeStop.MissingTool, why!.Value.Stop);
        Assert.Equal(Larder.Hammer.Id, why.Value.Item);

        // Give tool (non-consumed) -> now missing input.
        larder.Put(pack, Larder.Hammer, 1);
        why = recipes.Check(bakeTorch, atHearth);
        Assert.Equal(RecipeStop.MissingInput, why!.Value.Stop);
        Assert.Equal(Larder.Apple.Id, why.Value.Item);
        Assert.Equal(2UL, why.Value.Needed);
        Assert.Equal(0UL, why.Value.Have);
        Assert.Equal("Need 2 apples.", why.Value.Said);

        // Give 2 apples -> now missing fuel.
        larder.Put(pack, Larder.Apple, 2);
        why = recipes.Check(bakeTorch, atHearth);
        Assert.Equal(RecipeStop.MissingFuel, why!.Value.Stop);
        Assert.Equal(Larder.Coin.Id, why.Value.Item);
        Assert.Equal(1UL, why.Value.Needed);
        Assert.Equal(0UL, why.Value.Have);
        Assert.Equal("Need 1 coin for the hearth.", why.Value.Said);

        // Attempt Craft while missing fuel -> nothing half-crafts (apples untouched!).
        RecipeResult failed = recipes.Craft(bakeTorch, atHearth);
        Assert.False(failed.Succeeded);
        Assert.Equal(RecipeStop.MissingFuel, failed.Refusal!.Value.Stop);
        Assert.Equal(2UL, recipes.CountAvailable(crafter, Larder.Apple.Id));

        // Add fuel -> Check succeeds and Craft executes atomically; hammer remains intact.
        larder.Put(pack, Larder.Coin, 1);
        Assert.Null(recipes.Check(bakeTorch, atHearth));

        RecipeResult crafted = recipes.Craft(bakeTorch, atHearth);
        Assert.True(crafted.Succeeded);
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Apple.Id));
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Coin.Id));
        Assert.Equal(1UL, recipes.CountAvailable(crafter, Larder.Hammer.Id));
        Assert.Equal(3UL, recipes.CountAvailable(crafter, Larder.Torch.Id));
    }

    [Fact]
    public void Refuses_when_output_has_no_room_and_frees_input_room_before_adding_output()
    {
        // Pack carries at most 18 units in Larder (let's use a capped bench container of limit 3).
        larder.Most["bench"] = 3;
        game.Add("bench", new Vector3(0, 0, -1), new HoldsThings(game.Contents) { Look = Larder.Look });
        Container bench = game.Contents.TryGet("bench", out HoldsThings? held) ? held.Container : throw new InvalidOperationException();

        // Bench holds 2 apples (2/3 full). Recipe consumes 2 apples -> produces 3 torches (fits in freed room!).
        larder.Put(bench, Larder.Apple, 2);
        Recipe fits = new("bundle", [new RecipeInput(Larder.Apple.Id, 2)], [new RecipeOutput(Larder.Torch.Id, 3)]);
        Recipe tooBig = new("too-big", [new RecipeInput(Larder.Apple.Id, 2)], [new RecipeOutput(Larder.Torch.Id, 4)]);

        RecipeContext ctx = new("bench") { Crafter = crafter };
        RecipeRefusal? noRoom = recipes.Check(tooBig, ctx);
        Assert.NotNull(noRoom);
        Assert.Equal(RecipeStop.NoRoom, noRoom!.Value.Stop);

        RecipeResult badCraft = recipes.Craft(tooBig, ctx);
        Assert.False(badCraft.Succeeded);
        Assert.Equal(RecipeStop.NoRoom, badCraft.Refusal!.Value.Stop);
        Assert.Equal(2UL, recipes.CountAvailable("bench", Larder.Apple.Id));

        // Now craft the 3-torch recipe that relies on the 2 apples leaving first.
        Assert.Null(recipes.Check(fits, ctx));
        RecipeResult ok = recipes.Craft(fits, ctx);
        Assert.True(ok.Succeeded);
        Assert.Equal(0UL, recipes.CountAvailable("bench", Larder.Apple.Id));
        Assert.Equal(3UL, recipes.CountAvailable("bench", Larder.Torch.Id));
    }

    [Fact]
    public void Same_item_used_as_both_input_and_fuel_checks_combined_quantity()
    {
        larder.Put(pack, Larder.Torch, 2);
        Recipe smelt = new(
            "char",
            Inputs: [new RecipeInput(Larder.Torch.Id, 2)],
            Outputs: [new RecipeOutput(Larder.Coin.Id, 1)])
        {
            Fuel = [new RecipeInput(Larder.Torch.Id, 1)],
        };

        RecipeContext ctx = new(crafter);
        RecipeRefusal? shortFuel = recipes.Check(smelt, ctx);
        Assert.NotNull(shortFuel);
        Assert.Equal(RecipeStop.MissingFuel, shortFuel!.Value.Stop);

        larder.Put(pack, Larder.Torch, 1);
        Assert.Null(recipes.Check(smelt, ctx));
        Assert.True(recipes.Craft(smelt, ctx).Succeeded);
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Torch.Id));
        Assert.Equal(1UL, recipes.CountAvailable(crafter, Larder.Coin.Id));
    }

    [Fact]
    public void Custom_station_tool_fuel_and_extra_predicates_and_Also_hook_refuse_cleanly()
    {
        larder.Put(pack, Larder.Apple, 1);
        bool lit = false;
        bool known = false;
        bool alsoRan = false;

        Recipe potion = new("cider", [new RecipeInput(Larder.Apple.Id, 1)], [new RecipeOutput(Larder.Coin.Id, 1)])
        {
            StationRule = _ => null,
            ToolRule = _ => null,
            FuelRule = _ => lit ? null : "The hearth fire is out.",
            ExtraRule = _ => known ? null : "You have not learned this recipe.",
            Also = _ => alsoRan = true,
        };

        RecipeContext ctx = new(crafter);
        Assert.Equal(RecipeStop.MissingFuel, recipes.Check(potion, ctx)!.Value.Stop);
        Assert.Equal("The hearth fire is out.", recipes.Check(potion, ctx)!.Value.Said);

        lit = true;
        Assert.Equal(RecipeStop.RuleRefused, recipes.Check(potion, ctx)!.Value.Stop);
        Assert.Equal("You have not learned this recipe.", recipes.Check(potion, ctx)!.Value.Said);

        known = true;
        Assert.True(recipes.Craft(potion, ctx).Succeeded);
        Assert.True(alsoRan);
    }

    [Fact]
    public void Unique_output_participates_in_Check_discards_on_failure_and_leaves_no_orphan_entities()
    {
        int discarded = 0;
        List<Actor> createdActors = [];
        UniqueOutputFactory hammerFactory = new(
            Create: () =>
            {
                EntityId id = game.Village.Store.Create();
                createdActors.Add(new Actor(game.Village.Store, id));
                return new ItemState(id, Larder.Hammer);
            },
            Discard: item =>
            {
                discarded++;
                game.Village.Store.Destroy(item.Entity);
            });

        Assert.Throws<ArgumentNullException>(() => new UniqueOutputFactory(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new UniqueOutputFactory(() => null!, null!));

        Recipe forge = new(
            "forge-hammer",
            Inputs: [new RecipeInput(Larder.Coin.Id, 2)],
            Outputs: [new RecipeOutput(Larder.Hammer.Id) { Unique = hammerFactory }]);

        RecipeContext ctx = new(crafter);

        // Probe check fails on missing input and discards its probe entity cleanly.
        RecipeRefusal? missing = recipes.Check(forge, ctx);
        Assert.Equal(RecipeStop.MissingInput, missing!.Value.Stop);
        Assert.Equal(1, discarded);
        Assert.Equal(createdActors.Count, discarded);
        Assert.False(createdActors[^1].IsAlive);
        Assert.False(larder.Store.TryGetItem(createdActors[^1].Entity, out _));

        // Full separate destination with sufficient coins: Check AND Craft both refuse with NoRoom and leave zero orphan entities!
        larder.Most["full-box"] = 1;
        game.Add("full-box", new Vector3(0, 0, -1), new HoldsThings(game.Contents) { Look = Larder.Look });
        Container box = game.Contents.TryGet("full-box", out HoldsThings? held) ? held.Container : throw new InvalidOperationException();
        larder.Put(box, Larder.Apple, 1);
        larder.Put(pack, Larder.Coin, 2);

        RecipeContext toFullBox = new(crafter, "full-box") { Crafter = crafter };
        RecipeRefusal? checkFull = recipes.Check(forge, toFullBox);
        Assert.NotNull(checkFull);
        Assert.Equal(RecipeStop.NoRoom, checkFull!.Value.Stop);
        Assert.Equal(createdActors.Count, discarded);
        Assert.False(createdActors[^1].IsAlive);
        Assert.False(larder.Store.TryGetItem(createdActors[^1].Entity, out _));

        RecipeResult craftFull = recipes.Craft(forge, toFullBox);
        Assert.False(craftFull.Succeeded);
        Assert.Equal(RecipeStop.NoRoom, craftFull.Refusal!.Value.Stop);
        Assert.Equal(createdActors.Count, discarded);
        Assert.False(createdActors[^1].IsAlive);
        Assert.False(larder.Store.TryGetItem(createdActors[^1].Entity, out _));
        Assert.Equal(2UL, recipes.CountAvailable(crafter, Larder.Coin.Id));

        // Destination with room: Check probes & discards, then Craft commits with 1 live entity!
        Assert.Null(recipes.Check(forge, ctx));
        Assert.Equal(createdActors.Count, discarded);
        Assert.False(createdActors[^1].IsAlive);

        RecipeResult result = recipes.Craft(forge, ctx);
        Assert.True(result.Succeeded);
        Assert.Equal(createdActors.Count - 1, discarded);
        Assert.Equal(1UL, recipes.CountAvailable(crafter, Larder.Hammer.Id));
        Assert.True(createdActors[^1].IsAlive);
        Assert.True(larder.Store.TryGetItem(createdActors[^1].Entity, out _));
    }

    [Fact]
    public void Timed_recipe_composes_with_Uses_and_Promises_without_early_output()
    {
        // 1. Timed recipe via Uses (Use.Takes = recipe.CraftTime): no early output, single atomic completion when due.
        Recipe brew = new(
            "brew-torch",
            Inputs: [new RecipeInput(Larder.Apple.Id, 2)],
            Outputs: [new RecipeOutput(Larder.Torch.Id, 1)])
        {
            CraftTime = 2.0f,
        };
        Verb craftVerb = new("craft", "Crafts at the bench.") { Takes = Verb.AtIt };
        RecipeContext ctx = new(crafter) { Crafter = crafter };
        Assert.True(game.Things.Add("worktable", Cottage.Spot(new Vector3(0, 0, -1), 0f), Cottage.Box,
            actor => actor.Give(new TimedRecipePart(recipes, brew, craftVerb, _ => ctx))));

        // Refused before inputs exist.
        Assert.NotNull(game.Uses.WouldRefuse(crafter, "worktable", "craft"));

        // Supply inputs and begin timed craft.
        larder.Put(pack, Larder.Apple, 2);
        Assert.Null(game.Uses.Begin(crafter, "worktable", "craft"));
        Assert.True(game.Uses.Busy(crafter));

        // Halfway through CraftTime: still busy, no output created yet, inputs untouched.
        game.Uses.Step(1.0f);
        Assert.True(game.Uses.Busy(crafter));
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Torch.Id));
        Assert.Equal(2UL, recipes.CountAvailable(crafter, Larder.Apple.Id));

        // Complete CraftTime: single atomic craft executes once.
        game.Uses.Step(1.1f);
        Assert.False(game.Uses.Busy(crafter));
        Assert.Equal(1UL, recipes.CountAvailable(crafter, Larder.Torch.Id));
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Apple.Id));

        // 2. Timed recipe via Promises: due at now + CraftTime, no early output, completes atomically on SettleAt.
        larder.Put(pack, Larder.Apple, 2);
        Ownership ownership = new(game.Things, game.Village.Ledger, larder.Marks, new PlainOwners());
        int executions = 0;
        Promises promises = new(new RecipePromiseRules(recipes, brew, ctx, () => executions++), ownership);
        Promise order = promises.Give(brew.Id, Owner.Of(crafter), Owner.Of(crafter), made: 10.0, due: 10.0 + brew.CraftTime, about: "worktable");

        promises.SettleAt(10.0 + brew.CraftTime - 0.1);
        Assert.Equal(0, executions);
        Assert.Equal(1UL, recipes.CountAvailable(crafter, Larder.Torch.Id));

        promises.SettleAt(10.0 + brew.CraftTime);
        Assert.Equal(1, executions);
        Assert.Equal(2UL, recipes.CountAvailable(crafter, Larder.Torch.Id));
        Assert.Equal(0UL, recipes.CountAvailable(crafter, Larder.Apple.Id));
        Assert.Empty(promises.Open);
    }

    private sealed class TimedRecipePart(Recipes recipes, Recipe recipe, Verb verb, Func<Asking, RecipeContext> contextOf) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [verb];

        public void Offer(in Asking asking, List<Use> uses)
        {
            RecipeRefusal? why = recipes.Check(recipe, contextOf(asking));
            uses.Add(new Use(verb, $"Craft {recipe.Id}") { Takes = recipe.CraftTime, WhyNot = why?.Said });
        }

        public string? Do(in Asking asking, Verb verb)
        {
            RecipeResult result = recipes.Craft(recipe, contextOf(asking));
            return result.Succeeded ? null : result.Refusal?.Said ?? "Could not craft.";
        }
    }

    private sealed class RecipePromiseRules(Recipes recipes, Recipe recipe, RecipeContext ctx, Action onDone) : IPromiseRules
    {
        public Falls Due(Promise its, double at)
        {
            if (its.What == recipe.Id)
            {
                RecipeResult res = recipes.Craft(recipe, ctx);
                Assert.True(res.Succeeded);
                onDone();
            }
            return Falls.Over;
        }
    }

    private sealed class PlainOwners : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.Free;
        public bool IsOf(ActorId who, string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => "theirs";
    }

    [Fact]
    public void Consumed_followed_item_records_craft_cause_in_Histories()
    {
        Histories histories = larder.Histories;
        larder.Put(pack, Larder.Apple, 1);
        Lot appleLot = larder.Lot(pack, "apple");
        Assert.True(game.Contents.Follow("the prize apple", appleLot));

        Recipe cider = new("spiced-cider", [new RecipeInput(Larder.Apple.Id, 1)], [new RecipeOutput(Larder.Torch.Id, 1)]);
        RecipeContext ctx = new(crafter) { Crafter = crafter };

        Assert.Null(histories.WhatIsWrongAfter("the prize apple", () =>
        {
            RecipeResult res = recipes.Craft(cider, ctx);
            Assert.True(res.Succeeded);
        }, "crafted"));

        History? history = histories.Of("the prize apple");
        Assert.NotNull(history);
        Assert.True(history!.IsOver);
        Assert.Equal("crafted", history.Last.What);
        Assert.Equal(crafter, history.Last.By);
        Assert.Equal("spiced-cider", history.Last.Because);
    }
}
