using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// The game's Weapon Reference (0.48.2). Its lines Damage and Blast Radius come from the ini, where the EUFB is a warhead of 9000 with a few metres:
/// what kills at once is done by the mod itself (Ruin). For those four it says what they really do. The numbers the game fights with are not touched.
/// </summary>
internal static class Reference
{
    const float Feet = 3.28084f, Sure = 999999;

    /// <summary>Metres round its explosion in which it kills at once, 0 for every other weapon.</summary>
    internal static float Kill(string ammo) => ammo switch
    {
        "pwmk1_superrail" => SuperRail.Blast,
        "pwmk1_cordium" => Cordium.Kill,
        Eufb.Ammo or Spheres.BlameAmmo => Eufb.KillKm * 1000,
        _ => 0
    };

    internal static void Radius(MuseumWeaponEntry entry, ref float feet) { float kill = Kill(entry.IniRef); if (kill > 0) feet = kill * Feet; }
    internal static void Damage(MuseumWeaponEntry entry, ref float power) { if (Kill(entry.IniRef) > 0) power = Sure; }
}

[HarmonyPatch(typeof(MuseumWeaponEntry), nameof(MuseumWeaponEntry.BlastRadiusFeet), MethodType.Getter)]
internal static class ReferenceRadiusPatch { static void Postfix(MuseumWeaponEntry __instance, ref float __result) => Reference.Radius(__instance, ref __result); }

[HarmonyPatch(typeof(MuseumWeaponEntry), nameof(MuseumWeaponEntry.WarheadPower), MethodType.Getter)]
internal static class ReferenceDamagePatch { static void Postfix(MuseumWeaponEntry __instance, ref float __result) => Reference.Damage(__instance, ref __result); }
