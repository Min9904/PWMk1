using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The PW-Mk1's sonar (0.28.0; ships and the passive side since 0.34.0). The numbers are in systems/sensors.ini, PWMk1_SONAR. The game runs a sonar only while it is under
/// water and lets it hear what the sonar equation allows. This one works from a point just below the surface under the aircraft, whatever the distance, the layers and the land
/// between: active it gets an echo from every ship and submarine of another side, passive it hears them and torpedoes as well. The ping's 261 dB go through the game's own rules:
/// whoever listens hears them. Switched to passive it makes no sound.
/// </summary>
internal static class Ping
{
    internal const string Id = "PWMk1_SONAR";
    internal static bool Is(SensorSystem s) => s?._systemName == Id;

    internal static void Collect(Sonar sonar, List<ObjectBase> contacts, List<SensorEcho> into, bool torpedoes)
    {
        Vector3 here = sonar._parentSonarSystem.SensorPosition;
        foreach (var u in contacts)
        {
            if (!u || u.IsDestroyed || !(u is Submarine or Vessel || (torpedoes && u is Torpedo))) continue;
            Vector3 at = u.transform.position, way = at - here;
            into.Add(new SensorEcho
            {
                _objectBase = u, _objectUID = u.UniqueID, _unityPosition = at, _unitySpeedVector = u.UnityVelocityVector, _directionToTarget = way,
                _toTargetAngleRad = Utils.atan2ToMinusPiToPlusPi(Mathf.Atan2(way.z, way.x)), _distanceToSensorInUnity = way.magnitude,
                _distanceToSensorInM = way.magnitude / BossWeapons.M, _rcs = u._sensorData._maxTargetReflectionStrength, _signalValue = 100
            });
        }
    }
}

/// <summary>On from the start; the sonar button switches it off and on, and EMCON silences it.</summary>
[HarmonyPatch(typeof(SensorSystemSonar), nameof(SensorSystemSonar.LoadFromInI))]
internal static class PingOnPatch
{
    static void Postfix(SensorSystemSonar __instance) { if (Ping.Is(__instance)) __instance._sonar.IsActive.Value = true; }
}

[HarmonyPatch(typeof(SensorSystem), nameof(SensorSystem.SensorPosition), MethodType.Getter)]
internal static class PingPlacePatch
{
    static void Postfix(SensorSystem __instance, ref Vector3 __result) { if (__instance is SensorSystemSonar && Ping.Is(__instance)) __result.y = -.15f; }       // 10 m down
}

[HarmonyPatch(typeof(Sonar), "createActiveSonarContacts")]
internal static class PingPatch
{
    static bool Prefix(Sonar __instance, List<ObjectBase> ____potentialContacts, List<SensorEcho> ____rawActiveSonarEchoes)
    {
        if (!Ping.Is(__instance._parentSonarSystem)) return true;
        Ping.Collect(__instance, ____potentialContacts, ____rawActiveSonarEchoes, false);
        return false;
    }
}

[HarmonyPatch(typeof(Sonar), "createPassiveSonarContacts")]
internal static class ListenPatch
{
    static readonly System.Action<Sonar> tracks = AccessTools.MethodDelegate<System.Action<Sonar>>(AccessTools.Method(typeof(Sonar), "ProducePassiveTracks"));

    static bool Prefix(Sonar __instance, List<ObjectBase> ____potentialContacts)
    {
        if (!Ping.Is(__instance._parentSonarSystem)) return true;
        __instance.RawPassiveSonarReadings.Clear();
        Ping.Collect(__instance, ____potentialContacts, __instance.RawPassiveSonarReadings, true);
        tracks(__instance);
        return false;
    }
}
