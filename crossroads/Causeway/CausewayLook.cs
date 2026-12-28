using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Causeway;

/// <summary>What there is to see of the fight, drawn from what is written down of it and the time, and from nothing else.</summary>
internal static class CausewayLook
{
    /// <summary>How high a shot goes, in metres, and for how long the gun flashes, in seconds.</summary>
    private const float High = 45;
    private const double Flashes = .5;

    /// <summary>How high the gunner holds his rammer, in metres: where the fists of his raised arms are.</summary>
    internal const float RammerHigh = 2.1f;

    private static readonly Color Bright = new(1, .85f, .45f, 1), Flame = new(.95f, .45f, .12f, 1), Char = new(.08f, .07f, .07f, 1), Paper = new(.92f, .90f, .82f, 1);

    /// <summary>Where a shot is at a moment: over the straight line from the gun to where it comes down.</summary>
    internal static Vector3 Where(Shell shot, double now)
    {
        float part = (float)Math.Clamp((now - shot.Left) / (shot.Lands - shot.Left), 0, 1);
        return Vector3.Lerp(CausewayMap.Muzzle, CausewayMap.AimedAt(shot.Target), part) + Vector3.UnitY * (4 * High * part * (1 - part));
    }

    internal static void Draw(WagonGame game, Action<Box, float> draw)
    {
        FightSave fight = game.Fight!.Now;
        double now = game.Clock.Now;
        if (fight.HasGun) draw(fight.Broken ? CausewayMap.BarrelDown : CausewayMap.Barrel, fight.Broken ? .5f : 0);
        foreach (Shell shot in fight.InTheAir)
        {
            draw(new Box(Where(shot, now), new(.5f, .5f, .5f), Bright), 0);
            if (now - shot.Left < Flashes) draw(new Box(CausewayMap.Muzzle, new(1.2f, .8f, .8f), Bright), 0);
        }
        // Once hit, the middle of the parapet is gone for good.
        if (!fight.Hit.Contains(CausewayMap.Gatehouse)) draw(CausewayMap.Parapet, 0);
        foreach (Box end in CausewayMap.ParapetEnds) draw(end, 0);
        draw(fight.CheckpointOpens is null ? CausewayMap.BarUp : CausewayMap.Bar, 0);
        if (fight.OnTheBoard is not null) draw(CausewayMap.Paper(Paper), 0);
        if (game.Note is ClerksNote note)
        {
            NoteMap.Draw(note.Swung(now), note.Cut, draw);
            if (note.Order is not null) draw(NoteMap.Order, 0);
        }
        Box bin = WagonMap.Bin;
        if (fight.Hit.Contains(WagonMap.Store)) draw(new Box(bin.Centre - Vector3.UnitY * .2f, bin.Size + new Vector3(.04f, -.35f, .04f), Char), 0);
        if (fight.Fire is not null)
            for (int i = 0; i < 6; i++)
            {
                float leaps = .5f + .35f * MathF.Sin((float)(now % 60) * 7 + i * 2.1f);
                draw(new Box(bin.Centre + new Vector3((i % 2 - .5f) * .9f, bin.Size.Y / 2 + leaps / 2, (i / 2 - 1) * .7f), new(.35f, leaps, .35f), Flame), 0);
            }
        // He holds his rammer up for as long as it takes to fall.
        if (fight.BlowFalls is not null && game.Roster.PresenceOf(game.Of(SmallFight.Gunner)) != Presence.Away)
        {
            Standing he = game.Roster.StandingOf(game.Of(SmallFight.Gunner));
            draw(new Box(he.Feet + Vector3.UnitY * RammerHigh, new(1.8f, .12f, .12f), WagonMap.Pale), he.Yaw);
        }
    }
}
