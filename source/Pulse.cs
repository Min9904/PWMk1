using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace PWMk1;

internal sealed class Pulse : MonoBehaviour
{
    internal const float Speed = 2720f;
    const float M = BossWeapons.M;
    float radius = BossWeapons.ShellFuzeM*M, speed = Speed, size = 1, blast;      // blast: radius of the explosion at the end, 0 = only the corridor
    internal const float Reach = Speed*30;          // metres: 81.6 km, 44 nm (0.43.0; was a third). The spheres' beams keep BlueCluster.Reach
    float reach = Reach;
    Aircraft owner;
    AmmunitionParameters ammo;
    Vector3 origin, direction;
    double launched, ended = -1;
    float length, safe;             // safe: so far the line is known to be over the ground (Ground)
    bool everyone;                  // aimed at its own side too
    bool dive, asked;               // it goes on under water: something of the enemy is down there in its path
    HashSet<ObjectBase> struck;     // shared by a set of spheres
    readonly HashSet<ObjectBase> ships=new();       // hit by this slug
    Dictionary<ObjectBase,int> tally;               // hits on each ship by this set of spheres so far
    internal const int MostOfASet=9;                // that many slugs of one set count on a ship, one for each sphere
    RailShot shot;                  // the look; outlives this object while its smoke line fades
    static List<ObjectBase> snapshot;
    static int frame = -1;

    internal static Vector3 Aim(Vector3 from, ObjectBase target, float speed=Speed, float reach=Reach)
    {
        Vector3 delta=target.transform.position+Anywhere(target)-from;
        Vector3 velocity=target.UnityVelocityVector;
        float t=0;
        for(int i=0;i<6;i++)
            t=Mathf.Min(reach/speed,(delta+velocity*t).magnitude/(speed*M));
        return (delta+velocity*t).normalized;
    }

    internal const int Few=9;
    /// <summary>
    /// With fewer than Few targets about, a salvo at an aircraft is a fan and not one line (0.48.0): one step
    /// aside beat all of it. from and to: metres beside the point it is aimed at. Ships have theirs along the hull anyway.
    /// </summary>
    internal static Vector3 Fan(Vector3 from, ObjectBase target, Vector3 way, float least, float most)
    {
        if(!target || !target.IsAirUnit || most<=0) return way;
        Vector3 aside=Vector3.Cross(way,UnityEngine.Random.onUnitSphere);
        if(aside.sqrMagnitude<1e-6f) return way;
        float far=Mathf.Max((target.transform.position-from).magnitude,300*M), off=Mathf.Sqrt(Mathf.Lerp(least*least,most*most,UnityEngine.Random.value))*M;
        return (way*far+aside.normalized*Mathf.Min(off,far*.7f)).normalized;
    }

    /// <summary>
    /// Some place along a ship's hull, from its middle (0.48.0). Every slug was aimed at the middle and went off there: the
    /// middle sections died again and again, bow and stern stayed whole, and a ship that only sinks by its sections (the Fog's) never did.
    /// </summary>
    static Vector3 Anywhere(ObjectBase u) => u is Vessel or Submarine ? u.transform.forward*(Half(u)*UnityEngine.Random.Range(-.92f,.92f)) : Vector3.zero;
    static float Half(ObjectBase u) => Mathf.Max(0,u._obp._length)*.5f*M;

    /// <summary>The place on the middle line of a ship's hull that this slug's path passes closest; for anything else its own place.</summary>
    Vector3 Place(ObjectBase u)
    {
        Vector3 at=u.transform.position;
        if(u is not (Vessel or Submarine)) return at;
        Vector3 keel=u.transform.forward, to=origin-at;
        float along=Vector3.Dot(direction,keel), side=1-along*along, half=Half(u);
        if(side<.03f) return at;                    // fired along the ship: it goes through all of it
        return at+keel*Mathf.Clamp((Vector3.Dot(keel,to)-along*Vector3.Dot(direction,to))/side,-half,half);
    }

    internal static void Launch(Aircraft owner, Vector3 origin, Vector3 direction, AmmunitionParameters ammo, HashSet<ObjectBase> struck=null, float size=1, float speed=Speed, float blast=0, float reach=Reach, bool everyone=false, Dictionary<ObjectBase,int> tally=null)
    {
        if(direction.sqrMagnitude<.001f) return;
        var p=new GameObject("PW pulse").AddComponent<Pulse>();
        p.owner=owner;
        p.ammo=ammo;
        p.origin=origin;
        p.direction=direction.normalized;
        p.launched=GameTime.missionElapsedTime;
        p.struck=struck??new HashSet<ObjectBase>();
        p.tally=tally;
        p.size=size;
        p.blast=blast*M;
        p.speed=speed;
        p.reach=reach;
        p.everyone=everyone;
        p.radius*=size;
        p.shot=RailShot.Create(origin,p.direction,size,speed,reach);
        if(everyone) { Brief.On(p.gameObject,Brief.Arrive); Brief.On(p.shot.gameObject,Brief.Arrive); }
    }

    static readonly List<Pulse> flying=new();
    void OnEnable() => flying.Add(this);
    void OnDisable() => flying.Remove(this);

    /// <summary>The slugs of others on their way: place, way (units a second) and how near (units) they do harm. For a jet that wants to get out of the way.</summary>
    internal static IEnumerable<(Vector3 at, Vector3 way, float radius)> Incoming(ObjectBase jet)
    {
        foreach(var p in flying)
            if(p && p.ended<0 && p.owner!=jet && !(p.owner && p.owner._taskforce==jet._taskforce && !p.everyone)) yield return (p.origin+p.direction*p.length,p.direction*(p.speed*M),p.radius);
    }

    /// <summary>The lines that slugs of others have left and that still burn: begin, end, how near they do harm.</summary>
    internal static IEnumerable<(Vector3 a, Vector3 b, float radius)> Burning(ObjectBase jet)
    {
        foreach(var p in flying)
            if(p && p.length>0 && p.owner!=jet && !p.struck.Contains(jet) && !(p.owner && p.owner._taskforce==jet._taskforce && !p.everyone)) yield return (p.origin,p.origin+p.direction*p.length,p.radius);
    }

    void OnDestroy() { RailOnMap.Gone(this); if(shot) shot.End(length/M); }

    void Update()
    {
        try { Advance(); }
        catch(Exception e) { Entry.Log?.LogWarning("PW pulse: "+e); Destroy(gameObject); }
    }

    void Advance()
    {
        double now=GameTime.missionElapsedTime;
        if(now<launched || (ended>=0 && now-ended>=RailShot.Hazard)) { Destroy(gameObject); return; }
        if(shot) origin=shot.Origin;    // the game may have moved the world's origin
        if(frame!=Time.frameCount)
        {
            snapshot=Beam.Units();
            frame=Time.frameCount;
        }
        if(ended<0)
        {
            float next=Mathf.Min(reach*M,(float)(now-launched)*speed*M);
            bool contact=false;
            foreach(var u in snapshot)
            {
                if(!Valid(u)) continue;
                Vector3 delta=Place(u)-origin;
                float along=Vector3.Dot(delta,direction);
                if(along<length || along>next) continue;
                float r=(u is Vessel or Submarine ? 35f : 10f)*size*M;
                if((delta-direction*along).sqrMagnitude>r*r) continue;
                next=along;
                contact=true;
            }
            // hills, the water and the sea floor stop it (0.45.1)
            bool ground=Ground.Meets(origin,direction,ref safe,next,dive,out float stop);
            if(ground && !dive && !asked && (origin+direction*stop).y<Ground.Slack && Ground.Floor(origin+direction*stop)<-Ground.Slack)
            {
                asked=true;
                if(dive=Below(stop)) { safe=stop; ground=Ground.Meets(origin,direction,ref safe,next,true,out stop); }
            }
            if(ground) { next=stop; contact=false; }
            length=next;
            if(contact || ground || now-launched>=reach/speed)
            {
                ended=now;
                if(shot) shot.End(length/M);
                if(blast>0)
                {
                    RailBlast.Big(Top(origin+direction*length),SuperRail.Look);
                    // whole force in the whole radius, and a little beyond it less and less (0.31.1; they only got one shell's worth each)
                    Ruin.Blast(origin+direction*length,blast/M,blast/M*1.2f,ammo,owner,"super railgun");
                }
                else
                {
                    var end=Top(origin+direction*length);
                    RailBlast.Spawn(end,size);
                    if(contact||ground) { if(everyone) Spheres.Nuke(end,owner); else Beam.Explosion(end); }
                }
                if(blast>0 && (contact||ground)) Beam.Explosion(Top(origin+direction*length));
                Entry.Log?.LogInfo($"PW pulse {(ground?dive?"sea floor":"ground or water":contact?"impact":"airburst")} at {now-launched:F2}s, {length/M:F0}m");
            }
        }
        RailOnMap.Show(this,origin,origin+direction*length,size,owner,ended<0,ended<0?1:1-(float)(now-ended)/RailShot.Hazard);
        foreach(var u in snapshot)
        {
            // A set of spheres shares one list, for aircraft and land targets: 45 hits at once would be too many. On a ship MostOfASet of them count (0.48.0; one before that). Blame Monarch has its nukes.
            var list=u is Vessel or Submarine && !everyone ? ships : struck;
            if(!Valid(u) || list.Contains(u)) continue;
            var delta=Place(u)-origin;
            float along=Vector3.Dot(delta,direction);
            if(along<0 || (ended<0 && along>length)) continue;
            if((delta-direction*Mathf.Min(length,along)).sqrMagnitude>radius*radius) continue;
            list.Add(u);
            if(tally!=null && list==ships)
            {
                tally.TryGetValue(u,out int hits);
                if(hits>=MostOfASet) continue;
                tally[u]=hits+1;
            }
            Hit(u);
        }
    }

    // weapons of the own side pass (0.26.0): the corridor, 750 m to each side for the super railgun, destroyed the EUFB and the missiles that had just been let go
    bool Valid(ObjectBase u) => u!=null && u!=owner && !u.IsDestroyed && !u._externalDestructionNotified && !(u is WeaponBase && owner!=null && u._taskforce==owner._taskforce);

    /// <summary>A submerged submarine or a torpedo of somebody else in the path beyond this point.</summary>
    bool Below(float from)
    {
        foreach(var u in snapshot)
        {
            if(!Valid(u) || u.transform.position.y>-3*M || !everyone && owner!=null && u._taskforce==owner._taskforce) continue;
            var delta=u.transform.position-origin;
            float along=Vector3.Dot(delta,direction);
            if(along>from-radius && (delta-direction*along).sqrMagnitude<radius*radius) return true;
        }
        return false;
    }

    /// <summary>A hit under water shows on the surface, one in the ground on top of it.</summary>
    static Vector3 Top(Vector3 at) { at.y=Mathf.Max(at.y,Ground.Surface(at,false)); return at; }

    static int Disabled(ObjectBase u)
    {
        int count=0;
        foreach(var s in u._obp._systems) if(s!=null && s.Inoperable.Value) count++;
        return count;
    }

    void Hit(ObjectBase u)
    {
        if(u is WeaponBase weapon) { if(!Eufb.Is(weapon)) weapon.destroyObject(); return; }
        if(Depth.Down(u))
        {
            Depth.Hull(u,Depth.Share(ammo._ammunitionFileName),origin,ammo,owner);
            Entry.Log?.LogInfo($"PW beam on submarine {u.name} at {-u.transform.position.y/M:0} m, hull {u.Compartments?._limitIntegrity:0}/{u.Compartments?._maxLimitIntegrity:0}");
            return;
        }
        if(u is Vessel || u is Submarine)
        {
            int before=Disabled(u);
            // where it really goes through the hull, on one side or the other
            Vector3 hull=Place(u);
            if((hull-u.transform.position).sqrMagnitude<1e-8f) hull+=Anywhere(u);
            var at=hull+u.transform.right*((UnityEngine.Random.value<.5f?-1:1)*Mathf.Min(8,Half(u)/M*.06f)*M)+Vector3.up*(2*M);
            new Blastzone(ammo,at,direction,owner).CreateExplosion(u);
            Entry.Log?.LogInfo($"PW blast on {u.name}: disabled systems {before} -> {Disabled(u)}, damage {u._overallDamage}, destroyed {u.IsDestroyed}");
            if(ended<0 || Vector3.Distance(origin+direction*length,at)>Mathf.Max(radius,blast)) { RailBlast.Spawn(at,.7f*size); Beam.Explosion(at); }
            return;
        }
        if(u is LandUnit land) { Ruin.Land(land,origin+direction*length,0,0,size>2?1:.4f); return; }      // notifyOfHit does nothing to these; an air base takes three beams
        u.notifyOfHit(default(RaycastHit), AmmunitionParameters.Penetration.Always, AmmunitionParameters.ImpactSize.Large, false, 0f);
    }
}
