using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The STDM (0.28.0; 240 g on 12-29 after 1200 and 100). Speed, turn, fuze and seeker are in ammunition/pwmk1_aim-9x.ini. Here is what the game has no
/// setting for: the top speed (a missile with ApplyKinematics has none), and that it never gives up. The game lets a missile go when its target is more than
/// 90 degrees off, and one whose dice said "miss" flies straight on and destroys itself. This one flies past, turns round and gets new dice for every pass,
/// until MaxFlightTime is over.
/// One missile, one kill (0.30.0, and it can be fired at any angle to the aircraft: arcs in
/// the aircraft file). From 0.28.0 to 0.29.0 it flew through what it hit and took up to eight. Only when somebody else gets its target first does it still look for a new one.
/// </summary>
internal static class Stdm
{
    internal const string Ammo = "pwmk1_aim-9x";        // the name on disk stays, so that saves and missions go on working
    const float M = BossWeapons.M;

    // ---- balance ----
    internal static float Reach = 40000;                // metres: how far off it looks for the next one

    internal static float Odds = .5f;                   // least chance to hit in one pass; the game gives 5 % against anything at 2900 kn and more, 95 % against aircraft
    internal static float Eye = 20000;                  // metres: what is nearer it sees itself, also when the storm of a Calamity or an EUFB blinds every radar

    sealed class Chase { public bool Past, Dice, Again; public double Since, Look; public int Passes; }
    static readonly ConditionalWeakTable<Missile, Chase> all = new();
    internal static int Passes;                         // for tests

    internal static bool Is(WeaponBase w) => w?._ap?._ammunitionFileName == Ammo;

    internal static void Launched(Missile m)
    {
        all.Remove(m);                                  // missiles are used again
        all.Add(m, new Chase());
        // The sounds are the game's (0.30.1), those of its AIM-9 effects. The launch is played here, on the aircraft: the game leaves it where it began (Sfx.Game).
        Sfx.Game("effects/weapons/new_motor_effects/aam_small_effect_new_boost_5s", m._launchPlatform ? m._launchPlatform.transform : m.transform, 25, 4);
    }

    static bool Alive(ObjectBase u) => u && !u.IsDestroyed && !u._externalDestructionNotified;

    /// <summary>The next enemy that it sees itself or that its side knows of, and that it can still reach.</summary>
    static ObjectBase Next(Missile m)
    {
        ObjectBase best = null;
        float least = float.MaxValue, speed = Mathf.Max(200, m._velocityInKnots * .514444f);
        float reach = Mathf.Min(Reach, .7f * speed * (float)(m._launchTime + m._ap._maxFlightTime - GameTime.missionElapsedTime));
        Vector3 here = m.transform.position, ahead = m.transform.forward;
        var others = new System.Collections.Generic.List<ObjectBase>();
        foreach (var w in m._taskforce._taskforceWeapons)
            if (w is Missile o && o != m && Is(o) && o.isLaunched()) others.Add(o.CurrentIntendedTargetObject);
        foreach (var u in Beam.Units())
        {
            if (!PwTargets.Hostile(m, u) || u.isSubmerged() || u is WeaponBase and not Missile || Entry.IsPw(u._obp) && !Alive(u)) continue;
            Vector3 way = u.transform.position - here;
            float far = way.magnitude / M;
            if (far > reach || far > Eye && u.GetMapVehicle(m._taskforce) == null) continue;
            int rank = u is Missile x ? x.CurrentIntendedTargetObject == m._launchPlatform || x._seeker?._strongestSensorEcho?._objectBase == m._launchPlatform ? 0 : 2
                : u is Aircraft { _isInFlight: true } or Helicopter { _isInFlight: true } ? 1 : 3;
            float cost = rank * 1e6f + far + Vector3.Angle(ahead, way) * 15 + (others.Contains(u) ? 20000 : 0);
            if (cost < least) { least = cost; best = u; }
        }
        return best;
    }

    static void Take(Missile m, Chase c, ObjectBase next)
    {
        m.CurrentIntendedTargetObject = next;
        m._isTargetAirborne = next.isAirTarget();
        m._interceptionData.Clear();
        m._deviationMagnitudeWithJam = m._appliedDeviationMagnitude = 0;
        m.ConnectionLostForever.Value = false;
        m._targetLost = false;
        if (m._seeker != null) { m._seeker._lockedOnTarget = m._seeker._firstLockedOnTarget = null; m._seeker._strongestSensorEcho = null; }
        m.InitialTargetGeoPosition = m.AimPointGeoPosition = next._geoPosition;       // the old aim point is close by: the game would roll the dice for the new target at once
        m.CreateWaypoints();
        c.Past = c.Again = false;
        Entry.Log?.LogInfo($"STDM {m.getUIDAndName()} turns to {next.getUIDAndName()}, {Vector3.Distance(next.transform.position, m.transform.position) / M:0} m");
    }

    /// <summary>After every physics step of the missile.</summary>
    internal static void Step(Missile m)
    {
        if (m.IsDestroyed || m._externalDestructionNotified || m._flightStage != WeaponBase.FlightStage.TerminalApproach || !all.TryGetValue(m, out var c)) return;
        var target = m.CurrentTarget;
        double now = GameTime.missionElapsedTime;
        if (!Alive(target))                             // shot down by somebody else
        {
            if (now < c.Look && c.Look - now < 1) return;
            c.Look = now + .25;
            if (Next(m) is not { } next)
            {
                if (!m._targetLost) { m._targetLost = true; m._targetLostTime = now; }      // the game ends it after SelfDestructDelay + 2 s
                return;
            }
            Take(m, c, target = next);
        }
        Vector3 way = target.transform.position - m.transform.position;
        float far = way.magnitude / M, off = Vector3.Angle(m.transform.forward, way), speed = m._velocityInKnots * .514444f;
        // its turning circle: a target inside it cannot be hit by turning harder, only by flying out and coming back
        float round = speed / (Mathf.Deg2Rad * Mathf.Min(m._ap._maxTurnRateDegrees, Mathf.Rad2Deg * m._ap._maxTurnG * 9.8f / Mathf.Max(1, speed)));

        if (m._deviationMagnitudeWithJam > 0) { m._deviationMagnitudeWithJam = 0; m._interceptionData[target] = false; }         // jammed: this pass is lost, not the missile
        if (!c.Past)
        {
            bool missed = m._interceptionData.TryGetValue(target, out bool hit) && !hit;
            if (missed || far < 2 * round && off > 50 && now - m._launchTime > .4)
            {
                c.Past = true;
                c.Dice = missed;
                c.Since = now;
                m._interceptionData[target] = false;                                    // with this the game lets it fly straight on
            }
        }
        if (c.Past)
        {
            m._ignoreCollisions = true;
            m._fuseActive = false;
            m._targetLost = false;
            if ((off < 90 || far < 3 * round) && now - c.Since < Mathf.Max(3, 4 * round / Mathf.Max(1, speed))) return;
            c.Past = false;
            c.Again = c.Dice;
            c.Passes++;
            Passes++;
            m._ignoreCollisions = false;
            m._fuseActive = true;
            m.ConnectionLostForever.Value = false;
            m._interceptionData[target] = true;
            m._appliedDeviationMagnitude = 0;           // how far a miss goes past; it fades at 33 m a second only, and the next pass would miss as well
            Entry.Log?.LogInfo($"STDM {m.getUIDAndName()} comes back at {target.getUIDAndName()}: pass {c.Passes + 1}, {now - m._launchTime:0.0} s after the launch");
        }
        else if (c.Again && off < 45 && far < 1800)
        {
            c.Again = false;
            m._targetLost = false;
            m._interceptionData[target] = Utils.CalculateInterceptionChance(target, m, null, m._launchPlatform ? m._launchPlatform.getUIDAndName() : "");
        }
        m._targetLost = false;
    }
}

[HarmonyPatch(typeof(Missile), nameof(Missile.OnFixedUpdate))]
internal static class StdmChasePatch
{
    static bool failed;
    static void Postfix(Missile __instance)
    {
        if (failed || !Stdm.Is(__instance)) return;
        try { Stdm.Step(__instance); }
        catch (System.Exception e) { failed = true; Entry.Log?.LogError("STDM chase off: " + e); }
    }
}

[HarmonyPatch(typeof(Missile), "PerformMoveForward")]
internal static class StdmSpeedPatch
{
    static void Postfix(Missile __instance)
    {
        if (Stdm.Is(__instance)) __instance._velocityInKnots = Mathf.Min(__instance._velocityInKnots, __instance._ap._maxVelocityInKnots);
    }
}

/// <summary>It steers at any angle to its target, not only within 90 degrees.</summary>
[HarmonyPatch]
internal static class StdmAnglePatch
{
    static MethodBase TargetMethod() => AccessTools.Constructor(AccessTools.Inner(typeof(Missile), "TerminalApproach"), new[] { typeof(Missile) });
    static void Postfix(Missile __0, ref float ____maxBearingToTarget)
    {
        if (Stdm.Is(__0)) ____maxBearingToTarget = 400;
    }
}

[HarmonyPatch(typeof(Utils), nameof(Utils.CalculateInterceptionChance))]
internal static class StdmOddsPatch
{
    static void Postfix(ObjectBase __0, WeaponBase __1, ref bool __result)
    {
        if (__result || !__0 || !Stdm.Is(__1) || __1._targetLost) return;
        float game = Utils.GetInterceptionChance(__0, __1._ap, __1.IsPlayerObject).hitChance;
        if (game < Stdm.Odds) __result = Random.value < (Stdm.Odds - game) / (1 - game);           // both rolls together: Odds
    }
}

/// <summary>On its way round it passes the aircraft that fired it (the game spares that one only for the first 10 s), other friends, and the wrecks of what it has hit.</summary>
[HarmonyPatch(typeof(WeaponBase), "ResolveCollisionCandidate")]
internal static class StdmOwnPatch
{
    static bool Prefix(WeaponBase __instance, Collider __0, ref bool __result)
    {
        if (!__0 || !Stdm.Is(__instance)) return true;
        var u = __0.transform.root.GetComponentInChildren<ObjectBase>();
        if (!u || u != __instance._launchPlatform && u._taskforce != __instance._taskforce && !u.IsDestroyed && !u._externalDestructionNotified) return true;
        __result = false;
        return false;
    }
}
