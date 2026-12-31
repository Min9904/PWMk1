using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The landing gear of the PW-Mk1 (0.31.0). Its parts are in the model since tools/gear.py, GearMove knows how they move, this decides when: down while
/// taxiing, for the take-off run and on the catapult, on the way in to land, and when it is low and slow; up 100 ft after take-off. A mission that starts in the
/// air starts with the gear up. Five seconds, on game time. On the ground the wheels roll and the pistons are pressed in.
/// The parts are invisible in the ini and shown from here: should anything fail, the aircraft looks as it did without a gear.
/// </summary>
internal sealed class Gear
{
    const float M = BossWeapons.M, Foot = .3048f;
    const float Away = 100 * Foot;                                  // up this high above the runway after take-off
    const float Low = 1200 * Foot, Slow = 260, Patience = 3;        // below both for some seconds: down (metres, knots, seconds)
    const float High = 1500 * Foot, Fast = 300;                     // above one of them: up again

    static readonly ConditionalWeakTable<Aircraft, Gear> all = new();
    static bool told;

    readonly Transform[] parts = new Transform[GearMove.Count];
    readonly Renderer[] looks = new Renderer[GearMove.Count];
    readonly bool[] shown = new bool[GearMove.Count];
    readonly GearMove.Pose[] poses = new GearMove.Pose[GearMove.Count];

    bool off, started, down, leaving, fresh, ground, lifted;        // leaving: the gear still waits for the 100 ft; fresh: not yet high or fast since the take-off
    float p, noseWeight, mainWeight, spin, roll, waited, floor;     // spin = distance rolled (metres), roll = speed of the rims (m/s), floor = height of the runway (game units)
    double looked;
    MotionController known;
    bool rolling;

    /// <summary>Every frame for every aircraft.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (!ac || !Entry.IsPw(ac._obp)) return;
        if (!all.TryGetValue(ac, out var g)) all.Add(ac, g = new Gear());
        if (g.off) return;
        try { g.Step(ac); }
        catch (Exception e)
        {
            g.off = true;
            foreach (var r in g.looks) if (r) r.enabled = false;
            if (!told) Entry.Log?.LogWarning("landing gear off: " + e);
            told = true;
        }
    }

    void Find(Aircraft ac)
    {
        const string prefix = "pwmk1_gear_";
        int found = 0;
        foreach (var r in ac.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            int i = Array.IndexOf(GearMove.Names, r.name.Substring(prefix.Length));
            if (i < 0) continue;
            looks[i] = r;
            parts[i] = r.transform;
            found++;
        }
        if (found == 0) throw new InvalidOperationException("no parts of it in the model");
    }

    void Step(Aircraft ac)
    {
        if (ac.IsDestroyed) return;
        bool first = !started;
        if (first) { Find(ac); started = true; }
        float dt = first ? 0 : GameTime.IsPaused() ? 0 : GameTime.deltaTime, knots = ac._velocityInKnots;
        if (!first && dt <= 0) return;

        Where(ac, first);
        Decide(ac, knots, dt, first);
        float was = p, nose = noseWeight, main = mainWeight, turned = spin;
        bool stands = ground && !lifted;
        p = stands ? 1 : first ? (down ? 1 : 0) : Mathf.MoveTowards(p, down ? 1 : 0, dt / GearMove.Seconds);      // never comes out while it stands on the ground

        // weight: the nose wheel leaves the ground first when the aircraft lifts its nose
        float want = stands ? 1 : 0, wantNose = stands && Pitch(ac) < 1.5f ? 1 : 0;
        mainWeight = first ? want : Mathf.MoveTowards(mainWeight, want, dt / (want > mainWeight ? .2f : .45f));
        noseWeight = first ? wantNose : Mathf.MoveTowards(noseWeight, wantNose, dt / (wantNose > noseWeight ? .25f : .45f));
        // the wheels take the speed of the runway and run down in the air
        roll = stands ? Mathf.MoveTowards(roll, knots * .514444f, 400 * dt) : roll * Mathf.Exp(-dt * (down ? .35f : 2.5f));
        if (roll > .01f) spin = Mathf.Repeat(spin + roll * dt, 2 * Mathf.PI * GearMove.NoseRadius * GearMove.MainRadius * 100);

        if (first || p != was || (p > 0 && (nose != noseWeight || main != mainWeight || turned != spin))) Show();
        else if (p <= 0 && GameTime.missionElapsedTime - looked is > 1 or < 0) { looked = GameTime.missionElapsedTime; Hide(); }
    }

    /// <summary>On the ground, or already off it during the take-off run.</summary>
    void Where(Aircraft ac, bool first)
    {
        var mc = ac.Motioncontroller;
        if (!ReferenceEquals(mc, known))
        {
            known = mc;
            string kind = mc ? mc.GetType().Name : "";              // these classes are not public
            rolling = kind is "GroundTaxiPhysics" or "FixedWingTakeoffPhysics" or "CatapultTakeoffPhysics" or "EditorStandPhysics";
        }
        ground = mc ? rolling : !ac._isInFlight;
        if (!ground) { lifted = false; return; }
        float wheels = ac.transform.TransformPoint(ac._obp._onGroundPivot).y;
        bool run = mc && ac._flightDeckState is "PlaneTakeOff" or "STOLTakeOff";
        if (!run || first) { floor = wheels; lifted = false; }
        else if (!lifted) lifted = wheels - floor > .6f * M;        // a deck in a swell moves less than that in the few seconds of the run
        leaving = fresh = true;
    }

    void Decide(Aircraft ac, float knots, float dt, bool first)
    {
        if (ground && !lifted) { down = true; waited = 0; return; }
        if (ground || leaving)
        {
            // just taken off: up when it is 100 ft above the runway, or above the sea after a catapult
            float up = (ac.transform.TransformPoint(ac._obp._onGroundPivot).y - floor) / M;
            if (up > Away || knots > Fast || (!ground && Height(ac) > High)) { down = false; leaving = ground; }
            waited = 0;
            return;
        }
        if (ac.isLanding && ac._flightDeckState != "HoldingPattern") { down = true; waited = 0; return; }
        if (first) { down = false; return; }
        if (fresh && (knots > Fast || Height(ac) > High)) fresh = false;
        if (!down)
        {
            bool low = !fresh && knots < Slow && Supermanoeuvre.Now(ac) == null && Height(ac) < Low;
            waited = low ? waited + dt : 0;
            if (waited > Patience) { down = true; waited = 0; }
        }
        else
        {
            waited = knots > Fast || Height(ac) > High ? waited + dt : 0;
            if (waited > 1) { down = false; waited = 0; }
        }
    }

    /// <summary>Above the ground or sea, metres.</summary>
    static float Height(Aircraft ac) => (ac.transform.position.y - Needles.Surface(ac.transform.position)) / M;

    /// <summary>Nose up against the deck or runway, degrees.</summary>
    static float Pitch(Aircraft ac)
    {
        Vector3 way = ac.transform.forward;
        if (ac.transform.parent) way = ac.transform.parent.InverseTransformDirection(way);
        return Mathf.Asin(Mathf.Clamp(way.y, -1, 1)) * Mathf.Rad2Deg;
    }

    void Show()
    {
        GearMove.Place(p, noseWeight, mainWeight, spin / GearMove.NoseRadius, spin / GearMove.MainRadius, poses);
        for (int i = 0; i < parts.Length; i++)
        {
            if (!parts[i]) continue;
            ref var q = ref poses[i];
            if (shown[i] != q.Shown) looks[i].enabled = shown[i] = q.Shown;
            if (!q.Shown) continue;
            parts[i].localRotation = q.Turn;
            parts[i].localPosition = q.Shift * M;
        }
    }

    /// <summary>With the gear up now and then: the game's telescope view hides an aircraft's parts and shows them again as they were before.</summary>
    void Hide()
    {
        for (int i = 0; i < looks.Length; i++)
            if (looks[i] && !shown[i] && looks[i].enabled) looks[i].enabled = false;
    }
}

/// <summary>Runs in the air, on the ground and on deck alike (the flight physics, where the other parts hang on, rest while it taxis).</summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.OnUpdateEveryFrame))]
internal static class GearPatch
{
    static bool failed;
    static void Postfix(Aircraft __instance)
    {
        Gear.Tick(__instance);
        if (__instance && Entry.IsPw(__instance._obp)) HpTag.Tick(__instance);
        // Reloading does not depend on the flight physics any more (0.48.0): on deck, or held by another mod, the weapons stayed empty.
        if (failed || !__instance || !Entry.IsPw(__instance._obp) || __instance.IsDestroyed || GameTime.IsPaused()) return;
        try { ReloadSoon.Tick(__instance); Refill.Tick((AircraftParameters)__instance._obp); }
        catch (System.Exception e) { failed = true; Entry.Log?.LogWarning("reload: " + e); }
    }
}
