using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Telling;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.WatchGate;

/// <summary>Per-actor saved state for the <c>gate</c> scene.</summary>
internal sealed record GateKept(string? Pack = null, string? Laid = null, double Health = GateGame.GuardHealth);

/// <summary>Per-actor notes for the <c>gate</c> scene.</summary>
internal sealed record GateNotes(bool Stays = true);

/// <summary>What one guard last said aloud, saved so reloading neither repeats nor drops lines.</summary>
internal sealed record GuardSpoken(string Guard, string Key);

/// <summary>Complete save record for the <c>gate</c> scene (no KeyValuePair for WASM trimming safety).</summary>
internal sealed record GateSave(
    LedgerState<GateKept, GateNotes> People,
    ThingsState Things,
    KnowledgeState Knowledge,
    IReadOnlyList<Noticer> Notices,
    TalkState Talk,
    double Played,
    long Happened,
    IReadOnlyList<Happening> Happenings,
    bool GateOpen,
    bool ShowClothesLine,
    bool GuardsKnowFace,
    string? Messenger,
    bool ToldInner,
    IReadOnlyList<GuardSpoken> Spoken)
{
    public HotbarState? Hotbar { get; init; }
    public HotbarState? OwnCommands { get; init; }
}

/// <summary>
/// The Watch gate scenario proving <see cref="Uniforms"/>, <see cref="Sides.TakenFor"/>, <see cref="Knowledge"/>,
/// <see cref="Noticing"/>, and <see cref="Talk"/> together through public Worlds APIs only.
/// </summary>
internal sealed class GateGame : IActorMaker<GateKept, GateNotes>, IRosterRules, IUseRules, IOwnerRules, IKnowingRules, INoticingRules, ITalkRules, IUniformRules
{
    internal const string PlayerName = "player";
    internal const string Guard1Name = "guard-1";
    internal const string Guard2Name = "guard-2";
    internal const string Guard3Name = "guard-3";
    internal const string ChestName = "chest";
    internal const string CornerName = "corner";
    internal const string GatewayName = "gateway";
    internal const string InnerYardName = "inner-yard";
    internal const string ArchwayName = "archway";
    internal const double GuardHealth = 50;

    internal static readonly string[] GuardNames = [Guard1Name, Guard2Name, Guard3Name];
    internal static readonly BodySize PersonSize = new(.3f, 1.75f);
    private static readonly ulong[] Grids = [1];
    private static readonly Verb TalkVerb = new("talk", "Speaks with a guard.");
    private static readonly Verb LookVerb = new("search", "Looks inside a chest.");
    private static readonly Use LookInside = new(LookVerb, "Look inside");
    private static readonly Use LookEmpty = new(LookVerb, "Look inside (empty)");

    private readonly GateDoor gateDoor = new();
    private readonly ShutDoors shutDoors;
    private readonly WalkGrid grid;
    private readonly Wayfinder wayfinder;
    private readonly Nearby nearby = new();
    private readonly Happenings happenings = new(kept: 80);
    private readonly Dictionary<string, string> lastSpoken = new(StringComparer.Ordinal);
    private readonly Dictionary<ActorId, double> flinchUntil = [];
    private readonly Dictionary<ActorId, string> idToName = [];
    private readonly Dictionary<string, ActorId> nameToId = new(StringComparer.Ordinal);
    private readonly Dictionary<ActorId, double> health = [];
    private readonly Dictionary<string, double> recentStrike = new(StringComparer.Ordinal);

    private ulong step;
    private double played;
    private float playerSpeed;
    private Vector3 lastPlayerFeet;
    private float playerYaw;
    private bool gateOpen;
    private string? messenger;
    private bool toldInner;

    internal GateGame(IEngineContext engine, SpatialSession session, PlayTime play, GateSave? saved = null)
    {
        shutDoors = new ShutDoors(gateDoor);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = 1,
            CellSize = .25,
            Character = standard with { Shape = standard.Shape with { StandingHeight = PersonSize.Height, Radius = PersonSize.Radius } },
        }, shutDoors);
        grid.Derive(GateMap.Min, GateMap.Max);
        Ground = new WalkGround(new Barriers(engine.Spatial, session, shutDoors));
        wayfinder = new Wayfinder(Ground, new WalkRules
        {
            KeepApart = new BodiesApart(nearby, new()),
            Footing = new Footing(Ground, [grid], new(6, 1), within: 1, againAfter: 600),
            Backoff = new(8, 64),
        });

        Store.Register(EngineComponentTypes.Transform);
        Things = new Things(Store, this, Warned.Add) { Floor = Ground };
        Ledger = new Ledger<GateKept, GateNotes>(this);

        if (saved is not null)
        {
            Ledger.Restore(saved.People);
            Things.Restore(saved.Things);
            happenings.Restore(saved.Happened, saved.Happenings);
            played = saved.Played;
            gateOpen = saved.GateOpen;
            ShowClothesLine = saved.ShowClothesLine;
            GuardsKnowFace = saved.GuardsKnowFace;
            messenger = saved.Messenger;
            toldInner = saved.ToldInner;
            foreach (GuardSpoken s in saved.Spoken) lastSpoken[s.Guard] = s.Key;
        }
        gateDoor.SetShut(!gateOpen);

        ItemMarks marks = new();
        Whose = new Ownership(Things, Ledger, marks, this);
        Goods = new GateGoods(Store, Whose, marks, Warned.Add, PackOf, OnPlayerChangedClothes, (what, words) => Tell(what, words));
        Goods.Says = lot => Goods.WearingTag(lot);

        Roster = new Roster(Store, Ledger, this, played);
        Contents = new Contents(Things, Ledger, Roster, Goods.Containers, Goods) { Drop = null, Ownership = Whose };
        Goods.Contents = Contents;

        People people = new(Roster, PersonSize, NameOf);
        Uses = new Uses(Ledger, Roster, Ground.Barriers, this, Things, people) { Ownership = Whose, Play = play };

        Knowledge = new Knowledge(this);
        Uniforms = new Uniforms(Knowledge, this) { IdOf = IdOf };
        Goods.Uniforms = Uniforms;
        Noticing = new Noticing(this, Ground.Barriers, Knowledge);
        Talk = new Talk(this, Knowledge, OnHeardByTalk);

        if (saved is not null)
        {
            Knowledge.Restore(saved.Knowledge);
            Noticing.Restore(saved.Notices);
            Talk.Restore(saved.Talk);
        }

        Sides = new Sides(Ledger, Roster, Between)
        {
            TakenFor = Uniforms.ForSides(IdOf, () => played),
        };

        Player = RegisterActor(PlayerName, ActorOrigin.Named(PlayerName));
        Guard1 = RegisterActor(Guard1Name, ActorOrigin.Seeded(GateMap.Place, Guard1Name));
        Guard2 = RegisterActor(Guard2Name, ActorOrigin.Seeded(GateMap.Place, Guard2Name));
        Guard3 = RegisterActor(Guard3Name, ActorOrigin.Seeded(GateMap.Place, Guard3Name));

        Spot playerSpot = Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot(GateMap.Place, GateMap.PlayerStart, 0f);
        Roster.Send(Player, Whereabouts.At(playerSpot));
        Roster.Belong(GateMap.Place,
        [
            new(ActorOrigin.Seeded(GateMap.Place, Guard1Name), Ledger.WhereaboutsOf(Guard1)?.Spot ?? new Spot(GateMap.Place, GateMap.Guard1Post, MathF.PI)),
            new(ActorOrigin.Seeded(GateMap.Place, Guard2Name), Ledger.WhereaboutsOf(Guard2)?.Spot ?? new Spot(GateMap.Place, GateMap.Guard2Post, MathF.PI)),
            new(ActorOrigin.Seeded(GateMap.Place, Guard3Name), Ledger.WhereaboutsOf(Guard3)?.Spot ?? new Spot(GateMap.Place, GateMap.Guard3Post, MathF.PI * 0.65f)),
        ]);
        foreach (ActorId guard in (ActorId[])[Guard1, Guard2, Guard3])
            if (Ledger.NotesOf(guard) is null) Ledger.Note(guard, new GateNotes(Stays: true));
        Roster.Step(played);
        lastPlayerFeet = Roster.StandingOf(Player).Feet;
        playerYaw = Roster.StandingOf(Player).Yaw;

        Furnish();

        Inspector = new Inspector(Roster, Ledger, NameOf, Time, () => Player,
            new WhatTheySense(Noticing, IdOf, PlayerName),
            new WhatTheyKnow(Knowledge, IdOf),
            Uniforms);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<GateKept, GateNotes> Ledger { get; }
    internal Roster Roster { get; }
    internal Things Things { get; }
    internal Ownership Whose { get; }
    internal GateGoods Goods { get; }
    internal Contents Contents { get; }
    internal Uses Uses { get; }
    internal Knowledge Knowledge { get; }
    internal Noticing Noticing { get; }
    internal Talk Talk { get; }
    internal Uniforms Uniforms { get; }
    internal Sides Sides { get; }
    internal WalkGround Ground { get; }
    internal WalkGrid Grid => grid;
    internal ShutDoors Shut => shutDoors;
    internal Inspector Inspector { get; }
    internal List<string> Warned { get; } = [];
    internal Search? Search { get; set; }
    internal Hotbar? Hotbar { get; set; }

    internal ActorId Player { get; }
    internal ActorId Guard1 { get; }
    internal ActorId Guard2 { get; }
    internal ActorId Guard3 { get; }
    internal ActorId[] Guards => [Guard1, Guard2, Guard3];

    internal double Played => played;
    internal bool GateOpen => gateOpen;
    internal bool ShowClothesLine { get; set; } = true;
    internal bool GuardsKnowFace { get; set; }
    internal string? Messenger => messenger;
    internal bool ToldInner => toldInner;
    internal long Happened => happenings.Count;

    internal Gear Gear => Goods.Places;

    internal IReadOnlyList<string> WearingLines =>
        [$"Wearing as: {Uniforms.WearingAsLine(PlayerName) ?? "nobody's side"}"];

    internal string ClothesHudLine => ShowClothesLine ? FormatClothesHudLine(Uniforms.WearingAs(PlayerName)) : "";

    private string FormatClothesHudLine(in DressAppearance dress) => dress.Kind switch
    {
        DressKind.Uniform when dress.Side is string s => $"You wear the uniform of {ProseSideName(s)}.",
        DressKind.Partial when dress.Side is string s => dress.PiecesText.Length > 0
            ? $"You wear a {dress.PiecesText} of {ProseSideName(s)}."
            : $"You wear part of the uniform of {ProseSideName(s)}.",
        DressKind.Mixed => "You wear mixed clothes.",
        _ => "You wear nothing of any side.",
    };

    private string ProseSideName(string side) => side == GateGoods.WatchSide ? "the Watch" : SideName(side);

    private ActorId RegisterActor(string name, ActorOrigin origin)
    {
        ActorId id = Ledger.Know(origin);
        idToName[id] = name;
        nameToId[name] = id;
        return id;
    }

    private void Furnish()
    {
        Things.Add(ChestName, new Spot(GateMap.Place, GateMap.ChestBox.Centre), GateMap.ChestBox.Shape(), chest =>
        {
            chest.Give(new HoldsThings(Contents)
            {
                Look = LookInside,
                LookEmpty = LookEmpty,
                Fills = filling =>
                {
                    Goods.Put(filling.Edit, filling.Container, GateGoods.WatchCoat, 1);
                    Goods.Put(filling.Edit, filling.Container, GateGoods.WatchCap, 1);
                    Goods.Put(filling.Edit, filling.Container, GateGoods.WatchSash, 1);
                },
            });
        });
    }

    internal string NameOf(ActorId who) => idToName.TryGetValue(who, out string? name) ? name : $"{who}";
    internal string? IdOf(ActorId who) => idToName.TryGetValue(who, out string? name) ? name : null;
    internal ActorId? ActorByName(string id) => nameToId.TryGetValue(id, out ActorId who) ? who : null;
    internal HoldsThings? PackOf(ActorId who) => Roster.TryGet(who, out Actor? actor) ? Contents.PackOf(actor) : null;

    internal string DisplayGuard(string id) => id switch
    {
        Guard1Name => "Guard One",
        Guard2Name => "Guard Two",
        Guard3Name => "Guard Three",
        PlayerName => "you",
        _ => id,
    };

    internal bool IsFlinching(ActorId who) => flinchUntil.TryGetValue(who, out double until) && played < until;
    internal bool IsHostileToPlayer(ActorId guard) => Sides.Of(guard, Player) == Attitude.Hostile;
    internal bool IsRunningMessenger(ActorId guard) => messenger is string m && IdOf(guard) == m && !toldInner;

    private bool HasSight(in Standing watcher, in Standing subject) =>
        !Ground.Barriers.Stops(Reaching.Look, EyesOf(watcher), subject.Middle);

    internal float HeadYawOf(ActorId guard)
    {
        Standing standing = Roster.StandingOf(guard);
        Standing you = Roster.StandingOf(Player);
        if (Vector3.Distance(standing.Feet, you.Feet) <= 14f && HasSight(standing, you))
        {
            Vector3 toPlayer = (you.Feet - standing.Feet) with { Y = 0 };
            if (toPlayer.LengthSquared() > .01f) return Facing.Yaw(toPlayer);
        }
        return standing.Yaw;
    }

    internal void Step(float seconds, Vector3 playerFeet, float yaw)
    {
        step++;
        if (seconds > 0) playerSpeed = Vector3.Distance(playerFeet with { Y = 0 }, lastPlayerFeet with { Y = 0 }) / seconds;
        lastPlayerFeet = playerFeet;
        playerYaw = yaw;
        played += seconds;

        Roster.Walk(Player, playerFeet, yaw);
        Roster.Step(played);
        Things.Step(seconds);
        grid.Update();
        Uses.Step(seconds);
        Contents.Step();
        Noticing.Step(played);

        ObserveGuards();
        StepMessenger(seconds);
        UpdateGateAndSpeech();
    }

    private void ObserveGuards()
    {
        Standing you = Roster.StandingOf(Player);
        Spot playerSpot = new(GateMap.Place, you.Feet, you.Yaw);

        foreach (string guardName in GuardNames)
        {
            ActorId guardId = nameToId[guardName];
            Standing standing = Roster.StandingOf(guardId);
            float metres = Vector3.Distance(EyesOf(standing), you.Middle);
            if (metres > 18f || !HasSight(standing, you)) continue;

            // Keep stationary guards turned toward whoever approaches on their side of the wall.
            if (!IsRunningMessenger(guardId))
            {
                Vector3 toPlayer = (you.Feet - standing.Feet) with { Y = 0 };
                if (toPlayer.LengthSquared() > .01f) Roster.Walk(guardId, standing.Feet, Facing.Yaw(toPlayer));
            }

            if (Noticing.HowMuch(guardName, PlayerName) == Awareness.Knows || metres <= 12f)
                Uniforms.Observe(guardName, PlayerName, metres, played, light: 1f, through: 1f, where: playerSpot);
        }
    }

    private void StepMessenger(float seconds)
    {
        if (toldInner) return;

        // If an outer guard witnesses a hostile deed against the Watch, send one of the outer guards to warn guard-3.
        if (messenger is null)
        {
            bool g1Hostile = Sides.Of(Guard1, Player) == Attitude.Hostile;
            bool g2Hostile = Sides.Of(Guard2, Player) == Attitude.Hostile;
            if (g1Hostile || g2Hostile)
            {
                // Prefer the un-struck outer guard (usually guard-2) to run around the inner wall to guard-3.
                messenger = g2Hostile && !recentStrike.ContainsKey(Guard2Name) ? Guard2Name
                    : g1Hostile && !recentStrike.ContainsKey(Guard1Name) ? Guard1Name
                    : g2Hostile ? Guard2Name : Guard1Name;
                Tell("alarm", $"{DisplayGuard(messenger)} sets off round the inner wall to warn Guard Three.");
            }
            return;
        }

        ActorId runner = nameToId[messenger];
        Standing at = Roster.StandingOf(runner);
        Standing target = Roster.StandingOf(Guard3);
        if (Vector3.Distance(at.Feet with { Y = 0 }, target.Feet with { Y = 0 }) <= 3.2f)
        {
            DeliverWordToInnerGuard();
            return;
        }

        // Open gate if needed so the messenger can always reach the inner courtyard.
        if (!gateOpen) SetGateOpen(true, announce: false);

        Vector3 goal = target.Feet + new Vector3(1.6f, 0f, 0f);
        Walker walker = Roster.WalkerOf(runner);
        Roster.Near(GateMap.Place, walker.Feet, 3f, nearby);
        WalkStep next = wayfinder.Step(walker, new WalkRequest(goal, 3.8f * seconds, seconds, Grids, 8192, step));
        if (next.Kind is not (WalkKind.Straight or WalkKind.Stay))
        {
            Roster.Walk(runner, next.Feet, next.Yaw);
            if (Vector3.Distance(next.Feet with { Y = 0 }, target.Feet with { Y = 0 }) <= 3.2f)
                DeliverWordToInnerGuard();
        }
    }

    internal string TellInnerGuardNow()
    {
        if (toldInner) return "Guard Three has already been told.";
        string teller = Sides.Of(Guard2, Player) == Attitude.Hostile ? Guard2Name
            : Sides.Of(Guard1, Player) == Attitude.Hostile ? Guard1Name
            : Guard2Name;
        if (Knowledge.Of(teller, played).Count == 0)
            return $"{DisplayGuard(teller)} has nothing to tell Guard Three yet.";
        messenger = teller;
        DeliverWordToInnerGuard();
        return $"{DisplayGuard(teller)} tells Guard Three what they know.";
    }

    private void DeliverWordToInnerGuard()
    {
        if (toldInner || messenger is null) return;
        toldInner = true;
        Talk.Tell(messenger, Guard3Name, played);
        SpeakFor(Guard3Name, force: false);
    }

    private void UpdateGateAndSpeech()
    {
        TakenAs g1 = Uniforms.TakenFor(Guard1Name, PlayerName, played);
        TakenAs g2 = Uniforms.TakenFor(Guard2Name, PlayerName, played);
        bool hostileOuter = Sides.Of(Guard1, Player) == Attitude.Hostile || Sides.Of(Guard2, Player) == Attitude.Hostile;

        if (!hostileOuter)
        {
            bool accepted = IsCleanWatch(g1) && (g2.Kind == TakenKind.Unknown || IsCleanWatch(g2))
                || IsCleanWatch(g2) && (g1.Kind == TakenKind.Unknown || IsCleanWatch(g1));
            if (accepted && !gateOpen)
                SetGateOpen(true, announce: true);
            else if (!accepted && gateOpen && Roster.StandingOf(Player).Feet.Z > 0.6f)
                SetGateOpen(false, announce: true);
        }

        Standing you = Roster.StandingOf(Player);

        // Outer guards: when not in a hostile alarm, only the nearer outer guard hails so both never echo the same line.
        if (!hostileOuter)
        {
            string? nearer = null;
            float best = 8.0f;
            foreach (string name in (string[])[Guard1Name, Guard2Name])
            {
                Standing g = Roster.StandingOf(nameToId[name]);
                float dist = Vector3.Distance(g.Feet, you.Feet);
                if (dist <= best && HasSight(g, you) && Uniforms.TakenFor(name, PlayerName, played).Kind != TakenKind.Unknown)
                {
                    best = dist;
                    nearer = name;
                }
            }
            if (nearer is not null) SpeakOuter(nearer);
        }
        else
        {
            foreach (string name in (string[])[Guard1Name, Guard2Name])
            {
                Standing g = Roster.StandingOf(nameToId[name]);
                if (Vector3.Distance(g.Feet, you.Feet) <= 8.0f && HasSight(g, you))
                    SpeakFor(name, force: false);
            }
        }

        // Inner guard speaks for itself when you approach or once told.
        Standing g3 = Roster.StandingOf(Guard3);
        if (Vector3.Distance(g3.Feet, you.Feet) <= 8.0f && HasSight(g3, you))
            SpeakFor(Guard3Name, force: false);
    }

    private void SpeakOuter(string guardName)
    {
        TakenAs taken = Uniforms.TakenFor(guardName, PlayerName, played);
        if (taken.Kind == TakenKind.Unknown) return;
        string key = $"{taken.Kind}:{taken.Reason}:{taken.Side}:{taken.Learned?.From}";
        if (lastSpoken.TryGetValue("_outer", out string? prev) && prev == key) return;
        lastSpoken["_outer"] = key;
        lastSpoken[guardName] = key;
        Tell("guard", GuardLine(guardName, taken));
    }

    private static bool IsCleanWatch(in TakenAs taken) =>
        taken.Kind == TakenKind.Side && taken.Side == GateGoods.WatchSide;

    private void SetGateOpen(bool open, bool announce)
    {
        if (gateOpen == open) return;
        gateOpen = open;
        gateDoor.SetShut(!open);
        if (announce) Tell("gate", open ? "The gate rises." : "The gate drops shut.");
    }

    private void SpeakFor(string guardName, bool force)
    {
        TakenAs taken = Uniforms.TakenFor(guardName, PlayerName, played);
        if (taken.Kind == TakenKind.Unknown) return;
        string key = $"{taken.Kind}:{taken.Reason}:{taken.Side}:{taken.Learned?.From}";
        if (!force && lastSpoken.TryGetValue(guardName, out string? prev) && prev == key) return;
        lastSpoken[guardName] = key;
        Tell("guard", GuardLine(guardName, taken));
    }

    internal string GuardLine(string guardName, in TakenAs taken)
    {
        string who = DisplayGuard(guardName);
        if (taken.Kind == TakenKind.Deed)
        {
            if (taken.Learned?.From is string from)
                return $"{who}: \"{DisplayGuard(from)} told me you struck one of the Watch!\"";
            return guardName == messenger && !toldInner
                ? $"{who}: \"Traitor! I am going to warn Guard Three!\""
                : $"{who}: \"Traitor! You struck one of the Watch!\"";
        }
        if (taken.Reason == TakenReason.KnownFace)
            return $"{who}: \"I know your face. That coat won't get you past.\"";
        if (taken.Reason == TakenReason.SawChange)
            return $"{who}: \"I just saw you change clothes. Who are you?\"";
        if (taken.Reason == TakenReason.SeenCloseBefore)
            return $"{who}: \"I saw you a moment ago in other clothes. Who are you?\"";
        if (taken.Kind == TakenKind.Side && taken.Side == GateGoods.WatchSide)
            return guardName == Guard3Name
                ? $"{who}: \"All quiet in the yard, Watchman.\""
                : $"{who}: \"Pass, Watchman.\"";
        if (taken.Reason == TakenReason.PartialClothes)
        {
            string pieces = Uniforms.WearingAs(PlayerName).PiecesText;
            return pieces.Length > 0
                ? $"{who}: \"That's our {pieces}. Where's the rest of it?\""
                : $"{who}: \"That's half a Watch kit. Halt!\"";
        }
        if (taken.Reason == TakenReason.MixedClothes)
            return $"{who}: \"What sort of kit is that? Halt!\"";
        return $"{who}: \"Halt! Who are you? Only the Watch pass this gate.\"";
    }

    private void OnPlayerChangedClothes(string subject, string? wasSide)
    {
        Standing you = Roster.StandingOf(Player);
        Spot spot = new(GateMap.Place, you.Feet, you.Yaw);
        Noticing.Shows(subject, Uniforms.ChangeAccount(subject, played, wasSide, spot), plain: 2.5f, at: played);
        ObserveGuards();
        UpdateGateAndSpeech();
    }

    private void OnHeardByTalk(string who, Learned learned, double at)
    {
        if (who == Guard3Name && Uniforms.IsDeed(learned.Account))
            SpeakFor(Guard3Name, force: true);
    }

    internal string Strike(string? targetName, Vector3 looking)
    {
        Standing you = Roster.StandingOf(Player);
        ActorId? hit = null;
        string? hitName = null;
        float bestDist = 3.2f;

        if (targetName is not null)
        {
            if (ActorByName(targetName) is not ActorId named || named == Player)
                return $"There is no '{targetName}' to strike.";
            Standing its = Roster.StandingOf(named);
            float dist = Vector3.Distance(you.Feet with { Y = 0 }, its.Feet with { Y = 0 });
            if (dist > 3.2f) return $"{DisplayGuard(targetName)} is too far away ({dist:0.#} m).";
            if (Ground.Barriers.Stops(Reaching.Blow, EyesOf(you), its.Middle))
                return $"A wall stands between you and {DisplayGuard(targetName)}.";
            (hit, hitName) = (named, targetName);
        }
        else
        {
            Vector3 flatLook = (looking with { Y = 0 }).LengthSquared() > 1e-4f ? Vector3.Normalize(looking with { Y = 0 }) : Facing.Forward(you.Yaw);
            foreach (string name in GuardNames)
            {
                ActorId guard = nameToId[name];
                Standing its = Roster.StandingOf(guard);
                Vector3 to = (its.Feet - you.Feet) with { Y = 0 };
                float dist = to.Length();
                if (dist > bestDist || dist < 0.01f) continue;
                if (Vector3.Dot(to / dist, flatLook) < 0.45f) continue;
                if (Ground.Barriers.Stops(Reaching.Blow, EyesOf(you), its.Middle)) continue;
                bestDist = dist;
                hit = guard;
                hitName = name;
            }
        }

        if (hit is null || hitName is null)
        {
            Tell("strike", "You swing at the air.");
            return "You swing at the air.";
        }

        health[hit.Value] = Math.Max(10, health.GetValueOrDefault(hit.Value, GuardHealth) - 10);
        flinchUntil[hit.Value] = played + 0.55;
        recentStrike[hitName] = played;

        long num = Tell("strike", $"You strike {DisplayGuard(hitName)}.");
        Spot spot = new(GateMap.Place, you.Feet, you.Yaw);
        Account deed = Uniforms.DeedAccount(PlayerName, GateGoods.WatchSide, played, deed: "struck", where: spot, happening: num);
        // Victim always knows immediately by touch; eyewitnesses see it through Noticing.Shows (walls block guard-3!).
        Noticing.Touches(hitName, PlayerName, played);
        Uniforms.WitnessedDeed(hitName, PlayerName, GateGoods.WatchSide, played, intended: true, deed: "struck", where: spot, happening: num, how: How.Felt);
        Noticing.Shows(PlayerName, deed, plain: 3f, at: played);
        // Process immediate reactions cleanly in the same step (pick messenger first so Guard One and Guard Two speak distinct lines).
        Noticing.Step(played);
        if (messenger is null && (Sides.Of(Guard1, Player) == Attitude.Hostile || Sides.Of(Guard2, Player) == Attitude.Hostile))
            StepMessenger(0f);
        UpdateGateAndSpeech();
        return $"You strike {DisplayGuard(hitName)}.";
    }

    internal string TalkTo(string guardName)
    {
        if (ActorByName(guardName) is null) return $"Nobody called '{guardName}' is here.";
        Standing g = Roster.StandingOf(nameToId[guardName]);
        Standing you = Roster.StandingOf(Player);
        if (HasSight(g, you))
        {
            float metres = Vector3.Distance(EyesOf(g), you.Middle);
            Uniforms.Observe(guardName, PlayerName, metres, played, light: 1f, through: 1f, where: new Spot(GateMap.Place, you.Feet, you.Yaw));
        }
        TakenAs taken = Uniforms.TakenFor(guardName, PlayerName, played);
        string line = taken.Kind == TakenKind.Unknown
            ? $"{DisplayGuard(guardName)} looks you over."
            : GuardLine(guardName, taken);
        Tell("guard", line);
        return line;
    }

    internal string GuardSummary(string guardName)
    {
        ActorId guardId = nameToId[guardName];
        TakenAs taken = Uniforms.TakenFor(guardName, PlayerName, played);
        Attitude attitude = Sides.Of(guardId, Player);
        IReadOnlyList<string> lines = Knowledge.Tell(guardName, played);
        string detail = lines.Count > 0 ? string.Join(" | ", lines) : "knows nothing yet";
        string state = taken.Kind == TakenKind.Unsure ? "Wonders" : taken.Kind.ToString();
        return $"{DisplayGuard(guardName)}: {state} ({taken.Reason}, {attitude}) — {detail}";
    }

    internal string AllGuardsSummary() => string.Join('\n', GuardNames.Select(GuardSummary));

    internal string ToggleFace()
    {
        GuardsKnowFace = !GuardsKnowFace;
        UpdateGateAndSpeech();
        string line = GuardsKnowFace ? "The guards now know your face." : "The guards no longer know your face.";
        Tell("gate", line);
        return line;
    }

    internal string ToggleClothesLine()
    {
        ShowClothesLine = !ShowClothesLine;
        return ShowClothesLine ? "Clothes line is shown on screen." : "Clothes line is hidden.";
    }

    internal long Tell(string what, string words)
    {
        happenings.Add(new Happening(0, played, what) { Why = words });
        return happenings.Count;
    }

    internal void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);

    internal GateSave Save(HotbarState? hotbar = null, HotbarState? ownCommands = null) => new(
        Ledger.Read(),
        Things.Read(),
        Knowledge.Read(played),
        Noticing.Read(),
        Talk.Read(),
        played,
        happenings.Count,
        [.. happenings.Last],
        gateOpen,
        ShowClothesLine,
        GuardsKnowFace,
        messenger,
        toldInner,
        [.. lastSpoken.Select(pair => new GuardSpoken(pair.Key, pair.Value))])
    {
        Hotbar = hotbar,
        OwnCommands = ownCommands,
    };

    internal JsonObject Observe()
    {
        Standing you = Roster.StandingOf(Player);
        DressAppearance dress = Uniforms.WearingAs(PlayerName);
        JsonObject guards = new();
        foreach (string name in GuardNames)
        {
            ActorId id = nameToId[name];
            TakenAs taken = Uniforms.TakenFor(name, PlayerName, played);
            guards[name] = new JsonObject
            {
                ["takenKind"] = taken.Kind.ToString(),
                ["takenSide"] = taken.Side,
                ["takenReason"] = taken.Reason.ToString(),
                ["attitude"] = Sides.Of(id, Player).ToString(),
                ["sure"] = taken.Sure.ToString(),
                ["from"] = taken.Learned?.From,
                ["how"] = taken.Learned?.How.ToString(),
            };
        }
        return new JsonObject
        {
            ["played"] = Math.Round(played, 2),
            ["happened"] = happenings.Count,
            ["pack"] = PackOf(Player) is HoldsThings p ? $"{Goods.Write(p.Container)}|{p.Layout?.Write(p)}" : null,
            ["gateOpen"] = gateOpen,
            ["showClothesLine"] = ShowClothesLine,
            ["guardsKnowFace"] = GuardsKnowFace,
            ["wearingAs"] = Uniforms.WearingAsLine(PlayerName),
            ["dressKind"] = dress.Kind.ToString(),
            ["messenger"] = messenger,
            ["toldInner"] = toldInner,
            ["playerZ"] = Math.Round(you.Feet.Z, 2),
            ["guards"] = guards,
        };
    }

    // --- IActorMaker ---

    public void Make(ActorId who, Actor actor, ActorOrigin origin, GateKept? kept, GateNotes? notes)
    {
        actor.Add(new Body(PersonSize));
        health[who] = kept?.Health ?? GuardHealth;
        if (origin.Name == PlayerName)
        {
            PackLayout layout = new(GateGoods.PackPlaces);
            Container pack = Goods.Open(actor.Entity, who, kept?.Pack ?? "", GateGoods.PackPlaces);
            HoldsThings holds = new(Contents, pack, who) { Layout = layout };
            if (kept?.Laid is string laid) layout.Restore(holds, laid);
            actor.Give(holds);
            actor.Give(new PackUses(Contents, Goods));
            return;
        }

        actor.Add(new Side(GateGoods.WatchSide));
        string guardName = origin.Name;
        actor.Give(new OneUse(new(TalkVerb, $"Talk to {DisplayGuard(guardName)}"), _ => TalkTo(guardName)));
    }

    public GateKept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        if (origin.Name == PlayerName && Contents.PackOf(actor) is HoldsThings pack)
            return new(Goods.Write(pack.Container), pack.Layout?.Write(pack), health.GetValueOrDefault(who, GuardHealth));
        double hp = health.GetValueOrDefault(who, GuardHealth);
        return Math.Abs(hp - GuardHealth) > 0.01 ? new(null, null, hp) : null;
    }

    public void Unmake(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is HoldsThings pack) Goods.Close(pack.Container);
    }

    // --- IRosterRules ---

    public Ground GroundAt(in Spot spot) => RustyWorlds.Actors.Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    // --- IUseRules ---

    public float Reach(ActorId who, Actor actor) => 2.5f;
    public void Told(in Used used)
    {
        Search?.Told(used);
        if (used.Who == Player && used.How == UsedHow.Waits && used.Why is string why) Tell("said", why);
    }
    public void Warn(string what) => Warned.Add(what);

    // --- IOwnerRules ---

    public Owner Around(string thing, in Spot began) => Owner.Nobody;
    public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.Free;
    public bool IsOf(ActorId who, string group) => false;
    public bool IsGone(string group) => false;
    public Owner? After(in Owner gone) => null;
    public string Says(in Owner owner) => "";

    // --- IKnowingRules ---

    public double Lasts(string holder, Learned learned) => Uniforms.IsDeed(learned.Account) ? 600 : Uniforms.IsChanged(learned.Account) ? 180 : 300;
    public float Weighs(string holder, Learned learned) => Uniforms.IsDeed(learned.Account) ? 3f : Uniforms.IsChanged(learned.Account) ? 2f : 1f;
    public string Name(string id) => DisplayGuard(id);
    public string Time(double at) => string.Create(CultureInfo.InvariantCulture, $"{at:0.0} s");
    public string Say(Account account) => Uniforms.Say(account, this) ?? $"{account.Matter}: {account.What}";

    // --- INoticingRules ---

    public void Watchers(List<Watcher> watchers)
    {
        foreach (string name in GuardNames)
        {
            ActorId id = nameToId[name];
            Standing standing = Roster.StandingOf(id);
            watchers.Add(new(name, new(EyesOf(standing), Facing.Forward(HeadYawOf(id)))) { Keen = true });
        }
    }

    public void Subjects(List<Subject> subjects)
    {
        Standing you = Roster.StandingOf(Player);
        subjects.Add(new(PlayerThing(you)) { Speed = playerSpeed, Light = 1f });
    }

    public bool Minds(in Watcher watcher, in Subject subject) => subject.Thing.Id == PlayerName;
    public Account Knows(in Watcher watcher, in Subject subject, double at) =>
        new(subject.Thing.Id, "spotted") { By = subject.Thing.Id, At = at, Where = SpotOf(subject.Thing) };
    public Spot? SpotOf(in Thing thing) => new(GateMap.Place, thing.Feet);
    public Taking By(string watcher) => GuardTaking;
    private static readonly Taking GuardTaking = new() { Warns = 0.25f, Chance = 0f };

    // --- ITalkRules ---

    public Saying Says(string teller, string to, Learned known, double at) => known.Account;
    public (double Least, double Most) Until(string teller, string company) => (1, 1);

    // --- IUniformRules ---

    public UniformPiece? PieceOf(in Lot lot) => GateGoods.PieceOf(lot);
    public IReadOnlyList<Worn> WornBy(string subject) => subject == PlayerName ? Goods.WornBy(Player) : [];
    public string? TrueSideOf(string subject) => subject == PlayerName ? null : GateGoods.WatchSide;
    public Attitude Between(string side, string other) => string.Equals(side, other, StringComparison.Ordinal) ? Attitude.Friendly : Attitude.Neutral;
    public string SideName(string side) => side == GateGoods.WatchSide ? "The Watch" : side;
    public bool JudgesByClothes(string watcher) => watcher != PlayerName;
    public bool JudgedByClothes(string subject) => true;
    public bool KnowsFace(string watcher, string subject) => GuardsKnowFace && subject == PlayerName && watcher != PlayerName;
    public double SawChangeWithin => 0.75;
    public float CloseFaceMetres => 2.0f;
    public double RemembersCloseFor => 12.0;

    private static Vector3 EyesOf(in Standing one) => one.Feet + Vector3.UnitY * (one.Body.Height * .9f);
    private static Thing PlayerThing(in Standing you) => new(PlayerName, ThingKind.Someone, you.Feet, you.Body);

    private sealed class GateDoor : IDoors
    {
        private bool shut = true;
        private Door[] all = [new(1, GateMap.GateMin, GateMap.GateMax, Shut: true)];

        public ulong Revision { get; private set; }
        public IReadOnlyList<Door> All => all;

        internal void SetShut(bool value)
        {
            if (shut == value) return;
            shut = value;
            all = [new(1, GateMap.GateMin, GateMap.GateMax, Shut: shut)];
            Revision++;
        }
    }
}
