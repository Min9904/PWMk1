using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Why the BML-Us kept missing (0.29.0), and what is done about it. The 82 of a salvo are dealt out before the first one hits: with few enemies in the cone most of them flew
/// at something that was already gone. A missile whose target is gone, or that has flown past it, now takes the enemy that has the fewest BML-Us after it and that it can still turn to.
/// One that was meant for a ship, an aircraft or a land target takes another of those as long as it can reach one, and not a missile in the air (0.48.0).
/// The game's scatter around the aim point is left out, and against aircraft and missiles it hits with at least Odds (the game: 5 % against anything at 2900 kn and more).
/// </summary>
internal static class NeedleHoming
{
    const float M = BossWeapons.M;
    internal static float Odds = .7f;
    internal static float Reach = 30000;                // metres: how far off a new target may be
    internal static int Changes;                        // for tests

    sealed class State { public double Look; public ObjectBase Target; public float Best; }
    static readonly ConditionalWeakTable<Missile, State> all = new();
    static readonly Dictionary<ObjectBase, int> load = new();
    static double counted = -1;
    static int flying, onTargets;                       // BML-Us of this side in the air, and how many of them go for something that is no weapon

    internal static bool Is(WeaponBase w) => w?._ap?._ammunitionFileName == SwarmSpreadPatch.SwarmAmmo;

    /// <summary>Metres: the turning circle at its speed.</summary>
    internal static float Round(Missile m)
    {
        float speed = Mathf.Max(200, m._velocityInKnots) * .514444f;
        return speed / Mathf.Min(m._ap._maxTurnRateDegrees * Mathf.Deg2Rad, m._ap._maxTurnG * 9.8f / speed);
    }

    internal static void Step(Missile m)
    {
        if (m.IsDestroyed || m._externalDestructionNotified || !m.isLaunched()) return;
        double now = GameTime.missionElapsedTime;
        var s = all.GetOrCreateValue(m);                // used again for later launches: everything in it is checked against the present
        if (now < s.Look && s.Look - now < 1 || now - m._launchTime < 1) return;
        s.Look = now + .1 + .05 * Random.value;
        var t = m.CurrentIntendedTargetObject;
        if (!ReferenceEquals(t, s.Target)) { s.Target = t; s.Best = float.MaxValue; }
        if (PwTargets.Live(t))
        {
            Vector3 way = t.transform.position - m.transform.position;
            float far = way.magnitude / M;
            s.Best = Mathf.Min(s.Best, far);
            bool past = far > s.Best + 400 && Vector3.Angle(m.transform.forward, way) > 80 && s.Best < 4 * Round(m);
            if (!past && !m._targetLost) return;
        }
        if (Next(m, s.Target is not WeaponBase) is not { } next) return;
        Take(m, next);
        s.Target = next;
        s.Best = float.MaxValue;
    }

    static ObjectBase Next(Missile m, bool wasOnTarget)
    {
        double now = GameTime.missionElapsedTime;
        if (now != counted)
        {
            counted = now;
            load.Clear();
            flying = onTargets = 0;
            foreach (var w in m._taskforce._taskforceWeapons)
                if (w is Missile { IsDestroyed: false } o && Is(o) && o.isLaunched() && o.CurrentIntendedTargetObject is { } u && u)
                {
                    load[u] = load.TryGetValue(u, out int n) ? n + 1 : 1;
                    flying++;
                    if (u is not WeaponBase && PwTargets.Live(u)) onTargets++;
                }
        }
        bool targetsFirst = wasOnTarget || onTargets < flying * SwarmSpreadPatch.Least;
        ObjectBase best = null, bestWeapon = null;
        float least = float.MaxValue, leastWeapon = float.MaxValue, round = Round(m);
        Vector3 here = m.transform.position, ahead = m.transform.forward;
        foreach (var u in Beam.Units())
        {
            if (!PwTargets.Hostile(m, u) || u.isSubmerged()) continue;
            Vector3 way = u.transform.position - here;
            float far = way.magnitude / M, off = Vector3.Angle(ahead, way);
            if (far > Reach || far < 2.2f * round * Mathf.Sin(Mathf.Min(90, off) * Mathf.Deg2Rad) + (off > 90 ? 2.2f * round : 0)) continue;      // inside its turning circle
            load.TryGetValue(u, out int busy);
            float cost = far + off * 60 + busy * 3000 + (u is WeaponBase ? 15000 : 0);
            if (targetsFirst && u is WeaponBase) { if (cost < leastWeapon) { leastWeapon = cost; bestWeapon = u; } }
            else if (cost < least) { least = cost; best = u; }
        }
        return best ?? bestWeapon;
    }

    static void Take(Missile m, ObjectBase next)
    {
        if (m.CurrentIntendedTargetObject is { } old && old) { old._incomingWeapons.Remove(m); if (load.TryGetValue(old, out int n)) load[old] = n - 1; }
        load[next] = load.TryGetValue(next, out int k) ? k + 1 : 1;
        if (next is not WeaponBase) onTargets++;
        m.CurrentIntendedTargetObject = next;
        if (!next._incomingWeapons.Contains(m)) next._incomingWeapons.Add(m);
        m._isTargetAirborne = next.isAirTarget();
        m._interceptionData.Clear();
        m._deviationMagnitudeWithJam = m._appliedDeviationMagnitude = 0;
        m.ConnectionLostForever.Value = false;
        m._targetLost = m._ignoreCollisions = false;
        m._fuseActive = true;
        if (m._seeker != null) { m._seeker._lockedOnTarget = m._seeker._firstLockedOnTarget = null; m._seeker._strongestSensorEcho = null; }
        m.InitialTargetGeoPosition = m.AimPointGeoPosition = next._geoPosition;
        m._currentKnownTargetPosition = next.transform.position;
        m._lastKnownTargetVelocity = next.UnityVelocityVector;
        m.CreateWaypoints();
        Changes++;
    }
}

[HarmonyPatch(typeof(Missile), nameof(Missile.OnFixedUpdate))]
internal static class NeedleAimPatch
{
    static bool failed;
    /// <summary>What it can pull against aircraft (0.48.0): a jet that flips aside at the last moment (Supermanoeuvre) needs 180 g to be followed, and with the 400 of the ini a
    /// salvo took a PW-Mk1 from 15 to 0 in one second. Ships, land targets and weapons: the ini's. The ammunition is one for all of them, so it is changed for the length of each missile's own step.</summary>
    internal static float AirG = 35;

    static void Prefix(Missile __instance, out float __state)
    {
        __state = 0;
        if (failed || !NeedleHoming.Is(__instance)) return;
        if (__instance.CurrentIntendedTargetObject is Aircraft or Helicopter && __instance._ap._maxTurnG > AirG) { __state = __instance._ap._maxTurnG; __instance._ap._maxTurnG = AirG; }
        try { NeedleHoming.Step(__instance); NeedleRadar.Step(__instance); __instance._CEPdeviationMagnitude = 0; }
        catch (System.Exception e) { failed = true; Entry.Log?.LogError("BML-U homing off: " + e); }
    }

    static void Finalizer(Missile __instance, float __state) { if (__state > 0) __instance._ap._maxTurnG = __state; }
}

[HarmonyPatch(typeof(Utils), nameof(Utils.CalculateInterceptionChance))]
internal static class NeedleOddsPatch
{
    static void Postfix(ObjectBase __0, WeaponBase __1, ref bool __result)
    {
        if (__result || !__0 || !NeedleHoming.Is(__1) || __1._targetLost) return;
        float game = Utils.GetInterceptionChance(__0, __1._ap, __1.IsPlayerObject).hitChance;
        if (game < NeedleHoming.Odds) __result = Random.value < (NeedleHoming.Odds - game) / (1 - game);     // both rolls together: Odds
    }
}
