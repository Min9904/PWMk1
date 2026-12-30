using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The computer's PW-Mk1 (0.32.0): it flies at the nearest hostile unit its side knows of, at full speed, and fires everything that is ready at it.
/// Never the EUFB, the Super Rail Beam or the Calamity. With no target it flies on along its waypoints; with weapons on hold, landing or on its way home it does what the game says.
/// The game's own choice of targets and weapons is left out for it. The CIWS and the dodge work by themselves, as for the player.
/// </summary>
internal static class Brain
{
    const float Nm = 27.559496f, Look = 1;                          // units in a nautical mile; seconds between two looks
    const float Pass = .7f * Nm, Away = 4 * Nm;
    const float Low = 1830 * BossWeapons.M, Over = 150 * BossWeapons.M;     // its height over ships and land targets (6000 ft); above an aircraft it chases

    const float Again = 300; const int Gone = 41;                   // the next BML-U salvo: this many seconds after no more than this many of the last one still fly, that is after most of them hit

    /// <summary>A weapon it uses: orders at a time (one BML-U order is a whole salvo), range in nm (0 = the weapon's own), most of them in the air at once (0 = any number).</summary>
    readonly struct Arm { internal readonly string Ammo; internal readonly int Shots, Most; internal readonly float Reach; internal Arm(string ammo, int shots, float reach = 0, int most = 0) { Ammo = ammo; Shots = shots; Reach = reach; Most = most; } }
    static readonly Dictionary<string, Arm> arms = new()
    {
        ["PWMk1_AAM"] = new(Stdm.Ammo, 1, 0, 8),
        ["PWMk1_VLS"] = new(SwarmSpreadPatch.SwarmAmmo, 1, 30),
        ["PWMk1_RAILGUN"] = new("pwmk1_railgun", 1),
        ["PWMk1_ORB"] = new("pwmk1_orb", 1),
        ["PWMk1_406"] = new("pwmk1_cal_406mm", 20, 5),
    };
    internal static bool Never(string ammo) => ammo is "pwmk1_cordium" or "pwmk1_superrail" or Spheres.BlameAmmo || ammo == Eufb.Ammo;

    sealed class Mind { internal double Next, Swarm = double.MinValue; internal ObjectBase Target; internal bool Out; }     // Out: flying away from a ship after a pass; Swarm: when most of the last BML-Us were still flying
    static readonly ConditionalWeakTable<Aircraft, Mind> minds = new();

    /// <summary>A PW-Mk1 that no player commands.</summary>
    internal static bool Computer(ObjectBase u) => u is Aircraft && Entry.IsPw(u._obp) && u._taskforce != null && !u.IsPlayerObject;

    static bool Free(Aircraft ac) => Computer(ac) && ac._isInFlight && !ac.IsDestroyed && !ac._externalDestructionNotified && !ac.isLanding && ac.IsControllable &&
        ac._weaponStatus != ObjectBase.WeaponStatus.Hold && ac.CurrentOrder.Value.OrderType != Order.Type.ReturnToBase;

    /// <summary>What it flies at now, or null.</summary>
    internal static ObjectBase Target(Aircraft ac) => Free(ac) && minds.TryGetValue(ac, out var m) && Fits(ac, m.Target) ? m.Target : null;

    /// <summary>Over a ship or land target it flies straight on until it is Away, then turns back: its nose guns need the way.</summary>
    internal static bool Leaving(Aircraft ac, ObjectBase target, float flat)
    {
        if (!minds.TryGetValue(ac, out var m)) return false;
        return m.Out = !target.IsAirUnit && flat < (m.Out ? Away : Pass);
    }

    static bool Fits(Aircraft ac, ObjectBase u) => PwTargets.Hostile(ac, u) && u is not WeaponBase && !u.isSubmerged() && u is not (Aircraft { _isInFlight: false } or Helicopter { _isInFlight: false }) &&
        u.GetMapVehicle(ac._taskforce) != null;

    /// <summary>Every physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (!Free(ac)) return;
        var mind = minds.GetOrCreateValue(ac);
        double now = GameTime.missionElapsedTime;
        if (now < mind.Next && mind.Next - now <= Look) return;     // the second part: an older save was loaded
        mind.Next = now + Look;
        if (mind.Swarm > now) mind.Swarm = double.MinValue;
        if (Flying(ac, SwarmSpreadPatch.SwarmAmmo) > Gone) mind.Swarm = now;
        var target = Nearest(ac);
        if (target != mind.Target && target) Entry.Log?.LogInfo($"PW-Mk1 {ac.getUIDAndName()} goes for {target.getUIDAndName()}, {Far(ac, target) / Nm:0.0} nm");
        mind.Target = target;
        ac._currentEngageTasks.RemoveAll(t => t._targetObject != target);
        if (!target) return;
        ac.DesiredAltitude.Value = Height(ac, target);
        foreach (var system in ac._obp._weaponSystems) Use(ac, mind, system, target, now);
    }

    /// <summary>How many of its own shots of this kind are in the air.</summary>
    static int Flying(Aircraft ac, string ammo)
    {
        int n = 0;
        foreach (var u in ac._taskforce._taskforceWeapons)
            if (u is WeaponBase b && b && !b.IsDestroyed && b._launchPlatform == ac && b.isLaunched() && b._ap?._ammunitionFileName == ammo) n++;
        return n;
    }

    /// <summary>Its own height: the game's attack states dive at the target, at this speed into it (seen 12-29).</summary>
    internal static float Height(Aircraft ac, ObjectBase target) =>
        TerrainUtils.GetSafeAltitudeOverSurface(ac, target.IsAirUnit ? target.transform.position.y + Over : Low, ac.Ap._presetAltitudes[0], cantStayAtAltitude: true);

    static float Far(Aircraft ac, ObjectBase u) => Vector3.Distance(ac.transform.position, u.transform.position);

    static ObjectBase Nearest(Aircraft ac)
    {
        ObjectBase best = null; float least = float.MaxValue;
        void Scan<T>(List<T> units) where T : ObjectBase
        {
            foreach (var u in units)
            {
                if (!Fits(ac, u)) continue;
                float far = Far(ac, u);
                if (far < least) { least = far; best = u; }
            }
        }
        foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
        {
            if (side == null || side == ac._taskforce) continue;
            Scan(side._taskforceVessels); Scan(side._taskforceAircraft); Scan(side._taskforceHelicopters); Scan(side._taskforceSubmarines); Scan(side._taskforceLandUnits);
        }
        return best;
    }

    static void Use(Aircraft ac, Mind mind, WeaponSystem w, ObjectBase target, double now)
    {
        if (w._vwp == null || !arms.TryGetValue(w._vwp._systemName, out var arm) || w.Inoperable.Value || w._isOffline) return;
        if (w._executingEngageTask)
        {
            if (w._targetObject != target && !(w is WeaponSystemLauncher l && SalvoPatch.Launching(l))) w.ClearEngageTask();
            return;
        }
        if (w._isReloading || ac._currentEngageTasks.Exists(t => t._ammoId == arm.Ammo)) return;
        var ammo = ac.getAmmunitionByName(arm.Ammo);
        float reach = arm.Reach > 0 ? arm.Reach * Nm : ammo?._ap?._launchRangesInUnity.y ?? 0;
        if (Far(ac, target) > reach || !w.targetIsInFiringArc(target.transform.position)) return;
        if (arm.Most > 0 && Flying(ac, arm.Ammo) >= arm.Most) return;
        if (arm.Ammo == SwarmSpreadPatch.SwarmAmmo)
        {
            if (now < mind.Swarm + Again) return;
            mind.Swarm = now;
        }
        ac.AddEngageTask(new EngageTask(arm.Ammo, target, ac, arm.Shots));
    }
}

/// <summary>Its course: over the target, at its own height. The higher or lower it still is, the steeper, 25 degrees at most.</summary>
[HarmonyPatch(typeof(FixedWingFlightPhysics), "AdjustCommandPositionForTurnRadius")]
internal static class BrainCoursePatch
{
    [HarmonyPriority(Priority.First)]
    static void Prefix(FixedWingFlightPhysics __instance)
    {
        var ac = __instance._aircraft;
        if (!ac || !Entry.IsPw(__instance._aircraftParameters)) return;
        var target = Brain.Target(ac);
        if (!target) return;
        __instance.CommandVelocity = Entry.MaxSpeedMs;              // the game's air combat slows it to 900 kn
        Vector3 at = target.transform.position;
        Vector3 here = ac.transform.position;
        float flat = new Vector2(at.x - here.x, at.z - here.z).magnitude;
        if (Brain.Leaving(ac, target, flat))
        {
            flat = 50;
            at = here + Vector3.ProjectOnPlane(ac.transform.forward, Vector3.up).normalized * flat;
        }
        float steep = .47f * flat;
        __instance.CommandPosition = new Vector3(at.x, here.y + Mathf.Clamp(Brain.Height(ac, target) - here.y, -steep, steep), at.z);
    }
}

/// <summary>The game does not pick targets and weapons for it ...</summary>
[HarmonyPatch]
internal static class BrainOnlyPatch
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(AI), "AutoAttackOpponentInRange");
        yield return AccessTools.Method(typeof(AI), "AutoFireGunsInRange");
    }
    static bool Prefix(ObjectBase ____baseObject) => !Brain.Computer(____baseObject);
}

/// <summary>... and no order of the computer's side, such as an air strike, uses the three big ones.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.AddEngageTask))]
internal static class BrainNeverPatch
{
    static bool Prefix(ObjectBase __instance, EngageTask __0) => __0 == null || !Brain.Never(__0._ammoId) || !Brain.Computer(__instance);
}

/// <summary>Its magazines fill up by themselves, so it never goes home for more.</summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.CheckWinchester))]
internal static class BrainStayPatch
{
    static void Postfix(Aircraft __instance, ref bool __result) { if (__result && Brain.Computer(__instance)) __result = false; }
}
