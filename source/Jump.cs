using System;
using HarmonyLib;
using NodeCanvas.Framework;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// "Teleport" in the weapon list of the PW-Mk1 (0.45.0): one click and the aircraft is at its next waypoint. No cooldown, no rounds. It is only a button, not a weapon
/// system: the AI, the chaff key, evasion and orders at a waypoint have nothing they could fire.
/// The aircraft keeps its course and speed and takes the height ordered for that waypoint, never lower than 100 m above the ground. The waypoint counts as reached, so its other
/// orders (radars, weapon status) are carried out and the next click goes on to the one after it.
/// </summary>
internal static class Jump
{
    const string Label = "Teleport";
    static readonly System.Reflection.FieldInfo Reached = AccessTools.Field(typeof(GoToWaypointTask), "_isFinished");
    static readonly System.Reflection.FieldInfo EntryName = AccessTools.Field(typeof(WeaponEntry), "<Name>k__BackingField");

    internal static void AddTo(ObjectEffectorsViewModel list, Aircraft ac)
    {
        foreach (ContextMenuItem old in list.WeaponEntries)
            if (old?.Label as string == Label) return;
        var entry = new WeaponEntry(ac, BaseSystem.SystemType.Generic) { Label = Label, AmmoAmount = 1 };
        entry.Command = new DelegateCommand(_ =>
        {
            try { Go(ac); }
            catch (Exception e) { Entry.Log?.LogWarning("teleport: " + e); }
        });
        EntryName?.SetValue(entry, Label);
        list.WeaponEntries.Add(entry);
        int slot = list.WeaponEntries.Count - 1;
        if (slot < 10) entry.SetWeaponSlotShortcut(slot);
    }

    internal static bool Go(Aircraft ac)
    {
        if (ac == null || ac.IsDestroyed || !ac.AcceptsOrdersFromPlayer) return false;
        if (!ac._isInFlight || !ac.HasControl || ac.transform.parent != null && ac.transform.parent.GetComponentInParent<ObjectBase>() != null)
            return Say(ac, "Teleport: only in the air");
        if (ac.isLanding) return Say(ac, "Teleport: not while landing");
        if (!Next(ac, out VisualActionTask task, out GeoPosition place, out float? height)) return Say(ac, "Teleport: no waypoint set");

        float y = Mathf.Max(height ?? ac.DesiredAltitude.Value, Mathf.Max(0, TerrainUtils.GetHeightAt(place)) + 100 * BossWeapons.M);
        place._height = y;
        float course = Utils.UnityYawToTrueHeading(ac.transform.eulerAngles.y, ac._geoPosition), knots = ac.getVelocityInKnots();
        Vector3 at = Utils.longLatToLocalV3(place, Globals._currentCenterTile);
        at.y = y;
        ac.transform.SetPositionAndRotation(at, Quaternion.Euler(0, Utils.TrueHeadingToUnityYaw(course, place), 0));
        Rigidbody body = ac.RigidBody;
        if (body != null)
        {
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.position = at;
            body.rotation = ac.transform.rotation;
        }
        ac.SetTeleportProtection();                             // else the next shift of the world puts it back
        ac._lastCenterTile = Globals._currentCenterTile;
        ac.setVelocityInKnots(knots);
        ac.Motioncontroller?.SetVelocity(knots * .514444f);
        ac.DesiredAltitude.Value = y;
        ac.PublishKinematics();
        if (task is GoToWaypointTask) Reached?.SetValue(task, true);
        Entry.Log?.LogInfo($"PW-Mk1 {ac.name}: teleported to {place._latitude:0.000} {place._longitude:0.000}, {y / BossWeapons.M * 3.28084f:0} ft");
        return true;
    }

    /// <summary>The waypoint it is on its way to. A plain course order is none: its end is only a far point on that course.</summary>
    static bool Next(Aircraft ac, out VisualActionTask task, out GeoPosition place, out float? height)
    {
        task = null; place = default; height = null;
        if (ac._userRoot == null) return false;
        foreach (var view in ac._userRoot.TaskViewModels)
        {
            BBParameter<WaypointData.WaypointHeightState> state;
            switch (view?.Task)
            {
                case GoToWaypointTask w when !w._setCourse.value && !w._setTurn.value: task = w; state = w._heightState; break;
                case GoToRelativePoint r: task = r; state = r._heightState; break;
                case GoToRelativeToStationPoint s: task = s; state = s._heightState; break;
                default: continue;
            }
            place = task.WaypointPosition;
            if (place._latitude == 0 && place._longitude == 0) continue;
            if (state != null && state.value == WaypointData.WaypointHeightState.Number && place._height > 0) height = (float)place._height;
            return true;
        }
        return false;
    }

    static bool Say(Aircraft ac, string text)
    {
        Globals._mainGameViewModel?.RaiseAlert(ac, text);
        return false;
    }
}

[HarmonyPatch(typeof(ObjectEffectorsViewModel), "CreateWeaponsMenuItems")]
internal static class JumpButtonPatch
{
    static void Postfix(ObjectEffectorsViewModel __instance, ObjectBase objectBase, bool isWaypointEdit)
    {
        if (isWaypointEdit || !(objectBase is Aircraft ac) || !Entry.IsPw(ac.Ap) || !ac.AcceptsOrdersFromPlayer) return;
        try { Jump.AddTo(__instance, ac); }
        catch (Exception e) { Entry.Log?.LogWarning("no teleport button: " + e); }
    }
}
