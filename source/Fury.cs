using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Every hostile unit fires everything it has at a PW-Mk1 (0.48.0). By the game's own rule one missile is enough for one
/// aircraft, for the whole fleet together, and the next one leaves only when that is gone. Here each unit gives its own orders: every missile that can be used against aircraft, salvo after
/// salvo, and every gun. No unit and no weapon is known by name: the game's own test decides what can hit an aircraft, so it holds for the units of any mod. Launch rate, guidance channels,
/// ranges and magazines stay the units' own. Only the player's enemies do it, unless they hold fire: the player's own units and allies shoot as in the
/// game.
/// </summary>
internal static class Fury
{
    const float Nm = 27.559496f;
    const double Every = 2, Fresh = 10;             // seconds between two looks; a unit's list of weapons holds that long
    const int Salvo = 12, Most = 32;                // missiles of a kind in one order, and in the air from one ship or land unit
    const int Pair = 2, MostAir = 4;                // the same for an aircraft
    const float Loose = 12;                         // degrees a turret may be off: a target that turns all the time never lets it settle

    sealed class Clock { public double Next; public bool Told; }
    static readonly ConditionalWeakTable<Aircraft, Clock> clocks = new();
    sealed class Arms { public double Seen = double.MinValue; public readonly List<(string id, AmmunitionParameters ap, bool gun)> All = new(); }
    static readonly ConditionalWeakTable<ObjectBase, Arms> arms = new();
    static readonly List<Aircraft> jets = new();    // the PW-Mk1s that are flying
    internal static int Orders;                     // for tests
    static bool failed;

    internal static bool Fires(ObjectBase u, Aircraft pw) =>
        u && !u.IsDestroyed && !u._externalDestructionNotified && u is not WeaponBase && !Entry.IsPw(u._obp) && u._obp?._weaponSystems is { Count: > 0 } &&
        !Ally(u) && u._weaponStatus != ObjectBase.WeaponStatus.Hold && !u.isSubmerged() &&
        u is not (Aircraft { _isInFlight: false } or Helicopter { _isInFlight: false });

    /// <summary>The player's own side and everybody friendly to it.</summary>
    static bool Ally(ObjectBase u) => u.IsPlayerObject || u._taskforce == null || u._taskforce == Globals._playerTaskforce ||
        Globals._playerTaskforce != null && u._taskforce.RelationshipTo(Globals._playerTaskforce) == RelationsState.Friendly;

    /// <summary>Every physics step of a PW-Mk1.</summary>
    internal static void Tick(Aircraft pw)
    {
        if (failed || !pw) return;
        jets.RemoveAll(j => !j || j.IsDestroyed || j._externalDestructionNotified || !j._isInFlight);
        if (pw.IsDestroyed || pw._externalDestructionNotified || !pw._isInFlight || pw._taskforce == null) return;
        if (!jets.Contains(pw)) jets.Add(pw);
        var clock = clocks.GetOrCreateValue(pw);
        double now = GameTime.missionElapsedTime;
        if (now < clock.Next && clock.Next - now <= Every) return;
        clock.Next = now + Every;
        int orders = 0;
        try
        {
            foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
            {
                if (side == null || side == pw._taskforce || side.RelationshipTo(pw._taskforce) != RelationsState.Hostile || pw.GetMapVehicle(side) == null) continue;     // nobody shoots at what his side does not know of
                foreach (var u in new List<ObjectBase>(side._taskforceUnits)) if (Fires(u, pw)) orders += Order(u, pw, now);
            }
        }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("everybody's fire at the PW-Mk1 off: " + e); }
        Orders += orders;
        if (orders > 0 && !clock.Told) { clock.Told = true; Entry.Log?.LogInfo($"{pw.getUIDAndName()} is under fire from everything that can reach it"); }
    }

    static Arms Of(ObjectBase u, Aircraft pw, double now)
    {
        var a = arms.GetOrCreateValue(u);
        if (now >= a.Seen && now - a.Seen < Fresh) return a;
        a.Seen = now;
        a.All.Clear();
        foreach (var pair in u.AmmunitionAmountDictionary)
        {
            if (pair.Value < 1 || u.getAmmunitionByName(pair.Key)?._ap is not { } ap || ap._type is not (Ammunition.Type.Missile or Ammunition.Type.Projectile)) continue;
            if (u.DoesAmmoMatchTarget(ap, pw, out _, true)) a.All.Add((pair.Key, ap, ap._type == Ammunition.Type.Projectile));
        }
        return a;
    }

    static int Order(ObjectBase u, Aircraft pw, double now)
    {
        var a = Of(u, pw, now);
        if (a.All.Count == 0) return 0;
        float far = Vector3.Distance(u.transform.position, pw.transform.position);
        int n = 0;
        foreach (var (id, ap, gun) in a.All)
        {
            if (gun && u.IsAirUnit) continue;                                           // a fighter's gun is its pilot's
            if (far < ap._launchRangesInUnity.x || far > ap._launchRangesInUnity.y * .97f) continue;
            if (u._currentEngageTasks.Exists(t => t != null && t._targetObject == pw && t._ammoId == id)) continue;        // the last order still goes out
            int shots = 3;
            if (gun)
            {
                if (u._obp._weaponSystems.Exists(w => w is WeaponSystemGun g && g._executingEngageTask && g._targetObject == pw && g._ammoForEngage?._ap == ap)) continue;
            }
            else
            {
                int flying = 0;
                foreach (var m in pw._incomingWeapons) if (m && !m.IsDestroyed && m._launchPlatform == u && m._ap?._ammunitionFileName == ap._ammunitionFileName) flying++;
                shots = Math.Min(u.AmmunitionAmountDictionary.TryGetValue(id, out int left) ? left : 0, u.IsAirUnit ? Math.Min(Pair, MostAir - flying) : Math.Min(Salvo, Most - flying));
                if (shots <= 0) continue;
            }
            u.AddEngageTask(new EngageTask(id, pw, u, shots));
            n++;
        }
        return n;
    }

    static bool At(ObjectBase target) => target is Aircraft pw && pw && Entry.IsPw(pw._obp);

    /// <summary>The turret is laid on this point; near enough is good enough, the shell goes where the gun's solution says.</summary>
    internal static bool Near(WeaponSystemGun gun, Vector3 at)
    {
        if (!At(gun._targetObject) || !gun._executingEngageTask || !gun._solutionCalculated || GameTime.IsPaused() || !Fires(gun._baseObject, (Aircraft)gun._targetObject) || gun._ammoForEngage?._ap is not { } ap) return false;
        var mount = gun._vwp._mount.getMountObject().transform;
        Vector3 way = gun._solutionVector, points = mount.forward;
        if ((at - mount.position).magnitude > ap._launchRangesInUnity.y) return false;
        way.y = points.y = 0;
        return Vector3.Angle(way, points) < Loose;
    }

    /// <summary>The place is that of a flying PW-Mk1: the game asks for a missile's reach with the target's place and speed, not with the target.</summary>
    internal static bool Here(ObjectBase from, Vector3 at)
    {
        if (jets.Count == 0 || Ally(from)) return false;
        foreach (var j in jets) if (j && (j.transform.position - at).sqrMagnitude < 1e-4f) return true;
        return false;
    }
}

[HarmonyPatch(typeof(WeaponSystemGun), "AlignTurret")]
internal static class FuryTurretPatch
{
    static bool failed;
    static void Postfix(WeaponSystemGun __instance, Vector3 __0, ref bool __result)
    {
        if (__result || failed) return;
        try { __result = Fury.Near(__instance, __0); }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("turrets at the PW-Mk1 as in the game: " + e.Message); }
    }
}

/// <summary>Against a jet that flies away at Mach 2.7 for half a second the reach of a missile shrinks to a few miles, and the game breaks the launch off. It comes back: at least half the full range counts.</summary>
[HarmonyPatch(typeof(AmmunitionParameters), nameof(AmmunitionParameters.MaxRangeRough), new[] { typeof(ObjectBase), typeof(Vector3), typeof(Vector3), typeof(bool) })]
internal static class FuryReachPatch
{
    static void Postfix(AmmunitionParameters __instance, ObjectBase __0, Vector3 __1, ref float __result)
    {
        float least = __instance._launchRangesInUnity.y * .6f;
        if (__result < least && __instance._type == Ammunition.Type.Missile && __0 && !__0.IsAirUnit && Fury.Here(__0, __1)) __result = least;
    }
}
