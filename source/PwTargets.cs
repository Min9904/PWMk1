using HarmonyLib;
using SeaPower;

namespace PWMk1;

internal static class PwTargets
{
    internal static bool Offensive(string id) => id is "pwmk1_aim-9x" or "pwmk1_swarm"
        or "pwmk1_cal_406mm" or "pwmk1_cal_20mm_ciws" or "pwmk1_railgun" or "pwmk1_superrail" or "pwmk1_orb" or Spheres.BlameAmmo;

    internal static bool Live(ObjectBase u)
    {
        if(u==null || u.IsDestroyed || u._externalDestructionNotified || u._isUndetectable) return false;
        if(u is WeaponBase w)
            return w.isLaunched() && (w is Missile or UnguidedRocket or Torpedo or ASROC or RBU ||
                w is Bomb && w.isAirTarget());
        return u is Aircraft or Helicopter or Vessel or Submarine or LandUnit;
    }

    internal static bool Hostile(ObjectBase host,ObjectBase target)
        => host!=null && host._taskforce!=null && Live(target) && target._taskforce!=null &&
           target._taskforce!=host._taskforce && host._taskforce.RelationshipTo(target._taskforce)==RelationsState.Hostile;
}

// All overloads for ammunition names forward to this overload. Keep the normal
// reach, magazine and arc checks, which are evaluated separately by the game.
[HarmonyPatch]
internal static class PwTargetPatch
{
    static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(ObjectBase),
        nameof(ObjectBase.DoesAmmoMatchTarget),new[]{typeof(AmmunitionParameters),typeof(ObjectBase),
        typeof(bool).MakeByRefType(),typeof(bool)});

    static bool Prefix(ObjectBase __instance,AmmunitionParameters __0,ObjectBase __1,ref bool __2,ref bool __result)
    {
        if(!Entry.IsPw(__instance._obp) || __0==null || __1==null) return true;
        var id=__0._ammunitionFileName;
        if(id=="pwmk1_cordium" || id==Eufb.Ammo)
        {
            if(__1 is not Submarine && Cordium.CanTarget(__1)) return true;
            __2=false;
            __result=__1 is Submarine && PwTargets.Live(__1) && Beam.Eligible(__1,__instance._taskforce);
            return false;
        }
        if(!PwTargets.Offensive(id) || !PwTargets.Live(__1)) return true;
        __2=false;
        __result=Beam.Eligible(__1,__instance._taskforce);
        return false;
    }
}

// The stock seeker independently rejects missiles that have airborne targets.
[HarmonyPatch(typeof(SeekerBase),"isValidTarget")]
internal static class PwSeekerPatch
{
    // A BML-U has its own target and takes no other while that lives (0.41.0): all others are turned down here, before the game looks at them. 82 missiles asked about everything on the map, 12,000 times a
    // frame, and with that took a sixth of it (measured 12-31: 27 of 175 ms). Chaff goes on to the game's own test.
    static bool Prefix(WeaponBase ____ammoObject,ObjectBase __0,ref bool __result)
    {
        if(____ammoObject is not Missile m || !NeedleHoming.Is(m) || !__0 || __0._type==ObjectBase.ObjectType.Chaff) return true;
        var target=m.CurrentIntendedTargetObject;
        if(ReferenceEquals(__0,target) || !PwTargets.Live(target) || !Entry.IsPw(m._launchPlatform?._obp)) return true;
        __result=false;
        return false;
    }

    static void Postfix(SeekerBase __instance,WeaponBase ____ammoObject,ObjectBase __0,ref bool __result,bool __runOriginal)
    {
        if(!__runOriginal) return;                   // turned down above
        var id=__instance._ap?._ammunitionFileName;
        if(id=="pwmk1_cordium" || id==Eufb.Ammo)
        {
            __result=__result && Cordium.CanTarget(__0);
            return;
        }
        if(id!="pwmk1_swarm" && id!=Stdm.Ammo) return;
        if(____ammoObject==null || __0==null || !Entry.IsPw(____ammoObject._launchPlatform?._obp)) return;
        // The STDM sees all round, also the aircraft that fired it: only its target counts, and once that is gone any other hostile.
        if(id==Stdm.Ammo && __0!=____ammoObject.CurrentIntendedTargetObject &&
           (PwTargets.Live(____ammoObject.CurrentIntendedTargetObject) || !PwTargets.Hostile(____ammoObject,__0))) { __result=false; return; }
        // Each BML-U stays with the target it was dealt while that lives: the strongest echo drew the whole salvo to the biggest ship (0.41.0). Chaff still works.
        if(id=="pwmk1_swarm" && __0!=____ammoObject.CurrentIntendedTargetObject && PwTargets.Live(__0) && PwTargets.Live(____ammoObject.CurrentIntendedTargetObject)) { __result=false; return; }
        if(__0 is WeaponBase && PwTargets.Live(__0))
            __result=__0._hasControl && __0._sensorData!=null && Beam.Eligible(__0,____ammoObject._taskforce);
    }
}
