using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// The PW-Mk1 can be based on, fly from and land on everything with a flight deck (0.33.0): airfields, every carrier, and every ship or base with a helicopter pad.
/// Where a runway takes it (a launch and a landing spot for planes) nothing changes: catapult or run, normal landing. On all other decks it uses the game's vertical
/// take-off and landing, the one of the Harrier. Only the entry of the PW-Mk1 on such a deck is a VTOL; the aircraft itself stays a normal plane everywhere else.
/// </summary>
internal static class AnyDeck
{
    internal const string Unit = "usaf_pw-mk1";
    sealed class Mark { }
    static readonly ConditionalWeakTable<FlightDeck, Mark> vertical = new();

    internal static bool Is(string name) => string.Equals(name, Unit, StringComparison.OrdinalIgnoreCase);
    internal static bool Vertical(FlightDeck deck) => deck != null && vertical.TryGetValue(deck, out _);

    /// <summary>Once per deck, when it knows its spots and the aircraft types it takes.</summary>
    internal static void Prepare(FlightDeck deck)
    {
        var entry = deck._vehiclesOnBoard.FirstOrDefault(v => Is(v._fileName));
        if (entry == null || Vertical(deck)) return;
        bool Runs(FlightDeckPoint p) => p._allowedTypes.Contains(VehicleType.Plane) && p.CheckSupport(Unit, entry._unitRoles);
        if (deck._launchPoints.Any(Runs) && deck._recoveryPoints.Any(Runs)) return;
        vertical.Add(deck, new Mark());
        entry._type = VehicleType.VTOL;
        Open(deck._launchPoints);
        Open(deck._recoveryPoints);
    }

    /// <summary>Lets VTOLs use the helicopter pads, but only where the deck has no spot for them: no other aircraft gains by it, the deck does not take any.</summary>
    static void Open(IEnumerable<FlightDeckPoint> points)
    {
        if (points.Any(p => p._allowedTypes.Contains(VehicleType.VTOL))) return;
        foreach (var p in points)
            if (p._allowedTypes.Contains(VehicleType.Helicopter) || p._allowedTypes.Contains(VehicleType.Plane)) p._allowedTypes.Add(VehicleType.VTOL);
    }

    /// <summary>The way this aircraft lands on this deck. Asked at every step of the landing, also after a save was loaded.</summary>
    internal static void Set(FlightDeckTask task)
    {
        if (task?.Vehicle is Aircraft ac && Entry.IsPw(ac.Ap)) ac.Ap._isVTOL = Vertical(task._flightDeck);
    }
}

/// <summary>The one list that says which aircraft a deck takes: campaign, mission editor and the deck itself.</summary>
[HarmonyPatch]
internal static class DeckListPatch
{
    static MethodBase TargetMethod() => typeof(FlightDeck).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
        .Single(m => m.Name == "GetSupportedAircraftTypes" && m.GetParameters().Length == 6);

    static void Postfix(IniHandler ini, List<string> __result)
    {
        if (__result == null || ini == null || __result.Any(AnyDeck.Is)) return;
        if (ini.readValue("FlightDeck", "NumberOfRecoveryPoints", 0) > 0 && ini.readValue("FlightDeck", "NumberOfLaunchPoints", 0) > 0) __result.Add(AnyDeck.Unit);
    }
}

[HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadAircraftData))]
internal static class DeckLoadPatch
{
    static void Postfix(FlightDeck __instance)
    {
        try { AnyDeck.Prepare(__instance); }
        catch (Exception e) { Entry.Log?.LogWarning("flight deck: " + e.Message); }
    }
}

/// <summary>Lists of single types, roles and loadouts on a pad do not keep it away from a deck where it lands vertically.</summary>
[HarmonyPatch(typeof(FlightDeckPoint), nameof(FlightDeckPoint.CheckSupport))]
internal static class DeckSpotPatch
{
    static void Postfix(FlightDeckPoint __instance, string className, ref bool __result)
    {
        if (!__result && AnyDeck.Is(className) && AnyDeck.Vertical(__instance._flightDeck)) __result = true;
    }
}

[HarmonyPatch(typeof(HoldingPattern), nameof(HoldingPattern.onEnter))]
internal static class DeckHoldPatch
{
    static void Prefix(HoldingPattern __instance, FlightDeckTask ____flightDeckTask)
    {
        AnyDeck.Set(____flightDeckTask);
        var deck = ____flightDeckTask?._flightDeck;
        if (AnyDeck.Vertical(deck) && deck._holdWaypoints.Count == 0) deck._holdWaypoints = new List<UnityEngine.Vector3>(deck._helicopterHoldWaypoints);
    }
}

[HarmonyPatch(typeof(Approach), nameof(Approach.onEnter))]
internal static class DeckApproachPatch { static void Prefix(FlightDeckTask ____flightDeckTask) => AnyDeck.Set(____flightDeckTask); }

[HarmonyPatch(typeof(ClearRunway), nameof(ClearRunway.onEnter))]
internal static class DeckClearPatch { static void Prefix(FlightDeckTask ____flightDeckTask) => AnyDeck.Set(____flightDeckTask); }

/// <summary>Both take-offs of a VTOL ask whether the nozzles still turn and expect an animation for it. The PW-Mk1 has none: it gets one that never plays (0.33.2; without it every physics step failed).</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.GetCodeAnimationByName))]
internal static class NozzlePatch
{
    static readonly ObjectCodeAnimation still = new();

    static void Postfix(ObjectBase __instance, string animationKey, ref ObjectCodeAnimation __result)
    {
        if (__result == null && animationKey != null && animationKey.StartsWith("Nozzles_", StringComparison.Ordinal) && Entry.IsPw(__instance._obp)) __result = still;
    }
}
