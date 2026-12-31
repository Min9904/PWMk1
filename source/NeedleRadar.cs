using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// The BML-U's radar works from one second after the launch to the hit, and no horizon stops it (0.37.0; the game switches a seeker on for the last 8 nm only). The ships it flies
/// at hear it that early, too (the Calamity's radar the same since 0.47.0): their ESM gets it beyond the horizon. Until the last 8 nm each missile looks at its own target alone, so the salvo stays spread out and costs little.
/// </summary>
internal static class NeedleRadar
{
    const float Near = 8 * 1852 * BossWeapons.M;
    sealed class Mark { public double Launch = -1; }
    static readonly ConditionalWeakTable<WeaponBase, Mark> on = new();

    internal static bool Ours(WeaponBase w) => NeedleHoming.Is(w) || w?._ap?._ammunitionFileName == "pwmk1_cordium";

    /// <summary>Once per launch: what the game does with the seeker after that is left alone.</summary>
    internal static void Step(Missile m)
    {
        if (m._seeker == null || m.IsDestroyed || !m.isLaunched() || GameTime.missionElapsedTime - m._launchTime < 1) return;
        var mark = on.GetOrCreateValue(m);              // missiles are used again
        if (mark.Launch == m._launchTime) return;
        mark.Launch = m._launchTime;
        if (!m._seeker.isActive()) m._seeker.setActive(true);
    }

    internal static bool Radiates(ObjectBase o) => o is Missile m && Ours(m) && !m.IsDestroyed && m.isLaunched() && m._seeker != null && m._seeker.isActive();

    static ObjectBase Target(WeaponBase w) => PwTargets.Live(w.CurrentIntendedTargetObject) && !w.CurrentIntendedTargetObject.isSubmerged() ? w.CurrentIntendedTargetObject : null;
    internal static bool Far(WeaponBase w) => Target(w) is { } t && (t.transform.position - w.transform.position).magnitude > Near;
    internal static void Add(WeaponBase w, List<ObjectBase> contacts) { if (Target(w) is { } t && !contacts.Contains(t)) contacts.Add(t); }
}

[HarmonyPatch(typeof(ActiveRadarSeeker), "createListOfPotentialContacts")]
internal static class NeedleSeekPatch
{
    static bool Prefix(ActiveRadarSeeker __instance, WeaponBase ____ammoObject) => !NeedleRadar.Ours(____ammoObject) || !NeedleRadar.Far(____ammoObject);
    static void Postfix(ActiveRadarSeeker __instance, WeaponBase ____ammoObject) { if (NeedleRadar.Ours(____ammoObject)) NeedleRadar.Add(____ammoObject, __instance._potentialContacts); }
}

[HarmonyPatch(typeof(ESM), "createListOfPotentialContacts")]
internal static class NeedleHeardPatch
{
    static void Postfix(ESM __instance, List<ObjectBase> ____potentialContacts, ObjectBase ____homeObject)
    {
        if (!____homeObject || ____homeObject._taskforce == null) return;
        foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce })
        {
            if (side == null || side == ____homeObject._taskforce) continue;
            foreach (var w in side._taskforceWeapons)
                if (NeedleRadar.Radiates(w) && !____potentialContacts.Contains(w)) ____potentialContacts.Add(w);
        }
    }
}

[HarmonyPatch(typeof(RadarCalculator), nameof(RadarCalculator.getSignalStrengthFromWeapon))]
internal static class NeedleSignalPatch
{
    static void Prefix(ObjectBase targetObject, ref float overHorizonMultiplier) { if (NeedleRadar.Radiates(targetObject)) overHorizonMultiplier = 1000; }
}
