using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// One order, one shot (0.39.0) for the railguns and the spheres. The game lets a gun keep its order until the target is dead: they fired again by themselves after every reload.
/// The order ends with the next update, not in the middle of the shot. The nose guns go on until the target is gone.
/// </summary>
internal static class OneShot
{
    static readonly HashSet<WeaponSystemGun> done=new();
    internal static void Fired(WeaponSystemGun gun) => done.Add(gun);
    internal static void Step(WeaponSystemGun gun) { if(done.Remove(gun) && gun._executingEngageTask) gun.EndEngageTask(); }
}

// Skip the naval spotting wait on this aircraft. Keep magazine, reload and rate limits.
[HarmonyPatch(typeof(WeaponSystemGun),nameof(WeaponSystemGun.OnUpdate))]
internal static class ReactionPatch
{
    static void Prefix(WeaponSystemGun __instance, ref double ____canFireSpotShotTime, ref double ____fireTime)
    {
        var id=__instance._vwp?._systemName;
        if(id!="PWMk1_ORB" && id!=Spheres.BlameId && id!="PWMk1_RAILGUN" && id!="PWMk1_406" && id!=SuperRail.Id) return;
        OneShot.Step(__instance);
        __instance._engageDelay=0;
        ____canFireSpotShotTime=-1000;
        if(____fireTime==0 && GameTime.missionElapsedTime>0) ____fireTime=-1000;
    }
}

[HarmonyPatch(typeof(WeaponSystemLauncher),nameof(WeaponSystemLauncher.OnUpdate))]
internal static class ReadyPatch
{
    static void Prefix(WeaponSystemLauncher __instance)
    {
        var id=__instance._vwp?._systemName;
        if(id=="PWMk1_CORDIUM" || id=="PWMk1_EUFB") {
            if(__instance._isAutoEngaging) __instance.EndEngageTask();
            __instance._engageDelay=0;
        }
        if(id=="PWMk1_AAM" || id=="PWMk1_VLS") __instance._engageDelay=0;
    }
}

/// <summary>
/// The whole BML-U salvo leaves within its sound (0.30.0; the file is 1.6 s long, but it is at
/// full strength for .75 s only and then fades, so the last one leaves after .8 s). The game launches one
/// missile a frame at most: 82 took 7 s at 11 frames a second. Here the launcher is called again in the same frame until it has caught up.
/// </summary>
[HarmonyPatch(typeof(WeaponSystemLauncher),nameof(WeaponSystemLauncher.OnUpdate))]
internal static class SalvoPatch
{
    const float Seconds=.8f;
    sealed class Run { public float Start; public int Shot=int.MaxValue; }
    static readonly ConditionalWeakTable<WeaponSystemLauncher,Run> all=new();
    static bool again, failed;

    static void Postfix(WeaponSystemLauncher __instance, ref double ____lastLaunchTime, int ____currentShotInSalvo, bool ____isLaunchingSalvo)
    {
        if(again || failed || __instance._vwp?._systemName!="PWMk1_VLS" || GameTime.IsPaused()) return;
        Refill.Add(__instance._vwp._associatedMagazine);                                   // 82 on the display also while they leave
        var run=all.GetOrCreateValue(__instance);
        int shot=____currentShotInSalvo;
        if(!____isLaunchingSalvo || shot==0) { run.Shot=int.MaxValue; return; }
        if(shot<run.Shot) run.Start=Time.unscaledTime;                                     // a new salvo
        run.Shot=shot;
        int most=__instance._vwp._salvoFireAmount, due=Mathf.Min(most,1+(int)((Time.unscaledTime-run.Start)/Seconds*most));
        if(due<=shot) return;
        again=true;
        try {
            for(int i=shot;i<due;i++) {
                ____lastLaunchTime=-1000;
                __instance.OnUpdate();
                if(!Launching(__instance)) break;
            }
            run.Shot=Shot(__instance);
            Refill.Add(__instance._vwp._associatedMagazine);
        }
        catch(System.Exception e) { failed=true; Entry.Log?.LogWarning("salvo pace off: "+e); }
        finally { again=false; }
    }

    static readonly AccessTools.FieldRef<WeaponSystemLauncher,int> Shot=AccessTools.FieldRefAccess<WeaponSystemLauncher,int>("_currentShotInSalvo");
    internal static readonly AccessTools.FieldRef<WeaponSystemLauncher,bool> Launching=AccessTools.FieldRefAccess<WeaponSystemLauncher,bool>("_isLaunchingSalvo");
}

// The reload begins right after the shot (0.26.0, for the reload bar). The game starts it only with the next order for a gun that is empty (railguns, orb) and for a
// launcher that still has a missile on its other rail (STDM), so the bar would stand still and the next order would wait the whole reload.
internal static class ReloadSoon
{
    static readonly ConditionalWeakTable<Aircraft,List<WeaponSystem>> all=new();
    static readonly System.Reflection.MethodInfo topUp=AccessTools.Method(typeof(WeaponSystemLauncher),"TryTopUpRails");

    /// <summary>Every physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        if(!all.TryGetValue(ac,out var list)) {
            list=new();
            foreach(var s in ac._obp._systems)
                if(s is WeaponSystem w && w._vwp?._systemName is "PWMk1_RAILGUN" or "PWMk1_ORB" or Spheres.BlameId or SuperRail.Id or "PWMk1_AAM" or "PWMk1_VLS" or "PWMk1_406") list.Add((WeaponSystem)s);
            all.Add(ac,list);
        }
        foreach(var w in list) {
            var mag=w._vwp._associatedMagazine;
            if(w.Inoperable.Value || w._isOffline || mag==null) continue;
            // What a reload is to load must be in the magazine from its first moment: with an empty one the game ends it at once, with nothing loaded.
            if(w is WeaponSystemLauncher || mag.IsEmpty()) Refill.Add(mag,w is WeaponSystemLauncher || w._vwp._systemName is "PWMk1_ORB" or Spheres.BlameId or "PWMk1_406"?int.MaxValue:1);
            if(w._isReloading || mag.IsEmpty() || w._vwp._systemName=="PWMk1_VLS") continue;      // the BML-U launcher reloads by itself; it is here so that loaded + magazine is always 82
            if(w is WeaponSystemGun gun) { if(gun._sharedLoadedAmmoCount<1) gun.StartReload(); }
            else if(!w._executingEngageTask && !w._isAutoEngaging && w.getOnWeaponAmmunition() is { } ammo) topUp?.Invoke(w,new object[]{ammo});
        }
    }
}

// The nose gun's shell flies straight at its target. At anything lower than the gun the game leaves gravity aside and draws a
// parabola from the gun's height to the target's: from 6000 ft 457 m above the straight line. The way it has for air targets is the straight line with the shell's own small gravity.
[HarmonyPatch(typeof(Projectile),nameof(Projectile.fire))]
internal static class FlatShellPatch
{
    static void Postfix(Projectile __instance, ref bool ____canReachMaxHeight)
    {
        if(__instance._pp?._ammunitionFileName=="pwmk1_cal_406mm") ____canReachMaxHeight=false;
    }
}

// These two systems deploy plugin effects. A ship turret's ballistic solution and
// alignment do not control their launch direction. The caller still checks LOS.
[HarmonyPatch(typeof(WeaponSystemGun),"AlignTurret")]
internal static class BeamAimPatch
{
    static bool Prefix(WeaponSystemGun __instance, Vector3 __0, ref bool __result)
    {
        var gun=__instance;
        var id=gun._vwp?._systemName;
        var spheres=Spheres.Of(id);
        if(id!="PWMk1_RAILGUN" && spheres==null && id!=SuperRail.Id) return true;
        __result=false;
        if(GameTime.IsPaused() || gun._ammoForEngage==null || gun._targetObject==null || gun._isReloading) return false;
        var delta=__0-gun._baseObject.transform.position;
        float metres=delta.magnitude/BossWeapons.M;
        // The spheres stay where they are let go and fire five seconds later: with a little less than their reach the target is still in it (0.39.0; it was 120 km, and they found nothing).
        if(metres>(spheres?.Range??Pulse.Reach)) return false;
        gun._solutionVector=delta.normalized;
        gun._solutionCalculated=true;
        gun._projectileToTargetTime=metres/(id=="PWMk1_RAILGUN"?Pulse.Speed:id==SuperRail.Id?SuperRail.Speed:2000);
        gun._solution=1;
        __result=true;
        return false;
    }
}

// Use the game's unbounded sensor result. Terrain, arcs and kinematics are separate checks.
[HarmonyPatch(typeof(ObjectBase),nameof(ObjectBase.GetSensorRange))]
internal static class SensorLimitPatch
{
    static bool Prefix(ObjectBase __instance, ref ObjectBase.EstimatedSensorRangeData __result)
    {
        if(!Entry.IsPw(__instance._obp)) return true;
        __result=new ObjectBase.EstimatedSensorRangeData {
            SensorData=SensorSystem.SensorDistanceData.Unlimited,
            WeaponSensorLimit=float.MaxValue, UnscreenedWeaponSensorLimit=float.MaxValue,
            UnscreenedSensorDistance=float.MaxValue
        };
        return false;
    }
}

[HarmonyPatch(typeof(ObjectBase),nameof(ObjectBase.GetLocalAirTargetVisibilityRange))]
internal static class AirLimitPatch
{
    static bool Prefix(ObjectBase __instance, ref float __result)
    {
        if(!Entry.IsPw(__instance._obp)) return true;
        __result=float.MaxValue;
        return false;
    }
}

[HarmonyPatch(typeof(ObjectBase),nameof(ObjectBase.CrewVisionBlocksAmmo))]
internal static class CrewLimitPatch
{
    static bool Prefix(ObjectBase __instance, ref bool __result)
    {
        if(!Entry.IsPw(__instance._obp)) return true;
        __result=false;
        return false;
    }
}

[HarmonyPatch(typeof(WeaponSystem),nameof(WeaponSystem.IsVisionRequirementMet))]
internal static class VisionLimitPatch
{
    static bool Prefix(WeaponSystem __instance, ref float __1, ref bool __result)
    {
        if(!Entry.IsPw(__instance._baseObject?._obp)) return true;
        __1=0;
        __result=true;
        return false;
    }
}
