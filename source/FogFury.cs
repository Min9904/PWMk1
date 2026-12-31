using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The Fleet of Fog (Workshop 3853740808) against a PW-Mk1: salvo after salvo (0.47.0). By the game's own rule one missile is enough for one aircraft, for the whole fleet together, and the
/// next leaves only when that one is gone: four Light Lances in a whole battle. Range, guidance channels, launch rate and magazines stay the ships' own.
/// Guns: every turret, main guns too, which are for ships only; see FogBeam for what a beam does to the jet.
/// </summary>
internal static class FogFury
{
    const float NM = 1852f / 67.2f;                 // game units
    const double Every = 2;                         // seconds between two looks
    static readonly string[] Ships = { "rs_bb_", "rs_ss_" };
    // ammunition, missiles in one order, most of them in the air from one ship, nearest and farthest target in nm
    static readonly (string ammo, int salvo, int most, float near, float far)[] Fire =
    {
        ("rs_light_lance", 12, 36, 4, 110),
        ("rs_light_lance_sub", 6, 12, 4, 110),
        ("rs_sam_interceptor", 12, 24, .6f, 13),
    };
    sealed class Clock { public double Next; public bool Told; }
    static readonly ConditionalWeakTable<Aircraft, Clock> clocks = new();

    internal static void Tick(Aircraft pw)
    {
        if (!pw || pw.IsDestroyed || pw._externalDestructionNotified || pw._taskforce == null) return;
        var clock = clocks.GetOrCreateValue(pw);
        double now = GameTime.missionElapsedTime;
        if (now < clock.Next && clock.Next - now <= Every) return;      // (a loaded save can set the clock back)
        clock.Next = now + Every;
        foreach (var force in Singleton<TaskforceManager>.Instance._taskForces)
        {
            if (force == null || force == pw._taskforce || force.RelationshipTo(pw._taskforce) != RelationsState.Hostile) continue;
            foreach (var ship in new List<ObjectBase>(force._taskforceUnits))
                if (IsFog(ship) && Order(ship, pw) && !clock.Told)
                {
                    clock.Told = true;
                    Entry.Log?.LogInfo("Fleet of Fog: salvo fire on the PW-Mk1");
                }
        }
    }

    static bool IsFog(ObjectBase ship)
    {
        if (!ship || ship.IsDestroyed || ship._externalDestructionNotified || ship.IsPlayerObject || ship._weaponStatus == ObjectBase.WeaponStatus.Hold) return false;
        string name = ship.getObjectIniName() ?? "";
        return Array.Exists(Ships, s => name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    static bool Order(ObjectBase ship, Aircraft pw)
    {
        float far = (pw.transform.position - ship.transform.position).magnitude / NM;
        bool any = false;
        foreach (var f in Fire)
        {
            if (far < f.near || far > f.far || ship.getAmmunitionByName(f.ammo) == null) continue;
            if (ship._currentEngageTasks.Exists(t => t != null && t._targetObject == pw && t._ammoId == f.ammo)) continue;      // the last order is still going out
            int left = 0;
            foreach (var w in ship._obp._weaponSystems)
                if (w is WeaponSystemLauncher && !w.Inoperable.Value) left += w.getMagazineAmmoCount(f.ammo);
            int flying = 0;
            foreach (var m in pw._incomingWeapons)
                if (m && !m.IsDestroyed && m._launchPlatform == ship && m._ap._ammunitionFileName == f.ammo) flying++;
            int shots = Math.Min(f.salvo, Math.Min(left, f.most - flying));
            if (shots <= 0) continue;
            ship.AddEngageTask(new EngageTask(f.ammo, pw, ship, shots));
            any = true;
        }
        return Guns(ship, pw) || any;
    }

    /// <summary>One order per calibre: the game hands it to every turret that has the ammunition. The next one when the last is fired.</summary>
    static bool Guns(ObjectBase ship, Aircraft pw)
    {
        if (ship.isSubmerged()) return false;
        float far = (pw.transform.position - ship.transform.position).magnitude;
        List<string> orders = null;
        foreach (var pair in ship.AmmunitionAmountDictionary)
        {
            if (pair.Value < 1) continue;
            var ap = ship.getAmmunitionByName(pair.Key)?._ap;
            if (!FogBeam.IsGun(ap)) continue;
            float reach = ap._launchRangesInUnity.y;
            if (ap._maxAARangeInUnity < reach) ap._maxAARangeInUnity = reach;       // else the game allows 10 degrees of elevation only, a third of the range
            if (far > reach * .97f) continue;
            if (ship._currentEngageTasks.Exists(t => t != null && t._targetObject == pw && t._ammoId == pair.Key)) continue;
            if (ship._obp._gunWeapons.Exists(g => g != null && g._executingEngageTask && g._targetObject == pw && g._ammoForEngage?._ap == ap)) continue;
            (orders ??= new()).Add(pair.Key);
        }
        if (orders == null) return false;
        foreach (string ammo in orders) ship.AddEngageTask(new EngageTask(ammo, pw, ship, 3));
        return true;
    }

    internal static bool Fog(ObjectBase ship) => IsFog(ship);
}

/// <summary>
/// A Fog gun's beam on its way to a PW-Mk1. The game's own flight has so much drag that a beam needs most of a minute for 40 nm, and what bursts beside the jet does a thousandth of its health.
/// Here it goes straight, at its muzzle velocity, to where the jet will be; what passes close enough is a part of one of the 15 hits the jet takes. Turning still gets out of the way of it.
/// </summary>
internal static class FogBeam
{
    const float M = BossWeapons.M;
    sealed class Shot { public Aircraft Target; public float Radius, Part; }
    static readonly Dictionary<Projectile, Shot> shots = new();         // shells are used again: every launch puts its own in or takes the old one out

    internal static bool IsGun(AmmunitionParameters ap) => ap != null && ap._type == Ammunition.Type.Projectile &&
        ap._ammunitionFileName is { } n && n.StartsWith("rs_cal_") && !n.StartsWith("rs_cal_ciws");

    /// <summary>How near it has to pass (metres), and how much of a hit it is then.</summary>
    static (float radius, float part) Bite(string ammo) =>
        ammo.Contains("460mm") ? (80, 2) : ammo.Contains("356mm") ? (70, 1.5f) : ammo.Contains("155mm") ? (40, 1) :
        ammo.Contains("140mm") ? (35, .5f) : ammo.Contains("127mm") ? (18, .1f) : (12, .02f);

    internal static void Launch(Projectile p, Vector3 from)
    {
        shots.Remove(p);
        if (!IsGun(p._pp) || p._targetObject is not Aircraft pw || !pw || !Entry.IsPw(pw.Ap) || !FogFury.Fog(p._launchPlatform)) return;
        float speed = p._pp._muzzleVelocityInUnity;
        if (speed <= 0) return;
        Vector3 at = pw.transform.position, way = pw.UnityVelocityVector, aim = at;
        float time = 0;
        for (int i = 0; i < 5; i++) { time = (aim - from).magnitude / speed; aim = at + way * time; }
        aim += UnityEngine.Random.insideUnitSphere * (25 * M + .0015f * (aim - from).magnitude);     // 25 m, and 1.5 m more for every kilometre
        if (aim.y < 5 * M) aim.y = 5 * M;
        p._toTargetTime = Mathf.Max(time, .02f);
        p._projectileAimGeoPosition.FromUnity(aim);
        p._effectiveGravity = 1e-4f;
        var (radius, part) = Bite(p._pp._ammunitionFileName);
        shots[p] = new Shot { Target = pw, Radius = radius * M, Part = part };
    }

    internal static void Moved(Projectile p, Vector3 from, Vector3 to)
    {
        if (shots.Count == 0 || !shots.TryGetValue(p, out var shot)) return;
        var pw = shot.Target;
        if (!pw || pw.IsDestroyed || pw._externalDestructionNotified) { shots.Remove(p); return; }
        Vector3 step = to - from, at = pw.transform.position;
        float along = step.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector3.Dot(at - from, step) / step.sqrMagnitude) : 0;
        Vector3 near = from + step * along;
        if ((near - at).sqrMagnitude > shot.Radius * shot.Radius) return;
        shots.Remove(p);
        try { Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(p._pp.getEffectToPlay(pw), near)); } catch { }
        HitPointsPatch.Take(pw, shot.Part, p._pp._ammunitionFileName);
    }
}

/// <summary>The Fog's main guns are for ships only.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.DoesAmmoMatchTarget), new[] { typeof(AmmunitionParameters), typeof(ObjectBase), typeof(bool), typeof(bool) },
    new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
internal static class FogAimPatch
{
    static void Postfix(ObjectBase __instance, AmmunitionParameters __0, ObjectBase __1, ref bool __2, ref bool __result)
    {
        if (__result || __1 is not Aircraft pw || !Entry.IsPw(pw.Ap) || !FogBeam.IsGun(__0) || __0._targetType != Ammunition.Target.ASuW || !FogFury.Fog(__instance)) return;
        __result = __2 = true;
    }
}

[HarmonyPatch(typeof(Projectile), nameof(Projectile.fire))]
internal static class FogLaunchPatch
{
    static bool failed;
    [HarmonyPriority(Priority.First)]
    static void Prefix(Projectile __instance, Vector3 __0)
    {
        if (failed) return;
        try { FogBeam.Launch(__instance, __0); }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("Fog beams off: " + e); }
    }
}

[HarmonyPatch(typeof(Projectile), nameof(Projectile.MoveProjectile))]
internal static class FogFlightPatch
{
    static bool failed;
    static void Postfix(Projectile __instance, Vector3 ____currentPos, Vector3 ____newPos)
    {
        if (failed) return;
        try { FogBeam.Moved(__instance, ____currentPos, ____newPos); }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("Fog beam hits off: " + e); }
    }
}
