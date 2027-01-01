using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Trading;

/// <summary>Why a recipe cannot be crafted right now.</summary>
public enum RecipeStop
{
    None,

    /// <summary>One or more required material inputs are missing or short.</summary>
    MissingInput,

    /// <summary>Required fuel items or fuel source condition are missing.</summary>
    MissingFuel,

    /// <summary>A required non-consumed tool is missing or rejected by the tool rule.</summary>
    MissingTool,

    /// <summary>A required crafting station is not available or rejected by the station rule.</summary>
    MissingStation,

    /// <summary>The destination container lacks capacity, slots, or does not accept an output.</summary>
    NoRoom,

    /// <summary>A required input or fuel item is kept/equipped and cannot be consumed.</summary>
    Kept,

    /// <summary>A participating container or actor is not present.</summary>
    NotThere,

    /// <summary>A game-supplied extra predicate or edit hook refused the craft.</summary>
    RuleRefused,
}

/// <summary>Structured refusal explaining why a <see cref="Recipe"/> cannot run.</summary>
/// <param name="Stop">Category of refusal.</param>
/// <param name="Item">Item involved, when applicable (missing input/fuel/tool or blocked output).</param>
/// <param name="Needed">Quantity required, when applicable.</param>
/// <param name="Have">Quantity currently available, when applicable.</param>
/// <param name="Said">Human-readable sentence for the refusal.</param>
/// <param name="DealRefusal">Underlying atomic <see cref="Deal"/> refusal, if evaluation reached container execution.</param>
public readonly record struct RecipeRefusal(
    RecipeStop Stop,
    ItemDefinitionId? Item = null,
    ulong Needed = 0,
    ulong Have = 0,
    string? Said = null,
    Refused? DealRefusal = null);

/// <summary>One consumed material or fuel input of a <see cref="Recipe"/>.</summary>
/// <param name="Item">Item kind required.</param>
/// <param name="Quantity">How many must be consumed (must be &gt; 0).</param>
/// <param name="WhenShort">Optional game-supplied refusal text when short.</param>
public sealed record RecipeInput(ItemDefinitionId Item, ulong Quantity, string? WhenShort = null);

/// <summary>
/// Paired create/discard lifecycle callbacks for a unique crafted output.
/// Pairing both guarantees every unique output participates in <see cref="Recipes.Check"/> capacity trials
/// and never leaves an orphan entity in the store when a craft or check is refused.
/// </summary>
public sealed record UniqueOutputFactory(Func<ItemState> Create, Action<ItemState> Discard)
{
    public Func<ItemState> Create { get; } = Create ?? throw new ArgumentNullException(nameof(Create));
    public Action<ItemState> Discard { get; } = Discard ?? throw new ArgumentNullException(nameof(Discard));
}

/// <summary>One output produced by a <see cref="Recipe"/>.</summary>
/// <param name="Item">Item kind produced.</param>
/// <param name="Quantity">How many fungible units to create (must be &gt; 0; ignored for unique items, which always produce 1).</param>
public sealed record RecipeOutput(ItemDefinitionId Item, ulong Quantity = 1)
{
    /// <summary>Game-supplied stack detail passed to <see cref="Goes.Given"/>.</summary>
    public object? Given { get; init; }

    /// <summary>Ownership mark for created outputs (<see cref="Goes.Mark"/>).</summary>
    public Mark Mark { get; init; }

    /// <summary>
    /// Paired create/discard factory for a unique item output. Always participates in both <see cref="Recipes.Check"/>
    /// (discarded after trial) and <see cref="Recipes.Craft"/> (discarded on refusal, committed on success).
    /// </summary>
    public UniqueOutputFactory? Unique { get; init; }
}

/// <summary>
/// Game-supplied crafting recipe evaluated purely against live <see cref="Contents"/> and executed atomically via <see cref="Deal"/>.
/// Recipe catalogs, balancing, and crafting UI stay in the game.
/// </summary>
/// <param name="Id">Stable recipe identifier (also used as default <see cref="Cause.Because"/>).</param>
/// <param name="Inputs">Material inputs consumed on craft.</param>
/// <param name="Outputs">Outputs created on craft.</param>
public sealed record Recipe(string Id, IReadOnlyList<RecipeInput> Inputs, IReadOnlyList<RecipeOutput> Outputs)
{
    /// <summary>Optional consumed fuel items (drawn from <see cref="RecipeContext.FuelFrom"/> or <see cref="RecipeContext.InputsFrom"/>).</summary>
    public IReadOnlyList<RecipeInput>? Fuel { get; init; }

    /// <summary>Optional non-consumed tools that must be present in <see cref="RecipeContext.ToolsIn"/> or <see cref="RecipeContext.InputsFrom"/>.</summary>
    public IReadOnlyList<ItemDefinitionId>? Tools { get; init; }

    /// <summary>Optional required station tag (checked against <see cref="RecipeContext.HasStation"/> or <see cref="RecipeContext.Station"/>).</summary>
    public string? Station { get; init; }

    /// <summary>Optional work duration in seconds (pure metadata for game timers, <see cref="Uses"/>, or <see cref="Promises"/>).</summary>
    public float CraftTime { get; init; }

    /// <summary>Optional station predicate returning a refusal sentence or null.</summary>
    public Func<RecipeContext, string?>? StationRule { get; init; }

    /// <summary>Optional tool predicate (e.g., durability or equipped check) returning a refusal sentence or null.</summary>
    public Func<RecipeContext, string?>? ToolRule { get; init; }

    /// <summary>Optional non-item fuel predicate (e.g., lit hearth or kiln heat) returning a refusal sentence or null.</summary>
    public Func<RecipeContext, string?>? FuelRule { get; init; }

    /// <summary>Optional extra game rule (e.g., known recipe, skill gate, daylight) returning a refusal sentence or null.</summary>
    public Func<RecipeContext, string?>? ExtraRule { get; init; }

    /// <summary>Optional extra changes applied in the same atomic <see cref="ContainerEdit"/> (e.g., wearing down a tool).</summary>
    public Action<ContainerEdit>? Also { get; init; }

    /// <summary>Optional <see cref="Histories"/> cause for consumed followed items. Defaults to <c>new Cause("crafted", Crafter, Id)</c>.</summary>
    public Cause? Cause { get; init; }
}

/// <summary>Live context against which a <see cref="Recipe"/> is checked or crafted.</summary>
/// <param name="InputsFrom">Where consumed material inputs are drawn from.</param>
/// <param name="OutputsTo">Where created outputs are placed.</param>
public readonly record struct RecipeContext(Party InputsFrom, Party OutputsTo)
{
    /// <summary>Uses the same party for inputs, outputs, fuel, and tools.</summary>
    public RecipeContext(Party party) : this(party, party) { }

    /// <summary>Where consumed fuel items are drawn from. Defaults to <see cref="InputsFrom"/>.</summary>
    public Party? FuelFrom { get; init; }

    /// <summary>Where required non-consumed tools are checked. Defaults to <see cref="InputsFrom"/>.</summary>
    public Party? ToolsIn { get; init; }

    /// <summary>Actor performing the craft, recorded on <see cref="Cause.By"/> when no explicit cause overrides it.</summary>
    public ActorId? Crafter { get; init; }

    /// <summary>Single active station tag, when not using <see cref="HasStation"/>.</summary>
    public string? Station { get; init; }

    /// <summary>Optional multi-station predicate; takes precedence over <see cref="Station"/> when provided.</summary>
    public Func<string, bool>? HasStation { get; init; }

    /// <summary>Optional per-craft <see cref="Cause"/> override.</summary>
    public Cause? Cause { get; init; }

    internal Party EffectiveFuelFrom => FuelFrom ?? InputsFrom;
    internal Party EffectiveToolsIn => ToolsIn ?? InputsFrom;
}

/// <summary>Outcome of attempting to execute a <see cref="Recipe"/>.</summary>
public readonly record struct RecipeResult(Handover? Handover, RecipeRefusal? Refusal)
{
    /// <summary>Whether the craft executed atomically.</summary>
    public bool Succeeded => Handover is not null && Refusal is null;
}

/// <summary>
/// Pure recipe evaluator and atomic executor built over <see cref="Contents"/> and <see cref="Deal"/>.
/// <para>All consumption and creation route through <see cref="Contents.WhyNot(Deal)"/> and
/// <see cref="Contents.Do(Deal, out Refused?)"/> so nothing half-crafts, freed input weight/slots count toward
/// output room, and <see cref="Histories"/> records consumed followed items cleanly.</para>
/// </summary>
public sealed class Recipes(Contents contents)
{
    private readonly Contents contents = contents ?? throw new ArgumentNullException(nameof(contents));

    /// <summary>Counts how many units of <paramref name="item"/> exist across <paramref name="party"/>, including equipped/kept items.</summary>
    public ulong CountAvailable(Party party, ItemDefinitionId item) => contents.CountOf(party, item);

    /// <summary>
    /// Evaluates whether <paramref name="recipe"/> can be crafted in <paramref name="context"/> without mutating any container.
    /// Returns null when craftable, or a structured <see cref="RecipeRefusal"/> explaining the first unmet requirement.
    /// </summary>
    public RecipeRefusal? Check(Recipe recipe, in RecipeContext context)
    {
        Validate(recipe);
        if (CheckPredicates(recipe, context) is RecipeRefusal predicateRefusal) return predicateRefusal;

        List<(ItemState State, Action<ItemState> Discard)> probeUnique = [];
        try
        {
            Deal? deal = BuildDeal(recipe, context, out List<PartTag> tags, probeUnique);
            if (deal is null) return null;
            Refused? why = contents.WhyNot(deal);
            return why is Refused refused ? MapRefusal(refused, tags, context) : null;
        }
        finally
        {
            for (int i = probeUnique.Count - 1; i >= 0; i--)
                probeUnique[i].Discard(probeUnique[i].State);
        }
    }

    /// <summary>
    /// Evaluates and executes <paramref name="recipe"/> atomically in <paramref name="context"/> through <see cref="Contents.Do(Deal, out Refused?)"/>.
    /// On failure, no containers are mutated and any newly materialized unique outputs are passed to <see cref="UniqueOutputFactory.Discard"/>.
    /// </summary>
    public RecipeResult Craft(Recipe recipe, in RecipeContext context)
    {
        Validate(recipe);
        if (CheckPredicates(recipe, context) is RecipeRefusal predicateRefusal) return new(null, predicateRefusal);

        List<(ItemState State, Action<ItemState> Discard)> createdUnique = [];
        bool committed = false;
        try
        {
            Deal? deal = BuildDeal(recipe, context, out List<PartTag> tags, createdUnique);
            if (deal is null) return new(null, new RecipeRefusal(RecipeStop.RuleRefused, Said: "Recipe has no inputs or outputs."));
            Handover? handover = contents.Do(deal, out Refused? why);
            if (handover is null)
            {
                RecipeRefusal mapped = why is Refused refused
                    ? MapRefusal(refused, tags, context)
                    : new(RecipeStop.RuleRefused, Said: "Craft refused.");
                return new(null, mapped);
            }
            committed = true;
            return new(handover, null);
        }
        finally
        {
            if (!committed)
            {
                for (int i = createdUnique.Count - 1; i >= 0; i--)
                    createdUnique[i].Discard(createdUnique[i].State);
            }
        }
    }

    private enum PartRole { Input, Fuel, Output }

    private readonly record struct PartTag(Goes Part, PartRole Role, ItemDefinitionId Item, ulong Quantity);

    private static void Validate(Recipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe.Id);
        ArgumentNullException.ThrowIfNull(recipe.Inputs);
        ArgumentNullException.ThrowIfNull(recipe.Outputs);
        if (!float.IsFinite(recipe.CraftTime) || recipe.CraftTime < 0f)
            throw new ArgumentOutOfRangeException(nameof(recipe), "CraftTime must be finite and non-negative.");
        foreach (RecipeInput input in recipe.Inputs)
        {
            ArgumentNullException.ThrowIfNull(input);
            ArgumentNullException.ThrowIfNull(input.Item);
            ArgumentOutOfRangeException.ThrowIfZero(input.Quantity);
        }
        if (recipe.Fuel is not null)
        {
            foreach (RecipeInput fuel in recipe.Fuel)
            {
                ArgumentNullException.ThrowIfNull(fuel);
                ArgumentNullException.ThrowIfNull(fuel.Item);
                ArgumentOutOfRangeException.ThrowIfZero(fuel.Quantity);
            }
        }
        foreach (RecipeOutput output in recipe.Outputs)
        {
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(output.Item);
            if (output.Unique is null) ArgumentOutOfRangeException.ThrowIfZero(output.Quantity);
        }
    }

    private RecipeRefusal? CheckPredicates(Recipe recipe, in RecipeContext context)
    {
        if (recipe.Station is string requiredStation)
        {
            bool atStation = context.HasStation is not null
                ? context.HasStation(requiredStation)
                : string.Equals(context.Station, requiredStation, StringComparison.Ordinal);
            if (!atStation)
                return new(RecipeStop.MissingStation, Said: $"Requires station '{requiredStation}'.");
        }
        if (recipe.StationRule?.Invoke(context) is string stationWhy)
            return new(RecipeStop.MissingStation, Said: stationWhy);

        if (recipe.Tools is { Count: > 0 } tools)
        {
            Party toolsIn = context.EffectiveToolsIn;
            for (int i = 0; i < tools.Count; i++)
            {
                ItemDefinitionId tool = tools[i] ?? throw new ArgumentException("Recipe tool cannot be null.", nameof(recipe));
                if (contents.CountOf(toolsIn, tool) == 0)
                    return new(RecipeStop.MissingTool, tool, Needed: 1, Have: 0, Said: $"Missing required tool '{tool.Value}'.");
            }
        }
        if (recipe.ToolRule?.Invoke(context) is string toolWhy)
            return new(RecipeStop.MissingTool, Said: toolWhy);

        if (recipe.FuelRule?.Invoke(context) is string fuelWhy)
            return new(RecipeStop.MissingFuel, Said: fuelWhy);

        if (recipe.ExtraRule?.Invoke(context) is string extraWhy)
            return new(RecipeStop.RuleRefused, Said: extraWhy);

        return null;
    }

    private static Deal? BuildDeal(
        Recipe recipe,
        in RecipeContext context,
        out List<PartTag> tags,
        List<(ItemState State, Action<ItemState> Discard)> createdUnique)
    {
        tags = [];
        List<Goes> parts = [];

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            RecipeInput input = recipe.Inputs[i];
            Goes goes = new(context.InputsFrom, Party.Nobody, input.Item, input.Quantity) { WhenShort = input.WhenShort };
            parts.Add(goes);
            tags.Add(new(goes, PartRole.Input, input.Item, input.Quantity));
        }

        if (recipe.Fuel is { Count: > 0 } fuelList)
        {
            Party fuelFrom = context.EffectiveFuelFrom;
            for (int i = 0; i < fuelList.Count; i++)
            {
                RecipeInput fuel = fuelList[i];
                Goes goes = new(fuelFrom, Party.Nobody, fuel.Item, fuel.Quantity) { WhenShort = fuel.WhenShort };
                parts.Add(goes);
                tags.Add(new(goes, PartRole.Fuel, fuel.Item, fuel.Quantity));
            }
        }

        for (int i = 0; i < recipe.Outputs.Count; i++)
        {
            RecipeOutput output = recipe.Outputs[i];
            if (output.Unique is UniqueOutputFactory unique)
            {
                ItemState made = unique.Create() ?? throw new InvalidOperationException($"Recipe '{recipe.Id}' Unique.Create returned null.");
                createdUnique.Add((made, unique.Discard));
                Goes goes = new(context.OutputsTo, made) { Mark = output.Mark };
                parts.Add(goes);
                tags.Add(new(goes, PartRole.Output, made.Definition.Id, 1));
            }
            else
            {
                Goes goes = new(Party.Nobody, context.OutputsTo, output.Item, output.Quantity)
                {
                    Given = output.Given,
                    Mark = output.Mark,
                };
                parts.Add(goes);
                tags.Add(new(goes, PartRole.Output, output.Item, output.Quantity));
            }
        }

        if (parts.Count == 0) return null;

        Cause cause = context.Cause ?? recipe.Cause ?? new Cause("crafted", context.Crafter, recipe.Id);
        return new Deal([.. parts])
        {
            Cause = cause,
            Also = recipe.Also,
        };
    }

    private RecipeRefusal MapRefusal(in Refused refused, List<PartTag> tags, in RecipeContext context)
    {
        PartTag? matched = null;
        if (refused.Part is Goes part)
        {
            for (int i = 0; i < tags.Count; i++)
            {
                if (ReferenceEquals(tags[i].Part, part))
                {
                    matched = tags[i];
                    break;
                }
            }
        }

        return refused.Stop switch
        {
            ContainerStop.SourceShort when matched is { Role: PartRole.Fuel } fuel =>
                new(RecipeStop.MissingFuel, fuel.Item, fuel.Quantity, contents.CountOf(context.EffectiveFuelFrom, fuel.Item),
                    refused.Said ?? $"Not enough fuel '{fuel.Item.Value}'.", refused),
            ContainerStop.SourceShort when matched is { Role: PartRole.Input } input =>
                new(RecipeStop.MissingInput, input.Item, input.Quantity, contents.CountOf(context.InputsFrom, input.Item),
                    refused.Said ?? $"Not enough '{input.Item.Value}'.", refused),
            ContainerStop.SourceShort =>
                new(RecipeStop.MissingInput, Said: refused.Said ?? "Not enough ingredients.", DealRefusal: refused),
            ContainerStop.Kept =>
                new(RecipeStop.Kept, matched?.Item, matched?.Quantity ?? 0, 0,
                    refused.Said ?? "A required item cannot be consumed.", refused),
            ContainerStop.Limit or ContainerStop.Slots or ContainerStop.NotTaken =>
                new(RecipeStop.NoRoom, matched?.Item, matched?.Quantity ?? 0, 0,
                    refused.Said ?? "No room for crafted output.", refused),
            ContainerStop.NotThere =>
                new(RecipeStop.NotThere, matched?.Item, Said: refused.Said ?? "Required container is not present.", DealRefusal: refused),
            _ =>
                new(RecipeStop.RuleRefused, matched?.Item, Said: refused.Said ?? "Craft refused.", DealRefusal: refused),
        };
    }
}
