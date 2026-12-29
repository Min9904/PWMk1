using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Course of the Needles against ships and land targets: they cruise at the height they were fired from and follow
/// the ground, never lower than 1000 ft above it; fired from below that they climb first. The dive on the target begins at the
/// same angle as before (it was 1.2 nm from 10,000 ft). Against aircraft and missiles nothing changes.
/// </summary>
internal static class Needles
{
    const float M = BossWeapons.M, Clear = 304.8f * M;                                  // 1000 ft
    const float Dive = 2222 * M, Slope = 2222f / 3048f;                                 // level distance per height
    static readonly float[] Ahead = { 0, 1000, 2000, 3500, 5000, 7000, 9500, 12500, 16000 };    // metres; at 2.5 km/s they turn in a wide arc

    sealed class Flight { public float Height, Ground; public double Look; public bool Down; }
    static readonly ConditionalWeakTable<Missile, Flight> flights = new();

    internal static void Launched(Missile m)
    {
        flights.Remove(m);                                                              // missiles are used again
        Vector3 at = m.transform.position, way = m.transform.forward;
        flights.Add(m, new Flight { Height = at.y, Ground = Surface(at), Look = -1 });
        // The launcher fans them out in a cone, half of them downwards. Only one that is too low to level off in time goes up instead
        //. Measured: 720 ft lost at 28 degrees down and 950 kn, that is speed / turn rate * (1 - cos).
        if (way.y >= 0) return;
        float speed = Mathf.Max(m._velocityVecInUnity.magnitude, m._launchPlatform ? m._launchPlatform._velocityVecInUnity.magnitude : 0);
        float sink = 1.5f * speed / (m._ap._maxTurnRateDegrees * Mathf.Deg2Rad) * (1 - Mathf.Sqrt(1 - way.y * way.y)) + 60 * M;
        float ground = Mathf.Max(Surface(at), Mathf.Max(Surface(at + way * (800 * M)), Surface(at + way * (2000 * M))));
        if (at.y - ground < sink) m.transform.rotation = Quaternion.LookRotation(new Vector3(way.x, -way.y, way.z));
    }

    /// <summary>What it is aimed at now: a Needle whose aircraft is gone may go on to a ship.</summary>
    static bool InTheAir(Missile m)
    {
        var target = m.CurrentIntendedTargetObject;
        return target ? target.isAirTarget() : m._isTargetAirborne;
    }

    internal static float Surface(Vector3 at) => Mathf.Max(0, TerrainUtils.GetHeightAt(new GeoPosition(at)));

    internal static void Steer(Missile m, ref Vector3 aim)
    {
        if (InTheAir(m) || !flights.TryGetValue(m, out var f)) return;
        Vector3 at = m.transform.position, goal = m._currentKnownTargetPosition;
        float speed = Mathf.Max(m._velocityVecInUnity.magnitude, 5);
        goal += m._lastKnownTargetVelocity * (Vector3.Distance(at, goal) / speed);
        Vector3 level = new Vector3(goal.x - at.x, 0, goal.z - at.z);
        float left = level.magnitude;
        if (left <= Dive) return;                                                       // the last part is the game's, with its scatter
        f.Down |= left <= (at.y - goal.y) * Slope;
        if (f.Down) { aim = goal; return; }

        Vector3 way = level / left;
        double now = GameTime.missionElapsedTime;
        if (now >= f.Look || now < f.Look - 1)
        {
            f.Look = now + .25;
            f.Ground = 0;
            foreach (float far in Ahead)
                if (far * M < left) f.Ground = Mathf.Max(f.Ground, Surface(at + way * (far * M)));
        }
        float want = Mathf.Max(f.Height, f.Ground + Clear), reach = Mathf.Max(speed * 1.2f, 1000 * M);
        aim = at + way * reach + Vector3.up * Mathf.Clamp(want - at.y, -reach, reach * 1.2f);
    }
}

[HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.setCourseTowardsPosition))]
internal static class SteerPatch
{
    static void Prefix(WeaponBase __instance, ref Vector3 targetPosition)
    {
        if (__instance is not Missile m) return;
        string id = m._ap?._ammunitionFileName;
        if (id == "pwmk1_cordium") Cordium.Weave(m, ref targetPosition);
        else if (id == SwarmSpreadPatch.SwarmAmmo) Needles.Steer(m, ref targetPosition);
        else if (id == Eufb.Ammo) Eufb.Steer(m, ref targetPosition);
    }
}
