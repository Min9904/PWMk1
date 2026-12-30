using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The two launchers that let spheres go (BlueCluster in Beams.cs): the Railgun Spheres, and "Blame Monarch" (0.46.0): 32 spheres, spheres and slugs five times the size, with the sound of
/// the EUFB. Its slugs go off like the EUFB, but no storm follows (Nuke).
/// </summary>
internal sealed class Spheres
{
    internal const string NineId = "PWMk1_ORB", BlameId = "PWMk1_MONARCH", BlameAmmo = "pwmk1_monarch";

    internal readonly int Count, Arcs;                  // Arcs: how many jump around each one while it charges
    internal readonly float Size, Near, Far, Range;     // times the small one; metres from the aircraft, nearest and farthest; metres to the target when they are let go, infinite = everything on the map, allies and neutrals too
    Spheres(int count, float size, float near, float far, float range, int arcs) { Count = count; Size = size; Near = near; Far = far; Range = range; Arcs = arcs; }

    internal static readonly Spheres Nine = new(9, 1, 550, 850, Pulse.Reach - 1200, 26);
    internal static readonly Spheres Blame = new(32, 5, 4500, 7500, float.PositiveInfinity, 12);

    internal bool Endless => float.IsInfinity(Range);
    /// <summary>How far a slug goes, in metres: past its target in any case, the ground stops it soon after.</summary>
    internal float Flight(float toTarget) => Endless ? Mathf.Max(Pulse.Reach, toTarget * 1.25f + 20000) : BlueCluster.Reach;

    internal static Spheres Of(string id) => id == NineId ? Nine : id == BlameId ? Blame : null;

    const float Seconds = 10;
    /// <summary>
    /// The farther the target, the faster its slug: ten seconds to any target, never slower than the railgun's. Three times as fast at 44 nm, twenty times at 300.
    /// </summary>
    internal float Speed(float toTarget) => Endless ? Mathf.Max(Pulse.Speed, toTarget / Seconds) : Pulse.Speed;

    const float High = 2000;            // metres over the ground: from here up it goes off in the air
    /// <summary>
    /// A slug of Blame Monarch has hit a target or the ground (and with every slug, however slow the game gets):
    /// the EUFB's cloud, shock wave and kill zone, without the storm.
    /// </summary>
    internal static void Nuke(Vector3 at, ObjectBase by) => Eufb.Detonate(at, by, true, at.y - Ground.Surface(at, false) > High * Fx.M);

    static float bang = float.MinValue;
    /// <summary>The game has 32 voices and one bang takes three: more than three a second only cut each other off.</summary>
    internal static bool Bang()
    {
        if (Time.unscaledTime - bang < .35f) return false;
        bang = Time.unscaledTime;
        return true;
    }
}

/// <summary>
/// Takes an explosion or a beam of Blame Monarch away after 90 seconds on the player's clock. The game moves on by 1/30 s a frame at most: at two frames a second a cloud that
/// stands for 200 seconds of the mission would be there for fifty minutes, and keep the game that slow.
/// </summary>
internal sealed class Brief : MonoBehaviour
{
    internal const float Arrive = 12;           // mission seconds: every slug is at its target after ten, and gets there however slow the game runs
    float left = 90, least;
    double born;
    internal static void On(GameObject go, float least = 0)
    {
        if (!go) return;
        var b = go.AddComponent<Brief>();
        b.least = least;
        b.born = Fx.Now;
    }
    void Update()
    {
        if (!GameTime.IsPaused()) left -= Time.unscaledDeltaTime;
        if (left <= 0 && Fx.Now - born >= least) Destroy(gameObject);
    }
}
