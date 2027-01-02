using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>Persistent state of one roaming overland party on the procedural island.</summary>
internal sealed record IslandPartySave(
    string Id,
    double AnchorHour,
    bool Forward,
    bool Defeated = false,
    double RespawnAtHour = 0,
    double RestockedAtHour = 0);

/// <summary>One live hostile raider spawned on the 3D terrain when the player engages the roaming bandits.</summary>
internal sealed class LiveRaider(int index, string name, Vector3 feet, float yaw)
{
    internal int Index => index;
    internal string Name => name;
    internal Vector3 Feet { get; set; } = feet;
    internal float Yaw { get; set; } = yaw;
    internal float Health { get; set; } = 45f;
    internal float MaxHealth { get; } = 45f;
    internal float AttackCooldown { get; set; } = 0.8f;
    internal float HitFlash { get; set; }
    internal float FallProgress { get; set; } // 0 = standing, 1 = collapsed on ground
    internal bool Alive => Health > 0f;
}

/// <summary>
/// One living travelling party moving across the 7 km island on the shared world clock:
/// merchant caravan, watch patrol, or roaming bandits.
/// </summary>
internal sealed class IslandParty
{
    internal IslandParty(
        string id,
        string name,
        string kind,
        string disposition,
        Road road,
        double speedMetresPerHour,
        double startOffsetShare,
        string icon,
        string statusLine,
        string detailLine,
        bool startsForward = true)
    {
        Id = id;
        Name = name;
        Kind = kind;
        Disposition = disposition;
        Road = road;
        SpeedMetresPerHour = speedMetresPerHour;
        Icon = icon;
        StatusLine = statusLine;
        DetailLine = detailLine;
        StartsForward = startsForward;
        StartOffsetShare = Math.Clamp(startOffsetShare, 0, 1);
    }

    internal string Id { get; }
    internal string Name { get; }
    internal string Kind { get; }
    internal string Disposition { get; }
    internal Road Road { get; }
    internal double SpeedMetresPerHour { get; }
    internal string Icon { get; }
    internal string StatusLine { get; }
    internal string DetailLine { get; }
    internal bool StartsForward { get; }
    internal double StartOffsetShare { get; }

    internal bool Defeated { get; set; }
    internal double RespawnAtHour { get; set; }
    internal double RestockedAtHour { get; set; }
    internal double AnchorHour { get; set; }
    internal bool InitialForward { get; set; } = true;

    internal bool IsActive(double nowHour) => !Defeated || nowHour >= RespawnAtHour;

    /// <summary>Exact deterministic position and direction along the shuttle road at <paramref name="moment"/>.</summary>
    internal RoadMotion MotionAt(double moment)
    {
        if (!IsActive(moment)) return RoadMotion.Absent;
        double length = Road.Length;
        if (length <= 0.1 || SpeedMetresPerHour <= 0) return RoadMotion.Standing(Road.At(0));
        double elapsed = Math.Max(0, moment - AnchorHour);
        double cycle = length * 2.0;
        double offset = StartOffsetShare * length;
        double startPos = InitialForward ? offset : (cycle - offset);
        double dist = (startPos + elapsed * SpeedMetresPerHour) % cycle;
        bool forward = dist <= length;
        double metres = forward ? dist : (cycle - dist);
        // Compute next turn-around moment so RoadRanges always splits cleanly at each endpoint!
        double remaining = forward ? (length - metres) : metres;
        double until = moment + Math.Max(0.001, Math.Round(remaining / SpeedMetresPerHour, RoadCourse.TimeDigits));
        RoadCourse course = new(Road, metres, moment, SpeedMetresPerHour, passed: 0, forward ? RoadDirection.Forward : RoadDirection.Backward);
        return RoadMotion.Moving(course, until);
    }

    internal Spot SpotAt(double moment)
    {
        RoadMotion motion = MotionAt(moment);
        return motion.IsPresent ? motion.SpotAt(moment) : Road.At(0);
    }

    internal void MarkDefeated(double nowHour, double respawnHours = 24.0)
    {
        Defeated = true;
        RespawnAtHour = nowHour + respawnHours;
    }

    internal void ReviveIfDue(double nowHour)
    {
        if (Defeated && nowHour >= RespawnAtHour) Defeated = false;
    }

    internal IslandPartySave Save() => new(Id, AnchorHour, InitialForward, Defeated, RespawnAtHour, RestockedAtHour);

    internal void Restore(IslandPartySave saved)
    {
        AnchorHour = saved.AnchorHour;
        InitialForward = saved.Forward;
        Defeated = saved.Defeated;
        RespawnAtHour = saved.RespawnAtHour;
        RestockedAtHour = saved.RestockedAtHour;
    }
}

/// <summary>
/// Owns the island's three living travelling parties (Merchant Caravan, Watch Patrol, Roaming Bandits),
/// their shared <see cref="RoadSubject"/> readers, overhead Mount &amp; Blade 3D tokens/banners,
/// 1:1 on-foot 3D rendering, and live 3D melee combat against the bandit group.
/// </summary>
internal sealed class IslandParties
{
    internal const string CaravanId = "caravan";
    internal const string PatrolId = "patrol";
    internal const string BanditsId = "bandits";

    internal const string IconCaravan = "product-content/ui-art/travel/party-caravan.png";
    internal const string IconPatrol = "product-content/ui-art/travel/party-patrol.png";
    internal const string IconBandit = "product-content/ui-art/travel/party-bandit.png";

    private const ulong BaseDrawId = 52_000;
    private const float OnFootVisibleRange = 175f;
    private const float RaiderAggroRange = 36f;
    private const float RaiderAttackRange = 2.15f;
    private const float RaiderSpeed = 3.6f;

    private static readonly Color WoodDark = Color.FromSrgb(.30f, .20f, .12f);
    private static readonly Color WoodWarm = Color.FromSrgb(.48f, .34f, .20f);
    private static readonly Color Canvas = Color.FromSrgb(.86f, .80f, .66f);
    private static readonly Color Brass = Color.FromSrgb(.86f, .66f, .28f);
    private static readonly Color Lantern = Color.FromSrgb(1.0f, .82f, .40f);
    private static readonly Color Azure = Color.FromSrgb(.18f, .39f, .68f);
    private static readonly Color Crimson = Color.FromSrgb(.66f, .16f, .16f);
    private static readonly Color RaiderIron = Color.FromSrgb(.22f, .20f, .19f);
    private static readonly Color Skin = Color.FromSrgb(.82f, .64f, .50f);
    private static readonly Color Steel = Color.FromSrgb(.74f, .76f, .80f);
    private static readonly Color Leather = Color.FromSrgb(.34f, .23f, .15f);
    private static readonly Color Cream = Color.FromSrgb(.92f, .86f, .72f);

    private readonly IslandLand land;
    private readonly List<IslandParty> parties;
    private readonly List<RoadSubject> subjects;
    private readonly List<LiveRaider> liveRaiders = [];
    private double fightCooldownHour;

    internal IslandParties(IslandLand land, IslandTravelGraph graph, double startHour)
    {
        this.land = land;
        // Speeds in metres per in-game hour (matched to player base speed ~1,800 m/h):
        IslandParty caravan = new(
            CaravanId,
            "Merchant Caravan",
            "caravan",
            "friendly",
            graph.CaravanRoad,
            speedMetresPerHour: 1150,
            startOffsetShare: 0.22,
            IconCaravan,
            "Shuttling goods between villages",
            "Covered wagon & 2 armed guards",
            startsForward: true) { AnchorHour = startHour, InitialForward = true };

        IslandParty patrol = new(
            PatrolId,
            "Island Watch Patrol",
            "patrol",
            "friendly",
            graph.PatrolRoad,
            speedMetresPerHour: 1450,
            startOffsetShare: 0.45,
            IconPatrol,
            "Patrolling the bridge & road",
            "Sergeant & 2 watchmen",
            startsForward: false) { AnchorHour = startHour, InitialForward = false };

        IslandParty bandits = new(
            BanditsId,
            "Hill Raiders",
            "bandit",
            "hostile",
            graph.BanditRoad,
            speedMetresPerHour: 1300,
            startOffsetShare: 0.30,
            IconBandit,
            "Prowling the outer trail & shelter",
            "3 armed raiders · hostile",
            startsForward: true) { AnchorHour = startHour, InitialForward = true };

        parties = [caravan, patrol, bandits];
        subjects = [.. parties.Select(p => RoadSubject.From(p.Id, p.MotionAt))];
    }

    internal IReadOnlyList<IslandParty> All => parties;
    internal IReadOnlyList<RoadSubject> Subjects => subjects;
    internal IReadOnlyList<LiveRaider> LiveRaiders => liveRaiders;
    internal bool HasActiveAmbush => liveRaiders.Any(r => r.Alive);

    internal IslandParty? Find(string id) => parties.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));
    internal IslandParty Caravan => parties[0];
    internal IslandParty Patrol => parties[1];
    internal IslandParty Bandits => parties[2];

    internal void SpawnBanditAmbush(Vector3 center, float playerYaw, double nowHour)
    {
        liveRaiders.Clear();
        Vector3 ahead = Facing.Forward(playerYaw);
        Vector3 right = new(-ahead.Z, 0, ahead.X);
        (string Name, Vector3 Offset)[] slots =
        [
            ("Raider Captain", ahead * 11f),
            ("Trail Cutthroat", ahead * 13f - right * 4.2f),
            ("Outrider", ahead * 13f + right * 4.2f),
        ];
        for (int i = 0; i < slots.Length; i++)
        {
            Vector3 p = center + slots[i].Offset;
            p.Y = (float)land.Walks(p.X, p.Z).Height;
            float yaw = Facing.Yaw(center - p);
            liveRaiders.Add(new LiveRaider(i, slots[i].Name, p, yaw));
        }
        fightCooldownHour = nowHour;
    }

    internal void ClearAmbush() => liveRaiders.Clear();

    /// <summary>Updates nearby 3D bandit combat AI while on foot. Returns HP damage dealt to the player this step.</summary>
    internal float StepOnFoot(float seconds, double nowHour, Vector3 playerFeet, float playerYaw, Action<string>? onMessage)
    {
        foreach (IslandParty p in parties) p.ReviveIfDue(nowHour);
        // Auto-spawn live bandits if the player walks straight up to an active bandit party on foot.
        if (liveRaiders.Count == 0 && Bandits.IsActive(nowHour))
        {
            Spot bs = Bandits.SpotAt(nowHour);
            if (IslandTravelGraph.Flat(bs.Feet, playerFeet) < 28f && nowHour >= fightCooldownHour)
            {
                SpawnBanditAmbush(bs.Feet, playerYaw, nowHour);
                onMessage?.Invoke("Hill Raiders step onto the trail with blades drawn!");
            }
        }

        float damage = 0f;
        int aliveCount = 0;
        for (int i = 0; i < liveRaiders.Count; i++)
        {
            LiveRaider r = liveRaiders[i];
            if (r.HitFlash > 0) r.HitFlash = MathF.Max(0, r.HitFlash - seconds * 4f);
            if (!r.Alive)
            {
                r.FallProgress = MathF.Min(1f, r.FallProgress + seconds * 2.8f);
                continue;
            }
            aliveCount++;
            Vector3 toPlayer = playerFeet - r.Feet;
            toPlayer.Y = 0;
            float dist = toPlayer.Length();
            if (dist > 0.05f) r.Yaw = Facing.Yaw(toPlayer);
            if (dist > RaiderAttackRange && dist < RaiderAggroRange)
            {
                Vector3 next = r.Feet + Vector3.Normalize(toPlayer) * (RaiderSpeed * seconds);
                next.Y = (float)land.Walks(next.X, next.Z).Height;
                r.Feet = next;
            }
            if (r.AttackCooldown > 0) r.AttackCooldown -= seconds;
            if (dist <= RaiderAttackRange + 0.35f && r.AttackCooldown <= 0f)
            {
                damage += r.Index == 0 ? 9f : 6f;
                r.AttackCooldown = r.Index == 0 ? 1.35f : 1.7f;
                onMessage?.Invoke($"{r.Name} slashes at you!");
            }
        }
        if (liveRaiders.Count > 0 && aliveCount == 0 && Bandits.IsActive(nowHour))
        {
            Bandits.MarkDefeated(nowHour, respawnHours: 24.0);
            fightCooldownHour = nowHour + 24.0;
            onMessage?.Invoke("The Hill Raiders are defeated! You recover 2 rations and clear the trail.");
        }
        return damage;
    }

    /// <summary>Checks whether the player's melee strike hits a live bandit. Returns true when a raider was struck.</summary>
    internal bool TryPlayerStrike(Vector3 eyes, Vector3 look, float reach, float damage, out string? message)
    {
        return TryHit(eyes, look, reach, damage, "strike", out message);
    }

    /// <summary>Checks whether the player's bow shot hits a live bandit. Returns true when a raider was hit.</summary>
    internal bool TryPlayerShoot(Vector3 eyes, Vector3 look, float range, float damage, out string? message)
    {
        return TryHit(eyes, look, range, damage, "arrow", out message);
    }

    private bool TryHit(Vector3 eyes, Vector3 look, float maxRange, float damage, string how, out string? message)
    {
        message = null;
        if (liveRaiders.Count == 0) return false;
        Vector3 dir = Vector3.Normalize(look);
        LiveRaider? best = null;
        float bestDist = maxRange;
        for (int i = 0; i < liveRaiders.Count; i++)
        {
            LiveRaider r = liveRaiders[i];
            if (!r.Alive) continue;
            Vector3 center = r.Feet + Vector3.UnitY * 1.0f;
            Vector3 toTarget = center - eyes;
            float along = Vector3.Dot(toTarget, dir);
            if (along < 0.2f || along > bestDist) continue;
            Vector3 closest = eyes + dir * along;
            float perp = Vector3.Distance(closest, center);
            if (perp <= (how == "strike" ? 0.95f : 0.72f))
            {
                best = r;
                bestDist = along;
            }
        }
        if (best is null) return false;
        best.Health = MathF.Max(0, best.Health - damage);
        best.HitFlash = 1f;
        // Knockback step along attack vector.
        Vector3 push = dir with { Y = 0 };
        if (push.LengthSquared() > 0.01f)
        {
            Vector3 moved = best.Feet + Vector3.Normalize(push) * (best.Alive ? 0.65f : 1.1f);
            moved.Y = (float)land.Walks(moved.X, moved.Z).Height;
            best.Feet = moved;
        }
        message = best.Alive
            ? $"Your {how} wounds {best.Name} ({best.Health:0}/{best.MaxHealth:0})."
            : $"{best.Name} falls to the dirt!";
        return true;
    }

    /// <summary>Draws all active living parties either as scaled Mount &amp; Blade tokens (overhead) or 1:1 3D groups (on foot).</summary>
    internal void Publish(BoxWorld world, double nowHour, Vector3 playerFeet, bool overhead, float waveTime)
    {
        ulong id = BaseDrawId;
        float bob = MathF.Sin(waveTime * 3.2f) * (overhead ? 0.6f : 0.04f);

        for (int p = 0; p < parties.Count; p++)
        {
            IslandParty party = parties[p];
            if (!party.IsActive(nowHour)) continue;
            Spot spot = party.SpotAt(nowHour);
            float yaw = Facing.Yaw(Vector3.Transform(-Vector3.UnitZ, spot.Turn));
            Vector3 ground = new(spot.Feet.X, (float)land.Walks(spot.Feet.X, spot.Feet.Z).Height, spot.Feet.Z);

            if (!overhead)
            {
                // On foot, skip drawing parties far away — except live raiders which draw their own combat bodies.
                if (party.Id == BanditsId && liveRaiders.Count > 0) continue;
                if (IslandTravelGraph.Flat(ground, playerFeet) > OnFootVisibleRange) continue;
                DrawOnFootParty(world, ref id, party, ground, yaw);
            }
            else
            {
                DrawOverheadToken(world, ref id, party, ground, yaw, bob);
            }
        }

        // Always draw live combat raiders when spawned on foot (and their collapsed bodies!).
        if (!overhead && liveRaiders.Count > 0)
        {
            for (int i = 0; i < liveRaiders.Count; i++)
                DrawLiveRaider(world, ref id, liveRaiders[i]);
        }
    }

    private static void DrawOverheadToken(BoxWorld world, ref ulong id, IslandParty party, Vector3 pos, float yaw, float bob)
    {
        float s = 5.0f; // Scaled Mount & Blade figurine so parties read crisply from hundreds of metres up.
        Vector3 fwd = Facing.Forward(yaw);
        Vector3 right = new(-fwd.Z, 0, fwd.X);
        Color banner = party.Id == CaravanId ? Cream : party.Id == PatrolId ? Azure : Crimson;
        Color accent = party.Id == CaravanId ? Brass : party.Id == PatrolId ? Brass : RaiderIron;

        // Ground base ring plate for crisp contrast against grass & forest.
        world.Draw(id++, new Box(pos + Vector3.UnitY * 0.25f, new(2.4f * s, 0.35f, 2.4f * s), accent), yaw);
        if (party.Id == CaravanId)
        {
            // Covered wagon miniature with glowing amber lantern.
            world.Draw(id++, new Box(pos + Vector3.UnitY * (0.9f * s), new(1.2f * s, 0.9f * s, 2.3f * s), WoodWarm), yaw);
            world.Draw(id++, new Box(pos + Vector3.UnitY * (1.85f * s), new(1.28f * s, 1.05f * s, 2.1f * s), Canvas), yaw);
            world.Draw(id++, new Box(pos + fwd * (1.35f * s) + Vector3.UnitY * (1.4f * s), new(0.32f * s, 0.38f * s, 0.32f * s), Lantern) { Shines = true }, yaw);
        }
        else if (party.Id == PatrolId)
        {
            DrawMiniFigure(world, ref id, pos, yaw, s, Azure, Steel);
            DrawMiniFigure(world, ref id, pos - fwd * (1.1f * s) - right * (0.75f * s), yaw, s * 0.9f, Azure, Steel);
            DrawMiniFigure(world, ref id, pos - fwd * (1.1f * s) + right * (0.75f * s), yaw, s * 0.9f, Azure, Steel);
        }
        else
        {
            DrawMiniFigure(world, ref id, pos, yaw, s, RaiderIron, Crimson);
            DrawMiniFigure(world, ref id, pos - fwd * (1.0f * s) - right * (0.9f * s), yaw, s * 0.92f, RaiderIron, Leather);
            DrawMiniFigure(world, ref id, pos - fwd * (1.0f * s) + right * (0.9f * s), yaw, s * 0.92f, RaiderIron, Leather);
        }

        // Tall fluttering heraldic banner standard.
        float poleH = 5.0f * s;
        world.Draw(id++, new Box(pos + Vector3.UnitY * (poleH * 0.5f), new(0.18f * s, poleH, 0.18f * s), WoodDark), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (poleH - 0.85f * s + bob) - fwd * (1.05f * s), new(0.20f * s, 1.5f * s, 2.2f * s), banner), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (poleH + 0.3f * s), new(0.45f * s, 0.45f * s, 0.45f * s), accent), yaw);
    }

    private static void DrawMiniFigure(BoxWorld world, ref ulong id, Vector3 pos, float yaw, float s, Color tunic, Color trim)
    {
        world.Draw(id++, new Box(pos + Vector3.UnitY * (0.6f * s), new(0.45f * s, 1.2f * s, 0.35f * s), tunic), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (1.42f * s), new(0.38f * s, 0.42f * s, 0.38f * s), trim), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (1.85f * s), new(0.30f * s, 0.30f * s, 0.30f * s), Skin), yaw);
    }

    private static void DrawOnFootParty(BoxWorld world, ref ulong id, IslandParty party, Vector3 pos, float yaw)
    {
        Vector3 fwd = Facing.Forward(yaw);
        Vector3 right = new(-fwd.Z, 0, fwd.X);
        if (party.Id == CaravanId)
        {
            world.Draw(id++, new Box(pos + Vector3.UnitY * 0.9f, new(1.6f, 0.7f, 3.2f), WoodWarm), yaw);
            world.Draw(id++, new Box(pos + Vector3.UnitY * 1.95f, new(1.7f, 1.4f, 3.0f), Canvas), yaw);
            foreach (float sx in (float[])[-0.95f, 0.95f])
                foreach (float sz in (float[])[-1.0f, 1.0f])
                    world.Draw(id++, new Box(pos + right * sx + fwd * sz + Vector3.UnitY * 0.45f, new(0.22f, 0.9f, 0.9f), WoodDark), yaw);
            world.Draw(id++, new Box(pos + fwd * 1.72f + Vector3.UnitY * 1.45f, new(0.24f, 0.32f, 0.24f), Lantern) { Shines = true }, yaw);
            DrawPerson(world, ref id, pos + fwd * 2.6f, yaw, Leather, Brass);
            DrawPerson(world, ref id, pos - right * 1.8f, yaw, Azure, Steel);
            DrawPerson(world, ref id, pos + right * 1.8f, yaw, Azure, Steel);
            return;
        }
        Color coat = party.Id == PatrolId ? Azure : RaiderIron;
        Color trim = party.Id == PatrolId ? Brass : Crimson;
        DrawPerson(world, ref id, pos, yaw, coat, trim);
        DrawPerson(world, ref id, pos - fwd * 2.2f - right * 1.5f, yaw, coat, Steel);
        DrawPerson(world, ref id, pos - fwd * 2.2f + right * 1.5f, yaw, coat, Steel);
    }

    private static void DrawPerson(BoxWorld world, ref ulong id, Vector3 feet, float yaw, Color coat, Color trim)
    {
        Vector3 fwd = Facing.Forward(yaw);
        Vector3 right = new(-fwd.Z, 0, fwd.X);
        world.Draw(id++, new Box(feet + Vector3.UnitY * 0.42f, new(0.36f, 0.84f, 0.24f), Leather), yaw);
        world.Draw(id++, new Box(feet + Vector3.UnitY * 1.12f, new(0.48f, 0.62f, 0.30f), coat), yaw);
        world.Draw(id++, new Box(feet + Vector3.UnitY * 1.58f, new(0.26f, 0.28f, 0.26f), Skin), yaw);
        world.Draw(id++, new Box(feet + Vector3.UnitY * 1.74f, new(0.30f, 0.12f, 0.30f), trim), yaw);
        world.Draw(id++, new Box(feet + right * 0.34f + fwd * 0.28f + Vector3.UnitY * 1.12f, new(0.06f, 0.78f, 0.08f), Steel), yaw);
    }

    private static void DrawLiveRaider(BoxWorld world, ref ulong id, LiveRaider raider)
    {
        Color flash = raider.HitFlash > 0 ? Color.FromSrgb(1f, 0.55f, 0.45f) : (raider.Index == 0 ? Crimson : RaiderIron);
        Vector3 fwd = Facing.Forward(raider.Yaw);
        Vector3 right = new(-fwd.Z, 0, fwd.X);
        if (!raider.Alive)
        {
            // Ragdoll-like collapsed silhouette laid flat along ground.
            float pitch = MathF.Min(1f, raider.FallProgress) * (MathF.PI * 0.48f);
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -raider.Yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
            Vector3 down = raider.Feet + Vector3.UnitY * (0.18f + (1f - raider.FallProgress) * 0.6f);
            world.Draw(id++, new Box(down, new(0.48f, 1.35f, 0.28f), flash), turn);
            world.Draw(id++, new Box(down + Vector3.Transform(Vector3.UnitY * 0.85f, turn), new(0.26f, 0.28f, 0.26f), Skin), turn);
            return;
        }
        // Armored torso, shoulder pauldrons, cloak, iron helm & crest.
        world.Draw(id++, new Box(raider.Feet + Vector3.UnitY * 0.42f, new(0.36f, 0.84f, 0.24f), Leather), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet + Vector3.UnitY * 1.12f, new(0.50f, 0.64f, 0.30f), flash), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet - fwd * 0.18f + Vector3.UnitY * 0.96f, new(0.48f, 0.88f, 0.08f), raider.Index == 0 ? Crimson : WoodDark), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet - right * 0.30f + Vector3.UnitY * 1.34f, new(0.20f, 0.16f, 0.28f), RaiderIron), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet + right * 0.30f + Vector3.UnitY * 1.34f, new(0.20f, 0.16f, 0.28f), RaiderIron), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet + Vector3.UnitY * 1.58f, new(0.26f, 0.28f, 0.26f), Skin), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet + Vector3.UnitY * 1.72f, new(0.30f, 0.15f, 0.30f), RaiderIron), raider.Yaw);
        if (raider.Index == 0)
            world.Draw(id++, new Box(raider.Feet + Vector3.UnitY * 1.88f, new(0.08f, 0.18f, 0.28f), Crimson), raider.Yaw);
        // Raised saber in right hand + bossed buckler on left arm.
        world.Draw(id++, new Box(raider.Feet + right * 0.36f + fwd * 0.42f + Vector3.UnitY * 1.18f, new(0.06f, 0.92f, 0.09f), Steel), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet - right * 0.36f + fwd * 0.24f + Vector3.UnitY * 1.08f, new(0.10f, 0.48f, 0.48f), WoodDark), raider.Yaw);
        world.Draw(id++, new Box(raider.Feet - right * 0.42f + fwd * 0.24f + Vector3.UnitY * 1.08f, new(0.06f, 0.14f, 0.14f), Brass), raider.Yaw);
    }

    internal IReadOnlyList<IslandPartySave> Save() => [.. parties.Select(p => p.Save())];

    internal void Restore(IReadOnlyList<IslandPartySave>? saved)
    {
        if (saved is null) return;
        foreach (IslandPartySave s in saved)
            Find(s.Id)?.Restore(s);
    }
}
