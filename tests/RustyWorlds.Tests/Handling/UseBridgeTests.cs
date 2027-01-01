using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// Real-Engine tests for #13395: live screen-to-world <see cref="UseBridge"/> / <see cref="LotRef"/> / <see cref="Search"/>
/// integration, endpoint collider exclusion (<see cref="EndpointCollider"/>) with a keeper's 1.7 m walking box and a
/// real wall behind it, <see cref="PlayTime"/> policies, closing screens mid-action, goods moving/changing or guard
/// interruption before completion, save/reload mid-action, stock capping with one final account, and zero allocations.
/// </summary>
public sealed partial class UseBridgeTests
{
    private const ulong CounterMeshId = 601, KeeperMeshId = 602, WallBehindKeeperMeshId = 603, GuardBehindWallMeshId = 604;
    private static readonly ItemDefinition Loaf = new(ItemDefinitionId.Parse("loaf"), ItemKind.Fungible, 20, capacityCosts: [new(Larder.Weight, 1)]);
    private static readonly ItemDefinition Ring = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);
    private static readonly Owner Shop = Owner.Of("shop");
    private static readonly Verb TakeVerb = new("take", "Takes something along.") { Portions = true, Takes = "using" };

    [JsonSourceGenerationOptions(IncludeFields = true)]
    [JsonSerializable(typeof(ThingsState))]
    [JsonSerializable(typeof(KnowledgeState))]
    [JsonSerializable(typeof(CarriedOffState))]
    [JsonSerializable(typeof(UseBridgeState))]
    private sealed partial class BridgeSaveJson : JsonSerializerContext;

    private sealed class ShopOwnerRules(ActorId keeper) : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) =>
            verb.Name is "take" ? Leave.No : Leave.Free;
        public bool IsOf(ActorId who, string group) => group == Shop.Group && who == keeper;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => owner == Shop ? "the shop's" : "the keeper's";
        public string Say(Verb verb, string words, string whose, bool minded) => Ownership.StealWords(verb, words, whose, minded);
    }

    private sealed class ShopKnowingRules : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) => 3600;
        public float Weighs(string holder, Learned learned) => 1f;
        public string Name(string id) => id;
        public string Time(double at) => $"{at:0}s";
        public string Say(Account account) => account.What;
    }

    private sealed class ShopUniformRules(Dictionary<string, string> sides) : IUniformRules
    {
        public UniformPiece? PieceOf(in Lot lot) => null;
        public IReadOnlyList<Worn> WornBy(string subject) => [];
        public string? TrueSideOf(string subject) => sides.GetValueOrDefault(subject);
        public Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed) =>
            deed.SequenceEqual("returned") ? Attitude.Neutral
            : string.Equals(watcherSide, victimSide, StringComparison.Ordinal) ? Attitude.Hostile : null;
    }

    private static Vector3 EyesOf(in Standing standing) => standing.Feet + Vector3.UnitY * (standing.Body.Height * .92f);

    private sealed class ShopSightRules(BridgeRig rig) : ISightRules
    {
        public string Self => "player";

        public void About(List<Thing> things)
        {
            List<Usable> near = [];
            rig.Uses.Near(rig.Player, EyesOf(rig.Hamlet.Roster.StandingOf(rig.Player)), 10f, near);
            foreach (Usable one in near)
                things.Add(new Thing(one.Id, one.Person is null ? ThingKind.Something : ThingKind.Someone, one.Placed.At, new BodySize(.35f, .85f)) { Name = one.Id });
        }
    }

    private sealed class Pack(EntityId owner, ulong carries, Ownership ownership, ActorId who) : Container(owner)
    {
        public ulong Carries { get; set; } = carries;
        public override ulong? Limit(CapacityMetricId metric) => metric == Larder.Weight ? Carries : null;
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView view) => ownership.OwnFirst(who, this, view.Stacks);
        public override bool Takes(ItemDefinition item) => true;
    }

    private sealed class BridgeRig : IUseRules, IContentRules, IHistoryRules
    {
        private readonly Dictionary<ActorId, string> idMap = [];
        private readonly Dictionary<ActorId, EndpointCollider> actorColliders = [];
        private readonly Dictionary<string, string> sideMap = new(StringComparer.Ordinal);

        internal BridgeRig(Barriers barriers, bool wireEndpointColliders = true, ulong playerCarryLimit = 12, float takeDuration = 0.5f)
        {
            TakeDuration = takeDuration;
            Hamlet = new Hamlet(barriers: barriers)
            {
                Kinds = new()
                {
                    ["player"] = (10, new Body(Hamlet.Person)),
                    ["keeper"] = (10, new Body(Hamlet.Person)),
                    ["guard-wall"] = (10, new Body(Hamlet.Person)),
                    ["guard-open"] = (10, new Body(Hamlet.Person)),
                },
            };
            Things = new Things(Hamlet.Store, Hamlet, Warned.Add);
            Player = Spawn("player", new(0f, 0f, 0f), 0f);
            Keeper = Spawn("keeper", new(0f, 0f, -2.0f), MathF.PI); // Behind counter, facing +Z toward stall/player.
            GuardBehindWall = Spawn("guard-wall", new(0f, 0f, -3.8f), MathF.PI); // Behind real wall, facing +Z.

            if (wireEndpointColliders)
            {
                actorColliders[Keeper] = EndpointCollider.StaticMesh(KeeperMeshId);
                actorColliders[GuardBehindWall] = EndpointCollider.StaticMesh(GuardBehindWallMeshId);
            }

            sideMap["keeper"] = "shop";
            sideMap["guard-wall"] = "shop";
            sideMap["guard-open"] = "shop";

            Marks = new ItemMarks();
            Histories = new Histories(this);
            Containers = new ItemContainers(Store, id => id == Loaf.Id ? Loaf : id == Ring.Id ? Ring : Larder.Apple, new ItemDetails<string>(), Marks) { Histories = Histories };
            Ownership = new Ownership(Things, Hamlet.Ledger, Marks, new ShopOwnerRules(Keeper));
            Contents = new Contents(Things, Hamlet.Ledger, Hamlet.Roster, Containers, this)
            {
                Ownership = Ownership,
                Take = new Use(TakeVerb, "Take"),
            };
            People people = new(Hamlet.Roster, new BodySize(.3f, .3f), who => idMap.GetValueOrDefault(who, $"{who}"));
            Play = new PlayTime();
            Uses = new Uses(Hamlet.Ledger, Hamlet.Roster, barriers, this, Things, people)
            {
                Ownership = Ownership,
                Play = Play,
                ColliderOf = wireEndpointColliders ? who => actorColliders.GetValueOrDefault(who) : null,
            };
            Bridge = new UseBridge(Uses);
            Play.Takes("using", () => Uses.Busy(Player));

            Knowledge = new Knowledge(new ShopKnowingRules());
            Uniforms = new Uniforms(Knowledge, new ShopUniformRules(sideMap));
            Witnesses = new TakingWitnesses(
                Hamlet.Roster,
                barriers,
                Uniforms,
                who => idMap.GetValueOrDefault(who),
                owner => owner.Group ?? (owner.Person is ActorId p ? idMap.GetValueOrDefault(p) : null),
                () => Now,
                ownership: Ownership,
                onWitnessed: (w, u, l) => OnWitnessed?.Invoke(w, u, l),
                colliderOf: wireEndpointColliders ? who => actorColliders.GetValueOrDefault(who) : null);

            PlayerPack = GivePack(Player, playerCarryLimit);
            Sight = new Sight(new ShopSightRules(this), new WalkGround(barriers));
            Actions = new Actions(Sight, _ => { }, () => Sight.Look(new Gaze(EyesOf(Hamlet.Roster.StandingOf(Player)), -Vector3.UnitZ), Now)) { Time = Play };
            Search = new Search(Uses, Contents, Player, Actions.Ask);
            Pointing = new Pointing(Uses, Player);
            UseKey = new UseKey(Uses, Pointing, Player, Actions.Ask) { Search = Search };
            UseActions = new UseActions(Actions, Sight, Uses, UseKey, Player, Search);
        }

        internal Hamlet Hamlet { get; }
        internal Things Things { get; }
        internal InventoryStore Store { get; } = new();
        internal ItemMarks Marks { get; }
        internal Histories Histories { get; }
        internal ItemContainers Containers { get; }
        internal Ownership Ownership { get; }
        internal Contents Contents { get; }
        internal PlayTime Play { get; }
        internal Uses Uses { get; }
        internal UseBridge Bridge { get; }
        internal Knowledge Knowledge { get; }
        internal Uniforms Uniforms { get; }
        internal TakingWitnesses Witnesses { get; }
        internal Sight Sight { get; }
        internal Actions Actions { get; }
        internal Search Search { get; }
        internal Pointing Pointing { get; }
        internal UseKey UseKey { get; }
        internal UseActions UseActions { get; }
        internal ActorId Player { get; }
        internal ActorId Keeper { get; }
        internal ActorId GuardBehindWall { get; }
        internal Pack PlayerPack { get; }
        internal double Now { get; set; } = 10.0;
        internal DiscoveryPolicy Policy { get; set; } = DiscoveryPolicy.Witnessed;
        internal float TakeDuration { get; set; }
        internal float TakeKeeps { get; set; }
        internal Action<ActorId, Used, Learned?>? OnWitnessed { get; set; }
        internal List<Used> Events { get; } = [];
        internal List<string> Warned { get; } = [];
        internal long NextHappening { get; set; } = 1;

        internal ActorId Spawn(string name, Vector3 feet, float yaw)
        {
            ActorId id = Hamlet.Ledger.Know(ActorOrigin.Named(name));
            Hamlet.Roster.Send(id, Whereabouts.At(new Spot(Hamlet.Gate, feet, yaw)));
            Hamlet.Roster.Step(Now);
            idMap[id] = name;
            return id;
        }

        internal Pack GivePack(ActorId who, ulong carries)
        {
            Assert.True(Hamlet.Roster.TryGet(who, out Actor? actor));
            Pack pack = new(actor.Entity, carries, Ownership, who);
            Containers.Restore(pack, new([], []));
            actor.Give(new HoldsThings(Contents, pack, who)
            {
                Look = new(new("search", "Pick pocket."), "Pick pocket"),
                OpenTo = _ => true,
            });
            return pack;
        }

        internal void AddStall(string id = "stall", Vector3? at = null, ulong loaves = 14, bool withRing = false)
        {
            Vector3 pos = at ?? new(0f, 0f, -1.0f);
            Assert.True(Things.Add(id, new Spot(Hamlet.Gate, pos), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
            {
                thing.Give(new HoldsThings(Contents)
                {
                    Look = new(new("search", "Look inside."), "Look inside"),
                    Fills = filling =>
                    {
                        if (loaves > 0) filling.Edit.Add(filling.Container, Loaf.Id, loaves, WhenFull.RefuseAll);
                        if (withRing) filling.Edit.AddUnique(filling.Container, new ItemState(Hamlet.Store.Create(), Ring));
                    },
                }).Give(new Belongs(Ownership, Shop));
            }));
        }

        internal void AddBehindWallChest(string id = "back-chest")
        {
            Assert.True(Things.Add(id, new Spot(Hamlet.Gate, new(0f, 0f, -3.5f)), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
            {
                thing.Give(new HoldsThings(Contents)
                {
                    Look = new(new("search", "Look inside."), "Look inside"),
                    Fills = filling => filling.Edit.Add(filling.Container, Loaf.Id, 3, WhenFull.RefuseAll),
                }).Give(new Belongs(Ownership, Shop));
            }));
        }

        internal HoldsThings PlayerHolds => Contents.PackOf(Hamlet.Roster.TryGet(Player, out Actor? actor) ? actor : null!)!;

        internal void StepWorld(int steps, float dt = 1f / 60f)
        {
            for (int i = 0; i < steps; i++)
            {
                if (!Play.Goes) continue;
                Now += dt;
                Hamlet.Roster.Step(Now);
                Uses.Step(dt);
                Contents.Step();
                Play.Passed(dt);
            }
        }

        // IUseRules
        public void Arrange(in Asking asking, List<Use> uses)
        {
            if (TakeDuration <= 0f && TakeKeeps <= 0f) return;
            for (int i = 0; i < uses.Count; i++)
                if (uses[i].Verb.Name == "take" && uses[i].Minded)
                    uses[i] = uses[i] with { Takes = TakeDuration, Keeps = TakeKeeps };
        }

        public void Notice(in Asking asking, in Use use, List<ActorId> by) => Witnesses.FindWitnesses(asking, use, by);
        public string? StopMinded(in Asking asking, in Use use, ReadOnlySpan<ActorId> noticed) => TakingWitnesses.StopIfNoticed(Policy, use, noticed, "Guard stops your hand.");

        public void Told(in Used used)
        {
            Events.Add(used);
            Search.Told(used);
            Witnesses.Record(used, new Spot(Hamlet.Gate, Hamlet.Roster.StandingOf(used.Who).Feet), NextHappening++);
        }

        public void Warn(string what) => Warned.Add(what);

        // IContentRules
        public string Write(Container container)
        {
            InventoryView view = Store.View(container.Owner);
            IEnumerable<string> stacks = view.Stacks.Select(s => $"{s.Id.Value}|{s.Definition.Value}|{s.Quantity}|{Ownership.Write(Marks.Of(new StackPlace(container.Owner, s.Id)))}");
            IEnumerable<string> uniques = view.UniqueItems.Select(u => $"*|{u.Definition.Value}|{Ownership.Write(Marks.Of(u.Entity))}");
            return string.Join(';', stacks.Concat(uniques));
        }

        public void Read(Container container, string written)
        {
            if (string.IsNullOrEmpty(written)) { Containers.Restore(container, new([], [])); return; }
            List<InventoryStack> stacks = [];
            List<ItemState> uniques = [];
            List<(InventoryStackId, Mark)> stackMarks = [];
            List<(EntityId, Mark)> uniqueMarks = [];
            foreach (string part in written.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] bits = part.Split('|');
                if (bits[0] == "*")
                {
                    ItemDefinition def = bits[1] == Ring.Id.Value ? Ring : Larder.Apple;
                    EntityId entity = Hamlet.Store.Create();
                    uniques.Add(new ItemState(entity, def));
                    if (bits.Length > 2 && bits[2].Length > 0) uniqueMarks.Add((entity, Ownership.ReadMark(bits[2])));
                }
                else
                {
                    InventoryStackId sid = InventoryStackId.Parse(bits[0]);
                    stacks.Add(new InventoryStack(sid, ItemDefinitionId.Parse(bits[1]), ulong.Parse(bits[2])));
                    if (bits.Length > 3 && bits[3].Length > 0) stackMarks.Add((sid, Ownership.ReadMark(bits[3])));
                }
            }
            Containers.Restore(container, new(stacks, uniques));
            foreach ((InventoryStackId sid, Mark mark) in stackMarks) Marks.Set(new StackPlace(container.Owner, sid), mark);
            foreach ((EntityId eid, Mark mark) in uniqueMarks) Marks.Set(eid, mark);
        }

        public string Call(in Lot lot) => lot.Item == Loaf.Id ? "bread" : lot.Item == Ring.Id ? "ring" : lot.Item.Value;
        public string Call(in Holder who) => who.Thing ?? (who.Person is ActorId p ? idMap.GetValueOrDefault(p, "somebody") : "somebody");
    }

    private static void LayShopGeometry(Bed bed)
    {
        // Low counter at Z = -1.2 (0.9 m high — hands & sight go over it).
        bed.Add(CounterMeshId, Vector3.Zero, new Solid(new(-1.5f, 0f, -1.5f), new(1.5f, 0.9f, -1.0f)));
        // Keeper's own 1.7 m solid walking box behind the counter at Z = -2.0.
        bed.Add(KeeperMeshId, Vector3.Zero, new Solid(new(-0.35f, 0f, -2.35f), new(0.35f, 1.7f, -1.65f)));
        // Real solid wall behind the keeper at Z = -2.9.
        bed.Add(WallBehindKeeperMeshId, Vector3.Zero, new Solid(new(-4f, 0f, -3.1f), new(4f, 3f, -2.7f)));
        // Guard's own 1.7 m solid walking box behind the real wall at Z = -3.8.
        bed.Add(GuardBehindWallMeshId, Vector3.Zero, new Solid(new(-0.35f, 0f, -4.15f), new(0.35f, 1.7f, -3.45f)));
    }

    /// <summary>
    /// Taking one owned item through direct Use, projected screen row (LotRef + UseBridge), Search + UseBridge, and
    /// blind agent (Actions.Ask) all agree on reach, permission, elapsed time, witnesses (keeper with 1.7 m collider
    /// sees; guard behind real wall does NOT), and final state under both Witnessed and Prevented policies.
    /// </summary>
    [Theory]
    [InlineData("direct-use", DiscoveryPolicy.Witnessed)]
    [InlineData("projected-screen", DiscoveryPolicy.Witnessed)]
    [InlineData("search-bridge", DiscoveryPolicy.Witnessed)]
    [InlineData("blind-agent", DiscoveryPolicy.Witnessed)]
    [InlineData("direct-use", DiscoveryPolicy.Prevented)]
    [InlineData("projected-screen", DiscoveryPolicy.Prevented)]
    [InlineData("search-bridge", DiscoveryPolicy.Prevented)]
    [InlineData("blind-agent", DiscoveryPolicy.Prevented)]
    public void Owned_item_taken_via_direct_Use_projected_screen_Search_and_blind_agent_agree_with_keeper_collider_and_real_wall(
        string mode, DiscoveryPolicy policy) => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, wireEndpointColliders: true, takeDuration: 0.5f) { Policy = policy };
        rig.AddStall();
        rig.AddBehindWallChest();
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        // Keeper is reachable across the counter despite their 1.7 m solid walking box, while chest behind real wall is blocked!
        Assert.True(rig.Uses.TryGet("keeper", out Usable keeperUsable));
        Assert.Equal(InHand.Yes, rig.Uses.Reaches(rig.Player, keeperUsable));
        Assert.True(rig.Uses.TryGet("back-chest", out Usable backChest));
        Assert.Equal(InHand.TooFar, rig.Uses.Reaches(rig.Player, backChest));
        Assert.True(barriers.Stops(Reaching.Hand, EyesOf(rig.Hamlet.Roster.StandingOf(rig.Player)), new(0f, 1.0f, -3.5f)));

        UseOutcome submitted = default;
        switch (mode)
        {
            case "direct-use":
                Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 4)));
                break;

            case "projected-screen":
                // Projected row holds a stable LotRef back to the real lot without opening Search or stepping Uses synchronously.
                LotRef rowRef = LotRef.Of(stallUsable, stall.Lots[0]);
                submitted = rig.Bridge.Submit(rig.Player, rowRef, "take", many: 4);
                Assert.Equal(UseStatus.Pending, submitted.Status);
                Assert.True(submitted.Id > 0);
                Assert.Equal(UsedHow.Began, submitted.Used!.Value.How);
                break;

            case "search-bridge":
                Assert.Null(rig.Uses.Begin(rig.Player, "stall", "search"));
                Assert.True(rig.Search.IsOpen);
                Assert.NotNull(rig.Search.ChosenRef);
                Assert.Equal("stall", rig.Search.ChosenRef!.Value.Thing);
                rig.Search.More(-10); // 14 -> 4
                Assert.Equal(4ul, rig.Search.Many);
                submitted = rig.Bridge.Submit(rig.Search);
                Assert.Equal(UseStatus.Pending, submitted.Status);
                break;

            case "blind-agent":
                rig.Sight.Look(new Gaze(EyesOf(rig.Hamlet.Roster.StandingOf(rig.Player)), -Vector3.UnitZ), rig.Now);
                Assert.Null(rig.Actions.Ask(new Asked("search", "stall")));
                Assert.Null(rig.Actions.Ask(new Asked("take", "bread", 4)));
                break;
        }

        // Elapsed time: nothing has moved synchronously! Keeper (not guard behind real wall) already noticed Began!
        Assert.Equal(14ul, stall.Lots[0].Count);
        Assert.Empty(rig.PlayerHolds.Lots);
        Assert.True(rig.Uses.Busy(rig.Player));
        Used began = Assert.Single(rig.Events, e => e.Verb.Name == "take" && e.How == UsedHow.Began);
        Assert.Equal([rig.Keeper], began.Noticed);
        Assert.Empty(rig.Knowledge.Of("guard-wall", rig.Now));

        // Advance world time cleanly under PlayTime (0.5 s = 30 steps; run 35 to complete).
        rig.StepWorld(35);
        Assert.False(rig.Uses.Busy(rig.Player));

        if (policy == DiscoveryPolicy.Witnessed)
        {
            Assert.Equal(10ul, stall.Lots[0].Count);
            Assert.Equal(4ul, rig.PlayerHolds.Lines.Single().Count);
            Assert.Equal(new Mark(Shop, Leave.No), rig.Ownership.MarkOf(rig.PlayerHolds.Lots.Single()));
            TakenAs keeperKnows = rig.Uniforms.TakenFor("keeper", "player", rig.Now);
            Assert.Equal(TakenKind.Deed, keeperKnows.Kind);
            Assert.Contains("stole", keeperKnows.Learned!.Account.What);
            Assert.Empty(rig.Knowledge.Of("guard-wall", rig.Now));

            if (mode is "projected-screen" or "search-bridge")
            {
                Assert.True(rig.Bridge.TryGet(submitted.Id, out UseOutcome final));
                Assert.Equal(UseStatus.Finished, final.Status);
                Assert.Null(final.Refusal);
                Assert.Equal(UsedHow.Done, final.Used!.Value.How);
                Assert.Equal(4ul, final.Hands!.Went.Single().Count);
            }
        }
        else
        {
            Assert.Equal(14ul, stall.Lots[0].Count);
            Assert.Empty(rig.PlayerHolds.Lots);
            Assert.Contains(rig.Knowledge.Of("keeper", rig.Now), l => l.Account.What.Contains("tried to steal", StringComparison.Ordinal));
            Assert.DoesNotContain(rig.Knowledge.Of("keeper", rig.Now), l => l.Account.What.Contains("stole", StringComparison.Ordinal));
            Assert.Empty(rig.Knowledge.Of("guard-wall", rig.Now));

            if (mode is "projected-screen" or "search-bridge")
            {
                Assert.True(rig.Bridge.TryGet(submitted.Id, out UseOutcome final));
                Assert.Equal(UseStatus.Refused, final.Status);
                Assert.Equal("Guard stops your hand.", final.Refusal!.Why);
                Assert.Equal(UsedHow.Failed, final.Used!.Value.How);
                Assert.Null(final.Hands);
            }
        }
    });

    [Fact]
    public void PlayTime_policy_controls_pending_bridge_transfer_without_synchronous_stepping() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0.5f);
        rig.AddStall();

        bool screenOpen = true;
        Behind behindMode = Behind.Waits;
        rig.Play.Screen("pack", () => screenOpen, () => behindMode);

        // 1. Behind.Waits: world stands still while browsing, runs ONLY while transfer is underway, then waits again!
        Assert.False(rig.Play.Goes);
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));
        UseOutcome pending = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 3);
        Assert.Equal(UseStatus.Pending, pending.Status);
        Assert.True(rig.Play.Goes);
        Assert.Equal(14ul, stall.Lots[0].Count);

        rig.StepWorld(15); // 0.25 s — halfway through.
        Assert.True(rig.Play.Goes);
        Assert.True(rig.Bridge.TryGetProgress(pending.Id, out float into, out float takes));
        Assert.InRange(into, 0.20f, 0.30f);
        Assert.Equal(0.5f, takes);
        Assert.Equal(14ul, stall.Lots[0].Count);

        rig.StepWorld(20); // Finishes at 0.5 s -> Play.Goes returns to false automatically!
        Assert.False(rig.Play.Goes);
        Assert.True(rig.Bridge.TryGet(pending.Id, out UseOutcome done));
        Assert.Equal(UseStatus.Finished, done.Status);
        Assert.Equal(11ul, stall.Lots[0].Count);
        Assert.Equal(3ul, rig.PlayerHolds.Lines.Single().Count);

        // 2. Behind.Held: timed transfer is refused upfront by PlayTime.HeldFast, zero moved!
        behindMode = Behind.Held;
        Assert.False(rig.Play.Goes);
        UseOutcome held = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Refused, held.Status);
        Assert.Equal(RefusalKind.QuestionWaiting, held.Refusal!.Kind);
        Assert.Equal(11ul, stall.Lots[0].Count);

        // 3. Behind.GoesOn: world runs freely while screen is open and completes on normal ticks.
        behindMode = Behind.GoesOn;
        Assert.True(rig.Play.Goes);
        UseOutcome live = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Pending, live.Status);
        rig.StepWorld(35);
        Assert.True(rig.Bridge.Consume(live.Id, out UseOutcome finished));
        Assert.Equal(UseStatus.Finished, finished.Status);
        Assert.Equal(9ul, stall.Lots[0].Count);
        Assert.False(rig.Bridge.TryGet(live.Id, out _)); // Consumed cleanly.
    });

    [Fact]
    public void Closing_screen_mid_action_continues_cleanly_or_cancels_explicitly_with_one_final_account() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0.5f);
        rig.AddStall();
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        // A. Open Search, start timed take via UseBridge, close Search mid-action -> completes cleanly once!
        List<UseOutcome> callbacks = [];
        Assert.Null(rig.Uses.Begin(rig.Player, "stall", "search"));
        rig.Search.More(-10); // 4 loaves
        UseOutcome first = rig.Bridge.Submit(rig.Search, onComplete: callbacks.Add);
        Assert.Equal(UseStatus.Pending, first.Status);
        rig.StepWorld(10);
        rig.Search.Close();
        Assert.False(rig.Search.IsOpen);

        rig.StepWorld(25);
        UseOutcome cb = Assert.Single(callbacks);
        Assert.Equal(UseStatus.Finished, cb.Status);
        Assert.Equal(first.Id, cb.Id);
        Assert.Equal(4ul, cb.Hands!.Went.Single().Count);
        Assert.Equal(10ul, stall.Lots[0].Count);
        Assert.False(rig.Search.IsOpen);

        // B. Start a second timed take, close screen AND explicitly cancel via bridge -> single BrokeOff, 0 moved!
        callbacks.Clear();
        Assert.Null(rig.Uses.Begin(rig.Player, "stall", "search"));
        UseOutcome second = rig.Bridge.Submit(rig.Search, onComplete: callbacks.Add);
        Assert.Equal(UseStatus.Pending, second.Status);
        rig.StepWorld(10);
        rig.Search.Close();
        Assert.True(rig.Bridge.Cancel(second.Id));
        Assert.False(rig.Bridge.Cancel(second.Id)); // Second cancel is a safe no-op.

        UseOutcome cancelled = Assert.Single(callbacks);
        Assert.Equal(UseStatus.Refused, cancelled.Status);
        Assert.Equal(UsedHow.BrokeOff, cancelled.Used!.Value.How);
        Assert.Null(cancelled.Hands);
        Assert.Equal(10ul, stall.Lots[0].Count);
        Assert.Contains(rig.Knowledge.Of("keeper", rig.Now), l => l.Account.What.Contains("fumbled at", StringComparison.Ordinal));
    });

    [Fact]
    public void Goods_moving_changing_or_guard_interrupting_before_completion_leaves_nothing_duplicated() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0.5f);
        rig.AddStall();
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        // 1. Goods shrink below requested amount mid-action -> clean BrokeOff, 0 moved!
        UseOutcome shrink = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 6);
        Assert.Equal(UseStatus.Pending, shrink.Status);
        rig.StepWorld(10);
        Assert.True(rig.Contents.Change("stall", (edit, s) => edit.Use(s, Loaf.Id, 10))); // 14 -> 4 left!
        rig.StepWorld(25);
        Assert.True(rig.Bridge.TryGet(shrink.Id, out UseOutcome shrinkEnd));
        Assert.Equal(UseStatus.Refused, shrinkEnd.Status);
        Assert.Equal(UsedHow.BrokeOff, shrinkEnd.Used!.Value.How);
        Assert.Equal("There are only 4 left.", shrinkEnd.Refusal!.Why);
        Assert.Empty(rig.PlayerHolds.Lots);

        // 2. Guard hits player mid-action -> BrokeOff ("A blow broke it off."), 0 moved!
        UseOutcome hit = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 3);
        Assert.Equal(UseStatus.Pending, hit.Status);
        rig.StepWorld(10);
        rig.Hamlet.Harm.Hurt(rig.Player, new Blow(1, "baton"));
        rig.StepWorld(5);
        Assert.True(rig.Bridge.TryGet(hit.Id, out UseOutcome hitEnd));
        Assert.Equal(UseStatus.Refused, hitEnd.Status);
        Assert.Equal(UsedHow.BrokeOff, hitEnd.Used!.Value.How);
        Assert.Equal("A blow broke it off.", hitEnd.Refusal!.Why);
        Assert.Equal(4ul, stall.Lots[0].Count);
        Assert.Empty(rig.PlayerHolds.Lots);

        // 3. Guard switches to Prevented while player is mid-action -> Failed ("Guard stops your hand."), 0 moved!
        UseOutcome prevented = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 3);
        Assert.Equal(UseStatus.Pending, prevented.Status);
        rig.StepWorld(10);
        rig.Policy = DiscoveryPolicy.Prevented;
        rig.StepWorld(25);
        Assert.True(rig.Bridge.TryGet(prevented.Id, out UseOutcome preventedEnd));
        Assert.Equal(UseStatus.Refused, preventedEnd.Status);
        Assert.Equal(UsedHow.Failed, preventedEnd.Used!.Value.How);
        Assert.Equal("Guard stops your hand.", preventedEnd.Refusal!.Why);
        Assert.Equal(4ul, stall.Lots[0].Count);
        Assert.Empty(rig.PlayerHolds.Lots);

        // 4. Stale LotRef after stall is removed and recreated under the same id (Made mismatch) -> refused upfront!
        LotRef staleRef = LotRef.Of(stallUsable, stall.Lots[0]);
        rig.Things.Remove("stall");
        rig.Things.Restore(new(0, []));
        rig.AddStall();
        UseOutcome stale = rig.Bridge.Submit(rig.Player, staleRef, "take", many: 1);
        Assert.Equal(UseStatus.Refused, stale.Status);
        Assert.Equal(RefusalKind.Changed, stale.Refusal!.Kind);
    });

    [Fact]
    public void Save_and_reload_mid_action_resumes_once_or_breaks_off_cleanly_if_goods_vanished() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0.6f);
        rig.AddStall(loaves: 14);
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        // Begin timed take of 6 loaves, step 0.25 s (15 ticks) — still pending, nothing moved!
        UseOutcome pending = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 6);
        Assert.Equal(UseStatus.Pending, pending.Status);
        rig.StepWorld(15);
        Assert.Equal(14ul, stall.Lots[0].Count);
        Assert.Equal(1, rig.Knowledge.Of("keeper", rig.Now).Count(l => l.Account.What.Contains("reached for", StringComparison.Ordinal)));

        // Save everything as plain JSON via StateSnapshot!
        string thingsJson = StateSnapshot.Write(rig.Things.Read(), BridgeSaveJson.Default.ThingsState);
        string knowledgeJson = StateSnapshot.Write(rig.Knowledge.Read(rig.Now), BridgeSaveJson.Default.KnowledgeState);
        string carriedOffJson = StateSnapshot.Write(rig.Witnesses.Read(), BridgeSaveJson.Default.CarriedOffState);
        string bridgeJson = StateSnapshot.Write(rig.Bridge.Read(), BridgeSaveJson.Default.UseBridgeState);

        // A. Reload into a brand-new rig where the stall still has 14 loaves -> resumes at ~0.25 s with ZERO duplicate Began!
        BridgeRig reloaded = new(barriers, takeDuration: 0.6f) { Now = rig.Now, NextHappening = rig.NextHappening };
        reloaded.Things.Restore(StateSnapshot.Read(thingsJson, BridgeSaveJson.Default.ThingsState));
        reloaded.AddStall(loaves: 14);
        reloaded.Knowledge.Restore(StateSnapshot.Read(knowledgeJson, BridgeSaveJson.Default.KnowledgeState));
        reloaded.Witnesses.Restore(StateSnapshot.Read(carriedOffJson, BridgeSaveJson.Default.CarriedOffState));
        reloaded.Bridge.Restore(StateSnapshot.Read(bridgeJson, BridgeSaveJson.Default.UseBridgeState));

        Assert.True(reloaded.Bridge.TryGet(pending.Id, out UseOutcome resumed));
        Assert.Equal(UseStatus.Pending, resumed.Status);
        Assert.True(reloaded.Bridge.TryGetProgress(pending.Id, out float into, out float takes));
        Assert.InRange(into, 0.20f, 0.30f);
        Assert.Equal(0.6f, takes);
        Assert.Empty(reloaded.Events); // No duplicate Began fired!

        // Advance remaining 0.4 s (25 ticks) -> finishes ONCE with 6 moved and ONE "stole" deed!
        reloaded.StepWorld(25);
        Assert.True(reloaded.Bridge.TryGet(pending.Id, out UseOutcome finished));
        Assert.Equal(UseStatus.Finished, finished.Status);
        Assert.Equal(6ul, finished.Hands!.Went.Single().Count);
        Assert.True(reloaded.Contents.TryGet("stall", out HoldsThings? reloadedStall));
        Assert.Equal(8ul, reloadedStall.Lots[0].Count);
        Assert.Equal(6ul, reloaded.PlayerHolds.Lines.Single().Count);
        Assert.Equal(1, reloaded.Knowledge.Of("keeper", reloaded.Now).Count(l => l.Account.What.Contains("reached for", StringComparison.Ordinal)));
        Assert.Equal(1, reloaded.Knowledge.Of("keeper", reloaded.Now).Count(l => l.Account.What.Contains("stole", StringComparison.Ordinal)));

        // B. Reload into a rig where the stall vanished before restore -> settles cleanly to Refused (BrokeOff), 0 moved!
        BridgeRig missing = new(barriers, takeDuration: 0.6f) { Now = rig.Now };
        missing.Bridge.Restore(StateSnapshot.Read(bridgeJson, BridgeSaveJson.Default.UseBridgeState));
        Assert.False(missing.Bridge.HasPending(missing.Player));
        Assert.True(missing.Bridge.TryGet(pending.Id, out UseOutcome broken));
        Assert.Equal(UseStatus.Refused, broken.Status);
        Assert.Equal(UsedHow.BrokeOff, broken.Used!.Value.How);
        Assert.Empty(missing.PlayerHolds.Lots);
    });

    [Fact]
    public void Capping_to_available_stock_and_pack_room_produces_one_final_account() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, playerCarryLimit: 4, takeDuration: 0f);
        rig.AddStall(loaves: 14);
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        // Screen projected 14 loaves; 8 were consumed elsewhere, leaving 6; player pack only holds 4.
        LotRef projected = LotRef.Of(stallUsable, stall.Lots[0]);
        Assert.True(rig.Contents.Change("stall", (edit, s) => edit.Use(s, Loaf.Id, 8)));
        Assert.Equal(6ul, stall.Lots[0].Count);

        // Without capping, requesting 10 refuses upfront with zero events.
        UseOutcome uncapped = rig.Bridge.Submit(rig.Player, projected, "take", many: 10, capToAvailable: false);
        Assert.Equal(UseStatus.Refused, uncapped.Status);
        Assert.Equal("There are only 6 left.", uncapped.Refusal!.Why);
        Assert.Empty(rig.Events);

        // With default capping (capToAvailable: true), requesting 10 caps to available 6, pack takes 4 and 2 stay -> ONE final account!
        UseOutcome capped = rig.Bridge.Submit(rig.Player, projected, "take", many: 10, capToAvailable: true);
        Assert.Equal(UseStatus.Finished, capped.Status);
        Assert.Equal(4ul, capped.Hands!.Went.Single().Count);
        Assert.Equal(2ul, capped.Hands.Stayed);
        Assert.Equal(2ul, stall.Lots[0].Count);
        Assert.Equal(4ul, rig.PlayerHolds.Lines.Single().Count);
        Used singleAccount = Assert.Single(rig.Events);
        Assert.Equal(UsedHow.Done, singleAccount.How);
        Assert.Equal(6ul, singleAccount.What!.Value.Many);
    });

    [Fact]
    public void Steady_state_polling_stepping_and_endpoint_witness_checks_allocate_nothing() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 10f);
        rig.AddStall(loaves: 14);
        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        UseOutcome pending = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Pending, pending.Status);

        Assert.True(rig.Hamlet.Roster.TryGet(rig.Player, out Actor? playerActor));
        Asking asking = new(rig.Player, playerActor, stallUsable) { From = rig.Hamlet.Roster.StandingOf(rig.Player).Feet };
        Use take = new(TakeVerb, "Steal (the shop's)") { Minded = true };
        List<ActorId> witnesses = new(4);

        // Warm up caches before measuring.
        for (int i = 0; i < 3; i++) Tick();

        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 40; i++) Tick();
        }));

        void Tick()
        {
            rig.Bridge.HasPending(rig.Player);
            rig.Bridge.TryGet(pending.Id, out _);
            rig.Bridge.TryGetProgress(pending.Id, out _, out _);
            rig.Uses.Step(1f / 60f);
            witnesses.Clear();
            rig.Witnesses.FindWitnesses(asking, take, witnesses);
        }
    });

    /// <summary>
    /// R13395-1: when a witness callback (or <see cref="IUseRules.Told"/>) synchronously calls <see cref="Uses.Stop"/>
    /// on <see cref="UsedHow.Began"/>, the bridge must return <see cref="UseStatus.Refused"/> with <see cref="UsedHow.BrokeOff"/>,
    /// leaving zero pending entries and zero items transferred.
    /// </summary>
    [Fact]
    public void Immediate_guard_stop_on_Began_settles_as_Refused_BrokeOff_with_no_pending_entry() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0.5f);
        rig.AddStall(loaves: 14);
        rig.OnWitnessed = (_, used, _) =>
        {
            if (used.How == UsedHow.Began) rig.Uses.Stop(used.Who);
        };

        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        List<UseOutcome> completed = [];
        UseOutcome outcome = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 4, onComplete: completed.Add);
        Assert.Equal(UseStatus.Refused, outcome.Status);
        Assert.NotNull(outcome.Refusal);
        Assert.Equal(RefusalKind.Changed, outcome.Refusal!.Kind);
        Assert.Equal(UsedHow.BrokeOff, outcome.Used!.Value.How);
        Assert.Null(outcome.Hands);
        Assert.False(rig.Bridge.HasPending(rig.Player));
        Assert.Equal(0, rig.Bridge.PendingCount);
        Assert.False(rig.Uses.Busy(rig.Player));
        Assert.Empty(completed);
        Assert.Equal(14ul, stall.Lots[0].Count);
        Assert.Empty(rig.PlayerHolds.Lots);
    });

    /// <summary>
    /// R13395-2: direct projected <see cref="LotRef"/> submissions for immediate actions (<c>Takes == 0</c>) that owe
    /// recovery time (<c>Keeps &gt; 0</c>) notify <see cref="PlayTime.Begins"/> just like <see cref="Actions.Ask"/> so
    /// recovery ticks down while a waiting/paused screen remains open and pauses again once clear.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Immediate_projected_use_with_recovery_time_ticks_down_in_waiting_or_paused_screen(bool paused) => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        BridgeRig rig = new(barriers, takeDuration: 0f) { TakeKeeps = 0.3f };
        rig.AddStall(loaves: 14);

        bool screenOpen = true;
        if (paused) rig.Play.Holds("pause", () => paused, alsoByHand: false);
        rig.Play.Screen("pack", () => screenOpen, Behind.Waits);
        Assert.False(rig.Play.Goes);

        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

        UseOutcome first = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Finished, first.Status);
        Assert.Equal(2ul, first.Hands!.Went.Single().Count);
        Assert.True(rig.Uses.Busy(rig.Player));
        Assert.True(rig.Play.Goes); // PlayTime lets recovery pass while screen stays open!

        // While recovery is still owed, a second immediate take is refused as NotReady.
        UseOutcome tooSoon = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Refused, tooSoon.Status);
        Assert.Equal(RefusalKind.NotReady, tooSoon.Refusal!.Kind);

        // Advance world steps while screen stays open -> recovery finishes and Play.Goes returns to false!
        rig.StepWorld(25);
        Assert.False(rig.Uses.Busy(rig.Player));
        Assert.False(rig.Play.Goes);

        // Next projected submission succeeds cleanly with the screen still open.
        UseOutcome second = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, stall.Lots[0]), "take", many: 2);
        Assert.Equal(UseStatus.Finished, second.Status);
        Assert.Equal(10ul, stall.Lots[0].Count);
        Assert.Equal(4ul, rig.PlayerHolds.Lines.Single().Count);
    });

    /// <summary>
    /// R13395-3: if the selected unique item (or stack) disappears before save or before reload while an identical-kind
    /// sibling remains in the container, reload must settle as <see cref="UsedHow.BrokeOff"/> without substituting the sibling.
    /// </summary>
    [Fact]
    public void Save_and_reload_never_substitutes_a_sibling_unique_item_or_stack_when_selected_lot_disappears() => Bed.Run([], bed =>
    {
        LayShopGeometry(bed);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);

        // Case A: Two unique rings in stall; begin taking ring 1, remove ring 1 before save, save & reload -> ring 2 MUST stay put!
        BridgeRig rig = new(barriers, takeDuration: 0.6f);
        Assert.True(rig.Things.Add("stall", new Spot(Hamlet.Gate, new(0f, 0f, -1.0f)), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
        {
            thing.Give(new HoldsThings(rig.Contents)
            {
                Look = new(new("search", "Look inside."), "Look inside"),
                Fills = filling =>
                {
                    filling.Edit.AddUnique(filling.Container, new ItemState(rig.Hamlet.Store.Create(), Ring));
                    filling.Edit.AddUnique(filling.Container, new ItemState(rig.Hamlet.Store.Create(), Ring));
                },
            }).Give(new Belongs(rig.Ownership, Shop));
        }));

        Assert.True(rig.Uses.TryGet("stall", out Usable stallUsable));
        Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));
        Assert.Equal(2, stall.Lots.Count);
        Lot firstRing = stall.Lots[0];
        EntityId firstRingEntity = firstRing.Unique!.Value;

        UseOutcome pending = rig.Bridge.Submit(rig.Player, LotRef.Of(stallUsable, firstRing), "take", many: 1);
        Assert.Equal(UseStatus.Pending, pending.Status);
        rig.StepWorld(10);

        // Move/consume the selected ring BEFORE saving, leaving the second identical ring intact.
        Assert.True(rig.Contents.Change("stall", (edit, s) => edit.UseUnique(s, firstRingEntity)));
        Assert.Single(stall.Lots);

        string thingsJson = StateSnapshot.Write(rig.Things.Read(), BridgeSaveJson.Default.ThingsState);
        string bridgeJson = StateSnapshot.Write(rig.Bridge.Read(), BridgeSaveJson.Default.UseBridgeState);

        BridgeRig reloaded = new(barriers, takeDuration: 0.6f) { Now = rig.Now, NextHappening = rig.NextHappening };
        reloaded.Things.Restore(StateSnapshot.Read(thingsJson, BridgeSaveJson.Default.ThingsState));
        Assert.True(reloaded.Things.Add("stall", new Spot(Hamlet.Gate, new(0f, 0f, -1.0f)), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
        {
            thing.Give(new HoldsThings(reloaded.Contents)
            {
                Look = new(new("search", "Look inside."), "Look inside"),
            }).Give(new Belongs(reloaded.Ownership, Shop));
        }));
        reloaded.Bridge.Restore(StateSnapshot.Read(bridgeJson, BridgeSaveJson.Default.UseBridgeState));

        Assert.False(reloaded.Bridge.HasPending(reloaded.Player));
        Assert.True(reloaded.Bridge.TryGet(pending.Id, out UseOutcome broken));
        Assert.Equal(UseStatus.Refused, broken.Status);
        Assert.Equal(UsedHow.BrokeOff, broken.Used!.Value.How);
        reloaded.StepWorld(40);
        Assert.True(reloaded.Contents.TryGet("stall", out HoldsThings? reloadedStall));
        Assert.Single(reloadedStall.Lots); // The second ring stayed put!
        Assert.Empty(reloaded.PlayerHolds.Lots);

        // Case B: Missing stack id on reload when a different stack of the same item remains -> BrokeOff, sibling stack untouched!
        BridgeRig stackRig = new(barriers, takeDuration: 0.6f);
        Assert.True(stackRig.Things.Add("stall", new Spot(Hamlet.Gate, new(0f, 0f, -1.0f)), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
        {
            thing.Give(new HoldsThings(stackRig.Contents)
            {
                Look = new(new("search", "Look inside."), "Look inside"),
            }).Give(new Belongs(stackRig.Ownership, Shop));
        }));
        Assert.True(stackRig.Contents.TryGet("stall", out HoldsThings? stackStall));
        stackStall.Restore("10 stack-a|loaf|6|;stack-b|loaf|8|");
        Assert.True(stackRig.Uses.TryGet("stall", out Usable stackUsable));
        Lot stackA = stackStall.Lots.Single(l => l.Stack?.Value == "stack-a");

        UseOutcome pendingStack = stackRig.Bridge.Submit(stackRig.Player, LotRef.Of(stackUsable, stackA), "take", many: 4);
        Assert.Equal(UseStatus.Pending, pendingStack.Status);
        string stackBridgeJson = StateSnapshot.Write(stackRig.Bridge.Read(), BridgeSaveJson.Default.UseBridgeState);

        // Reload into a container that only has stack-b (stack-a is gone) -> must settle BrokeOff, never take from stack-b!
        BridgeRig reloadedStack = new(barriers, takeDuration: 0.6f);
        Assert.True(reloadedStack.Things.Add("stall", new Spot(Hamlet.Gate, new(0f, 0f, -1.0f)), new Shape(new Extent(new(-.35f, 0f, -.35f), new(.35f, .85f, .35f))), thing =>
        {
            thing.Give(new HoldsThings(reloadedStack.Contents)
            {
                Look = new(new("search", "Look inside."), "Look inside"),
            }).Give(new Belongs(reloadedStack.Ownership, Shop));
        }));
        Assert.True(reloadedStack.Contents.TryGet("stall", out HoldsThings? onlyBStall));
        onlyBStall.Restore("10 stack-b|loaf|8|");
        reloadedStack.Bridge.Restore(StateSnapshot.Read(stackBridgeJson, BridgeSaveJson.Default.UseBridgeState));

        Assert.False(reloadedStack.Bridge.HasPending(reloadedStack.Player));
        Assert.True(reloadedStack.Bridge.TryGet(pendingStack.Id, out UseOutcome brokenStack));
        Assert.Equal(UseStatus.Refused, brokenStack.Status);
        Assert.Equal(UsedHow.BrokeOff, brokenStack.Used!.Value.How);
        reloadedStack.StepWorld(40);
        Assert.Equal(8ul, onlyBStall.Lots.Single().Count);
        Assert.Empty(reloadedStack.PlayerHolds.Lots);
    });
}
