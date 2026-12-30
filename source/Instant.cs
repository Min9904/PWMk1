using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using Unity.Entities;

namespace PWMk1;

/// <summary>
/// The PW-Mk1 knows at once what it sees (0.44.0): the first track any of its sensors makes of a unit, a missile or a torpedo already carries the type and the side, spy ships in
/// disguise too, and by data link the whole side knows it. Its crew needs no time to work on a new contact.
/// </summary>
internal static class Instant
{
    static bool failed;

    internal static bool Pw(ObjectBase u) => u is Aircraft && Entry.IsPw(u._obp);

    internal static void Name(Entity track, ObjectBase host, ObjectBase target)
    {
        if (failed || !Pw(host) || !target || target == host || host._taskforce == null || target._taskforce == null) return;
        if (!target.isUnit() && target is not (Missile or Torpedo)) return;
        try
        {
            if (target.GetMapVehicle(host._taskforce)?.Identified.Value == true) return;        // known: the chart keeps it
            var spies = host._taskforce._identifiedSpyUnits;
            if (target._obp != null && !string.IsNullOrEmpty(target._obp._disguisedAs) && !spies.Contains(target)) spies.Add(target);
            SensorUtils.CheckClassificationOrIdentification(track, host, target, true);
        }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("instant identification off: " + e); }
    }
}

[HarmonyPatch]
internal static class InstantNamePatch
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(TrackComponent))) if (m.Name == nameof(TrackComponent.MakeEmptyTrack)) yield return m;
    }

    static void Postfix(Entity __result, ObjectBase host, ObjectBase target) => Instant.Name(__result, host, target);
}

[HarmonyPatch(typeof(ReactionTime), nameof(ReactionTime.ScaleFor))]
internal static class InstantCrewPatch
{
    static void Postfix(ObjectBase unit, ref float __result) { if (__result > 0 && Instant.Pw(unit)) __result = 0; }
}
