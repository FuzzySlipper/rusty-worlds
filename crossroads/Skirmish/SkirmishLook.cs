using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using Blow = Crossroads.Ring.Blow;

namespace Crossroads.Skirmish;

/// <summary>
/// Draws the battle. A person is drawn as their fight has them, and a number where they stand, with blows that are only for show, since nobody has decided any. Both have the same
/// body, so that nobody sees where the border runs. Nothing goes back from here into the battle.
/// </summary>
internal sealed class SkirmishLook(Skirmish battle, BoxWorld world, Bodies bodies)
{
    private const ulong FirstBody = 100_000;
    private static readonly Color Blue = new(.16f, .28f, .62f, 1), Red = new(.66f, .16f, .13f, 1), Steel = new(.72f, .74f, .78f, 1), Wood = new(.3f, .2f, .12f, 1), Person = new(1, .85f, .2f, 1), Number = new(.55f, .55f, .55f, 1);
    private static readonly string[] blows = [Words.Of(Blow.Above).Name, Words.Of(Blow.FromRight).Name, Words.Of(Blow.Thrust).Name];

    // Where a number is seen. It is said once a round, and they walk there.
    private readonly Vector2?[] seen = new Vector2?[battle.All.Count];
    private double last;

    /// <summary>Whether everybody has a mark over their head that says whether they are a person or a number.</summary>
    internal bool Marks { get; set; }

    internal void Draw(Vector3 seenFrom)
    {
        double now = battle.Clock.Now;
        float passed = (float)Math.Max(0, now - last);
        last = now;
        bodies.SeenFrom = seenFrom;
        ulong id = 1;
        foreach (One one in battle.All)
        {
            bool blue = one.Of.Side == "blue";
            string who = blue ? "enemy-sword" : "enemy-axe";
            Color coat = blue ? Blue : Red;
            Vector2 at = battle.FeetOf(one);
            if (one.Lies is not null)
            {
                Vector3 lies = new(at.X, 0, at.Y);
                if (!bodies.Show(FirstBody + (ulong)one.Index, who, Move.Lie, lies, one.Yaw + MathF.PI, now)) world.Draw(id++, new Box(lies + Vector3.UnitY * .15f, new(.45f, .3f, 1.75f), coat), one.Yaw);
                else world.Draw(id++, new Box(lies + Vector3.UnitY * .17f, new(.44f, .24f, .5f), coat), one.Yaw);
                seen[one.Index] = null;
                continue;
            }
            bool runs = one.Fled is not null, wavers = one.Heart.Is == Heart.Wavering;
            (Fighting does, WeaponArm arm, float yaw, bool walks) = one.IsNear ? Of(battle.People.Of(one)) : Counted(one, at, passed, now);
            walks |= runs && does.Move == Move.Ready && Vector2.Distance(at, seen[one.Index] ?? at) > .001f;
            // Whoever has just become a person or a number is where they were seen last, and walks on from there.
            Vector2 shown = one.IsNear ? at : seen[one.Index]!.Value;
            if (one.IsNear) seen[one.Index] = at;
            Vector3 feet = new(shown.X, 0, shown.Y);
            does = does with { Right = new(arm.Hand, arm.Blade) };
            Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);
            Vector3 InTheField(Vector3 of) => feet + Vector3.Transform(new(of.X, of.Y, -of.Z), turned);
            // Whoever runs looks back now and then, and whoever wavers shies away between two blows.
            if (wavers && does.Move == Move.Ready) does = does with { Move = Move.Shies };
            Move goes = !runs ? Move.Walk : (now + one.Index * .7) % 2.4 > 1.7 ? Move.RunsLooking : Move.Run;
            bool body = walks ? bodies.Show(FirstBody + (ulong)one.Index, who, goes, feet, yaw, now) : bodies.Show(FirstBody + (ulong)one.Index, who, does, feet, yaw, now);
            if (!body) world.Draw(id++, new Box(feet + Vector3.UnitY * .87f, new(.45f, 1.75f, .45f), coat), yaw);
            else world.Draw(id++, new Box(feet + Vector3.UnitY * 1.18f, new(.46f, .3f, .32f), coat), yaw);
            if (!walks) id = Sword(id, InTheField(arm.Hand), InTheField(arm.Hand + arm.Blade));
            if (Marks) world.Draw(id++, new Box(feet + Vector3.UnitY * 2.05f, new(.12f, .12f, .12f), one.IsNear ? Person : Number) { Shines = true }, yaw);
        }
        if (battle.People.YouAreUp) Yours(id);
    }

    private ulong Sword(ulong id, Vector3 hand, Vector3 tip)
    {
        Vector3 way = tip - hand;
        world.Draw(id++, new Box((hand + tip) / 2, new(.035f, .06f, way.Length()), Steel), RingLook.Along(way with { Z = -way.Z }));
        return id;
    }

    /// <summary>Your own sword, as it is seen from your eyes: X to the right, Y up and Z behind you.</summary>
    private void Yours(ulong id)
    {
        Doing doing = battle.People.YourDoing;
        YourValues own = battle.People.Yours;
        float back = doing.Is is DoingIs.Warning or DoingIs.Committed ? Swing.Eased((float)doing.Into / own.Warning) : 0, guard = doing.Guard!.Height;
        // From the drawn arm across to the left, and back to its place while they recover.
        float runs = doing.Is == DoingIs.Strike ? Swing.Eased(doing.IntoStrike) : doing.Is == DoingIs.Recovery ? 1 - Swing.Eased(doing.Over) : 0;
        Vector3 hand = new(.26f + .14f * back - .4f * runs - .22f * guard, -.3f + .18f * back + .1f * guard, -.5f);
        Vector3 blade = Vector3.Normalize(new(-.1f + .5f * back - .9f * runs - .7f * guard, .8f + .3f * back - .6f * runs, -.6f + .4f * back - .3f * runs + .3f * guard));
        Quaternion turn = RingLook.Along(new(blade.X, blade.Y, -blade.Z));
        world.Draw(id++, new Box(hand + blade * .02f, new(.045f, .045f, .2f), Wood), turn, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(hand + blade * .12f, new(.18f, .035f, .035f), Wood), turn, RenderLayer.Viewmodel);
        world.Draw(id, new Box(hand + blade * .5f, new(.05f, .014f, .74f), Steel), turn, RenderLayer.Viewmodel);
    }

    /// <summary>How a person is, from what they are at.</summary>
    private (Fighting, WeaponArm, float Yaw, bool Walks) Of((Standing Stands, Doing Doing, double Health) person)
    {
        Doing doing = person.Doing;
        FoeValues sword = battle.People.Sword;
        WeaponArm rest = sword.Kind.Form.AtRest;
        float yaw = person.Stands.Yaw, into = (float)doing.Into;
        if (doing.Attack is Attack attack && Named(attack.Name) is Blow blow)
        {
            Move move = Of(blow);
            switch (doing.Is)
            {
                case DoingIs.Warning or DoingIs.Committed:
                    float drawn = Math.Clamp(into / sword.Warning, 0, 1);
                    return (new(move, Fighting.Part(0, drawn)), Swing.Between(rest, sword.Kind.Form.Back(blow), Swing.Eased(drawn)), yaw, false);
                case DoingIs.Strike:
                    return (new(move, Fighting.Part(1, doing.IntoStrike)), sword.Kind.Form.Struck(blow, doing.IntoStrike), yaw, false);
                case DoingIs.Recovery:
                    return (new(move, Fighting.Part(2, doing.Over)), sword.Kind.Form.Runs(blow, doing.Over), yaw, false);
            }
        }
        float up = doing.Guard!.Height;
        bool walks = doing.Rest == Stance.Walking && up <= 0;
        return doing.Is is DoingIs.Flinch ? (new(Move.Flinch, doing.Over), rest, yaw, false) : (new(up > 0 ? Move.Guards : Move.Ready), up > 0 ? Swing.Between(rest, Form.OnGuard, up) : rest, yaw, walks && person.Stands.Fate == Fate.Alive && IsFar(person.Stands));
    }

    // Whoever is at somebody keeps their sword up between two steps, and only who has a way to go walks.
    private bool IsFar(in Standing own)
    {
        foreach (One other in battle.All) if (other.Stands && Vector2.DistanceSquared(battle.FeetOf(other), new(own.Feet.X, own.Feet.Z)) is > .01f and < 12) return false;
        return true;
    }

    /// <summary>How a number is seen: they walk to where the last round has them, and whoever is at somebody strikes and guards about as often as a person does.</summary>
    private (Fighting, WeaponArm, float Yaw, bool Walks) Counted(One one, Vector2 at, float passed, double now)
    {
        Vector2 was = seen[one.Index] ?? at, way = at - was;
        float far = way.Length(), goes = MathF.Max(battle.People.Pace * 1.2f, far / 1.2f) * passed;
        bool marches = one.Of.March is not null;
        seen[one.Index] = marches || far <= goes ? at : was + way / far * goes;
        WeaponArm rest = battle.People.Sword.Kind.Form.AtRest;
        if (marches || far > goes + .02f) return (new(Move.Ready), rest, one.Yaw, true);
        if (one.At < 0) return (new(Move.Ready), rest, one.Yaw, false);
        // Everybody has a beat of their own.
        const double beat = 3.4, blows = 1.5;
        double into = (now + one.Index * 1.37) % beat;
        if (into > blows) return (new(Move.Ready), rest, one.Yaw, false);
        Blow blow = Named(SkirmishLook.blows[(int)((now + one.Index * 1.37) / beat + one.Index) % SkirmishLook.blows.Length])!.Value;
        FoeValues sword = battle.People.Sword;
        float drawn = (float)into / sword.Warning, strikes = (float)(into - sword.CommitsAt - .4f) / sword.Strike, runs = (float)(into - sword.CommitsAt - .4f - sword.Strike) / sword.Recovery;
        return strikes <= 0 ? (new(Of(blow), Fighting.Part(0, Math.Min(1, drawn))), Swing.Between(rest, sword.Kind.Form.Back(blow), Swing.Eased(drawn)), one.Yaw, false)
            : strikes < 1 ? (new(Of(blow), Fighting.Part(1, strikes)), sword.Kind.Form.Struck(blow, strikes), one.Yaw, false)
            : (new(Of(blow), Fighting.Part(2, Math.Min(1, runs))), sword.Kind.Form.Runs(blow, Math.Min(1, runs)), one.Yaw, false);
    }

    private static Blow? Named(string name) => name == blows[0] ? Blow.Above : name == blows[1] ? Blow.FromRight : name == blows[2] ? Blow.Thrust : null;
    private static Move Of(Blow blow) => blow switch { Blow.Above => Move.Above, Blow.FromRight => Move.FromRight, _ => Move.Thrust };
}
