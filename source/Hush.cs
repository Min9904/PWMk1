using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The game's own explosion sounds are left out where a Calamity or an EUFB goes off: they lay over the mod's. The pictures stay.
/// BML-U and STDM are heard with the game's sounds only:
/// of the mod's there is only the launch sound of the whole BML-U salvo, and the 82 motors that start under it are silent. The STDM's launch is played on the aircraft instead (Stdm.Launched).
/// </summary>
internal static class Hush
{
    static int depth;
    static double lastHit;
    internal static bool On => depth > 0;
    internal static GameObject Motor;                   // the effect whose start is not to be heard, while a BML-U starts its effects
    internal static int Silenced, Motors;               // for tests
    internal static bool Mine(AmmunitionParameters ap) => ap?._ammunitionFileName is "pwmk1_cordium" or Eufb.Ammo;
    internal static void Begin() => depth++;
    internal static void End() => depth = Mathf.Max(0, depth - 1);

    /// <summary>A hit of the small missiles shakes the camera when it is near.</summary>
    internal static void Small(WeaponBase w, Vector3 at)
    {
        bool stdm = Stdm.Is(w);
        if (!stdm && w._ap?._ammunitionFileName != SwarmSpreadPatch.SwarmAmmo || System.Math.Abs(Fx.Now - lastHit) < .06) return;      // 80 of them land together
        lastHit = Fx.Now;
        Shake.At(at, stdm ? 1.4f : 1.2f, 2000, 1);
    }
}

[HarmonyPatch(typeof(EffectsManager), nameof(EffectsManager.PlayEffectAudio))]
internal static class HushPatch
{
    static bool Prefix(GameObject prefab)
    {
        if (Hush.Motor && prefab == Hush.Motor) { Hush.Motors++; return false; }
        if (Hush.On) Hush.Silenced++;
        return !Hush.On;
    }
}

[HarmonyPatch(typeof(Missile), "UpdateFlightEffects")]
internal static class HushMotorPatch
{
    static void Prefix(Missile __instance) => Hush.Motor = __instance._ap is { _ammunitionFileName: SwarmSpreadPatch.SwarmAmmo or Stdm.Ammo } ap ? ap._boosterEffect?._singleEffect : null;
    static void Postfix(Missile __instance)
    {
        if (!Hush.Motor) return;                        // neither BML-U nor STDM
        if (Stdm.Is(__instance))                        // the flight sound of its smoke effect is to be heard among the ships' engines
        {
            if (__instance._inFlightEffect && __instance._inFlightEffect.TryGetComponent<AudioSource>(out var s)) s.priority = 35;
            return;
        }
        Thin.Make(__instance._boosterEffect);
        Thin.Make(__instance._inFlightEffect);
    }
    static void Finalizer() => Hush.Motor = null;
}

[HarmonyPatch(typeof(Blastzone), nameof(Blastzone.CreateExplosion))]
internal static class HushBlastPatch
{
    static void Prefix(AmmunitionParameters ____ap, out bool __state) { if (__state = Hush.Mine(____ap)) Hush.Begin(); }
    static void Finalizer(bool __state) { if (__state) Hush.End(); }
}

[HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.Destruction))]
internal static class HushEndPatch
{
    static void Prefix(WeaponBase __instance, Vector3 __0, out bool __state)
    {
        __state = false;
        if (__instance.IsDestroyed) return;
        if (__state = Hush.Mine(__instance._ap)) { Hush.Begin(); return; }
        try { Hush.Small(__instance, __0); } catch (System.Exception e) { Entry.Log?.LogWarning("hit: " + e.Message); }
    }
    static void Finalizer(bool __state) { if (__state) Hush.End(); }
}
