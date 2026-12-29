using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

[HarmonyPatch(typeof(WeaponSystemCIWS),"AquireTarget")]
internal static class CiwsAcquirePatch
{
    internal static bool IsPw(WeaponSystemCIWS gun) =>
        gun?._vwp?._systemName=="PWMk1_CIWS" && Entry.IsPw(gun._baseObject?._obp);

    static readonly System.Reflection.MethodInfo Stop=AccessTools.Method(typeof(WeaponSystemCIWS),"StopEngage");

    // Prefer an incoming weapon, then other weapons, then the nearest unit.
    // Both mounts may defend against a lone threat but split simultaneous threats.
    internal static int Priority(bool incoming,bool weapon,bool covered)
        => (incoming?0:weapon?2:4)+(covered?1:0);

    static ObjectBase Select(WeaponSystemCIWS gun,float rangeSq)
    {
        var host=gun._baseObject;
        if(host._weaponStatus==ObjectBase.WeaponStatus.Hold || gun._isReloading || gun._isOffline ||
           gun._isEmpty || gun._ammoForEngage==null || host._taskforce==null || rangeSq<=0) return null;
        var origin=gun._vwp._mountObject.transform.position;
        ObjectBase best=null,covered=null;
        foreach(var other in host._obp._ciwsWeapons)
            if(other!=gun && IsPw(other) && !other.Inoperable.Value && !other._isReloading)
                covered=other._currentClosestTarget;
        int priority=int.MaxValue;
        float distance=float.MaxValue;

        void Scan(List<ObjectBase> list)
        {
            for(int i=0;i<list.Count;i++)
            {
                var u=list[i];
                if(!PwTargets.Live(u) || u._taskforce==host._taskforce) continue;
                float d=(u.transform.position-origin).sqrMagnitude;
                if(d>rangeSq || u.isSubmerged()) continue;
                bool incoming=u is WeaponBase w && (w.CurrentIntendedTargetObject==host ||
                    w._seeker?._strongestSensorEcho?._objectBase==host || host._threats.Contains(u));
                int rank=Priority(incoming,u is WeaponBase,u==covered);
                if(u==gun._currentClosestTarget) d*=.85f;
                if(rank>priority || (rank==priority && d>=distance)) continue;
                priority=rank;
                distance=d;
                best=u;
            }
        }
        void Side(Taskforce tf)
        {
            if(tf==null || tf==host._taskforce || host._taskforce.RelationshipTo(tf)!=RelationsState.Hostile) return;
            Scan(tf._taskforceWeapons);
            Scan(tf._taskforceAircraft);
            Scan(tf._taskforceHelicopters);
            Scan(tf._taskforceVessels);
            Scan(tf._taskforceSubmarines);
            Scan(tf._taskforceLandUnits);
        }
        Side(Globals._enemyTaskforce);
        Side(Globals._playerTaskforce);
        Side(Globals._neutralTaskforce);
        return best;
    }

    static bool Prefix(WeaponSystemCIWS __instance,float ____maxRangeSq,ref ObjectBase ____trackedTarget,
        ref double ____trackStartTime,ref Vector3 ____currentAimOffset,ref bool ____moveToRestPosition)
    {
        var gun=__instance;
        if(!IsPw(gun)) return true;
        gun._firePause=0;
        var target=Select(gun,____maxRangeSq);
        if(target==null)
        {
            if(gun._isAutoEngaging || gun._isFiring || gun._currentClosestTarget!=null) Stop.Invoke(gun,null);
            return false;
        }
        if(target!=gun._currentClosestTarget)
        {
            if(gun._isFiring || gun._isAutoEngaging) Stop.Invoke(gun,null);
            gun._currentClosestTarget=____trackedTarget=target;
            ____trackStartTime=GameTime.missionElapsedTime;
            gun._targetAimOffset=____currentAimOffset=Vector3.zero;
            gun._changeAimTime=0;
            gun._aimPosition=target.transform.position;
            gun._currentTargetPoint=default;
            Entry.Log?.LogInfo($"PW CIWS {gun._vwp._sectionName} tracking {target.getUIDAndName()}");
        }
        if(target is LandUnit && (gun._currentTargetPoint._associatedSystems==null ||
            !Utils.IsCurrentTargetPointStillValid(gun._currentTargetPoint)))
            gun._currentTargetPoint=Utils.AssignLandUnitTargetPoint(target,true,gun._baseObject);
        ____moveToRestPosition=false;
        gun._isAutoEngaging=true;
        return false;
    }
}

// The stock CheckTarget drops a missile if it is not pointed at the shooter.
[HarmonyPatch(typeof(WeaponSystemCIWS),"IsAdvancedCiwsExtraTarget")]
internal static class CiwsTrackPatch
{
    static void Postfix(WeaponSystemCIWS __instance,ObjectBase __0,ref bool __result)
    {
        if(CiwsAcquirePatch.IsPw(__instance) && __0 is WeaponBase && PwTargets.Hostile(__instance._baseObject,__0))
            __result=true;
    }
}

[HarmonyPatch(typeof(WeaponSystemCIWS),"HoldFireRangeSqUnity")]
internal static class CiwsRangePatch
{
    static bool Prefix(WeaponSystemCIWS __instance,float ____maxRangeSq,ref float __result)
    {
        if(!CiwsAcquirePatch.IsPw(__instance)) return true;
        __result=____maxRangeSq;
        return false;
    }
}

// No dice against missiles and aircraft (0.23.0): the rounds in Shells.cs hit what they really pass.
[HarmonyPatch(typeof(WeaponSystemCIWS),"ResolveFireTick")]
internal static class CiwsResolvePatch
{
    static bool Prefix(WeaponSystemCIWS __instance,ObjectBase ____burstTarget)
        // The game's own rounds go on applying shell damage to ships and installations.
        => !CiwsAcquirePatch.IsPw(__instance) || ____burstTarget==null || !(____burstTarget is WeaponBase || ____burstTarget.IsAirUnit);
}

[HarmonyPatch(typeof(WeaponSystemCIWS),nameof(WeaponSystemCIWS.OnFixedUpdate))]
internal static class CiwsShellPatch
{
    static bool failed;
    static void Postfix(WeaponSystemCIWS __instance)
    {
        if(failed || !CiwsAcquirePatch.IsPw(__instance)) return;
        try { Shells.Tick(__instance); }
        catch(Exception e) { failed=true; Entry.Log?.LogError("CIWS rounds off: "+e); }
    }
}

// Slow rounds keep the speed of an aircraft at 1700 kn, so it aims in its own frame at everything, not only at air targets.
[HarmonyPatch(typeof(WeaponSystemCIWS),nameof(WeaponSystemCIWS.LeadsInShooterFrame))]
internal static class CiwsLeadPatch
{
    static void Postfix(WeaponSystemCIWS __instance,ObjectBase __0,ref bool __result)
    {
        if(__0!=null && CiwsAcquirePatch.IsPw(__instance)) __result=true;
    }
}

[HarmonyPatch(typeof(CIWS),nameof(CIWS.setMuzzleVelocity))]
internal static class CiwsTracerPatch
{
    // The rounds in Shells.cs replace the game's tracer stream. Sea Power pools the effect: the next owner gets its stream back.
    static readonly ConditionalWeakTable<ParticleSystem,object> Off=new();
    static void Postfix(WeaponSystemCIWS ____baseSystem,ParticleSystem ____tracersStreamPS)
    {
        var ps=____tracersStreamPS;
        if(!ps) return;
        var emission=ps.emission;
        if(CiwsAcquirePatch.IsPw(____baseSystem))
        {
            if(!emission.enabled) return;
            emission.enabled=false;
            Off.Remove(ps);
            Off.Add(ps,Off);
        }
        else if(Off.TryGetValue(ps,out _))
        {
            emission.enabled=true;
            Off.Remove(ps);
        }
    }
}
