using System;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The weapons that hang visibly on the PW-Mk1 (0.25.0): two EUFB bombs under the engine ducts and two STDMs under the red rails.
/// They are parts of the aircraft model (tools/hang.py). Each is shown while it is there and hidden when it has been let go; the
/// weapon starts from its place.
/// </summary>
internal sealed class Racks
{
    static readonly ConditionalWeakTable<Aircraft, Racks> all = new();

    sealed class Pair
    {
        internal string Ammo;
        internal bool Stock;                    // counts the magazine too: the bombs are all outside, a new STDM comes with the reload
        internal WeaponSystem Launcher;
        internal readonly Renderer[] Part = new Renderer[2];

        internal void Show()
        {
            if (Launcher == null || !Part[0] || !Part[1]) return;
            int there = Launcher.getLoadedAmmoCount(Ammo) + (Stock ? Launcher.getMagazineAmmoCount(Ammo) : 0), shown = (Part[0].enabled ? 1 : 0) + (Part[1].enabled ? 1 : 0);
            if (there > 2) there = 2;
            for (int i = 0; i < 2 && shown != there; i++)
            {
                if (Part[i].enabled == shown < there) continue;
                Part[i].enabled = !Part[i].enabled;
                shown += Part[i].enabled ? 1 : -1;
            }
        }
    }

    readonly Pair bombs = new() { Ammo = Eufb.Ammo, Stock = true }, missiles = new() { Ammo = "pwmk1_aim-9x" };

    static Racks Of(Aircraft ac)
    {
        if (all.TryGetValue(ac, out var r)) return r;
        r = new Racks();
        foreach (var s in ac._obp._systems)
            if (s is WeaponSystem w)
            {
                if (w._vwp?._systemName == "PWMk1_EUFB") r.bombs.Launcher = w;
                else if (w._vwp?._systemName == "PWMk1_AAM") r.missiles.Launcher = w;
            }
        foreach (var part in ac.GetComponentsInChildren<Renderer>(true))
        {
            int side = part.name.EndsWith("_l", StringComparison.Ordinal) ? 0 : 1;
            if (part.name.StartsWith("pwmk1_eufb_", StringComparison.Ordinal)) r.bombs.Part[side] = part;
            else if (part.name.StartsWith("pwmk1_stdm_", StringComparison.Ordinal)) r.missiles.Part[side] = part;
        }
        foreach (var p in new[] { r.bombs, r.missiles })
            if (p.Launcher == null || !p.Part[0] || !p.Part[1]) Entry.Log?.LogWarning($"racks: {p.Ammo} not complete");
        all.Add(ac, r);
        return r;
    }

    /// <summary>Every physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        var r = Of(ac);
        r.bombs.Show();
        r.missiles.Show();
    }

    /// <summary>A bomb or missile has been let go: it starts where the nearest one hung, and that one is gone.</summary>
    internal static void Released(Missile m)
    {
        if (m._launchPlatform is not Aircraft ac || !Entry.IsPw(ac.Ap)) return;
        var r = Of(ac);
        string id = m._ap?._ammunitionFileName;
        var pair = id == r.bombs.Ammo ? r.bombs : id == r.missiles.Ammo ? r.missiles : null;
        if (pair == null) return;
        Renderer from = null;
        float near = float.MaxValue;
        foreach (var part in pair.Part)
        {
            if (!part || !part.enabled) continue;
            float d = (part.bounds.center - m.transform.position).sqrMagnitude;
            if (d < near) { near = d; from = part; }
        }
        if (!from) return;
        m.transform.position = from.bounds.center;
        if (pair == r.bombs) m.transform.rotation = ac.transform.rotation;
        from.enabled = false;
    }
}
