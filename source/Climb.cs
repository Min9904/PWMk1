using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Climbing and descending (0.38.0). The steering of the PW-Mk1 (AgileTurnPatch) pointed the nose straight at the waypoint: with one 16 nm away a change of 1200 ft was a slope of 0.7 degrees.
/// Now the heading comes from the waypoint and the nose from the ordered height: up to 60 degrees up or down, less and less near the height, so that it levels off there.
/// </summary>
internal static class Climb
{
    internal static float Steepest = 60, Ease = 1.6f;       // degrees; seconds: the rate is what is left of the height over this time

    /// <summary>The way to steer for this way to the waypoint.</summary>
    internal static Vector3 Way(FixedWingFlightPhysics body, Vector3 way)
    {
        if (body._directPoint) return way;                  // it is to fly through exactly that point (gun runs, landing)
        var level = new Vector3(way.x, 0, way.z);
        if (level.sqrMagnitude < 1e-6f) level = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
        if (level.sqrMagnitude < 1e-6f) return way;
        float rate = (body.CommandAltitude - body.transform.position.y) / BossWeapons.M / Ease, most = Mathf.Sin(Steepest * Mathf.Deg2Rad);
        float up = Mathf.Clamp(rate / Mathf.Max(body.Velocity, 50), -most, most);
        float far = Mathf.Max(level.magnitude, 1);
        return level.normalized * (far * Mathf.Sqrt(1 - up * up)) + Vector3.up * (far * up);
    }
}
