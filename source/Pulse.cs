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
    HashSet<ObjectBase> struck;
    RailShot shot;                  // the look; outlives this object while its smoke line fades
    static List<ObjectBase> snapshot;
    static int frame = -1;

    internal static Vector3 Aim(Vector3 from, ObjectBase target, float speed=Speed, float reach=Reach)
    {
        Vector3 delta=target.transform.position-from;
        Vector3 velocity=target.UnityVelocityVector;
        float t=0;
        for(int i=0;i<6;i++)
            t=Mathf.Min(reach/speed,(delta+velocity*t).magnitude/(speed*M));
        return (delta+velocity*t).normalized;
    }

    internal static void Launch(Aircraft owner, Vector3 origin, Vector3 direction, AmmunitionParameters ammo, HashSet<ObjectBase> struck=null, float size=1, float speed=Speed, float blast=0, float reach=Reach, bool everyone=false)
    {
        if(direction.sqrMagnitude<.001f) return;
        var p=new GameObject("PW pulse").AddComponent<Pulse>();
        p.owner=owner;
        p.ammo=ammo;
        p.origin=origin;
        p.direction=direction.normalized;
        p.launched=GameTime.missionElapsedTime;
        p.struck=struck??new HashSet<ObjectBase>();
        p.size=size;
        p.blast=blast*M;
        p.speed=speed;
        p.reach=reach;
        p.everyone=everyone;
        p.radius*=size;
        p.shot=RailShot.Create(origin,p.direction,size,speed,reach);
        if(everyone) { Brief.On(p.gameObject,Brief.Arrive); Brief.On(p.shot.gameObject,Brief.Arrive); }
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
                Vector3 delta=u.transform.position-origin;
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
            if(!Valid(u) || struck.Contains(u)) continue;
            var delta=u.transform.position-origin;
            float along=Vector3.Dot(delta,direction);
            if(along<0 || (ended<0 && along>length)) continue;
            if((delta-direction*Mathf.Min(length,along)).sqrMagnitude>radius*radius) continue;
            struck.Add(u);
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
            var at=u.transform.position+Vector3.up*(2*M);
            new Blastzone(ammo,at,direction,owner).CreateExplosion(u);
            Entry.Log?.LogInfo($"PW blast on {u.name}: disabled systems {before} -> {Disabled(u)}, damage {u._overallDamage}, destroyed {u.IsDestroyed}");
            if(ended<0 || Vector3.Distance(origin+direction*length,at)>Mathf.Max(radius,blast)) { RailBlast.Spawn(at,.7f*size); Beam.Explosion(at); }
            return;
        }
        if(u is LandUnit land) { Ruin.Land(land,origin+direction*length,0,0,size>2?1:.4f); return; }      // notifyOfHit does nothing to these; an air base takes three beams
        u.notifyOfHit(default(RaycastHit), AmmunitionParameters.Penetration.Always, AmmunitionParameters.ImpactSize.Large, false, 0f);
    }
}
