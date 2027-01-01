using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using RustyWorlds.Actors;
using RustyWorlds.Answering;
using RustyWorlds.Containers;
using RustyWorlds.Conversing;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Holding;
using RustyWorlds.Hotbars;
using RustyWorlds.Lasting;
using RustyWorlds.Living;
using RustyWorlds.Maps;
using RustyWorlds.Minding;
using RustyWorlds.Moving;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Politics;
using RustyWorlds.Questing;
using RustyWorlds.Reading;
using RustyWorlds.Roads;
using RustyWorlds.Telling;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using RustyWorlds.Trading;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Saving;

/// <summary>What .NET generates here for all that Worlds gives a game to save. It is outside of Worlds, like a game's own, so it can only set what is public.</summary>
[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(AirwayState))]
[JsonSerializable(typeof(CarriedOffState))]
[JsonSerializable(typeof(CarryState))]
[JsonSerializable(typeof(ChoosingState))]
[JsonSerializable(typeof(ChronicleState))]
[JsonSerializable(typeof(CivicStandingState))]
[JsonSerializable(typeof(ClimbSaveState))]
[JsonSerializable(typeof(ClimbStaminaState))]
[JsonSerializable(typeof(ClockState))]
[JsonSerializable(typeof(CompanionEntry))]
[JsonSerializable(typeof(CompanionsState))]
[JsonSerializable(typeof(ConditionState))]
[JsonSerializable(typeof(CourageState))]
[JsonSerializable(typeof(DirectivesState))]
[JsonSerializable(typeof(DoingState))]
[JsonSerializable(typeof(FieldRoadState))]
[JsonSerializable(typeof(FlowState))]
[JsonSerializable(typeof(GuardState))]
[JsonSerializable(typeof(Happening))]
[JsonSerializable(typeof(HeldHandsState))]
[JsonSerializable(typeof(HerdEntry))]
[JsonSerializable(typeof(History))]
[JsonSerializable(typeof(HotbarState))]
[JsonSerializable(typeof(JournalState))]
[JsonSerializable(typeof(JourneyState))]
[JsonSerializable(typeof(KnowledgeState))]
[JsonSerializable(typeof(LedgerState<string, string>))]
[JsonSerializable(typeof(LightState))]
[JsonSerializable(typeof(LitState))]
[JsonSerializable(typeof(LungeState))]
[JsonSerializable(typeof(MapBookState))]
[JsonSerializable(typeof(MechanismsState))]
[JsonSerializable(typeof(MeetingOffer))]
[JsonSerializable(typeof(Noticer))]
[JsonSerializable(typeof(OnFootState))]
[JsonSerializable(typeof(PassageState))]
[JsonSerializable(typeof(PendingUseState))]
[JsonSerializable(typeof(Picked))]
[JsonSerializable(typeof(PostEntry))]
[JsonSerializable(typeof(PracticeState))]
[JsonSerializable(typeof(PressureState))]
[JsonSerializable(typeof(PromisesState))]
[JsonSerializable(typeof(PushedState))]
[JsonSerializable(typeof(QuestState))]
[JsonSerializable(typeof(QuestsState))]
[JsonSerializable(typeof(RangePairState))]
[JsonSerializable(typeof(RecoveryState))]
[JsonSerializable(typeof(Relation))]
[JsonSerializable(typeof(ResponsesState))]
[JsonSerializable(typeof(RumourState))]
[JsonSerializable(typeof(Said))]
[JsonSerializable(typeof(SeenSquare))]
[JsonSerializable(typeof(SeenWall))]
[JsonSerializable(typeof(SetOutEntry))]
[JsonSerializable(typeof(SightingWatchState))]
[JsonSerializable(typeof(SightState))]
[JsonSerializable(typeof(SitesState))]
[JsonSerializable(typeof(StashesState))]
[JsonSerializable(typeof(StrikesState))]
[JsonSerializable(typeof(TalkState))]
[JsonSerializable(typeof(TallyState))]
[JsonSerializable(typeof(TextEntry))]
[JsonSerializable(typeof(ThingsState))]
[JsonSerializable(typeof(ThreatState))]
[JsonSerializable(typeof(TownState))]
[JsonSerializable(typeof(TracesState))]
[JsonSerializable(typeof(TravelState))]
[JsonSerializable(typeof(UseBridgeState))]
[JsonSerializable(typeof(WaterSaveState))]
[JsonSerializable(typeof(WeatherShelterState))]
[JsonSerializable(typeof(Yielded))]
[JsonSerializable(typeof(ZonesState))]
internal sealed partial class SavedJson : JsonSerializerContext;

public sealed class GeneratedJsonTests
{
    public static TheoryData<Type> Saved => [.. typeof(SavedJson).GetCustomAttributesData()
        .Where(one => one.AttributeType == typeof(JsonSerializableAttribute)).Select(one => (Type)one.ConstructorArguments[0].Value!)];

    /// <summary>Everything in it that isn't worked out from the rest is given a value, read by what is generated, and written again.</summary>
    [Theory]
    [MemberData(nameof(Saved))]
    public void A_game_reads_back_all_it_saved_with_JSON_that_is_generated(Type saved)
    {
        JsonTypeInfo how = SavedJson.Default.GetTypeInfo(saved)!;
        JsonNode save = Filled(saved, [])!;
        JsonNode again = JsonSerializer.SerializeToNode(JsonSerializer.Deserialize(save, how), how)!;
        Same(save, again, saved.Name);
    }

    private static JsonNode? Filled(Type type, HashSet<Type> inside)
    {
        JsonTypeInfo how = SavedJson.Default.GetTypeInfo(type)!;
        switch (how.Kind)
        {
            case JsonTypeInfoKind.Enumerable:
                return new JsonArray(Filled(how.ElementType!, inside));
            case JsonTypeInfoKind.Dictionary:
                return new JsonObject { ["one"] = Filled(how.ElementType!, inside) };
            case JsonTypeInfoKind.Object:
                // One that can hold others of its kind holds none.
                if (!inside.Add(type)) return null;
                JsonObject all = [];
                foreach (JsonPropertyInfo each in how.Properties)
                    if (each.Set is not null || each.AssociatedParameter is not null) all[each.Name] = Filled(each.PropertyType, inside);
                inside.Remove(type);
                return all;
        }
        Type plain = Nullable.GetUnderlyingType(type) ?? type;
        if (plain != type) return Filled(plain, inside);
        if (type == typeof(string)) return "one";
        if (type == typeof(bool)) return true;
        return type.IsEnum ? JsonValue.Create(Convert.ToInt32(Enum.GetValues(type).GetValue(1), null)) : JsonValue.Create(1);
    }

    /// <summary>What was written first is there again. There can be more, which the thing works out for whoever reads the save.</summary>
    private static void Same(JsonNode? one, JsonNode? again, string at)
    {
        if (one is JsonObject all) foreach ((string name, JsonNode? each) in all) Same(each, again?[name], $"{at}.{name}");
        else if (one is JsonArray list) for (int i = 0; i < list.Count; i++) Same(list[i], again?[i], $"{at}[{i}]");
        else Assert.True(JsonNode.DeepEquals(one, again), $"{at} was {one?.ToJsonString() ?? "null"} and is {again?.ToJsonString() ?? "null"}");
    }
}
