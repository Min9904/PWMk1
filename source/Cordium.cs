using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

// Keep the game's launch, damage, interception and ammunition accounting.
[HarmonyPatch(typeof(Missile),nameof(Missile.Container_Launch))]
internal static class CallPatch
{
    static void Prefix(Missile __instance, ref ObjectBase __0, ref Vector3 __1, WeaponSystem __3)
    {
        if(__3?._vwp?._systemName!="PWMk1_CORDIUM") return;
        Cordium.Call(__instance,__3,ref __0,ref __1);
    }

    static void Postfix(Missile __instance)
    {
        try { Racks.Released(__instance); }
        catch(System.Exception e) { Entry.Log?.LogWarning("racks: "+e.Message); }
        if(Eufb.Is(__instance)) Eufb.Dropped(__instance);
    }
}

[HarmonyPatch(typeof(Missile),nameof(Missile.CalcEstimatedTargetPosition))]
internal static class CoursePatch
{
    static bool Prefix(Missile __instance) => !Cordium.Guide(__instance) && !Depth.Guide(__instance);
}

[HarmonyPatch(typeof(Missile),nameof(Missile.Destruction))]
internal static class BurstPatch
{
    static bool Prefix(Missile __instance,Vector3 __0,ObjectBase __2,bool __3)
    {
        if(__instance.IsDestroyed) return true;
        if(Eufb.Is(__instance)) {
            if(__2==null && !__3 && __0.y>Needles.Surface(__0)+30*BossWeapons.M) return false;      // target lost, in the air: the bomb falls on
            Eufb.Ended(__instance,__0);
        }
        else if(Depth.Ours(__instance) && __instance._ap._ammunitionFileName!="pwmk1_cordium") Depth.Burst(__0,__instance._ap,__instance._launchPlatform);
        if(__instance._ap?._ammunitionFileName=="pwmk1_cordium") Cordium.Resolve(__instance,__0,
            __2!=null || __3 || (!__instance._externalDestructionNotified && __0.y<=5*BossWeapons.M));
        return true;
    }
}

[HarmonyPatch(typeof(Missile),nameof(Missile.destroyObject))]
internal static class InterceptPatch
{
    static void Prefix(Missile __instance)
    {
        if(__instance._ap?._ammunitionFileName=="pwmk1_cordium")
            Cordium.Resolve(__instance,__instance.transform.position,false);
    }
}

internal sealed class Cordium : MonoBehaviour
{
    internal const float Kill = 3704;           // metres round a hit in which nothing is left: 2 nm
    const float M=BossWeapons.M;
    const int Group=3;
    const float Search=SwarmSpreadPatch.Vicinity*1852*M;            // 10 nm as for the BML-U (0.42.0, was 12 km)
    internal const float Start=60*1852;   // metres from the aim point where they come in (0.47.0, was 46 km): never nearer than 50 nm to a target, at the edge of the search too
    static readonly Dictionary<Missile,Cordium> active=new();
    static readonly Dictionary<WeaponSystem,Cordium> loading=new();
    sealed class Flight
    {
        public ObjectBase target;
        public CordiumLight glow;
        public AudioSource hum;
        public int index;
        public double dodgeUntil,check,launched;
        public float alarm,threat;
    }
    readonly Dictionary<Missile,Flight> flights=new();
    readonly List<ObjectBase> targets=new();
    WeaponSystem launcher;
    Taskforce side;
    GeoPosition anchor;
    Vector3 center => anchor.ToUnity();
    Vector3 front;
    int sent,expected,gone;
    double last;
    bool broke;

    // They come in as calm groups of three lights (source2.mp4 10:26 - 11:06) and manoeuvre when they have a reason to:
    // an interceptor is after them, or the final approach has begun. Then each breaks away on its own: corkscrews one way,
    // corkscrews the other way, or weaves. Hardest with the interceptor close; straight again just before the hit.
    const float Hunted=10000*M, Close=3800*M, Final=9500*M, Full=7000*M, Loose=2700*M, Straight=1300*M, Wild=36, Panic=50, Floor=140*M;

    internal const float Most=.6f;      // share of the missiles that must be gone before the world changes

    internal static bool CanTarget(ObjectBase unit) => unit is Vessel or LandUnit or Submarine;

    bool Valid(ObjectBase u) => CanTarget(u) && Beam.Eligible(u,side) &&
        (u.transform.position-center).sqrMagnitude<=Search*Search;

    void Collect(ObjectBase first)
    {
        // Dealt out as the BML-U (0.42.0): the ordered target, then every enemy round it, nearest first, one missile each in turn; neutrals after all enemies.
        targets.Clear();
        var middle=center;
        float Cost(ObjectBase u) => (u.transform.position-middle).magnitude+(side.RelationshipTo(u._taskforce)==RelationsState.Hostile?0:1e6f);
        foreach(var u in Beam.Units()) if(u!=first && Valid(u)) targets.Add(u);
        targets.Sort((a,b)=>Cost(a).CompareTo(Cost(b)));
        if(Valid(first)) targets.Insert(0,first);
    }

    ObjectBase Pick(int i)
    {
        targets.RemoveAll(u=>!Valid(u));
        if(targets.Count==0) Collect(null);
        return targets.Count==0?null:targets[i%targets.Count];
    }

    internal static void Call(Missile missile,WeaponSystem ws,ref ObjectBase target,ref Vector3 aim)
    {
        double now=GameTime.missionElapsedTime;
        if(!loading.TryGetValue(ws,out var wave) || !wave || wave.sent>=wave.expected)
        {
            wave=new GameObject("PW Cordium strike").AddComponent<Cordium>();
            loading[ws]=wave;
            wave.launcher=ws;
            wave.side=ws._baseObject._taskforce;
            wave.anchor=new GeoPosition(target!=null?target.transform.position:aim);
            wave.front=Vector3.ProjectOnPlane(target!=null?target.transform.forward:wave.center-ws._baseObject.transform.position,Vector3.up).normalized;
            if(wave.front==Vector3.zero) wave.front=Vector3.forward;
            wave.expected=ws._vwp._salvoFireAmount;
            wave.Collect(target);
            Sfx.Ride(ws._baseObject.transform,default,"pwmk1/calamity_launch",1,10,false,15);       // the call, heard at the aircraft
            Entry.Log?.LogInfo($"Cordium call: {wave.expected} missiles, {wave.targets.Count} targets");
        }
        int i=wave.sent++, rank=i/(3*Group), lane=i%Group-1;
        wave.last=now;
        target=wave.Pick(i);
        aim=target!=null?target.transform.position:wave.center;
        var radial=Quaternion.AngleAxis((i/Group%3-1)*90,Vector3.up)*wave.front;
        var start=wave.center+radial*((Start+rank*2100)*M)+Vector3.Cross(Vector3.up,radial)*(lane*430*M);
        start.y=Mathf.Max(start.y,0)+(3300+rank*300+lane*110)*M;
        missile.transform.SetPositionAndRotation(start,Quaternion.LookRotation(aim-start));
        active[missile]=wave;
        if(i%(3*Group)==0) Sfx.Ride(missile.transform,default,"pwmk1/calamity_launch",1,30,false,60);
        wave.flights[missile]=new Flight { target=target,index=i,glow=CordiumLight.Attach(missile.transform,i*2.4f),launched=now,hum=Hum(missile.transform,i) };
    }

    /// <summary>The engine: the roar that swells in the video while they come in (tools/passing.py). The first of each three carries it, the others are quieter and give way.</summary>
    static AudioSource Hum(Transform missile,int i)
    {
        try
        {
            var s=Sfx.Ride(missile,default,"pwmk1/cordium_engine",i%Group==0?1:.5f,16,true,i%Group==0?45:150);
            if(!s) return null;
            s.pitch=Random.Range(.93f,1.07f);
            s.time=Random.Range(0,s.clip.length*.95f);          // 36 of them in step would sound like one
            return s;
        }
        catch(System.Exception e) { Entry.Log?.LogWarning("Calamity engine: "+e.Message); return null; }
    }

    static void Still(Flight f) { if(f.hum) Object.Destroy(f.hum.gameObject); }

    internal static bool Guide(Missile m)
    {
        if(!active.TryGetValue(m,out var wave)) return false;
        var f=wave.flights[m];
        NeedleRadar.Step(m);                             // its radar is on all the way (0.47.0)
        if(!wave.Valid(f.target)) f.target=wave.Pick(f.index);
        var t=f.target;
        if(m.CurrentIntendedTargetObject!=t)
        {
            if(m.CurrentIntendedTargetObject!=null) m.CurrentIntendedTargetObject._incomingWeapons.Remove(m);
            m.CurrentIntendedTargetObject=t;
            if(t!=null && !t._incomingWeapons.Contains(m)) t._incomingWeapons.Add(m);
        }
        var p=t!=null?t.transform.position:wave.center;
        p.y=Mathf.Max(p.y,-3*M);                         // a submerged submarine: to the water above it (Depth)
        double now=GameTime.missionElapsedTime;
        if(now>=f.check)
        {
            f.check=now+.18;
            float nearest=Hunted;
            foreach(var w in m._incomingWeapons)
                if(w!=null && !w.IsDestroyed && w.CurrentIntendedTargetObject==m)
                    nearest=Mathf.Min(nearest,(w.transform.position-m.transform.position).magnitude);
            if(nearest<Hunted) { f.dodgeUntil=now+1.5; f.threat=nearest<Close?1:.55f; }
        }
        m._currentKnownTargetPosition=p;
        m._lastKnownTargetVelocity=t!=null?t.UnityVelocityVector:Vector3.zero;
        return true;
    }

    /// <summary>Bends the course of a Cordium missile: aim is the point the game wants it to fly to.</summary>
    internal static void Weave(Missile m,ref Vector3 aim)
    {
        if(!active.TryGetValue(m,out var wave) || !wave.flights.TryGetValue(m,out var f)) return;
        var at=m.transform.position;
        var to=aim-at;
        float range=to.magnitude;
        double now=GameTime.missionElapsedTime;
        float age=(float)(now-f.launched);
        var goal=f.target!=null?f.target.transform.position:wave.center;
        float left=(goal-at).magnitude;
        f.alarm=Mathf.MoveTowards(f.alarm,now<f.dodgeUntil?f.threat:0,GameTime.fixedDeltaTime*2);
        float strength=Mathf.Max(1-Fx.Smooth(Full,Final,left),Mathf.Clamp01(f.alarm*1.5f))*Fx.Smooth(Straight,Loose,left);
        if(strength<.01f || range<1e-4f) return;
        var ahead=to/range;
        var side=Vector3.Cross(Vector3.up,ahead).normalized;
        if(side==Vector3.zero) return;
        var over=Vector3.Cross(ahead,side);
        float swing=Mathf.Lerp(Wild,Panic,f.alarm)*strength, own=f.index*2.39996f;
        float t=age*(1.35f+.3f*Fx.Hash(f.index*13)), yaw, pitch;
        switch(f.index%3)
        {
            case 0: yaw=Mathf.Cos(t+own); pitch=.8f*Mathf.Sin(t+own); break;
            case 1: yaw=.8f*Mathf.Sin(t*1.1f+own)+.35f*Mathf.Sin(t*2.3f+own*2); pitch=.55f*Mathf.Sin(t*1.7f+own); break;
            default: yaw=Mathf.Cos(t+own); pitch=-.8f*Mathf.Sin(t+own); break;
        }
        // with an interceptor behind it: a hard break on top, a new direction every 0.7 s
        if(f.alarm>0)
        {
            int k=f.index*7+(int)(now/.7)*11;
            yaw+=f.alarm*.7f*(Fx.Hash(k)*2-1);
            pitch+=f.alarm*.5f*(Fx.Hash(k+1)*2-1);
        }
        var way=Quaternion.AngleAxis(yaw*swing,over)*Quaternion.AngleAxis(pitch*swing,side)*ahead;
        if(way.y<0 && m.AltitudeOverClutter<Floor) way.y=.12f;      // never into the sea by its own manoeuvre
        aim=at+way.normalized*range;
    }

    internal static void Resolve(Missile m,Vector3 at,bool hit)
    {
        if(!active.TryGetValue(m,out var wave)) return;
        active.Remove(m);
        if(wave.flights.TryGetValue(m,out var f)) { if(f.glow) f.glow.End(); Still(f); }
        wave.flights.Remove(m);
        wave.gone++;
        try { if(m) { CordiumBlast.Spawn(at,!hit); RedWorld.Flash(at,hit?1:.6f); } }
        catch(System.Exception e) { Entry.Log?.LogWarning("Cordium blast: "+e.Message); }
        // a hit destroys everything within 2 nm and does less and less out to 2.4 (0.36.0, was 285 / 700 m); one that is shot down only what its fire covers
        try { if(m) Ruin.Blast(at,hit?Kill:200,hit?Kill*1.2f:500,m._ap,m._launchPlatform,"Calamity blast"); }
        catch(System.Exception e) { Entry.Log?.LogWarning("Calamity damage: "+e.Message); }
        if(!wave.broke && wave.gone>=Mathf.CeilToInt(wave.expected*Most)) wave.Break(m?at:wave.center);
    }

    void Break(Vector3 at)
    {
        broke=true;
        Entry.Log?.LogInfo($"Cordium strike: {gone} of {expected} missiles gone, the sky breaks");
        RedWorld.Begin(at);
    }

    void Update()
    {
        double now=GameTime.missionElapsedTime;
        if(now<last || side==null) { Destroy(gameObject); return; }
        Missile lost=null;
        foreach(var pair in flights)
            if(!pair.Key || pair.Key.IsDestroyed || !pair.Key.isLaunched()) { lost=pair.Key; break; }
        if(!ReferenceEquals(lost,null)) Resolve(lost,lost?lost.transform.position:center,false);
        if(flights.Count!=0 || (sent<expected && now-last<5)) return;
        Entry.Log?.LogInfo($"Cordium strike resolved: {sent} missiles");
        if(!broke) Break(center);
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        if(!ReferenceEquals(launcher,null) && loading.TryGetValue(launcher,out var current) && current==this) loading.Remove(launcher);
        foreach(var pair in flights) { active.Remove(pair.Key); if(pair.Value.glow) pair.Value.glow.End(); Still(pair.Value); }
    }
}

// Keep the tactical contact icon available for interception, without a text label.
[HarmonyPatch(typeof(SeapowerUI.MapLabelRegistry),nameof(SeapowerUI.MapLabelRegistry.SetAnchor))]
internal static class QuietContactPatch
{
    static bool Prefix(SeapowerUI.MapLabelCandidate __0)
        => __0.Descriptor!=SeapowerUI.MapLabelDescriptors.Contact ||
           __0.Content is not SeapowerUI.MapUnitViewModel view ||
           view.Unit?.BaseObject is not Missile m || m._ap?._ammunitionFileName!="pwmk1_cordium";
}

// The native active seeker can prefer an echo over the intended target, even
// with TargetMemory. Keep the assigned non-allied unit during terminal flight.
[HarmonyPatch(typeof(WeaponBase),nameof(WeaponBase.CurrentTarget),MethodType.Getter)]
internal static class StrikeTargetPatch
{
    static bool Prefix(WeaponBase __instance,ref ObjectBase __result)
    {
        if(__instance._ap?._ammunitionFileName!="pwmk1_cordium") return true;
        var target=__instance.CurrentIntendedTargetObject;
        __result=Cordium.CanTarget(target)?target:null;
        return false;
    }
}
