using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

// The same interference applies to every radar echo and fire control calculation,
// including units that spawn after the strike. Do not synthesize a jammer contact.
[HarmonyPatch(typeof(RadarCalculator),"ApplyJammingToDetectionRange")]
internal static class Storm
{
    internal static bool Active;
    internal static bool Restore;
    internal static float Range(float metres) => Mathf.Min(12000f,metres*.15f);

    static void Postfix(ref float __result)
    {
        if(Active) __result=Range(__result);
    }
}

[HarmonyPatch(typeof(SeapowerUI.MapUnitViewModel),nameof(SeapowerUI.MapUnitViewModel.Update))]
internal static class JamMarker
{
    static void Postfix(SeapowerUI.MapUnitViewModel __instance)
    {
        if(!Storm.Active || !string.IsNullOrEmpty(__instance.ContactInfoLine4)) return;
        var unit=__instance.Unit?.BaseObject;
        if(unit!=null && !unit.IsDestroyed && unit is not WeaponBase)
            __instance.ContactInfoLine4="☼";
    }
}

[HarmonyPatch(typeof(SaveLoadManager),"WriteModManifest")]
internal static class StormSave
{
    static void Postfix(IniHandler __0)
    {
        if(Storm.Active) __0.writeValue("PWMk1","CordiumStorm",true);
    }
}

[HarmonyPatch(typeof(SaveLoadManager),nameof(SaveLoadManager.LoadMetadata))]
internal static class StormLoad
{
    static void Postfix()
    {
        Storm.Active=Storm.Restore=SaveLoadManager.IsASaveFile &&
            Singleton<SceneCreator>.Instance.MissionIni.readValue("PWMk1","CordiumStorm",false,false);
    }
}

[HarmonyPatch(typeof(MissionManager),nameof(MissionManager.OnUpdate))]
internal static class RestoreSky
{
    static void Postfix()
    {
        if(!Storm.Restore || !CameraManager.Main) return;
        Storm.Restore=false;
        RedWorld.Begin(CameraManager.Main.transform.position,true);
    }
}

[HarmonyPatch(typeof(MissionManager),nameof(MissionManager.DoUnload))]
internal static class StormEnd
{
    static void Prefix() => Storm.Restore=Storm.Active=false;
}
