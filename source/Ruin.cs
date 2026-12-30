using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Damage by explosions and beams (0.28.0). The game's own blast reaches only what is within the few metres of its ImpactSize
/// class, however big the fire looks, and its notifyOfHit does nothing at all to land units: beams and the super railgun's explosion left them unharmed.
/// </summary>
internal static class Ruin
{
    const float M = BossWeapons.M;
    internal static int Destroyed, Damaged;             // for tests

    static bool Big(LandUnit u) => u.LandUnitParams._landUnitSubType is LandUnitParameters.LandUnitSubType.AirBase or LandUnitParameters.LandUnitSubType.Installation
        or LandUnitParameters.LandUnitSubType.Port or LandUnitParameters.LandUnitSubType.Bridge or LandUnitParameters.LandUnitSubType.OilRig;

    /// <summary>
    /// Destroys any unit, each kind the way the game does it itself (Trigger, "destroy units"). notifyOfExternalDestruction alone counts only for aircraft, helicopters and
    /// weapons: ships and land units took no notice and lived on, and weapons no longer aimed at them. The EUFB and the death of a PW-Mk1 had that fault up to 0.27.
    /// </summary>
    internal static void Kill(ObjectBase u)
    {
        if (Spared(u) || u.IsDestroyed) return;
        if (u is Vessel or Submarine && u.Compartments is { } hull) hull.DebugDamageToDestroy();
        else if (u is LandUnit)
            foreach (var s in new List<BaseSystem>(u._obp._systems)) { if (s != null) s.CurrentIntegrity = 0; }
        else u.notifyOfExternalDestruction();
    }

    static bool Spared(ObjectBase u) => !DM._canKill || DM._godMode && u.IsPlayerUnit;

    /// <summary>Metres from a point to the unit; for a ship to the nearest part of its hull.</summary>
    internal static float Distance(ObjectBase u, Vector3 at)
    {
        Vector3 to = at - u.transform.position;
        if (u is Vessel or Submarine)
        {
            float half = Mathf.Max(0, u._obp._length) * .5f * M;
            to -= u.transform.forward * Mathf.Clamp(Vector3.Dot(to, u.transform.forward), -half, half);
        }
        return to.magnitude / M;
    }

    /// <summary>An explosion: whole force up to "dead" metres, less and less of it up to "reach". PW-Mk1s and weapons of its own side are spared.</summary>
    internal static void Blast(Vector3 at, float dead, float reach, AmmunitionParameters ammo, ObjectBase by, string what)
    {
        int gone = Destroyed, hurt = Damaged;
        foreach (var u in Beam.Units())
        {
            try
            {
                if (!u || u.IsDestroyed || u._externalDestructionNotified || Entry.IsPw(u._obp) || Spared(u)) continue;
                if (u is WeaponBase w && (Eufb.Is(w) || !w.isLaunched() || by && w._taskforce == by._taskforce)) continue;
                if (u is LandUnit land && Big(land)) { Land(land, at, dead, reach, 1); continue; }
                float far = Distance(u, at);
                if (far < reach) Strike(u, Mathf.Clamp01((reach - far) / (reach - dead)), ammo, by, at);
            }
            catch (Exception e) { Entry.Log?.LogWarning($"{what} on {u.name}: {e.Message}"); }
        }
        Depth.Blast(at, dead, reach, ammo, by, what);
        if (Destroyed > gone || Damaged > hurt) Entry.Log?.LogInfo($"PW {what}: {Destroyed - gone} units destroyed, {Damaged - hurt} damaged within {reach:0} m");
    }

    static void Strike(ObjectBase u, float share, AmmunitionParameters ammo, ObjectBase by, Vector3 at)
    {
        if (u is WeaponBase or Aircraft or Helicopter)
        {
            if (share < .15f) return;
            Kill(u);
            Destroyed++;
        }
        else if (u is LandUnit land) Land(land, at, 0, 0, share);
        else if (u.Compartments is { } hull)
        {
            if (u.transform.position.y < -60 * M) return;
            // fires, flooding and systems: the game's own way, as strong as the blast is out there
            float power = ammo._warheadPower;
            try
            {
                if (share < 1) ammo._warheadPower = Mathf.Min(power, 60 * share);
                new Blastzone(ammo, u.transform.position + Vector3.up * (2 * M), (u.transform.position - at).normalized, by).CreateExplosion(u);
            }
            finally { ammo._warheadPower = power; }
            hull._limitIntegrity -= share * hull._maxLimitIntegrity * (share < 1 ? .9f : 1.1f);
            if (hull._limitIntegrity < 0 && hull._delayedSinkTime < 0) hull._delayedSinkTime = .001;       // as Blastzone does it: it goes down with the next update
            if (hull._limitIntegrity < 0) Destroyed++; else Damaged++;
        }
    }

    /// <summary>A land unit loses its systems; the big ones (air base, port ...) one by one, by their own distance. reach 0: "share" everywhere.</summary>
    internal static void Land(LandUnit u, Vector3 at, float dead, float reach, float share)
    {
        if (u.IsDestroyed || u._externalDestructionNotified || Spared(u)) return;
        if (!Big(u))
        {
            if (reach > 0) share *= Mathf.Clamp01((reach - Distance(u, at)) / (reach - dead));
            if (share >= .3f) { Kill(u); Destroyed++; return; }
        }
        bool any = false, left = false;
        foreach (var s in new List<BaseSystem>(u._obp._systems))
        {
            if (s == null || s.IsDestroyed) continue;
            float part = reach > 0 && Big(u) ? share * Mathf.Clamp01((reach - Vector3.Distance(s.AimPointPosition, at) / M) / (reach - dead)) : share;
            if (part > 0) { s.AddDamage(s._maxIntegrity * part * 1.05f); any = true; }
            left |= !s.IsDestroyed;
        }
        if (any && !left) Destroyed++; else if (any) Damaged++;
    }
}
