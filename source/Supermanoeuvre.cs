using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Post-stall dodge of the PW-Mk1 (0.24.0). When a missile is close: the aircraft flies on with its momentum while the
/// airframe swings round, nose pulled up like a thrust-vectoring fighter, to a random direction across the missile's path (any way
/// round the full circle, up to 45 degrees towards or away from the missile, never into the ground). Then 80 percent of the
/// momentum goes into that direction, 20 percent stays in the old one and dies down, and the engines push the new way. After it a rest, so that many missiles one
/// after the other still get through.
/// </summary>
internal sealed class Supermanoeuvre
{
    const float M = BossWeapons.M;

    // ---- balance ----
    internal static float Near = 1.1f;          // seconds to impact at which it begins
    internal static float Rest = 1;             // seconds after one before the next can begin
    internal static float Heading = 15;         // degrees: a missile whose path (seen from the aircraft) points further past it than this is left alone
    internal static float Least = 50;           // degrees: no smaller turns, they save nothing and look like a twitch (0.28.0)
    internal static float Kept = .8f;           // share of the momentum that goes the new way
    internal static float Lean = 45;            // degrees off square to the missile
    internal static float Boost = 180;          // m/s each second: the engines push the new way (0 to 1728 kn in 10 s is the aircraft's own figure)
    // ---- movement ----
    internal static float Swing = 330;          // degrees per second, on average (0.30.0)
    const float Shortest = .25f, Longest = .55f, Back = .5f;       // seconds: the swing, and until it steers with full force again
    const float Push = .15f, Run = .4f;         // seconds: momentum changes over; flies on the new way before it steers again
    const float Clearance = 150 * M;

    internal static int Begun;                  // for tests

    static readonly ConditionalWeakTable<Aircraft, Supermanoeuvre> all = new();

    bool active;
    float age, rest, gained, calm = Back;                            // counted in physics steps: the mission clock moves only once a frame
    double seen, missed = -1;                   // missed: it does not react to shells and slugs until then
    float turn, swing, roll;                    // degrees, seconds, degrees
    Vector3 nose, axis, goal, before;           // first heading, axis of the swing, new direction, momentum at the start (units/s)
    internal Vector3 Momentum;
    Quaternion facing;                          // at the last step
    Vector3 spinAxis;                           // how the aircraft was turning when the dodge began; that swing runs out during it instead of stopping dead
    float spin;                                 // degrees per second

    internal static Supermanoeuvre Now(ObjectBase u) => u is Aircraft a && all.TryGetValue(a, out var s) && s.active ? s : null;

    /// <summary>One physics step. True: the aircraft was moved here, the game's own step is left out.</summary>
    internal static bool Step(FixedWingFlightPhysics body)
    {
        var ac = body._aircraft;
        float dt = GameTime.fixedDeltaTime;
        if (ac == null || dt <= 0) return false;
        var s = all.GetValue(ac, _ => new Supermanoeuvre());
        double now = GameTime.missionElapsedTime;
        if (now < s.seen) { s.active = false; s.rest = 0; s.missed = -1; }                             // another mission or save
        s.seen = now;
        s.rest = Mathf.Max(0, s.rest - dt);
        s.calm = Mathf.Min(Back, s.calm + dt);
        if (!s.active)
        {
            (body.transform.rotation * Quaternion.Inverse(s.facing)).ToAngleAxis(out s.spin, out s.spinAxis);
            if (s.spin > 180) s.spin -= 360;
            s.spin = Mathf.Abs(s.spin) < 30 ? Mathf.Clamp(s.spin / dt, -300, 300) : 0;      // more in one step is no turn, it was set down there
            s.facing = body.transform.rotation;
        }
        if (!s.active)
        {
            // the AI's long rest is for missiles; a shell or a slug may break it after 1.5 s, or the missiles would take every turn (seen in a duel: 13 to 2)
            bool resting = s.rest > 0;
            if (resting && !(s.rest < 4 * Rest - 1.5f && Brain.Crewed(ac)) || !ac._isInFlight || ac.IsDestroyed || ac.isLanding || body.Velocity < 60) return false;
            var threat = resting ? null : Closest(ac);
            if (threat != null) s.Begin(body, (threat.transform.position - body.transform.position).normalized, $"{threat.getUIDAndName()} at {Vector3.Distance(threat.transform.position, body.transform.position) / M:0} m");
            else if (Brain.Crewed(ac) && now >= s.missed && Shot(ac, out var from, out var what))
            {
                if (Random.value > Sees) { s.missed = now + 1.5; return false; }        // this one it does not see coming
                s.Begin(body, from, what);
            }
            else return false;
        }
        s.age += dt;
        s.Move(body, dt);
        return true;
    }

    /// <summary>The hostile missile on its way to this aircraft that will be here first, if that is soon.</summary>
    static WeaponBase Closest(Aircraft ac)
    {
        WeaponBase first = null;
        float soonest = Near;
        Vector3 here = ac.transform.position, own = ac.UnityVelocityVector;
        foreach (var side in new[] { Globals._enemyTaskforce, Globals._playerTaskforce, Globals._neutralTaskforce })
        {
            if (side == null || side == ac._taskforce) continue;
            foreach (var u in side._taskforceWeapons)
            {
                if (u is not Missile m || !m || m.IsDestroyed || m._externalDestructionNotified || !m.isLaunched()) continue;
                Vector3 way = here - m.transform.position;
                float far = way.magnitude;
                if (far > 6000 * M || far < 1e-4f) continue;
                float closing = Vector3.Dot(m.UnityVelocityVector - own, way / far);
                if (closing <= 0 || far / closing >= soonest || Vector3.Angle(m.UnityVelocityVector - own, way) > Heading || m._targetLost) continue;
                if (m.CurrentIntendedTargetObject != ac && m._seeker?._strongestSensorEcho?._objectBase != ac) continue;
                soonest = far / closing;
                first = m;
            }
        }
        return first;
    }

    const float Shell = 90;                     // metres: a shell that will pass nearer than this is one to dodge
    internal static float Sees = .6f;           // it tries to get out of the way of so many of them, not of all
    const float Small = 2;                      // Power: weaker shells, below about 76 mm, are not worth it
    static readonly AccessTools.FieldRef<Projectile, Vector3> path = AccessTools.FieldRefAccess<Projectile, Vector3>("_pathVelocity"), place = AccessTools.FieldRefAccess<Projectile, Vector3>("_currentPos");

    /// <summary>A shell or a rail slug that will be here within Near seconds (0.48.0): the AI pilot only.</summary>
    static bool Shot(Aircraft ac, out Vector3 from, out string what)
    {
        Vector3 here = ac.transform.position, own = ac.UnityVelocityVector, best = default;
        float soonest = Near;
        string name = null;
        void Look(Vector3 at, Vector3 way, float radius, string kind)
        {
            Vector3 to = here - at, rate = own - way;               // how the way between the two changes
            float speed = rate.sqrMagnitude;
            if (speed < 1e-6f) return;
            float time = -Vector3.Dot(to, rate) / speed;
            if (time <= 0 || time >= soonest || (to + rate * time).sqrMagnitude > radius * radius) return;
            soonest = time;
            best = rate.normalized;                                 // seen from the aircraft it comes from there
            name = kind;
        }
        foreach (var p in Singleton<ProjectileManager>.Instance._activeProjectiles)
        {
            if (p?._pp == null || p._taskforce == null || p._taskforce == ac._taskforce || p._launchPlatform == ac || p._pp._warheadPower < Small) continue;
            Vector3 at = place(p);
            if ((at - here).sqrMagnitude < 12000 * M * (12000 * M)) Look(at, path(p), Shell * M, "a shell");
        }
        foreach (var (at, way, radius) in Pulse.Incoming(ac)) Look(at, way, radius * 1.3f, "a rail slug");
        // the zone round a slug's path burns on for some seconds: not into it
        Vector3 there = here + own * Near;
        foreach (var (a, b, radius) in Pulse.Burning(ac))
        {
            Vector3 near = Closest(a, b, here), next = Closest(a, b, there);
            float now = (near - here).magnitude, then = (next - there).magnitude;
            if (now <= radius || then >= radius * 1.1f && Vector3.Dot(near - here, next - there) > 0) continue;       // in it already, or not into it and not through it
            float time = Near * Mathf.Clamp01((now - radius) / Mathf.Max(1e-4f, now + (Vector3.Dot(near - here, next - there) > 0 ? -then : then)));
            if (time >= soonest) continue;
            soonest = time;
            best = (near - here).normalized;
            name = "the burning path of a slug";
        }
        from = best;
        what = name == null ? null : $"{name}, {soonest:0.0} s away";
        return name != null;
    }

    static Vector3 Closest(Vector3 a, Vector3 b, Vector3 to)
    {
        Vector3 way = b - a;
        return a + way * Mathf.Clamp01(Vector3.Dot(to - a, way) / Mathf.Max(1e-9f, way.sqrMagnitude));
    }

    void Begin(FixedWingFlightPhysics body, Vector3 from, string what)
    {
        var t = body.transform;
        active = true;
        age = gained = 0;
        Begun++;
        nose = t.forward;
        Momentum = before = nose * (body.Velocity * M);
        goal = Choose(t.position, from);

        turn = Vector3.Angle(nose, goal);
        axis = Vector3.Cross(nose, goal);
        axis = axis.sqrMagnitude > 1e-6f ? axis.normalized : -t.right;
        swing = Mathf.Clamp(turn / Swing, Shortest, Longest);
        roll = Vector3.SignedAngle(Vector3.Cross(axis, nose), t.up, nose);              // it rolls so that the nose is always pulled up, never pushed
        Entry.Log?.LogInfo($"PW-Mk1 {body._aircraft.name} supermanoeuvre: {turn:0} degrees in {swing:0.0} s, {what}");
    }

    /// <summary>A random direction square to the missile, give or take Lean, that stays clear of the ground.</summary>
    Vector3 Choose(Vector3 here, Vector3 missile)
    {
        Vector3 a = Vector3.Cross(missile, Mathf.Abs(missile.y) < .95f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(missile, a);
        float speed = before.magnitude, margin = Mathf.Min(Clearance, .7f * (here.y - Needles.Surface(here))), most = float.MinValue;
        Vector3 best = Vector3.up;
        for (int i = 0; i < 40; i++)
        {
            float round = Random.value * 2 * Mathf.PI, lean = Random.Range(-Lean, Lean) * Mathf.Deg2Rad;
            Vector3 way = (a * Mathf.Cos(round) + b * Mathf.Sin(round)) * Mathf.Cos(lean) + missile * Mathf.Sin(lean);
            float angle = Vector3.Angle(nose, way), time = Mathf.Clamp(angle / Swing, Shortest, Longest), clear = float.MaxValue;
            if (angle < Least && i < 30) continue;
            Vector3 turned = here + before * (time + Push * .5f);
            for (float far = 0; far <= Run + 1; far += .3f)                             // + 1: until it has pulled out of a dive again
            {
                Vector3 at = turned + (way * Kept + before / speed * ((1 - Kept) * .5f)) * (speed * far);
                clear = Mathf.Min(clear, at.y - Needles.Surface(at));
                if (at.y > Globals._maxObjectAltitude - 10) clear = Mathf.Min(clear, -1);
            }
            if (clear >= margin) return way;
            if (clear > most) { most = clear; best = way; }
        }
        return best;
    }

    void Move(FixedWingFlightPhysics body, float dt)
    {
        var t = body.transform;
        float s = Mathf.Clamp01(age / swing), since = age - swing;
        float at = turn * Soft(s);                      // the nose starts and stops softly
        Vector3 to = Quaternion.AngleAxis(at, axis) * nose;
        t.rotation = Quaternion.AngleAxis(roll * (1 - Soft(s)), to) * Quaternion.LookRotation(to, Vector3.Cross(axis, to));
        if (spin != 0) t.rotation = Quaternion.AngleAxis(spin * age * Mathf.Exp(-age / .12f), spinAxis) * t.rotation;
        facing = t.rotation;

        if (since > 0)
        {
            if (Momentum.magnitude < body.CommandVelocity * M) gained += Boost * M * dt;       // never beyond the speed that is ordered
            Vector3 after = goal * (Kept * before.magnitude + gained) + before * ((1 - Kept) * Mathf.Exp(-2 * since));
            Momentum = Vector3.Lerp(before, after, Mathf.SmoothStep(0, 1, since / Push));
        }
        Vector3 place = t.position + Momentum * dt;
        place.y = Mathf.Max(place.y, Needles.Surface(place) + 15 * M);
        t.position = place;
        body.Velocity = Momentum.magnitude / M;
        body.LastVelocityVector = Momentum / M;
        body._aircraft._velocityVecInUnity = Momentum;
        if (since < Run) return;
        active = false;
        rest = Brain.Crewed(body._aircraft) ? 4 * Rest : Rest;         // the AI pilot does it a quarter as often (0.48.0)
        calm = 0;
    }

    static float Soft(float x) => x * x * x * (x * (x * 6 - 15) + 10);

    /// <summary>0 when a dodge has just ended, 1 when the aircraft steers with full force again: it comes back to its course in a curve, not with a jerk.</summary>
    internal static float Calm(Aircraft a) => all.TryGetValue(a, out var s) ? Mathf.SmoothStep(0, 1, s.calm / Back) : 1;
}

[HarmonyPatch(typeof(FixedWingFlightPhysics), nameof(FixedWingFlightPhysics.OnFixedUpdate))]
internal static class SupermanoeuvrePatch
{
    static bool failed;
    static bool Prefix(FixedWingFlightPhysics __instance)
    {
        if (failed || !Entry.IsPw(__instance._aircraftParameters)) return true;
        try { return !Supermanoeuvre.Step(__instance); }
        catch (System.Exception e) { failed = true; Entry.Log?.LogError("supermanoeuvre off: " + e); return true; }
    }
}

// Every frame the game sets an aircraft's movement to be along its nose. During the swing it is not: missiles, guns and sensors get the real one.
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.OnUpdateEveryFrame))]
internal static class MomentumPatch
{
    static void Postfix(Aircraft __instance)
    {
        var s = Supermanoeuvre.Now(__instance);
        if (s != null) __instance._velocityVecInUnity = s.Momentum;
    }
}
