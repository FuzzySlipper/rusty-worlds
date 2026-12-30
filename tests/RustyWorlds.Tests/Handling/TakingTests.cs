using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Commands;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// Real-Engine tests for #13174: taking somebody else's goods (container stack of 14, unattended thing, living person's
/// pocket, and carrying off), radial "Steal …" naming, discovery policies (Prevented vs Witnessed), ownership-without-theft
/// opt-out, distinct Began/BrokeOff/Failed/Done observers, immediate "Hands off!" reaction, guard in sight / behind closed
/// door / looking away, absent owner learning later from a witness (missing goods never name a thief), giving back, and
/// save/reload without duplicate notices or duplicated goods.
/// </summary>
public sealed class TakingTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private static readonly ItemDefinition Loaf = new(ItemDefinitionId.Parse("loaf"), ItemKind.Fungible, 20, capacityCosts: [new(Larder.Weight, 1)]);
    private static readonly ItemDefinition WeightlessRing = new(ItemDefinitionId.Parse("ring"), ItemKind.Unique, 1);
    private static readonly Owner Shop = Owner.Of("shop"), Neutral = Owner.Of("inn");

    private sealed class StealOwnerRules(ActorId keeper, bool nameAsSteal = true) : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Nobody;

        public Leave May(in Asking asking, Verb verb, in Owner owner)
        {
            if (owner == Neutral) return Leave.Free;
            return verb.Name switch
            {
                "take" or "search" => Leave.No,
                _ => Leave.Free,
            };
        }

        public bool IsOf(ActorId who, string group) => group == Shop.Group && who == keeper;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => owner == Shop ? "the shop's" : owner == Neutral ? "the inn's" : "the merchant's";
        public string Say(Verb verb, string words, string whose, bool minded) =>
            nameAsSteal ? Ownership.StealWords(verb, words, whose, minded) : ((IOwnerRules)this).Say(words, whose);
    }

    private sealed class SimpleDoors : IDoors
    {
        private readonly List<Door> all = [];
        public ulong Revision { get; private set; } = 1;
        public IReadOnlyList<Door> All => all;
        public void Set(params Door[] doors) { all.Clear(); all.AddRange(doors); Revision++; }
    }

    private sealed class SimpleKnowingRules(Dictionary<string, string> names) : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) => 3600;
        public float Weighs(string holder, Learned learned) => 1f;
        public string Name(string id) => names.TryGetValue(id, out string? n) ? n : id;
        public string Time(double at) => $"{at:0}s";
        public string Say(Account account) => account.What;
    }

    private sealed class SimpleUniformRules(Dictionary<string, string> sides) : IUniformRules
    {
        public UniformPiece? PieceOf(in Lot lot) => null;
        public IReadOnlyList<Worn> WornBy(string subject) => [];
        public string? TrueSideOf(string subject) => sides.GetValueOrDefault(subject);
        public Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed)
        {
            if (deed.SequenceEqual("returned")) return Attitude.Neutral;
            if (watcherSide is null) return null;
            return string.Equals(watcherSide, victimSide, StringComparison.Ordinal) || ((IUniformRules)this).Between(watcherSide, victimSide) == Attitude.Friendly
                ? Attitude.Hostile
                : null;
        }
    }

    private sealed class TakingRig : IUseRules, IContentRules, IHistoryRules
    {
        private readonly Dictionary<ActorId, string> idMap = [];
        private readonly Dictionary<string, ActorId> byName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> sideMap = new(StringComparer.Ordinal);

        internal TakingRig(Barriers barriers, bool nameAsSteal = true, ulong playerCarryLimit = 12, bool allowTheft = true, bool resolveRecipients = true)
        {
            AllowTheft = allowTheft;
            Hamlet = new Hamlet(barriers: barriers)
            {
                Kinds = new()
                {
                    ["player"] = (10, new Body(Hamlet.Person)),
                    ["guard"] = (10, new Body(Hamlet.Person)),
                    ["keeper"] = (10, new Body(Hamlet.Person)),
                    ["merchant"] = (10, new Body(Hamlet.Person)),
                },
            };
            Things = new Things(Hamlet.Store, Hamlet, Warned.Add);
            Player = Spawn("player", new(0, 0, 0), 0);
            Keeper = Spawn("keeper", new(-8, 0, -8), 0);
            sideMap["guard"] = "shop";
            sideMap["guard-door"] = "shop";
            sideMap["guard-away"] = "shop";
            sideMap["keeper"] = "shop";
            sideMap["merchant"] = "merchant";

            Marks = new ItemMarks();
            Histories = new Histories(this);
            Containers = new ItemContainers(Store, id => id == Loaf.Id ? Loaf : id == WeightlessRing.Id ? WeightlessRing : Larder.Apple, new ItemDetails<string>(), Marks) { Histories = Histories };
            Ownership = new Ownership(Things, Hamlet.Ledger, Marks, new StealOwnerRules(Keeper, nameAsSteal));
            Contents = new Contents(Things, Hamlet.Ledger, Hamlet.Roster, Containers, this) { Ownership = Ownership };
            People people = new(Hamlet.Roster, new BodySize(.3f, .3f), who => idMap.GetValueOrDefault(who, $"{who}"));
            Uses = new Uses(Hamlet.Ledger, Hamlet.Roster, barriers, this, Things, people) { Ownership = Ownership };

            Knowledge = new Knowledge(new SimpleKnowingRules(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["player"] = "Player", ["guard"] = "Guard", ["guard-door"] = "Door Guard", ["guard-away"] = "Turned Guard", ["keeper"] = "Keeper", ["merchant"] = "Merchant",
            }));
            Uniforms = new Uniforms(Knowledge, new SimpleUniformRules(sideMap));
            Witnesses = new TakingWitnesses(
                Hamlet.Roster,
                barriers,
                Uniforms,
                who => idMap.GetValueOrDefault(who),
                owner => owner.Group ?? (owner.Person is ActorId p ? idMap.GetValueOrDefault(p) : null),
                () => Now,
                ownership: Ownership,
                personOf: resolveRecipients ? name => byName.TryGetValue(name, out ActorId p) ? p : null : null,
                onWitnessed: (w, u, l) => WitnessCallbacks.Add((w, u, l)));

            PlayerPack = GivePack(Player, playerCarryLimit);
            Search = new Search(Uses, Contents, Player, asked => Uses.Begin(Player, asked.Id ?? asked.To!, asked.Do));
            Pointing = new Pointing(Uses, Player);
            UseKey = new UseKey(Uses, Pointing, Player, asked => Uses.Begin(Player, asked.Id ?? asked.To!, asked.Do)) { Search = Search };
        }

        internal Hamlet Hamlet { get; }
        internal Things Things { get; }
        internal InventoryStore Store { get; } = new();
        internal ItemMarks Marks { get; }
        internal Histories Histories { get; }
        internal ItemContainers Containers { get; }
        internal Ownership Ownership { get; }
        internal Contents Contents { get; }
        internal Uses Uses { get; }
        internal Knowledge Knowledge { get; }
        internal Uniforms Uniforms { get; }
        internal TakingWitnesses Witnesses { get; }
        internal Search Search { get; }
        internal Pointing Pointing { get; }
        internal UseKey UseKey { get; }
        internal ActorId Player { get; }
        internal ActorId Keeper { get; }
        internal Pack PlayerPack { get; }
        internal double Now { get; set; } = 10.0;
        internal DiscoveryPolicy Policy { get; set; } = DiscoveryPolicy.Witnessed;
        internal bool AllowTheft { get; set; }
        internal float TakeDuration { get; set; }
        internal List<Used> Events { get; } = [];
        internal List<(ActorId Witness, Used Used, Learned? Learned)> WitnessCallbacks { get; } = [];
        internal List<string> Warned { get; } = [];
        internal long NextHappening { get; set; } = 1;

        internal ActorId Spawn(string name, Vector3 feet, float yaw)
        {
            string kind = name.StartsWith("guard", StringComparison.Ordinal) ? "guard" : name;
            ActorId id = Hamlet.Ledger.Know(ActorOrigin.Named(name));
            Hamlet.Roster.Send(id, Whereabouts.At(new Spot(Hamlet.Gate, feet, yaw)));
            Hamlet.Kinds.TryAdd(name, Hamlet.Kinds[kind]);
            Hamlet.Roster.Step(Now);
            idMap[id] = name;
            byName[name] = id;
            return id;
        }

        internal Pack GivePack(ActorId who, ulong carries, params (ItemDefinition Item, ulong Count)[] items)
        {
            Assert.True(Hamlet.Roster.TryGet(who, out Actor? actor));
            Pack pack = new(actor.Entity, carries, Ownership, who);
            Containers.Restore(pack, new([], []));
            if (items.Length > 0)
            {
                using ContainerEdit edit = Containers.Edit();
                foreach ((ItemDefinition item, ulong count) in items) edit.Add(pack, item.Id, count, WhenFull.RefuseAll);
                Assert.True(edit.Publish());
            }
            actor.Give(new HoldsThings(Contents, pack, who)
            {
                Look = new(new("search", "Pick pocket."), "Pick pocket"),
                OpenTo = _ => true,
            });
            return pack;
        }

        internal void AddStall(string id, Vector3 at, Owner owner, ulong loaves)
        {
            Assert.True(Things.Add(id, new Spot(Hamlet.Gate, at), new Shape(new Extent(new(-.35f, 0, -.35f), new(.35f, .85f, .35f))), thing =>
            {
                thing.Give(new HoldsThings(Contents)
                {
                    Look = new(new("search", "Look inside."), "Look inside"),
                    Fills = filling => filling.Edit.Add(filling.Container, Loaf.Id, loaves, WhenFull.RefuseAll),
                }).Give(new Belongs(Ownership, owner));
            }));
        }

        internal void AddLooseLoaf(string id, Vector3 at, Owner owner)
        {
            Assert.True(Things.Add(id, new Spot(Hamlet.Gate, at), new Shape(new Extent(new(-.15f, 0, -.15f), new(.15f, .2f, .15f))), thing =>
            {
                thing.Give(new Loose())
                    .Give(new HoldsThings(Contents)
                    {
                        Whole = new(Contents.Take.Verb, "Take the bread"),
                        GoesWhenEmpty = true,
                        TakesIn = false,
                        Fills = filling => filling.Edit.Add(filling.Container, Loaf.Id, 1, WhenFull.RefuseAll),
                    })
                    .Give(new Belongs(Ownership, owner));
            }));
        }

        internal string NameOf(ActorId who) => idMap[who];

        // IUseRules
        public string? Unable(in Asking asking, in Use use) =>
            !AllowTheft && use.Minded && use.Verb.Name == "take" ? "You cannot steal in this game." : null;

        public void Arrange(in Asking asking, List<Use> uses)
        {
            if (TakeDuration <= 0f) return;
            for (int i = 0; i < uses.Count; i++)
                if (uses[i].Verb.Name == "take" && uses[i].Minded) uses[i] = uses[i] with { Takes = TakeDuration };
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
            return string.Join(';', view.Stacks.Select(s => $"{s.Definition.Value}:{s.Quantity}:{Ownership.Write(Marks.Of(new StackPlace(container.Owner, s.Id)))}"));
        }

        public void Read(Container container, string written)
        {
            if (string.IsNullOrEmpty(written)) { Containers.Restore(container, new([], [])); return; }
            List<InventoryStack> stacks = [];
            List<(InventoryStackId, Mark)> marks = [];
            int n = 0;
            foreach (string part in written.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] bits = part.Split(':');
                InventoryStackId sid = InventoryStackId.Parse($"s{++n}");
                stacks.Add(new InventoryStack(sid, ItemDefinitionId.Parse(bits[0]), ulong.Parse(bits[1])));
                if (bits.Length > 2 && bits[2].Length > 0) marks.Add((sid, Ownership.ReadMark(bits[2])));
            }
            Containers.Restore(container, new(stacks, []));
            foreach ((InventoryStackId sid, Mark mark) in marks) Marks.Set(new StackPlace(container.Owner, sid), mark);
        }

        public string Call(in Lot lot) => lot.Item == Loaf.Id ? "bread" : lot.Item == WeightlessRing.Id ? "ring" : lot.Item.Value;
        public string? KindOf(in Lot lot) => "bag";

        // IHistoryRules
        public string Call(in Holder who) => who.Thing ?? (who.Person is ActorId p ? idMap.GetValueOrDefault(p, "somebody") : "somebody");
    }

    private sealed class Pack(EntityId owner, ulong carries, Ownership ownership, ActorId who) : Container(owner)
    {
        public ulong Carries { get; set; } = carries;
        public override ulong? Limit(CapacityMetricId metric) => metric == Larder.Weight ? Carries : null;
        public override IEnumerable<InventoryStack> EmptyOrder(InventoryView view) => ownership.OwnFirst(who, this, view.Stacks);
        public override bool Takes(ItemDefinition item) => true;
    }

    [Fact]
    public void Stack_of_fourteen_partial_transfer_full_pack_and_radial_steal_naming()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TakingRig rig = new(barriers, nameAsSteal: true, playerCarryLimit: 12);
            rig.AddStall("stall", new(0, 0, -1.2f), Shop, loaves: 14);
            rig.AddLooseLoaf("loaf", new(0.8f, 0, -1.2f), Shop);
            rig.AddStall("inn-crate", new(-0.9f, 0, -1.2f), Neutral, loaves: 5);

            // 1. Unattended loaf names forbidden taking explicitly ("Steal the bread (the shop's)").
            Assert.True(rig.Things.TryGet("loaf", out Usable loafUsable));
            List<Use> offered = [];
            rig.Uses.Of(rig.Player, loafUsable, offered);
            Use stealLoaf = Assert.Single(offered);
            Assert.True(stealLoaf.Minded);
            Assert.Equal("Steal the bread (the shop's)", stealLoaf.Words);

            // 2. Unified radial on the shop stall offers "Steal" -> "Bread" -> "Steal bread" (1 / Half 7 / All 14 / Number…).
            rig.Pointing.Look(new Gaze(new(0, 1.55f, 0), -Vector3.UnitZ));
            Assert.Null(rig.UseKey.Show("stall"));
            Ring useRing = Radial.OfUses("Stall", rig.UseKey, out _, new Dictionary<string, int> { ["search"] = 1, ["take"] = 3 }, search: rig.Search);
            RingLine stealSub = Assert.Single(useRing.Lines.OfType<RingLine>(), l => l.Words == "Steal");
            Assert.NotNull(stealSub.Opens);
            RingLine breadLine = Assert.Single(stealSub.Opens!.Lines.OfType<RingLine>(), l => l.Words == "Bread");
            Assert.NotNull(breadLine.Opens);
            Assert.Equal("Steal bread", breadLine.Opens!.Title);
            Assert.All(breadLine.Opens.Lines.OfType<RingLine>(), l =>
            {
                if (l.NumberPicker is NumberPrompt picker)
                {
                    Assert.Equal("Steal bread", picker.Title);
                    Assert.NotNull(picker.Minded);
                }
                else
                {
                    Assert.True(l.Minded);
                }
            });
            rig.UseKey.Close();

            // 3. Transfer 6 from stack of 14: 8 remain, 6 arrive marked as shop's (Leave.No).
            Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
            Assert.Equal(8ul, stall.Lots[0].Count);
            HoldsThings pack = Contents.PackOf(rig.Hamlet.Roster.TryGet(rig.Player, out Actor? pActor) ? pActor : null!)!;
            Assert.Equal(6ul, pack.Lines[0].Count);
            Assert.Equal(6ul, rig.Ownership.NotTheirs(rig.Player, pack.Lines[0]));
            Assert.Equal(new Mark(Shop, Leave.No), rig.Ownership.MarkOf(pack.Lots[0]));

            // 4. Reduce remaining room to 4 (capacity 10 -> 4 left) and request 6 again: only 4 transfer, 4 left in stall.
            rig.PlayerPack.Carries = 10;
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
            Assert.Equal(4ul, stall.Lots[0].Count);
            Assert.Equal(10ul, pack.Lines[0].Count);
            Assert.Equal(2ul, rig.Events[^1].Hands!.Stayed);

            // 5. Pack is now completely full (10/10): attempting to steal more refuses upfront and creates NO witness/theft record.
            rig.Spawn("guard", new(0, 0, -3.0f), MathF.PI); // Facing player (+Z).
            int eventsBeforeFull = rig.Events.Count;
            Refusal? fullRefusal = rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 1));
            Assert.NotNull(fullRefusal);
            Assert.Equal(eventsBeforeFull, rig.Events.Count);
            Assert.Empty(rig.Knowledge.Of("guard", rig.Now));

            // 6. Permitted transfer from neutral inn crate creates zero marks and zero witness deeds.
            rig.PlayerPack.Carries = 15;
            Assert.True(rig.Contents.TryGet("inn-crate", out HoldsThings? innCrate));
            Assert.Null(rig.Uses.Begin(rig.Player, "inn-crate", "take", new Portion(innCrate.Lots[0], 2)));
            Assert.False(rig.Events[^1].Minded);
            Assert.Empty(rig.Events[^1].Noticed);
            Assert.Empty(rig.Knowledge.Of("guard", rig.Now));

            // 7. Mixed container (player-owned weightless ring + shop bread in stall):
            //    - Radial names permitted ring "Ring" (not minded), forbidden bread "Steal bread" (minded), and aggregate "Steal all" (minded).
            //    - With pack at weight limit, "take all" recovers ONLY the weightless ring and records ZERO "stole" deeds!
            using (ContainerEdit edit = rig.Containers.Edit())
            {
                edit.AddUnique(rig.PlayerPack, new ItemState(rig.Hamlet.Store.Create(), WeightlessRing));
                Assert.True(edit.Publish());
            }
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "put", new Portion(pack.Lots.Single(l => l.Item == WeightlessRing.Id), 1)));
            rig.Pointing.Look(new Gaze(new(0, 1.55f, 0), -Vector3.UnitZ));
            Assert.Null(rig.UseKey.Show("stall"));
            Ring mixedRing = Radial.OfUses("Stall", rig.UseKey, out _, new Dictionary<string, int> { ["search"] = 1, ["take"] = 3 }, search: rig.Search);
            RingLine mixedTake = Assert.Single(mixedRing.Lines.OfType<RingLine>(), l => l.Words == "Take");
            Assert.NotNull(mixedTake.Opens);
            Assert.Contains(mixedTake.Opens!.Lines.OfType<RingLine>(), l => l.Words == "Ring" && !l.Minded);
            Assert.Contains(mixedTake.Opens.Lines.OfType<RingLine>(), l => l.Words == "Steal bread" && l.Opens is { Title: "Steal bread" });
            Assert.Contains(mixedTake.Opens.Lines.OfType<RingLine>(), l => l.Words == "Steal all" && l.Minded);
            rig.UseKey.Close();

            rig.PlayerPack.Carries = 12; // Currently 10 bread + 2 inn bread = 12/12 weight limit.
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", Portion.Everything));
            Assert.Equal(4ul, stall.Lots.Single(l => l.Item == Loaf.Id).Count);
            Assert.Contains(pack.Lots, l => l.Item == WeightlessRing.Id);
            Assert.Empty(rig.Knowledge.Of("guard", rig.Now));
        });
    }

    [Fact]
    public void Guard_in_sight_behind_closed_door_looking_away_and_absent_owner_learns_only_when_told()
    {
        Bed.Run([], bed =>
        {
            SimpleDoors doors = new();
            doors.Set(new Door(101, new(1.4f, 0f, -2.5f), new(1.6f, 2.4f, 1.0f), Shut: true));
            Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(doors));
            TakingRig rig = new(barriers);

            // Guard in sight (at Z = -3.5 facing +Z toward player at Z = 0).
            ActorId guardInSight = rig.Spawn("guard", new(0, 0, -3.5f), MathF.PI);
            // Guard behind a shut door at X = 1.5 (facing -X toward player, blocked by shut door).
            ActorId guardBehindDoor = rig.Spawn("guard-door", new(3.0f, 0, -0.5f), -MathF.PI / 2f);
            // Guard in open view but looking away (at X = -2.5 facing -X away from player).
            ActorId guardLookingAway = rig.Spawn("guard-away", new(-2.5f, 0, -0.5f), -MathF.PI / 2f);

            rig.AddStall("stall", new(0, 0, -1.0f), Shop, loaves: 14);
            Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

            // Follow one loaf in Histories to prove missing history alone does not tell the absent owner who took it.
            Assert.True(rig.Contents.Follow("marked-loaf", stall.Lots[0], new Cause("baked")));

            // Steal 3 loaves under Witnessed policy.
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 3)));
            Used completed = rig.Events[^1];
            Assert.Equal(UsedHow.Done, completed.How);
            Assert.Equal([guardInSight], completed.Noticed);

            // Only guard-in-sight has the witnessed deed in Knowledge; closed-door guard, turned-away guard, and absent keeper do NOT!
            TakenAs guardKnows = rig.Uniforms.TakenFor("guard", "player", rig.Now);
            Assert.Equal(TakenKind.Deed, guardKnows.Kind);
            Assert.Equal(Attitude.Hostile, guardKnows.Attitude);
            Assert.Contains("stole", guardKnows.Learned!.Account.What);

            Assert.Empty(rig.Knowledge.Of("guard-door", rig.Now));
            Assert.Empty(rig.Knowledge.Of("guard-away", rig.Now));
            Assert.Empty(rig.Knowledge.Of("keeper", rig.Now));

            // Absent keeper notices the missing goods count (11 left instead of 14), yet STILL has no thief identity until told!
            Assert.Equal(11L, stall.Lots.Sum(l => (long)l.Count));
            Assert.Empty(rig.Knowledge.Of("keeper", rig.Now));

            // Later, guard-in-sight tells the keeper through Knowledge.Tells -> keeper now knows from the guard!
            rig.Now += 20;
            Assert.True(rig.Witnesses.TellOn(guardInSight, rig.Keeper, rig.Player));
            TakenAs keeperKnows = rig.Uniforms.TakenFor("keeper", "player", rig.Now);
            Assert.Equal(TakenKind.Deed, keeperKnows.Kind);
            Assert.Equal(Attitude.Hostile, keeperKnows.Attitude);
            Assert.Equal("guard", keeperKnows.Learned!.From);

            // Open the door and turn guard-door toward the stall: now both guardInSight and guardBehindDoor see a second theft!
            doors.Set();
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 1)));
            Assert.Contains(guardInSight, rig.Events[^1].Noticed);
            Assert.Contains(guardBehindDoor, rig.Events[^1].Noticed);
            Assert.DoesNotContain(guardLookingAway, rig.Events[^1].Noticed);
        });
    }

    [Fact]
    public void Discovery_policies_prevented_vs_witnessed_opt_out_and_living_person_pocket()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TakingRig rig = new(barriers);
            ActorId guard = rig.Spawn("guard", new(0, 0, -3.0f), MathF.PI);
            ActorId merchant = rig.Spawn("merchant", new(0.8f, 0, -0.6f), 0); // Merchant faces -Z (away from player at 0,0,0).
            rig.GivePack(merchant, 10, (Loaf, 3));
            rig.AddStall("stall", new(0, 0, -1.0f), Shop, loaves: 14);
            Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

            // 1. Prevented policy: guard sees attempt -> StopMinded prevents transfer, nothing leaves stall, witness sees "tried to steal" (not "stole").
            rig.Policy = DiscoveryPolicy.Prevented;
            Refusal? stopped = rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 4));
            Assert.NotNull(stopped);
            Assert.Equal("Guard stops your hand.", stopped!.Why);
            Assert.Equal(14ul, stall.Lots[0].Count);
            Assert.Equal(UsedHow.Failed, rig.Events[^1].How);
            Assert.Null(rig.Events[^1].Hands);
            Assert.Equal([guard], rig.Events[^1].Noticed);
            Learned preventedDeed = Assert.Single(rig.Knowledge.Of("guard", rig.Now));
            Assert.Contains("tried to steal", preventedDeed.Account.What);
            Assert.DoesNotContain("stole", preventedDeed.Account.What);

            // 2. Same path for a living person's pocket: Ownership marks search/take as Minded with merchant as owner,
            //    and merely looking into a minded container/pocket does NOT record a "stole" theft deed!
            Assert.True(rig.Uses.TryGet("merchant", out Usable merchantUsable));
            List<Use> merchantUses = [];
            rig.Uses.Of(rig.Player, merchantUsable, merchantUses);
            Use pocketSearch = Assert.Single(merchantUses, u => u.Verb.Name == "search");
            Assert.True(pocketSearch.Minded);
            Assert.Equal(Owner.Of(merchant), pocketSearch.Whose);

            int deedsBeforeLook = rig.Knowledge.Of("guard", rig.Now).Count;
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "search"));
            Assert.Equal(deedsBeforeLook, rig.Knowledge.Of("guard", rig.Now).Count);

            // Under Witnessed policy, stealing 1 loaf from living merchant's pocket works through the same path and marks it!
            rig.Policy = DiscoveryPolicy.Witnessed;
            Assert.True(rig.Hamlet.Roster.TryGet(merchant, out Actor? merchantActor));
            HoldsThings merchantPack = Contents.PackOf(merchantActor)!;
            Assert.Null(rig.Uses.Begin(rig.Player, "merchant", "take", new Portion(merchantPack.Lots[0], 1)));
            Assert.Equal(2ul, merchantPack.Lots[0].Count);
            Assert.Equal(UsedHow.Done, rig.Events[^1].How);
            Assert.Equal(Owner.Of(merchant), rig.Events[^1].Whose);

            // 3. Ownership without theft: game sets AllowTheft=false -> refused upfront, zero witnesses, nothing moves.
            rig.AllowTheft = false;
            int countBefore = rig.Knowledge.Of("guard", rig.Now).Count();
            Refusal? disabled = rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 2));
            Assert.NotNull(disabled);
            Assert.Equal(14ul, stall.Lots[0].Count);
            Assert.Equal(countBefore, rig.Knowledge.Of("guard", rig.Now).Count());
        });
    }

    [Fact]
    public void Timed_reach_notifies_beginning_for_immediate_Hands_off_and_keeps_interrupted_distinct_from_completed()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TakingRig rig = new(barriers) { TakeDuration = 0.6f };
            ActorId guard = rig.Spawn("guard", new(0, 0, -3.0f), MathF.PI);
            rig.AddStall("stall", new(0, 0, -1.0f), Shop, loaves: 14);
            Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

            // 1. Begin timed take -> guard is notified IMMEDIATELY on Began (can speak "Hands off!" before completion!).
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
            Assert.Equal(UsedHow.Began, rig.Events[^1].How);
            Assert.Equal([guard], rig.Events[^1].Noticed);
            Assert.Contains(rig.WitnessCallbacks, c => c.Witness == guard && c.Used.How == UsedHow.Began);
            Assert.Equal(14ul, stall.Lots[0].Count); // Nothing moved yet!

            // 2. Player hears "Hands off!" and lets go before 0.6 s -> UsedHow.BrokeOff with guard distinct from completion, zero stolen!
            rig.Uses.Step(0.2f);
            rig.Uses.Stop(rig.Player);
            Assert.Equal(UsedHow.BrokeOff, rig.Events[^1].How);
            Assert.Equal([guard], rig.Events[^1].Noticed);
            Assert.Equal(14ul, stall.Lots[0].Count);
            Assert.DoesNotContain(rig.Knowledge.Of("guard", rig.Now), l => l.Account.What.Contains("stole", StringComparison.Ordinal));
            Assert.Contains(rig.Knowledge.Of("guard", rig.Now), l => l.Account.What.Contains("reached for", StringComparison.Ordinal));
            Assert.Contains(rig.Knowledge.Of("guard", rig.Now), l => l.Account.What.Contains("fumbled at", StringComparison.Ordinal));

            // 3. Begin again and have the target lot disappear mid-reach -> fails cleanly without recording a completed theft.
            Assert.Null(rig.Uses.Begin(rig.Player, "stall", "take", new Portion(stall.Lots[0], 6)));
            rig.Things.Remove("stall");
            rig.Uses.Step(0.7f);
            Assert.Equal(UsedHow.BrokeOff, rig.Events[^1].How);
            Assert.DoesNotContain(rig.Knowledge.Of("guard", rig.Now), l => l.Account.What.Contains("stole", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Carrying_off_giving_back_and_save_reload_preserve_exact_state_without_duplicates()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TakingRig rig = new(barriers);
            ActorId guard = rig.Spawn("guard", new(0, 0, -2.5f), MathF.PI);
            rig.AddStall("stall", new(0, 0, -1.0f), Shop, loaves: 14);
            rig.AddStall("neutral-box", new(1.0f, 0, -1.0f), Neutral, loaves: 0);
            Assert.True(rig.Contents.TryGet("stall", out HoldsThings? stall));

            // 1. Carrying off a shop crate: inside shop boundary (<= 3 m) -> 0 deeds; past boundary (> 3 m) -> 1 "carried off" deed, deduplicated across reload!
            Spot from = new(Hamlet.Gate, new(0, 0, -1f));
            Spot near = new(Hamlet.Gate, new(0, 0, 0.5f));
            Spot away = new(Hamlet.Gate, new(0, 0, 3.0f));
            static bool LeftShop(Spot a, Spot b) => Vector3.Distance(a.Feet, b.Feet) > 3f;

            Assert.Equal(0, rig.Witnesses.CheckCarriedOff(rig.Player, "crate-shop", from, near, Shop, LeftShop));
            Assert.Equal(1, rig.Witnesses.CheckCarriedOff(rig.Player, "crate-shop", from, away, Shop, LeftShop));
            Assert.Equal(0, rig.Witnesses.CheckCarriedOff(rig.Player, "crate-shop", from, away, Shop, LeftShop)); // Deduplicated.
            Assert.Contains(rig.Knowledge.Of("guard", rig.Now), l => l.Account.What.Contains("carried off", StringComparison.Ordinal));

            // Save Things + Knowledge + carriedOff state BEFORE taking and restore into a fresh rig: 14 loaves, zero "stole", deduplicated carry-off!
            string savedThings = JsonSerializer.Serialize(rig.Things.Read(), Json);
            string savedKnowledge = JsonSerializer.Serialize(rig.Knowledge.Read(rig.Now), Json);
            IReadOnlyList<string> savedCarryOff = rig.Witnesses.ReadCarriedOff();

            TakingRig reloaded = new(barriers) { Now = rig.Now };
            reloaded.Spawn("guard", new(0, 0, -2.5f), MathF.PI);
            reloaded.Things.Restore(JsonSerializer.Deserialize<ThingsState>(savedThings, Json)!);
            reloaded.AddStall("stall", new(0, 0, -1.0f), Shop, loaves: 14);
            reloaded.AddStall("neutral-box", new(1.0f, 0, -1.0f), Neutral, loaves: 0);
            reloaded.Knowledge.Restore(JsonSerializer.Deserialize<KnowledgeState>(savedKnowledge, Json)!);
            reloaded.Witnesses.RestoreCarriedOff(savedCarryOff);
            Assert.True(reloaded.Contents.TryGet("stall", out stall));
            Assert.Equal(14ul, stall.Lots.Single().Count);
            Assert.DoesNotContain(reloaded.Knowledge.Of("guard", reloaded.Now), l => l.Account.What.Contains("stole", StringComparison.Ordinal));
            Assert.Equal(0, reloaded.Witnesses.CheckCarriedOff(reloaded.Player, "crate-shop", from, away, Shop, LeftShop));

            // 2. Steal 4 loaves from stall, put 2 into a NEUTRAL box (NOT a return!), then test unresolved/third-party give (NOT a return!), then put 2 BACK into stall (IS a return!).
            reloaded.Now += 5;
            Assert.Null(reloaded.Uses.Begin(reloaded.Player, "stall", "take", new Portion(stall.Lots[0], 4)));
            Assert.Equal(TakenKind.Deed, reloaded.Uniforms.TakenFor("guard", "player", reloaded.Now).Kind);
            Assert.Equal(Attitude.Hostile, reloaded.Uniforms.TakenFor("guard", "player", reloaded.Now).Attitude);

            HoldsThings pack = Contents.PackOf(reloaded.Hamlet.Roster.TryGet(reloaded.Player, out Actor? pActor) ? pActor : null!)!;
            reloaded.Now += 2;
            Assert.Null(reloaded.Uses.Begin(reloaded.Player, "neutral-box", "put", new Portion(pack.Lots[0], 2)));
            Assert.Equal(Attitude.Hostile, reloaded.Uniforms.TakenFor("guard", "player", reloaded.Now).Attitude);
            Assert.DoesNotContain(reloaded.Knowledge.Of("guard", reloaded.Now), l => l.Account.What.Contains("returned", StringComparison.Ordinal));

            // Unresolved gift recipient (personOf omitted or unknown) MUST NOT be credited as a return!
            TakingRig noRecipientRig = new(barriers, resolveRecipients: false) { Now = reloaded.Now };
            noRecipientRig.Spawn("guard", new(0, 0, -2.5f), MathF.PI);
            noRecipientRig.Knowledge.Restore(reloaded.Knowledge.Read(reloaded.Now));
            Handover giftHands = new();
            giftHands.Add(new Handed(Loaf.Id, 2, default, default) { Of = Shop, With = Leave.No });
            Used unresolvedGive = new(noRecipientRig.Player, "stranger", new Verb("give", "Gives."), UsedHow.Done) { Hands = giftHands };
            noRecipientRig.Witnesses.Record(unresolvedGive, new Spot(Hamlet.Gate, Vector3.Zero), 99);
            Assert.Equal(Attitude.Hostile, noRecipientRig.Uniforms.TakenFor("guard", "player", noRecipientRig.Now).Attitude);
            Assert.DoesNotContain(noRecipientRig.Knowledge.Of("guard", noRecipientRig.Now), l => l.Account.What.Contains("returned", StringComparison.Ordinal));

            // Giving stolen shop goods to an unrelated third party (merchant) MUST NOT be credited as a return!
            reloaded.Spawn("merchant", new(0.8f, 0, -0.6f), 0);
            Used thirdPartyGive = new(reloaded.Player, "merchant", new Verb("give", "Gives."), UsedHow.Done) { Hands = giftHands };
            reloaded.Witnesses.Record(thirdPartyGive, new Spot(Hamlet.Gate, Vector3.Zero), 100);
            Assert.Equal(Attitude.Hostile, reloaded.Uniforms.TakenFor("guard", "player", reloaded.Now).Attitude);
            Assert.DoesNotContain(reloaded.Knowledge.Of("guard", reloaded.Now), l => l.Account.What.Contains("returned", StringComparison.Ordinal));

            // Put the other 2 stolen loaves BACK into the shop stall: mark clears and guard records "returned" (superseding hostility!).
            reloaded.Now += 2;
            Assert.Null(reloaded.Uses.Begin(reloaded.Player, "stall", "put", new Portion(pack.Lots[0], 2)));
            Assert.Equal(12L, stall.Lots.Sum(l => (long)l.Count));
            Assert.All(stall.Lots, lot => Assert.Equal(Mark.None, reloaded.Ownership.MarkOf(lot)));
            TakenAs afterReturn = reloaded.Uniforms.TakenFor("guard", "player", reloaded.Now);
            Assert.Equal(TakenKind.Deed, afterReturn.Kind);
            Assert.Equal(Attitude.Neutral, afterReturn.Attitude);
            Assert.Contains("returned", afterReturn.Learned!.Account.What);
        });
    }
}
