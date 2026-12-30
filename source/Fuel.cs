using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// The PW-Mk1 never runs out of fuel (0.33.0). Uses the game's own switch for it, set before every fuel step, because the game clears it for some flights
/// (air strikes) and a loaded save brings its own value. The tank is filled up too: old saves and short departures start with less.
/// With the switch on, the game shows an endless range and never orders the return for low fuel.
/// </summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.UpdateFuelConsumption))]
internal static class EndlessFuelPatch
{
    static void Prefix(Aircraft __instance)
    {
        var ap = __instance.Ap;
        if (!Entry.IsPw(ap)) return;
        __instance._unlimitedFuel = true;
        if (__instance.RangeInKm.Value < ap._maxRangeInKm) __instance.RangeInKm.Value = ap._maxRangeInKm;
    }
}
