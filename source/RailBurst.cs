using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>The super railgun: one single beam, five times as big as the railgun's (danger zone along it too) and half as fast,
/// that ends in an explosion that kills within 5 nm.</summary>
internal static class SuperRail
{
    internal const string Id = "PWMk1_SUPERRAIL";
    internal const float Size = 5, Speed = Pulse.Speed / 2, Blast = 9260, Look = 2000;       // times, m/s, metres: 5 nm killed (0.35.0), the explosion looks as big as before
}

// A magazine charge commits six pulses even when the first hit ends the engagement.
internal sealed class RailBurst : MonoBehaviour
{
    Aircraft owner;
    ObjectBase selected;
    Vector3 muzzle, fallback;
    double start;
    int fired;
    readonly HashSet<ObjectBase> aimed = new();
    AmmunitionParameters ammo;
    RailCharge charge;
    float size = 1, speed = Pulse.Speed, blast;
    const double Rate = 6;                              // slugs a second
    int shots = 6;                                      // 0.30.0, as in Kings
    const float WindUp = 1.065f, Low = .45f;            // seconds from the charge sound to the shot (0.30.0); the super railgun's are played lower and so longer (.62 until 0.30.0)
    float lead = WindUp;

    internal static void StartBurst(Aircraft ac, ObjectBase target, Vector3 at, Vector3 direction, AmmunitionParameters ammo, bool super = false)
    {
        var burst = ac.gameObject.AddComponent<RailBurst>();
        burst.owner = ac;
        burst.ammo = ammo;
        if (super) { burst.size = SuperRail.Size; burst.speed = SuperRail.Speed; burst.blast = SuperRail.Blast; burst.shots = 1; burst.lead = WindUp / Low; }
        burst.selected = target;
        burst.muzzle = ac.transform.InverseTransformPoint(at);
        burst.fallback = direction;
        burst.start = GameTime.missionElapsedTime + burst.lead;
        var hum = Sfx.Ride(ac.transform, at, "pwmk1/railgun_charge", 1, super ? 40 : 15, false, 20);
        if (hum) hum.pitch = super ? Low : 1;
        burst.charge = RailCharge.Attach(ac.transform, burst.muzzle, burst.lead + (burst.shots - 1) / (float)Rate + (super ? 1 : .25f), burst.size);
        burst.Update();
    }

    void Deep(AudioSource sound) { if (sound && size > 1) sound.pitch *= Low; }

    void Update()
    {
        if (!owner || owner.IsDestroyed || owner._taskforce == null ||
            owner._weaponStatus == ObjectBase.WeaponStatus.Hold)
        { Destroy(this); return; }
        try
        {
            while (fired < shots && GameTime.missionElapsedTime-start >= fired / Rate)
            {
                Vector3 at = owner.transform.TransformPoint(muzzle);
                var units = Beam.Units();
                var order = new List<(float cost, ObjectBase unit)>();
                foreach (var u in units)
                {
                    if (!Beam.Eligible(u,owner._taskforce)) continue;
                    float dist = Vector3.Distance(u.transform.position,at);
                    if (dist > Pulse.Reach * BossWeapons.M) continue;
                    float cost = dist + (aimed.Contains(u) ? 10000 : 0);
                    if (fired == 0 && u == selected) cost = -1;
                    order.Add((cost,u));
                }
                bool few = shots > 1 && order.FindAll(o => o.unit is not WeaponBase && PwTargets.Hostile(owner,o.unit)).Count < Pulse.Few;
                // Missiles are always the nearest: the first half of a burst is for ships, aircraft and land targets (0.48.0)
                if (fired < Mathf.CeilToInt(shots * SwarmSpreadPatch.Least))
                {
                    bool Real(ObjectBase u) => u == selected && fired == 0 || u is not WeaponBase && PwTargets.Hostile(owner,u);
                    if (order.Exists(o => Real(o.unit) && Ground.Clear(at,o.unit.transform.position))) order.RemoveAll(o => !Real(o.unit));
                }
                // the first that no hill hides; the ordered target in any case
                order.Sort((a,b) => a.cost.CompareTo(b.cost));
                ObjectBase best = order.Count > 0 ? order[0].unit : null;
                if (best != null && !(fired == 0 && best == selected))
                    foreach (var (_, u) in order)
                        if (Ground.Clear(at,u.transform.position)) { best = u; break; }
                if (best != null)
                {
                    aimed.Add(best);
                    fallback = Pulse.Aim(at,best,speed);
                    if (few && fired % 3 != 0) fallback = Pulse.Fan(at,best,fallback,180,420);       // two of six straight at it, four round it
                }
                fired++;
                Entry.Log?.LogInfo($"PW rail {fired}/{shots} at {best?.name ?? "last bearing"} distinct={aimed.Count}");
                Deep(Sfx.Ride(owner.transform,at,"pwmk1/railgun_fire_boom",1,size>1?60:15,false,30));
                Deep(Sfx.Ride(owner.transform,at,Sfx.Any("pwmk1/rail_crack",3),.8f,size>1?60:15,false,20));
                if (size>1) Deep(Sfx.Ride(owner.transform,at,Sfx.Any("pwmk1/rail_blast",2),1,60,false,25));      // the punch under the crack
                Shake.At(at,size>1?3.4f:1.3f,size>1?2500:900,size>1?1.8f:.6f);
                Pulse.Launch(owner,at,fallback,ammo,null,size,speed,blast);
                if (charge) charge.Shot();
            }
            if (fired == shots) Destroy(this);
        }
        catch(Exception e) { Entry.Log?.LogWarning("rail burst: "+e); Destroy(this); }
    }
}
