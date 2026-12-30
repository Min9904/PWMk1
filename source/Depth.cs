using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Submerged submarines are targets for every weapon of the PW-Mk1 but its CIWS (0.40.0). The rail beams go through the water. Shells and missiles are aimed at the surface right above
/// the submarine, go off there and hurt it whatever its depth. The EUFB destroys every submarine in its kill zone. The game itself refuses such orders, drops them, or lets the weapon
/// burst on the water without any effect below.
/// </summary>
internal static class Depth
{
    const float M = BossWeapons.M, Deep = -60 * M;          // from here down Ruin.Strike leaves a submarine alone and Blast takes over
    internal const float Under = 150;                       // metres to the side of a small burst on the water that still reach the submarine
    static ObjectBase dry;                                  // the submarine a gun of ours is working on: for the length of that step the game takes it for a surfaced one

    internal static bool Down(ObjectBase u) => u is Submarine s && s && !s.IsDestroyed && s.isSubmerged();
    internal static bool Dry(ObjectBase u) => ReferenceEquals(dry, u);
    internal static void Work(ObjectBase u) => dry = u is Submarine ? u : null;

    internal static bool Ours(WeaponBase w) => w?._ap?._ammunitionFileName is SwarmSpreadPatch.SwarmAmmo or Stdm.Ammo or Eufb.Ammo or "pwmk1_cordium";

    /// <summary>How much of the hull one hit on or over a submarine takes.</summary>
    internal static float Share(string ammo) => ammo switch { Stdm.Ammo => .6f, SwarmSpreadPatch.SwarmAmmo => .12f, "pwmk1_cal_406mm" => .06f, _ => .5f };

    static Vector3 Above(ObjectBase u) { var p = u.transform.position; p.y = Mathf.Max(p.y, -3 * M); return p; }

    /// <summary>The missile flies to the water above the submarine.</summary>
    internal static bool Guide(Missile m)
    {
        if (!Ours(m) || !Down(m.CurrentIntendedTargetObject)) return false;
        var target = m.CurrentIntendedTargetObject;
        m._currentKnownTargetPosition = Above(target);
        var way = target.UnityVelocityVector;
        m._lastKnownTargetVelocity = new Vector3(way.x, 0, way.z);
        return true;
    }

    static IEnumerable<ObjectBase> All()
    {
        foreach (var u in Beam.Units()) if (u is Submarine && u && !u.IsDestroyed && !u._externalDestructionNotified && !Entry.IsPw(u._obp)) yield return u;
    }

    static float Aside(ObjectBase u, Vector3 at) { at.y = u.transform.position.y; return Ruin.Distance(u, at); }

    /// <summary>A shell or a missile has gone off on the water.</summary>
    internal static void Burst(Vector3 at, AmmunitionParameters ammo, ObjectBase by)
    {
        if (ammo == null || at.y > 15 * M) return;
        foreach (var u in All())
            if (Down(u) && u._taskforce != by?._taskforce && Aside(u, at) < Under) Hull(u, Share(ammo._ammunitionFileName), at, ammo, by);
    }

    /// <summary>What an explosion with a kill zone (Ruin.Blast) does to the submarines too deep for it.</summary>
    internal static void Blast(Vector3 at, float dead, float reach, AmmunitionParameters ammo, ObjectBase by, string what)
    {
        foreach (var u in All())
        {
            if (u.transform.position.y >= Deep) continue;
            float far = Ruin.Distance(u, at);
            if (far < reach) { Hull(u, 1.1f * Mathf.Clamp01((reach - far) / (reach - dead)), at, ammo, by); Entry.Log?.LogInfo($"PW {what}: submarine {u.name} at {-u.transform.position.y / M:0} m"); }
        }
    }

    internal static void Hull(ObjectBase u, float share, Vector3 at, AmmunitionParameters ammo, ObjectBase by)
    {
        if (u.Compartments is not { } hull || !DM._canKill || DM._godMode && u.IsPlayerUnit) return;
        try { new Blastzone(ammo, u.transform.position + Vector3.up * (2 * M), (u.transform.position - at).normalized, by).CreateExplosion(u); }
        catch (Exception e) { Entry.Log?.LogWarning("submarine: " + e.Message); }
        hull._limitIntegrity -= share * hull._maxLimitIntegrity;
        if (hull._limitIntegrity < 0 && hull._delayedSinkTime < 0) hull._delayedSinkTime = .001;
    }

    /// <summary>A nuclear explosion: every submarine within so many kilometres, at any depth.</summary>
    internal static int Nuke(Vector3 at, float km)
    {
        int gone = 0;
        foreach (var u in All())
        {
            if ((u.transform.position - at).magnitude > km * 1000 * M) continue;
            Ruin.Kill(u);
            if (u.Compartments is { } hull) { hull._limitIntegrity = -1; if (hull._delayedSinkTime < 0) hull._delayedSinkTime = .001; }
            gone++;
        }
        return gone;
    }
}

[HarmonyPatch(typeof(Submarine), nameof(Submarine.isSubmerged))]
internal static class DryPatch { static void Postfix(Submarine __instance, ref bool __result) { if (__result && Depth.Dry(__instance)) __result = false; } }

/// <summary>The game ends the order of a gun at a submerged target with the next update.</summary>
[HarmonyPatch(typeof(WeaponSystemGun), nameof(WeaponSystemGun.OnUpdate))]
internal static class DepthGunPatch
{
    static void Prefix(WeaponSystemGun __instance) { if (__instance._vwp?._systemName is "PWMk1_406" or "PWMk1_RAILGUN" or "PWMk1_ORB" or Spheres.BlameId or SuperRail.Id) Depth.Work(__instance._targetObject); }
    static void Finalizer() => Depth.Work(null);
}

/// <summary>The nose guns aim at the surface above it.</summary>
[HarmonyPatch(typeof(WeaponSystemGun), "AlignTurret")]
internal static class DepthAimPatch
{
    [HarmonyPriority(Priority.First)]
    static void Prefix(WeaponSystemGun __instance, ref Vector3 __0) { if (__0.y < 0 && __instance._vwp?._systemName == "PWMk1_406" && __instance._targetObject is Submarine) __0.y = 0; }
}

/// <summary>A missile without a lock on it (no seeker sees under water) keeps the submarine it was sent at.</summary>
[HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.CurrentTarget), MethodType.Getter)]
internal static class DepthTargetPatch
{
    static void Postfix(WeaponBase __instance, ref ObjectBase __result)
    {
        if (__result == null && Depth.Ours(__instance) && Depth.Down(__instance.CurrentIntendedTargetObject)) __result = __instance.CurrentIntendedTargetObject;
    }
}

/// <summary>A nose gun shell that goes into the water.</summary>
[HarmonyPatch(typeof(Projectile), nameof(Projectile.MoveProjectile))]
internal static class DepthShellPatch
{
    static void Prefix(Vector3 ____newPos, out bool __state) => __state = ____newPos.y >= 0;
    static void Postfix(Projectile __instance, Vector3 ____newPos, bool __state)
    {
        if (__state && ____newPos.y < 0 && __instance._pp?._ammunitionFileName == "pwmk1_cal_406mm") Depth.Burst(____newPos, __instance._pp, __instance._launchPlatform);
    }
}
