using System.Linq;
using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// An order to fire leaves the course of the PW-Mk1 alone (0.39.0). The turning towards the target is switched off in the unit ini (EngageOnlyInsideArc=True); this is the rest of it: the
/// game flies an aircraft to a target in the air that is still out of a missile's range. The order waits for the range instead. Only the BML-U is still flown there.
/// </summary>
internal static class OwnCourse
{
    internal static EngageTask Wanted(Aircraft ac) =>
        ac._currentEngageTasks.FirstOrDefault(t => t?._ammunition?._ap?._ammunitionFileName == SwarmSpreadPatch.SwarmAmmo && ac.EngageTaskBeyondShotRange(t));
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.HasMoveToEngageTask))]
internal static class NoApproachPatch
{
    static void Postfix(Aircraft __instance, ref bool __result) { if (__result && Entry.IsPw(__instance.Ap)) __result = OwnCourse.Wanted(__instance) != null; }
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.GetMoveToEngageTask))]
internal static class ApproachTaskPatch
{
    static void Postfix(Aircraft __instance, ref EngageTask __result) { if (__result != null && Entry.IsPw(__instance.Ap)) __result = OwnCourse.Wanted(__instance); }
}
