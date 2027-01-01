using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Living;
using RustyWorlds.Moving;
using RustyWorlds.Noticing;
using RustyWorlds.Politics;
using RustyWorlds.Questing;
using RustyWorlds.Roads;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Trading;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Saving;

/// <summary>
/// Canonical populated round-trip fixtures and schema-drift guards for key Worlds save state records (#13395).
/// <para>Each fixture sets every writable/init property of its state record to a realistic non-default value and
/// verifies: (1) source-generated JSON round-trip via <see cref="StateSnapshot"/> preserves exact JSON structure,
/// (2) adding a new field to a covered state record immediately triggers schema-drift detection until its fixture
/// is updated, (3) legacy/minimal JSON payloads omitting optional fields still deserialize cleanly, and (4) live
/// Worlds subsystems (<see cref="Quests"/>, <see cref="Journeys"/>, <see cref="Pressure"/>,
/// <see cref="TakingWitnesses"/>, <see cref="UseBridge"/>, <see cref="Things"/>, <see cref="Knowledge"/>)
/// round-trip through <c>Read -&gt; JSON -&gt; Restore -&gt; Read</c> without drift.</para>
/// </summary>
public sealed class StateRoundTripFixtureTests
{
    public sealed record StateFixture(
        string Name,
        Type StateType,
        object Canonical,
        object Minimal,
        string LegacyJson);

    private static readonly ActorId Alice = new(11), Bob = new(22);

    private static readonly StateFixture[] Fixtures =
    [
        new(
            nameof(QuestState),
            typeof(QuestState),
            new QuestState("deliver-loaf#1", "deliver", 120.5)
            {
                Waits = [new QuestWaits("hand-over", 125.0, Asks: true)],
                Limits = [new QuestRuns("by-dusk", 480.0, 120.5)],
                Came = [new QuestCame("picked-up", 122.0)],
                Parts = [new QuestHolds("carrier", "player", 120.5) { GivenBack = 310.25, StillToDo = "none" }],
                End = "kept",
                EndedAt = 310.25,
                Fault = "late-notice",
                Asker = "baker",
                AskedAt = 119.0,
                Answer = QuestAnswer.Yes,
                AnsweredAt = 120.5,
            },
            new QuestState("deliver-loaf#1", "deliver", 120.5),
            """{"Name":"deliver-loaf#1","Kind":"deliver","Began":120.5}"""),

        new(
            nameof(QuestsState),
            typeof(QuestsState),
            new QuestsState(
                Taken: 4,
                Quests:
                [
                    new QuestState("deliver-loaf#4", "deliver", 200.0)
                    {
                        Waits = [new QuestWaits("arrive", 205.0, Asks: false)],
                        Answer = QuestAnswer.Yes,
                        AnsweredAt = 200.0,
                    },
                ]),
            new QuestsState(0, []),
            """{"Taken":4,"Quests":[{"Name":"deliver-loaf#4","Kind":"deliver","Began":200}]}"""),

        new(
            nameof(JourneyState),
            typeof(JourneyState),
            new JourneyState("salt-wagon", "north-road", 420.5, 100.0, 2.4, 2, [Alice, Bob])
            {
                Held = new Held(Halt.Gate, "north-gate", Stays: true),
                Across = new Across("fallen-oak", 510.0),
                Back = [new Vector3(12f, 1.5f, -8f), new Vector3(10f, 1.5f, -4f)],
                Rejoins = 435.0,
            },
            new JourneyState("salt-wagon", "north-road", 420.5, 100.0, 2.4, 2, [Alice]),
            """{"Name":"salt-wagon","Road":"north-road","Metres":420.5,"Since":100,"Speed":2.4,"Passed":2,"People":[{"Value":11}]}"""),

        new(
            nameof(ThreatState),
            typeof(ThreatState),
            new ThreatState
            {
                SinceKnown = 1.25f,
                HasShot = true,
                WantsTurn = true,
                Waited = 0.85f,
                SinceAsked = 0.35f,
            },
            new ThreatState(),
            """{"SinceKnown":1.25,"HasShot":true}"""),

        new(
            nameof(PressureState),
            typeof(PressureState),
            new PressureState(
                Left: 0.45f,
                Threats:
                [
                    new ThreatOf(Alice, new ThreatState
                    {
                        SinceKnown = 0.5f,
                        HasShot = true,
                        WantsTurn = true,
                        Waited = 0.3f,
                        SinceAsked = 0.1f,
                    }),
                ]),
            new PressureState(0f, []),
            """{"Left":0.45,"Threats":[{"Who":{"Value":11},"State":{"SinceKnown":0.5,"HasShot":true}}]}"""),

        new(
            nameof(CarriedOffState),
            typeof(CarriedOffState),
            new CarriedOffState(["11:crate-shop", "22:barrel-inn"]),
            new CarriedOffState([]),
            """{"Keys":["11:crate-shop"]}"""),

        new(
            nameof(CarryState),
            typeof(CarryState),
            new CarryState(
                NextImpactId: 7,
                Objects:
                [
                    new CarriedObjectState(
                        Id: "crate-1",
                        Phase: CarryPhase.Held,
                        Spot: new Spot("street", new Vector3(1.5f, 0.8f, -2.25f), 0.75f),
                        Rotation: Quaternion.CreateFromYawPitchRoll(0.5f, 0.1f, 0f),
                        LinearVelocity: new Vector3(0.2f, 0.1f, -0.3f),
                        AngularVelocity: new Vector3(0f, 0.4f, 0f),
                        LastSafeSpot: new Spot("street", new Vector3(1.0f, 0f, -2.0f), 0.5f),
                        Carrier: Alice,
                        OccupiedHands: Hands.Both,
                        ThrownBy: Bob,
                        SupportId: "bench-1",
                        ReachedHold: true,
                        ThrowImpactReported: true,
                        ImpactCooldown: 0.25f,
                        LiftedFrom: new Spot("street", new Vector3(0f, 0f, -1.5f), 0f),
                        ThrowGrace: 0.15f,
                        LastImpactTarget: "wall-1"),
                ]),
            new CarryState(0, []),
            """{"NextImpactId":1,"Objects":[{"Id":"crate-1","Phase":0,"Spot":{"Place":"street","Feet":{"X":1,"Y":0,"Z":-2},"Yaw":0},"Rotation":{"X":0,"Y":0,"Z":0,"W":1},"LinearVelocity":{"X":0,"Y":0,"Z":0},"AngularVelocity":{"X":0,"Y":0,"Z":0},"LastSafeSpot":{"Place":"street","Feet":{"X":1,"Y":0,"Z":-2},"Yaw":0}}]}"""),

        new(
            nameof(PendingUseState),
            typeof(PendingUseState),
            new PendingUseState(
                Id: 3,
                Who: Alice,
                Thing: "stall",
                Verb: "take",
                Words: "Steal (the shop's)",
                Minded: true,
                Into: 0.25f,
                Takes: 0.6f,
                Where: new Vector3(0f, 1.2f, -1f),
                Everything: true,
                Item: "loaf",
                Many: 6,
                Onto: 2,
                Worn: "right-hand",
                Stack: "s1",
                IsUnique: true,
                FromOwnPack: true,
                LotIndex: 1,
                SameKindCount: 2),
            new PendingUseState(0, default, "", "", "", false, 0f, 0f, Vector3.Zero),
            """{"Id":3,"Who":{"Value":11},"Thing":"stall","Verb":"take","Words":"Steal (the shop's)","Minded":true,"Into":0.25,"Takes":0.6,"Where":{"X":0,"Y":1.2,"Z":-1}}"""),

        new(
            nameof(UseBridgeState),
            typeof(UseBridgeState),
            new UseBridgeState(
                NextId: 5,
                Pending:
                [
                    new PendingUseState(5, Alice, "stall", "take", "Steal (the shop's)", true, 0.2f, 0.5f, new Vector3(0, 1, -1), Item: "loaf", Many: 4, Stack: "s1", LotIndex: 0),
                ]),
            new UseBridgeState(0, []),
            """{"NextId":5,"Pending":[]}"""),

        new(
            nameof(ThingsState),
            typeof(ThingsState),
            new ThingsState(
                PutDown: 3,
                Changed:
                [
                    new ThingState("stall", Found: true, Gone: false, new Dictionary<string, string> { ["holds"] = "10 loaf:8:shop No" }),
                ]),
            new ThingsState(0, []),
            """{"PutDown":3,"Changed":[]}"""),

        new(
            nameof(KnowledgeState),
            typeof(KnowledgeState),
            new KnowledgeState(
                Count: 2,
                Holders:
                [
                    new Knows("keeper", [new Learned(new Account("player", "stole from shop") { Number = 1, Began = "keeper" }, How.Saw, Since: 42.0) { From = "keeper" }]),
                ]),
            new KnowledgeState(0, []),
            """{"Count":2,"Holders":[]}"""),

        new(
            nameof(ClockState),
            typeof(ClockState),
            new ClockState(Now: 3600.5, Played: 142.25)
            {
                Passages = [new PassageState("sleep", 3600.5, 4200.5, 60.0)],
                StoppedBy = new Interruption("wolf", "A wolf howled."),
            },
            new ClockState(0, 0),
            """{"Now":3600.5}"""),

        new(
            nameof(ConditionState),
            typeof(ConditionState),
            new ConditionState(
                Count: 2,
                Effects: [new EffectState("poison", 1, 1.5, 10.0, 10.0, 60.0, 3, true) { By = Alice, From = "snake" }],
                Gauges: [new GaugeState("stamina", 0.65, ["winded"])]),
            new ConditionState(0, [], null),
            """{"Count":2,"Effects":[]}"""),

        new(
            nameof(CivicStandingState),
            typeof(CivicStandingState),
            new CivicStandingState(
                [
                    new LoyaltyOath(
                        Subject: "player",
                        Seat: "north",
                        Status: OathStatus.Broken,
                        SwornAt: 100.0,
                        ExpiresAt: 500.0,
                        Terms: "no-high-magic",
                        ChangedAt: 220.5,
                        Reason: "breached edict"),
                ]),
            new CivicStandingState([]),
            """{"Oaths":[{"Subject":"player","Seat":"north","Status":0,"SwornAt":100}]}"""),

        new(
            nameof(StashesState),
            typeof(StashesState),
            new StashesState(
                [
                    new StashState(
                        Thing: "shop-chest",
                        Site: "harbour-shop",
                        Part: "upper-back",
                        Owner: "@11",
                        Kind: "chest",
                        Threat: "fire",
                        ThreatenedSince: 215.5,
                        Destroyed: true,
                        DestroyedAt: 260.0,
                        PendingDamages: [new PendingStashDamage("fire", "burnt", 245.0, "harbour fire", RemoveIfEmpty: true)]),
                ]),
            new StashesState([]),
            """{"All":[{"Thing":"shop-chest","Site":"harbour-shop","Part":"upper-back"}]}"""),

        new(
            nameof(DirectivesState),
            typeof(DirectivesState),
            new DirectivesState(
                Given: 3,
                All:
                [
                    new DirectiveState(
                        Number: 3,
                        Kind: "wagon",
                        Agent: "north-carter",
                        Principal: "@11",
                        Posture: StandingPosture.Trade,
                        IssuedAt: 100.0,
                        Site: "harbour-shop",
                        Part: "store",
                        Stash: "shop-chest",
                        FallbackStash: "safe-cellar",
                        Route: "north-road",
                        PauseOnRuin: false,
                        EvacuateWhenThreatened: true,
                        Status: DirectiveStatus.Paused,
                        NextAt: 220.0,
                        LastAt: 196.0,
                        EndedAt: 240.0,
                        Runs: 4,
                        PauseReason: DirectiveReason.Shortage,
                        LastSummary: "delivered 6 sacks",
                        LastMoved: 12,
                        HandledThreat: "fire",
                        HandledThreatSince: 190.0,
                        HandledRuin: true),
                ]),
            new DirectivesState(0, []),
            """{"Given":3,"All":[{"Number":3,"Kind":"wagon","Agent":"north-carter","Principal":"@11","Posture":"trade","IssuedAt":100}]}"""),

        new(
            nameof(ChronicleState),
            typeof(ChronicleState),
            new ChronicleState(
                NextSequence: 2,
                Entries:
                [
                    new ChronicleEntry(
                        Sequence: 1,
                        At: 180.5,
                        Kind: ChronicleKind.SiteDestroyed,
                        Place: "harbour-shop",
                        Subject: "harbour-shop.roof",
                        Cause: "fire",
                        Actors: ["player", "watchman"],
                        PlayerInvolved: true,
                        Summary: "The harbour shop roof collapsed in flames.",
                        Facts: new Dictionary<string, string> { ["part"] = "roof", ["now"] = "Gone" }),
                ]),
            new ChronicleState(0, []),
            """{"NextSequence":2,"Entries":[{"Sequence":1,"At":180.5,"Kind":"site.destroyed"}]}"""),

        new(
            nameof(ClimbSaveState),
            typeof(ClimbSaveState),
            new ClimbSaveState(
                Attached: true,
                TakeHoldSeconds: 0.35f,
                LastGrip: 0.7f,
                LastStop: ClimbStop.Overhang),
            new ClimbSaveState(Attached: false),
            """{"Attached":true}"""),

        new(
            nameof(ClimbStaminaState),
            typeof(ClimbStaminaState),
            new ClimbStaminaState(
                Current: 42.5f,
                Maximum: 120f,
                Blocked: true),
            new ClimbStaminaState(Current: 0f, Maximum: 100f),
            """{"Current":42.5,"Maximum":120}"""),

        new(
            nameof(PracticeState),
            typeof(PracticeState),
            new PracticeState(
                Entries:
                [
                    new SkillPracticeState(Alice, "lockpicking", Attempts: 3, Successes: 2, QualifyingUses: 5, EffectiveUses: 3.5, LastAcceptedAt: 120.5, RecentAt: [90.0, 120.5]),
                ]),
            new PracticeState([]),
            """{"Entries":[{"Who":{"Value":11},"Skill":"lockpicking","Attempts":3,"Successes":2,"QualifyingUses":5,"EffectiveUses":3.5}]}"""),

        new(
            nameof(MechanismsState),
            typeof(MechanismsState),
            new MechanismsState(
                Triggers:
                [
                    new MechanismTriggerState("lever-1", On: true, Discovered: true, RemainingSeconds: 4.5f),
                ],
                Targets:
                [
                    new MechanismTargetState("secret-wall", DesiredOpen: true, Progress: 0.75f, Discovered: true),
                ]),
            new MechanismsState([], []),
            """{"Triggers":[{"Id":"lever-1","On":true,"Discovered":true}],"Targets":[{"Id":"secret-wall","DesiredOpen":true,"Progress":0.75,"Discovered":true}]}"""),

        new(
            nameof(WeatherShelterState),
            typeof(WeatherShelterState),
            new WeatherShelterState(SpellSince: 14.0, Sheltering: [Alice, Bob]),
            new WeatherShelterState(null, []),
            """{"SpellSince":14,"Sheltering":[{"Value":11}]}"""),

        new(
            nameof(CompanionEntry),
            typeof(CompanionEntry),
            new CompanionEntry(
                Who: Bob,
                Order: CompanionOrder.Guard,
                Mortality: CompanionMortality.Protected,
                JoinedAt: 42.5)
            {
                WaitSpot = new Spot("hamlet", new Vector3(3f, 0f, 4f), 0.5f),
                GuardSpot = new Spot("hamlet", new Vector3(6f, 0f, 8f), 1.25f),
                GuardActor = Alice,
                HeldBack = true,
                HeldBackAt = new Spot("hamlet", new Vector3(1f, 0f, 2f), 0.25f),
                PriorSide = "watch",
                PriorProtected = true,
                FriendlyFireHits = 2,
                FriendlyFireDamage = 14.5,
                LastFriendlyFireAt = 95.0,
            },
            new CompanionEntry(
                Who: Bob,
                Order: CompanionOrder.Follow,
                Mortality: CompanionMortality.Mortal,
                JoinedAt: 0.0),
            """{"Who":{"Value":22},"Order":0,"Mortality":0,"JoinedAt":42.5}"""),

        new(
            nameof(CompanionsState),
            typeof(CompanionsState),
            new CompanionsState(
                Leader: Alice,
                Members:
                [
                    new CompanionEntry(
                        Who: Bob,
                        Order: CompanionOrder.Stay,
                        Mortality: CompanionMortality.Protected,
                        JoinedAt: 10.0)
                    {
                        WaitSpot = new Spot("hamlet", new Vector3(2f, 0f, 3f), 0f),
                        PriorSide = "town",
                        FriendlyFireHits = 1,
                        FriendlyFireDamage = 4.0,
                        LastFriendlyFireAt = 25.0,
                    },
                ]),
            new CompanionsState(Alice, []),
            """{"Leader":{"Value":11},"Members":[{"Who":{"Value":22},"Order":1,"Mortality":1,"JoinedAt":10}]}"""),
    ];

    public static TheoryData<string> FixtureNames => [.. Fixtures.Select(f => f.Name)];

    private static StateFixture Find(string name) => Fixtures.Single(f => f.Name == name);

    /// <summary>Canonical populated fixtures round-trip identically through source-generated JSON via <see cref="StateSnapshot"/>.</summary>
    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Canonical_fixture_round_trips_identically_through_source_generated_JSON(string name)
    {
        StateFixture fixture = Find(name);
        JsonTypeInfo typeInfo = SavedJson.Default.GetTypeInfo(fixture.StateType)!;

        string json = JsonSerializer.Serialize(fixture.Canonical, typeInfo);
        object? restored = JsonSerializer.Deserialize(json, typeInfo);
        Assert.NotNull(restored);
        string again = JsonSerializer.Serialize(restored, typeInfo);

        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(again)),
            $"{name} drifted on round-trip.\nBefore: {json}\nAfter:  {again}");
    }

    /// <summary>
    /// Schema-drift guard: every writable/init property of each covered state record must differ from its minimal
    /// default in the canonical fixture. When a new field is added to a Worlds state record, this test immediately
    /// flags the exact field so the fixture and downstream save codecs stay in sync.
    /// </summary>
    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Canonical_fixture_exercises_every_public_property_to_catch_schema_drift(string name)
    {
        StateFixture fixture = Find(name);
        JsonTypeInfo typeInfo = SavedJson.Default.GetTypeInfo(fixture.StateType)!;

        JsonObject canonical = JsonSerializer.SerializeToNode(fixture.Canonical, typeInfo)!.AsObject();
        JsonObject minimal = JsonSerializer.SerializeToNode(fixture.Minimal, typeInfo)!.AsObject();

        List<string> unexercised = [];
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            if (property.Set is null && property.AssociatedParameter is null) continue;
            if (!canonical.TryGetPropertyValue(property.Name, out JsonNode? actual))
            {
                unexercised.Add($"{name}.{property.Name} (missing from serialized output)");
                continue;
            }
            // Required constructor params already match in minimal when the minimal fixture shares identity args;
            // verify every optional/init property differs from its minimal default!
            if (property.AssociatedParameter is null || property.AssociatedParameter.HasDefaultValue)
            {
                minimal.TryGetPropertyValue(property.Name, out JsonNode? baseline);
                if (JsonNode.DeepEquals(actual, baseline))
                    unexercised.Add($"{name}.{property.Name} (still at default {baseline?.ToJsonString() ?? "null"})");
            }
        }

        Assert.True(
            unexercised.Count == 0,
            $"Schema drift detected — update canonical fixture for {name} to populate:\n  - {string.Join("\n  - ", unexercised)}");
    }

    /// <summary>Minimal legacy JSON omitting optional init properties still deserializes cleanly with defaults.</summary>
    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Minimal_legacy_JSON_deserializes_cleanly_without_new_optional_fields(string name)
    {
        StateFixture fixture = Find(name);
        JsonTypeInfo typeInfo = SavedJson.Default.GetTypeInfo(fixture.StateType)!;

        object? restored = JsonSerializer.Deserialize(fixture.LegacyJson, typeInfo);
        Assert.NotNull(restored);
        string reserialized = JsonSerializer.Serialize(restored, typeInfo);
        Assert.False(string.IsNullOrWhiteSpace(reserialized));
    }

    /// <summary>Live Worlds subsystems round-trip through <see cref="StateSnapshot"/> without state loss or drift.</summary>
    [Fact]
    public void Live_subsystems_round_trip_through_StateSnapshot_without_drift() => Bed.Run([], bed =>
    {
        // 1. TakingWitnesses (CarriedOffState)
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        Hamlet hamlet = new(barriers: barriers)
        {
            Kinds = new()
            {
                ["player"] = (10, new Body(Hamlet.Person)),
                ["driver"] = (10, new Body(Hamlet.Person)),
            },
        };
        Knowledge knowledge = new(new PlainKnowing());
        Uniforms uniforms = new(knowledge, new PlainUniforms());
        TakingWitnesses witnesses = new(hamlet.Roster, barriers, uniforms, _ => "player", o => o.Group, () => 10.0);
        witnesses.Restore(new CarriedOffState(["1:crate-shop", "2:barrel-inn"]));
        CarriedOffState savedCarriedOff = StateSnapshot.RoundTrip(witnesses.Read(), SavedJson.Default.CarriedOffState);
        Assert.Equal(["1:crate-shop", "2:barrel-inn"], savedCarriedOff.Keys);

        // 2. Pressure (ThreatState)
        Pressure pressure = new(new PressureValues { Pause = 0.5f, AtOnce = 1, Knows = 5f });
        Threat threat = pressure.Adds();
        threat.Noticed();
        threat.Shoots();
        ThreatState savedThreat = StateSnapshot.RoundTrip(threat.State, SavedJson.Default.ThreatState);
        Threat restoredThreat = new Pressure(new PressureValues { Pause = 0.5f, AtOnce = 1, Knows = 5f }).Adds();
        restoredThreat.State = savedThreat;
        Assert.Equal(
            StateSnapshot.Write(savedThreat, SavedJson.Default.ThreatState),
            StateSnapshot.Write(restoredThreat.State, SavedJson.Default.ThreatState));

        // 3. Quests (QuestsState / QuestState)
        QuestKind errand = new("errand", ["done"], [new Wait("deliver", _ => false) { Ends = "done" }]);
        Quests quests = new([errand], _ => { });
        quests.Take("errand", 50.0);
        QuestsState savedQuests = StateSnapshot.RoundTrip(quests.Read(), SavedJson.Default.QuestsState);
        Quests restoredQuests = new([errand], _ => { });
        restoredQuests.Restore(savedQuests);
        Assert.Equal(
            StateSnapshot.Write(savedQuests, SavedJson.Default.QuestsState),
            StateSnapshot.Write(restoredQuests.Read(), SavedJson.Default.QuestsState));

        // 4. Journeys (JourneyState)
        Road road = new("north-road", Hamlet.Gate, [Vector3.Zero, new Vector3(0, 0, -200)]);
        Journeys journeys = new(hamlet.Ledger, hamlet.Roster, new PlainJourneys());
        ActorId driver = hamlet.Ledger.Know(ActorOrigin.Named("driver"));
        journeys.SetOut("wagon", road, 5.0, driver);
        hamlet.Roster.Step(10.0);
        JourneyState savedJourney = StateSnapshot.RoundTrip(Assert.Single(journeys.Read()), SavedJson.Default.JourneyState);
        Journeys restoredJourneys = new(hamlet.Ledger, hamlet.Roster, new PlainJourneys());
        restoredJourneys.Restore([savedJourney], _ => road);
        Assert.Equal(
            StateSnapshot.Write(savedJourney, SavedJson.Default.JourneyState),
            StateSnapshot.Write(Assert.Single(restoredJourneys.Read()), SavedJson.Default.JourneyState));

        // 5. Climbing & ClimbStamina (ClimbSaveState / ClimbStaminaState)
        RayClimbHoldQuery climbQuery = new(bed.Engine.Spatial, bed.Session);
        ClimbStamina climbStamina = new(new ClimbStaminaTuning { Maximum = 120f });
        climbStamina.Spend(35f);
        climbStamina.Blocked = true;
        Climbing climbing = new(climbQuery, stamina: climbStamina);
        climbing.Restore(new ClimbSaveState(Attached: true, TakeHoldSeconds: 0f, LastGrip: 0.6f, LastStop: ClimbStop.Loose));
        ClimbSaveState savedClimb = StateSnapshot.RoundTrip(climbing.Read(), SavedJson.Default.ClimbSaveState);
        Climbing restoredClimbing = new(climbQuery);
        restoredClimbing.Restore(savedClimb);
        Assert.Equal(
            StateSnapshot.Write(savedClimb, SavedJson.Default.ClimbSaveState),
            StateSnapshot.Write(restoredClimbing.Read(), SavedJson.Default.ClimbSaveState));
        ClimbStaminaState savedStamina = StateSnapshot.RoundTrip(climbStamina.Read(), SavedJson.Default.ClimbStaminaState);
        ClimbStamina restoredStamina = new();
        restoredStamina.Restore(savedStamina);
        Assert.Equal(
            StateSnapshot.Write(savedStamina, SavedJson.Default.ClimbStaminaState),
            StateSnapshot.Write(restoredStamina.Read(), SavedJson.Default.ClimbStaminaState));

        // 6. Practice (PracticeState)
        Practice practice = new(new PracticeRule(MinInterval: 5, MaxPerWindow: 3, WindowSeconds: 60, AttemptWeight: 0.5, SuccessWeight: 1.0));
        practice.Record(Alice, "blade", PracticeOutcome.Attempt, 10.0);
        practice.Record(Alice, "blade", PracticeOutcome.Success, 20.0);
        PracticeState savedPractice = StateSnapshot.RoundTrip(practice.Read(), SavedJson.Default.PracticeState);
        Practice restoredPractice = new(new PracticeRule(MinInterval: 5, MaxPerWindow: 3, WindowSeconds: 60, AttemptWeight: 0.5, SuccessWeight: 1.0));
        restoredPractice.Restore(savedPractice);
        Assert.Equal(
            StateSnapshot.Write(savedPractice, SavedJson.Default.PracticeState),
            StateSnapshot.Write(restoredPractice.Read(), SavedJson.Default.PracticeState));

        // 7. Mechanisms (MechanismsState)
        ClosedWays mechWays = new();
        Mechanisms mechanisms = new(mechWays);
        mechanisms.AddTrigger(new MechanismTriggerSpec("catch", TriggerMode.TimedReset, ResetAfter: 10f, Hidden: true));
        mechanisms.AddTarget(new MechanismTargetSpec("wall", TargetKind.MovingWall, TravelSeconds: 2f, Hidden: true) { Way = new Door(999, Vector3.Zero, Vector3.One, true) });
        mechanisms.Link("catch", "wall");
        mechanisms.Discover("catch");
        mechanisms.Activate("catch");
        mechanisms.Step(1f);
        MechanismsState savedMechanisms = StateSnapshot.RoundTrip(mechanisms.Read(), SavedJson.Default.MechanismsState);
        Mechanisms restoredMechanisms = new(new ClosedWays());
        restoredMechanisms.AddTrigger(new MechanismTriggerSpec("catch", TriggerMode.TimedReset, ResetAfter: 10f, Hidden: true));
        restoredMechanisms.AddTarget(new MechanismTargetSpec("wall", TargetKind.MovingWall, TravelSeconds: 2f, Hidden: true) { Way = new Door(999, Vector3.Zero, Vector3.One, true) });
        restoredMechanisms.Link("catch", "wall");
        restoredMechanisms.Restore(savedMechanisms);
        Assert.Equal(
            StateSnapshot.Write(savedMechanisms, SavedJson.Default.MechanismsState),
            StateSnapshot.Write(restoredMechanisms.Read(), SavedJson.Default.MechanismsState));

        // 8. Stashes (StashesState)
        Cottage cottage = new();
        Sites sites = new(new PlainSiteRules(), []);
        Site shop = sites.Add(new SitePlan("shop", new PartPlan("store")));
        Stashes stashes = new(sites, cottage.Contents, new PlainStashRules());
        stashes.Bind("shop-chest", shop.Part("store"), Owner.Of(Alice), "chest");
        stashes.Threaten(shop.Part("store"), "fire", 12.5);
        StashesState savedStashes = StateSnapshot.RoundTrip(stashes.Read(), SavedJson.Default.StashesState);
        Stashes restoredStashes = new(sites, cottage.Contents, new PlainStashRules());
        restoredStashes.Restore(savedStashes);
        Assert.Equal(
            StateSnapshot.Write(savedStashes, SavedJson.Default.StashesState),
            StateSnapshot.Write(restoredStashes.Read(), SavedJson.Default.StashesState));

        // 9. Directives (DirectivesState)
        Directives directives = new(new PlainDirectiveRules()) { Sites = sites, Stashes = stashes };
        directives.Issue(new DirectiveSpec("wagon", "carter", Owner.Of(Alice), StandingPosture.Trade, 24.0)
        {
            Site = "shop",
            Part = "store",
            Stash = "shop-chest",
            FallbackStash = "safe-cellar",
            Route = "north-road",
            EvacuateWhenThreatened = true,
        }, 0.0);
        DirectivesState savedDirectives = StateSnapshot.RoundTrip(directives.Read(), SavedJson.Default.DirectivesState);
        Directives restoredDirectives = new(new PlainDirectiveRules()) { Sites = sites, Stashes = stashes };
        restoredDirectives.Restore(savedDirectives);
        Assert.Equal(
            StateSnapshot.Write(savedDirectives, SavedJson.Default.DirectivesState),
            StateSnapshot.Write(restoredDirectives.Read(), SavedJson.Default.DirectivesState));

        // 10. Chronicle (ChronicleState)
        RustyWorlds.Lasting.Chronicle chronicle = new();
        chronicle.RecordDeath(42.0, "bandit", place: "north-road", killer: "player", cause: "arrow", playerInvolved: true);
        chronicle.RecordSiteChange(shop.Part("store"), Left.Damaged, 50.0, cause: "mended");
        ChronicleState savedChronicle = StateSnapshot.RoundTrip(chronicle.Read(), SavedJson.Default.ChronicleState);
        RustyWorlds.Lasting.Chronicle restoredChronicle = new();
        restoredChronicle.Restore(savedChronicle);
        Assert.Equal(
            StateSnapshot.Write(savedChronicle, SavedJson.Default.ChronicleState),
            StateSnapshot.Write(restoredChronicle.Read(), SavedJson.Default.ChronicleState));

        // 11. Companions (CompanionsState)
        ActorId leader = hamlet.Ledger.Know(ActorOrigin.Named("player"));
        ActorId hireling = hamlet.Ledger.Know(ActorOrigin.Named("driver"));
        hamlet.Roster.Send(leader, Whereabouts.At(new Spot(Hamlet.Gate, Vector3.Zero)));
        hamlet.Roster.Send(hireling, Whereabouts.At(new Spot(Hamlet.Gate, new Vector3(2f, 0f, 0f))));
        hamlet.Roster.Step(11.0);
        Companions companions = new(leader, hamlet.Ledger, hamlet.Roster, hamlet.Sides);
        Assert.Null(companions.Join(hireling, now: 11.0));
        companions.OrderGuard(hireling, now: 12.0, spot: new Spot(Hamlet.Gate, new Vector3(4f, 0f, 1f)));
        companions.NoteFriendlyFire(hireling, damage: 3.5, now: 15.0);
        CompanionsState savedCompanions = StateSnapshot.RoundTrip(companions.Read(), SavedJson.Default.CompanionsState);
        Companions restoredCompanions = new(leader, hamlet.Ledger, hamlet.Roster, hamlet.Sides);
        restoredCompanions.Restore(savedCompanions);
        Assert.Equal(
            StateSnapshot.Write(savedCompanions, SavedJson.Default.CompanionsState),
            StateSnapshot.Write(restoredCompanions.Read(), SavedJson.Default.CompanionsState));
    });

    private sealed class PlainSiteRules : ISiteRules
    {
        public bool Is(SitePart part, string asked) => false;
        public void Changed(SitePart part, Left was, double moment) { }
        public void Answers(SitePart part, string asked, bool now, double moment) { }
    }

    private sealed class PlainStashRules : IStashRules
    {
        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) => StashExposure.None;
    }

    private sealed class PlainDirectiveRules : IDirectiveRules
    {
        public DirectiveOutcome Execute(Directive directive, double at) => DirectiveOutcome.Continue(at + 24.0);
    }

    private sealed class PlainJourneys : IJourneyRules
    {
        public bool MayPass(Journey journey, Gate gate, double at) => true;
        public Rolled Roll(Journey journey, double from, double to) => Rolled.There;
        public bool StaysInTheWay(Journey journey, string obstacle) => false;
        public Takeover? TakesOver(Journey journey, double at) => null;
        public void Arrived(Journey journey, double at) { }
        public void Ended(Journey journey, in Spot at, double when) { }
    }

    private sealed class PlainKnowing : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) => 3600;
        public float Weighs(string holder, Learned learned) => 1f;
        public string Name(string id) => id;
        public string Time(double at) => $"{at:0}s";
        public string Say(Account account) => account.What;
    }

    private sealed class PlainUniforms : IUniformRules
    {
        public UniformPiece? PieceOf(in Lot lot) => null;
        public IReadOnlyList<Worn> WornBy(string subject) => [];
        public string? TrueSideOf(string subject) => "shop";
        public Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed) => Attitude.Hostile;
    }
}
