using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// EUFB, the PW-Mk1's bomb (0.25.0). Two of them hang under the engine intakes (parts EufbLeft / EufbRight of the aircraft model) and are not refilled: what is
/// dropped is gone from its pylon and falls from there. Dropped by an order at a ship or a land target within 16 nm; it glides at the height it was let go until it is
/// nearly over the target and dives on it. On impact: Euromod's 500 kt burst, BlastWave.cs around it, everything within KillKm is destroyed whatever its side, and the
/// world changes as after a Calamity (RedWorld, with its radar storm). Nothing can shoot it down (0.26.0): guns and missiles go for
/// it in vain, and if its target is gone it falls on the last place it knew.
/// </summary>
internal static class Eufb
{
    internal const string Ammo = "pwmk1_eufb";
    const float M = BossWeapons.M;
    internal static float KillKm = 20;          // ships, submarines at any depth, aircraft, land units; every side, except PW-Mk1s
    const float Slope = .62f;                   // level distance per height at which the dive begins: about 58 degrees

    sealed class Fall { public float Height; public bool Down, Done; }
    static readonly ConditionalWeakTable<Missile, Fall> falling = new();

    internal static bool Is(WeaponBase w) => w?._ap?._ammunitionFileName == Ammo;

    internal static void Dropped(Missile m)
    {
        falling.Remove(m);                      // missiles are used again
        falling.Add(m, new Fall { Height = m.transform.position.y });
        Entry.Log?.LogInfo($"PW-Mk1 EUFB away at {m.transform.position.y / M / .3048f:0} ft");
    }

    internal static void Steer(Missile m, ref Vector3 aim)
    {
        if (!falling.TryGetValue(m, out var f)) return;
        Vector3 at = m.transform.position, goal = m._currentKnownTargetPosition;
        float speed = Mathf.Max(m._velocityVecInUnity.magnitude, 2);
        goal += m._lastKnownTargetVelocity * (Vector3.Distance(at, goal) / speed);
        Vector3 level = new Vector3(goal.x - at.x, 0, goal.z - at.z);
        float left = level.magnitude;
        f.Down |= left <= (at.y - goal.y) * Slope;
        if (f.Down || left < 1e-3f) { aim = goal; return; }
        Vector3 way = level / left;
        float reach = Mathf.Max(speed * 2, 1500 * M), want = Mathf.Max(f.Height, Needles.Surface(at + way * reach) + 600 * M);
        aim = at + way * reach + Vector3.up * Mathf.Clamp(want - at.y, -reach * .3f, reach * .6f);
    }

    /// <summary>The bomb has reached its target, the ground or the sea.</summary>
    internal static void Ended(Missile m, Vector3 at)
    {
        if (!falling.TryGetValue(m, out var f) || f.Done) return;
        f.Done = true;
        try { Detonate(at, m._launchPlatform); }
        catch (Exception e) { Entry.Log?.LogWarning("EUFB: " + e); }
    }

    const string Euromod = "effects/explosions/emitters/nuclear_500kt_surface/nuclear_500kt_surface.ini";
    const float Size = 11, Pace = .4f;          // Euromod's 500 kt burst that much bigger and slower: a cloud of some 10 km that takes its time

    /// <summary>
    /// Fireball and mushroom cloud: the Euromod effect that the PW-Mk1's own end uses too. A copy of our own for every bomb, because the
    /// game's pool plays it only once at a time (a second bomb within five minutes had none).
    /// </summary>
    static GameObject Cloud(Vector3 at)
    {
        var model = Singleton<ResourceLoader>.Instance.getGameObjectResource(Euromod);
        if (!model) { Entry.Log?.LogWarning("EUFB: Euromod's nuclear effect is missing"); return null; }
        var go = UnityEngine.Object.Instantiate(model);
        go.name = "PW EUFB cloud";
        go.transform.SetParent(null);
        go.transform.SetPositionAndRotation(at, Quaternion.identity);
        go.transform.localScale = Vector3.one * Size;
        go.SetActive(true);
        foreach (var part in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = part.main;
            main.simulationSpeed *= Pace;
            part.GetComponent<ParticleSystemRenderer>().maxParticleSize = 8;
        }
        var whole = go.GetComponent<ParticleSystem>();
        whole.Clear(true);
        whole.Play(true);
        var stand = go.AddComponent<Standing>();
        stand.Born = Fx.Now;
        stand.Until = Fx.Now + 200;
        stand.Grow();
        return SvEffects.Track(go);
    }

    internal static float Behind = .6f;         // the fireball and its cloud reach this share of the way to the shock front at most

    /// <summary>How far Euromod's fireball and smoke reach to each side by themselves, in metres at Size and Pace (its size curves; the outer third of the picture is clear).</summary>
    static float Natural(float t)
    {
        float core = t * Pace / 5, smoke = t * Pace / 20;
        float a = core >= 1 ? 0 : core < .04f ? Mathf.Lerp(.025f, .32f, core / .04f) : core < .12f ? Mathf.Lerp(.32f, .65f, (core - .04f) / .08f) : core < .3f ? Mathf.Lerp(.65f, 1, (core - .12f) / .18f) : 1;
        float b = smoke < .12f ? Mathf.Lerp(.06f, .5f, smoke / .12f) : Mathf.Lerp(.5f, 1, (smoke - .12f) / .88f);
        return Mathf.Max(7800 * a, 9900 * b);
    }

    /// <summary>Keeps the cloud at its place on the globe, holds it back behind the shock front (0.30.0; it was 11 km wide to each side when the front had come 3 km) and takes it away in the end.</summary>
    sealed class Standing : MonoBehaviour
    {
        const float Hidden = 3.2f;              // seconds: until then there is only the sun of BlastWave, as in source4.mp4
        internal double Until, Born;
        ParticleSystemRenderer[] parts;
        bool shown;
        Anchor anchor;
        internal void Grow()
        {
            float t = Mathf.Max(.05f, (float)(Fx.Now - Born));
            bool seen = t > Hidden;
            if (parts == null || seen != shown)
            {
                parts ??= GetComponentsInChildren<ParticleSystemRenderer>(true);
                foreach (var p in parts) if (p) p.enabled = seen;
                shown = seen;
            }
            transform.localScale = Vector3.one * (Size * Mathf.Min(1, Behind * BlastWave.Reach(t) / Natural(t)));
        }
        void Start() => anchor = Anchor.At(transform.position);
        void LateUpdate()
        {
            if (Fx.Now > Until || Fx.Now < Until - 201) { Destroy(gameObject); return; }
            if (anchor.Moved(out var place)) transform.position = place;
            Grow();
        }
    }

    /// <summary>monarch: a slug of Blame Monarch, the same without the red sky and the jammed radars after it, and in the air if it hit there.</summary>
    internal static void Detonate(Vector3 at, ObjectBase by, bool monarch = false, bool air = false)
    {
        if (!air) at.y = Needles.Surface(at);
        if (monarch) { Brief.On(Cloud(at)); Brief.On(BlastWave.Spawn(at, Spheres.Bang())); }
        else { Cloud(at); BlastWave.Spawn(at); RedWorld.Begin(at, false, true); }
        int gone = 0;
        foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
        {
            if (side == null) continue;
            var all = new List<ObjectBase>();
            all.AddRange(side._taskforceVessels);
            all.AddRange(side._taskforceAircraft);
            all.AddRange(side._taskforceHelicopters);
            all.AddRange(side._taskforceLandUnits);
            foreach (var u in all)
            {
                if (u == null || u.IsDestroyed || Entry.IsPw(u._obp) || (u.transform.position - at).magnitude > KillKm * 1000 * M) continue;
                try { Ruin.Kill(u); gone++; }
                catch (Exception e) { Entry.Log?.LogWarning("EUFB on " + u.name + ": " + e.Message); }
            }
        }
        gone += Depth.Nuke(at, KillKm);
        Entry.Log?.LogInfo($"{(monarch ? "PW Blame Monarch" : "PW-Mk1 EUFB")} detonated: {gone} units destroyed within {KillKm} km");
    }
}

/// <summary>Nothing brings the bomb down: gunfire, interceptors and blasts all report here.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.notifyOfExternalDestruction))]
internal static class EufbInvinciblePatch
{
    static bool Prefix(ObjectBase __instance) => __instance is not Missile m || !Eufb.Is(m);
}

/// <summary>... and nobody counts it as shot down: no "intercepted" message for every burst of a Phalanx or missile that does nothing.</summary>
[HarmonyPatch(typeof(WeaponSystemCIWS), nameof(WeaponSystemCIWS.InterceptAirTarget))]
internal static class EufbGunPatch
{
    static bool Prefix(ObjectBase __0) => __0 is not Missile m || !Eufb.Is(m);
}

[HarmonyPatch(typeof(Blastzone), "OnHitWeapon")]
internal static class EufbBlastPatch
{
    static bool Prefix(WeaponBase __0) => !Eufb.Is(__0);
}
