using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

// The barrel callback runs once per actual shot, after the native magazine debit. The nose guns only get their sound here; flash and smoke are the game's own (0.30.1).
[HarmonyPatch(typeof(GunBarrel), "LaunchProjectile")]
internal static class BarrelPatch
{
    // the game's muzzle flash brings a gun sound of its own along (M39): silent, the mod's is played
    static void Finalizer(bool __state) { if (__state) Hush.End(); }

    static bool Prefix(WeaponSystemGun ____vwsg, Ammunition __0, Vector3 __1, out bool __state)
    {
        __state = false;
        var gun = ____vwsg;
        string id = gun?._vwp?._systemName;
        var spheres = Spheres.Of(id);
        if (spheres == null && id != "PWMk1_RAILGUN" && id != "PWMk1_406" && id != SuperRail.Id) return true;
        try
        {
            if (gun._baseObject is not Aircraft ac || !Entry.IsPw(ac._obp)) return true;
            Entry.Log?.LogInfo($"PW-Mk1 fired {id}");
            if (id != "PWMk1_406") OneShot.Fired(gun);
            var dir = gun._solutionVector.normalized;
            if (dir == Vector3.zero) dir = ac.transform.forward;
            if (spheres != null)
            {
                if (!gun._isAutoEngaging)
                {
                    BlueCluster.Deploy(ac, __0._ap, gun._targetObject, spheres);
                    for (int i = 1; i < spheres.Count; i++) gun.ConsumeRound(__0._ap._ammunitionFileName);       // all go at once; the first is counted by the game
                }
                return false;
            }
            if (id == "PWMk1_406")
            {
                Hush.Begin();
                __state = true;
                Sfx.Ride(ac.transform, __1, "pwmk1/nose_gun_shot", 1, 4, false, 12);          // 32 voices are all the game has; with 170 the ships' engines (128) took every one of them (0.31.1)
                return true;
            }
            RailBurst.StartBurst(ac,gun._targetObject,__1,dir,__0._ap,id==SuperRail.Id);
        }
        catch (Exception e) { Entry.Log?.LogWarning("barrel: " + e); }
        // The beam replaces the delayed projectile, avoiding a second impact.
        return id == "PWMk1_406";
    }
}

internal static class Beam
{
    const float M = BossWeapons.M;
    static Material light;
    static Effect impact;
    internal static Material Light
    {
        get
        {
            if (!light) light = new Material(Shader.Find("Sprites/Default"));
            return light;
        }
    }

    internal static bool Eligible(ObjectBase u, Taskforce side)
        => u != null && !u.IsDestroyed && !u._externalDestructionNotified && u._taskforce != null &&
           u._taskforce != side && side.RelationshipTo(u._taskforce) != RelationsState.Friendly;

    internal static List<ObjectBase> Units()
    {
        var all = new List<ObjectBase>();
        foreach (var tf in new[]{Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce})
        {
            if (tf == null) continue;
            all.AddRange(tf._taskforceVessels);
            all.AddRange(tf._taskforceAircraft);
            all.AddRange(tf._taskforceHelicopters);
            all.AddRange(tf._taskforceLandUnits);
            all.AddRange(tf._taskforceSubmarines);
            all.AddRange(tf._taskforceWeapons);
        }
        return all;
    }

    internal static void Explosion(Vector3 at)
    {
        if (impact == null)
        {
            var ini = Utils.openIniFile("", "assets/pwmk1/pwmk1_death.ini");
            if (ini != null) impact = new Effect(ini, "Particles", "BeamImpact");
        }
        if (impact != null && impact._isAvailable)
            SvEffects.Track(Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(impact, at, Quaternion.identity, true, 1f)), 20);
    }
}

/// <summary>
/// The Railgun Spheres (Energy Orbs until 0.30.0). Nine lights stay where the aircraft lets them go, scattered all round it. After five seconds each fires five rail beams from its
/// centre, all 45 of them aimed (27 aimed and 18 at random before that). In the last two seconds the railgun's arcs play around each centre.
/// </summary>
internal sealed class BlueCluster : MonoBehaviour
{
    const float M = BossWeapons.M;
    internal const float Reach = Pulse.Reach;       // metres, 44 nm (0.44.0, was 14.7): how far off a target may be, and how far a beam goes
    const int Aimed = 5;
    const float Charge = 5, Arcs = 2, ArcSize = 8;             // seconds between letting go and firing, seconds of arcs before it, how much bigger than the railgun's
    Spheres kind;
    int Count => kind.Count;
    Aircraft owner;
    Taskforce side;
    double launch;
    AmmunitionParameters ammo;
    Anchor place;
    Glower[] lights;
    RailCharge[] arcs;
    bool charging;
    ObjectBase ordered;
    Vector3 toward;                 // from here to the target of the order, its last place once it is gone

    internal static void Deploy(Aircraft ac, AmmunitionParameters ammo, ObjectBase ordered, Spheres kind)
    {
        var group = SvEffects.Track(new GameObject("PW railgun spheres").AddComponent<BlueCluster>());
        group.kind = kind;
        group.lights = new Glower[kind.Count];
        group.arcs = new RailCharge[kind.Count];
        group.owner = ac;
        group.side = ac._taskforce;
        group.launch = GameTime.missionElapsedTime;
        group.ammo = ammo;
        // They stay where they were let go: the aircraft flies on, the lights hang there, then fire at what is in reach.
        group.transform.position = ac.transform.position - ac.transform.up * (3*M);
        group.place = Anchor.At(group.transform.position);
        group.ordered = ordered;
        group.toward = ordered ? ordered.transform.position - group.transform.position : ac.transform.forward * (Reach*M);
        group.transform.localScale = Vector3.one*.004f;
        Entry.Log?.LogInfo($"Railgun spheres deployed from {ac.name}: {kind.Count}, size {kind.Size}");
        var spread = UnityEngine.Random.rotationUniform;
        for(int i=0;i<kind.Count;i++)
        {
            var offset = Way(i,kind.Count,spread)*(UnityEngine.Random.Range(kind.Near,kind.Far)*M);       // all round the aircraft, above and below too
            offset.y = Mathf.Max(offset.y, Needles.Surface(group.transform.position+offset)+60*kind.Size*M-group.transform.position.y);
            group.lights[i] = Glower.Create(group.transform, offset, i*2, kind.Size);
        }
    }

    /// <summary>Blame Monarch spares nobody but the aircraft that fires it. Weapons of its own side are no targets: the slugs pass through them.</summary>
    bool Anyone(ObjectBase u) => u && u!=owner && !u.IsDestroyed && !u._externalDestructionNotified && u._taskforce!=null && !(u is WeaponBase && u._taskforce==side);

    /// <summary>Directions over the whole sphere: evenly spread (golden spiral), each a little off its place and all turned at random.</summary>
    static Vector3 Way(int i,int of,Quaternion turn)
    {
        float y=1-(i+UnityEngine.Random.value)*2/of, a=(i+UnityEngine.Random.Range(-.3f,.3f))*2.39996f, r=Mathf.Sqrt(Mathf.Max(0,1-y*y));
        return turn*new Vector3(r*Mathf.Cos(a),y,r*Mathf.Sin(a));
    }

    void Update()
    {
        float age=(float)(GameTime.missionElapsedTime-launch);
        if(age<0 || side==null) { Destroy(gameObject); return; }
        if(place.Moved(out var at)) transform.position=at;
        if(ordered && !ordered.IsDestroyed) toward=ordered.transform.position-transform.position;
        transform.localScale=Vector3.one*Mathf.SmoothStep(.004f,1f,age/1.6f);
        if(!charging && age>=Charge-Arcs)
        {
            charging=true;
            for(int i=0;i<Count;i++) arcs[i]=RailCharge.Attach(lights[i].transform,Vector3.zero,Charge-age,ArcSize*kind.Size,true,kind.Arcs);
        }
        if(age<Charge) return;
        enabled=false;
        try
        {
            var targets=new List<ObjectBase>();
            foreach(var u in Beam.Units())
                if(kind.Endless ? Anyone(u) : Beam.Eligible(u,side) && (u.transform.position-transform.position).magnitude <= Reach*M)
                    targets.Add(u);
            bool Real(ObjectBase u)=>u==ordered || u is not WeaponBase && side.RelationshipTo(u._taskforce)==RelationsState.Hostile;       // ships, aircraft and land targets before missiles (0.48.0)
            float Cost(ObjectBase u)=>(u.transform.position-transform.position).magnitude+(side.RelationshipTo(u._taskforce)==RelationsState.Hostile || !kind.Endless && Real(u)?0:1e6f)+(kind.Endless || Real(u)?0:1e5f);
            targets.Sort((a,b)=>Cost(a).CompareTo(Cost(b)));       // enemies first, nearest first
            var open=new List<ObjectBase>();                       // the first 45 that no hill hides from here (0.45.1)
            var clock=System.Diagnostics.Stopwatch.StartNew();                                // a line across the whole map takes milliseconds to follow: after 40 of them the rest goes unchecked
            foreach(var u in targets) if(open.Count<Count*Aimed && (clock.ElapsedMilliseconds>40 || Ground.Clear(transform.position,u.transform.position))) open.Add(u);
            if(open.Count>0) targets=open;
            if(!kind.Endless && targets.Count>0)
            {
                int real=targets.FindAll(Real).Count;                // they come first in the list
                targets.Sort((a,b)=>Cost(a).CompareTo(Cost(b)));
                targets=SwarmSpreadPatch.Deal(real,targets.Count-real,Count*Aimed).ConvertAll(i=>targets[i]);
                Entry.Log?.LogInfo($"PW-Mk1 railgun spheres: {targets.FindAll(u=>u is not WeaponBase).Count} of {targets.Count} slugs for {real} targets, the rest for weapons in the air");
            }
            Sfx.Boom("pwmk1/sphere_fire",transform.position,2,3000,14);                     // 0.31.2, clean room: tools/sfx.py
            Sfx.Boom("pwmk1/rail_barrage",transform.position,2,3000,16);                   // 0.31.0
            if(kind.Size>2) { Sfx.Boom("pwmk1/eufb_blast",transform.position,3,40000,0); Shake.At(transform.position,6,40000,9); }     // as the bomb itself (BlastWave)
            else Shake.At(transform.position,1.5f,2500,1);
            var struck = new HashSet<ObjectBase>();
            var tally = new Dictionary<ObjectBase,int>();
            var sent = new Dictionary<ObjectBase,int>();           // slugs for each target so far
            bool few = !kind.Endless && new HashSet<ObjectBase>(targets.FindAll(u=>u is not WeaponBase)).Count < Pulse.Few;
            // With nothing in reach any more they fire at the place of the ordered target (0.39.0): no beam at all looked broken.
            for(int i=0;i<Count*Aimed;i++)
            {
                var start=lights[i%Count].transform.position;
                var target=targets.Count>0 ? targets[i%targets.Count] : null;
                float gap=target ? Vector3.Distance(start,target.transform.position)/M : 0, far=kind.Flight(gap), speed=kind.Speed(gap);
                var way=target ? Pulse.Aim(start,target,speed,far) : transform.position+toward+UnityEngine.Random.insideUnitSphere*(400*M)-start;
                if(few && target)
                {
                    sent.TryGetValue(target,out int before);
                    sent[target]=before+1;
                    if(before>=5) way=Pulse.Fan(start,target,way,0,750);        // five straight at it, the rest all round it
                }
                Pulse.Launch(owner,start,way,ammo,struck,kind.Size,speed,reach:far,everyone:kind.Endless,tally:tally);
            }
            foreach(var c in arcs) if(c) c.Shot();
        }
        catch(Exception ex) { Entry.Log?.LogWarning("railgun spheres: "+ex); }
        finally
        {
            foreach(var light in lights) if(light) light.Fire();
            Destroy(gameObject);
        }
    }
}
