using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The PW-Mk1's sonar (0.28.0). The numbers are in systems/sensors.ini, PWMk1_SONAR. The game runs a sonar only while it is under water and lets it hear what the
/// sonar equation allows. This one works from a point just below the surface under the aircraft and gets an echo from every submarine of another side, whatever the distance,
/// the layers and the land between. Its 261 dB go through the game's own rules: whoever listens hears them.
/// </summary>
internal static class Ping
{
    internal const string Id = "PWMk1_SONAR";
    internal static bool Is(SensorSystem s) => s?._systemName == Id;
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
        Vector3 here = __instance._parentSonarSystem.SensorPosition;
        foreach (var u in ____potentialContacts)
        {
            if (u is not Submarine || !u || u.IsDestroyed) continue;
            Vector3 at = u.transform.position, way = at - here;
            ____rawActiveSonarEchoes.Add(new SensorEcho
            {
                _objectBase = u, _objectUID = u.UniqueID, _unityPosition = at, _unitySpeedVector = u.UnityVelocityVector, _directionToTarget = way,
                _toTargetAngleRad = Utils.atan2ToMinusPiToPlusPi(Mathf.Atan2(way.z, way.x)), _distanceToSensorInUnity = way.magnitude,
                _distanceToSensorInM = way.magnitude / BossWeapons.M, _rcs = u._sensorData._maxTargetReflectionStrength, _signalValue = 100
            });
        }
        return false;
    }
}
