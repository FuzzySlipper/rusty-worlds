using System.Numerics;
using System.Text;
using Rusty.Engine;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;
using Xunit;

namespace RustyWorlds.Tests.Presentation;

public sealed class TravelPageTests
{
    [Fact]
    public void WritePublishesNullWhenInactiveOrMissing()
    {
        TravelPage page = new();
        UiValueBuilder values = new();

        uint nullHandle = page.Write(values, null);
        Assert.Equal(0, values.Utf8.Length);
        Assert.Equal(StructuredValueKind.Null, values.Nodes[(int)nullHandle].Kind);

        values.Clear();
        uint inactiveHandle = page.Write(values, new TravelScreenState { Active = false });
        Assert.Equal(0, values.Utf8.Length);
        Assert.Equal(StructuredValueKind.Null, values.Nodes[(int)inactiveHandle].Kind);
    }

    [Fact]
    public void WriteSerializesCompleteOverlandTravelStateIncludingRoutePreview()
    {
        Road trail = new("trail", "island", [new Vector3(0, 10, 0), new Vector3(1000, 10, 0), new Vector3(1800, 12, 0)]);
        RoadNetwork network = new([trail], places: [new RoadPlace("village", new OnRoad(trail, 1800))]);
        RoutePreview preview = network.BestRoute(new OnRoad(trail, 0), "village", 0, new SteadyPolicy(1.0, "Dry road"))!;

        TravelScreenState state = new()
        {
            Title = "Island Overland",
            Region = "North Trail",
            DayLabel = "Day 2",
            TimeLabel = "14:30",
            WeatherLabel = "Rain",
            Phase = TravelPage.PhaseName(TravelPhase.Moving),
            TimeScale = 2,
            PaceId = "forced",
            PartyName = "Wayfarer",
            PartyStatus = "Marching",
            PositionX = 240,
            PositionZ = -120,
            PartyScreenX = 0.42f,
            PartyScreenY = 0.56f,
            ActiveRoute = TravelRouteFacts.FromPreview("Old Village", preview, secondsPerHour: 600, terrainFactor: 0.9, weatherFactor: 0.75,
                screenPoints: [new(0.42f, 0.56f), new(0.68f, 0.44f)], isPreview: false) with { ProgressShare = 0.35 },
            Gauges = [new("stamina", "Stamina", 72, 100, "72%", "stamina", Low: false)],
            Markers =
            [
                new("village", "Old Village", "village", 1800, 0, 0.68f, 0.44f, 1560, Subtitle: "Settlement", Selected: true),
                new("bandits", "Hill Raiders", "bandit", 600, -40, 0.55f, 0.48f, 365, Disposition: "hostile", IsParty: true, Stale: true),
            ],
            Spotted =
            [
                new("caravan", "Merchant Caravan", "caravan", "friendly", "E", 420, "Heading to Walled Village",
                    [new("hail", "Hail / Trade", Tone: "primary"), new("avoid", "Avoid")]),
            ],
            Encounter = new("enc-1", "Merchant Caravan", "caravan", "friendly", "A mule train halts beside the bridge.",
                [new("trade", "Trade / Parley", Tone: "primary"), new("step-in", "Step Into World"), new("leave", "Evade / Break Off")],
                Speaker: "Aldric", DistanceLabel: "18 m", Forced: false),
            SelectedMarkerId = "village",
            CanHaltOrResume = true,
            StatusMessage = "Clear sight ahead.",
            KeysHelp = "Space pause · 1-4 speed",
            Camera = new(YawRadians: 0.5f, PitchDegrees: 52, ZoomShare: 0.6f),
        };

        TravelPage page = new();
        UiValueBuilder values = new();
        TravelRouteFacts routeFacts = TravelRouteFacts.FromPreview("Old Village", preview, secondsPerHour: 600, terrainFactor: 0.9, weatherFactor: 0.75,
            screenPoints: [new(0.42f, 0.56f), new(0.68f, 0.44f)], isPreview: false) with { ProgressShare = 0.35 };
        Assert.Equal("Old Village", routeFacts.Destination);
        Assert.Equal(1800, routeFacts.DistanceMetres, 2);
        Assert.Equal(3.0, routeFacts.EstimatedHours, 3);
        Assert.Equal(0.9, routeFacts.TerrainFactor, 3);
        Assert.Equal(0.75, routeFacts.WeatherFactor, 3);
        Assert.Equal("Dry road", routeFacts.ConditionNote);
        Assert.Equal(0.35, routeFacts.ProgressShare, 3);
        Assert.Equal(2, routeFacts.ScreenPoints!.Count);

        page.Write(values, state);
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains("Island Overland", text);
        Assert.Contains("North Trail", text);
        Assert.Contains("moving", text);
        Assert.Contains("forced", text);
        Assert.Contains("Old Village", text);
        Assert.Contains("Dry road", text);
        Assert.Contains("Hill Raiders", text);
        Assert.Contains("Merchant Caravan", text);
        Assert.Contains("Trade / Parley", text);
        Assert.Contains("Evade / Break Off", text);
        Assert.Contains("activeRoute", text);
        Assert.Contains("screenPoints", text);
        Assert.Contains("isParty", text);
        Assert.Contains("stale", text);
        Assert.Contains("spotted", text);
        Assert.Contains("encounter", text);

        // Verify reuse across repeated frames produces identical UTF-8 output with no corruption.
        values.Clear();
        page.Write(values, state);
        Assert.Equal(text, Encoding.UTF8.GetString(values.Utf8));
    }

    [Fact]
    public void DoParsesEveryTravelIntentAndIgnoresUnrelatedInput()
    {
        TravelPage page = new();
        string[] payloads =
        [
            """{"act":"speed","id":"4x","value":4,"number":1}""",
            """{"act":"pace","id":"careful","value":0.75,"number":2}""",
            """{"act":"camp","number":3}""",
            """{"act":"step-in","number":4}""",
            """{"act":"halt","number":5}""",
            """{"act":"resume","number":6}""",
            """{"act":"map-click","x":0.45,"y":0.62,"number":7}""",
            """{"act":"map-hover","x":0.5,"y":0.5,"number":8}""",
            """{"act":"camera-drag","dx":0.04,"dy":-0.02,"number":9}""",
            """{"act":"camera-orbit","dx":0.12,"dy":0,"number":10}""",
            """{"act":"camera-zoom","steps":1,"number":11}""",
            """{"act":"travel-marker","id":"walled-village","number":12}""",
            """{"act":"party-action","id":"bandits","action":"intercept","number":13}""",
            """{"act":"encounter-action","id":"enc-1","action":"trade","number":14}""",
            """{"act":"close","number":15}""",
        ];

        string[] expectedActs =
        [
            "speed", "pace", "camp", "step-in", "halt", "resume",
            "map-click", "map-hover", "camera-drag", "camera-orbit", "camera-zoom",
            "travel-marker", "party-action", "encounter-action", "close",
        ];

        for (int i = 0; i < payloads.Length; i++)
        {
            ProductInputEvent ev = MakePayload("worlds.travel", "worlds.travel.v1", payloads[i]);
            Assert.True(page.Do(ev, out TravelRequest? req));
            Assert.NotNull(req);
            Assert.Equal(expectedActs[i], req!.Act);
        }

        ProductInputEvent unrelated = MakePayload("worlds.map", "worlds.map.v1", """{"act":"close","map":"x"}""");
        Assert.False(page.Do(unrelated, out TravelRequest? ignored));
        Assert.Null(ignored);

        ProductInputEvent blank = MakePayload("worlds.travel", "worlds.travel.v1", """{"act":""}""");
        Assert.False(page.Do(blank, out TravelRequest? invalid));
        Assert.Null(invalid);
    }

    private static ProductInputEvent MakePayload(string intent, string contract, string json) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes(intent),
        PayloadContract = Encoding.UTF8.GetBytes(contract),
        PayloadData = Encoding.UTF8.GetBytes(json),
    };

    [Fact]
    public void FormattingAndBearingHelpersMatchWorldsCoordinates()
    {
        Assert.Equal("0 m", TravelPage.FormatDistance(0));
        Assert.Equal("420 m", TravelPage.FormatDistance(419.6));
        Assert.Equal("1.8 km", TravelPage.FormatDistance(1820));

        Assert.Equal("0m", TravelPage.FormatDurationHours(0));
        Assert.Equal("30m", TravelPage.FormatDurationHours(0.5));
        Assert.Equal("2h", TravelPage.FormatDurationHours(2.0));
        Assert.Equal("1h 15m", TravelPage.FormatDurationHours(1.25));

        Assert.Equal("N", TravelPage.BearingLabel(0, -10));
        Assert.Equal("NE", TravelPage.BearingLabel(10, -10));
        Assert.Equal("E", TravelPage.BearingLabel(10, 0));
        Assert.Equal("SE", TravelPage.BearingLabel(10, 10));
        Assert.Equal("S", TravelPage.BearingLabel(0, 10));
        Assert.Equal("SW", TravelPage.BearingLabel(-10, 10));
        Assert.Equal("W", TravelPage.BearingLabel(-10, 0));
        Assert.Equal("NW", TravelPage.BearingLabel(-10, -10));
        Assert.Equal("—", TravelPage.BearingLabel(0, 0));
    }

    private sealed class SteadyPolicy(double speed, string note) : IRoutePolicy
    {
        public bool MayUse(RouteLeg leg, out string? whyNot) { whyNot = null; return true; }
        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) { whyNot = null; return true; }
        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
            new(speed, [new TravelCostRate("stamina", perMetre: 0.01)], note: note);
    }
}
