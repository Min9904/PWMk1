using System;
using System.Runtime.CompilerServices;
using SeaPower;

namespace PWMk1;

// Keep a salvo queued per Aegis cruiser in this scenario only.
// The game's launchers retain their own guidance, range and magazine constraints.
internal static class AegisMission
{
    const string Mission = "PW-Mk1 vs Aegis Carrier Strike Group.ini";
    const string Missile = "usn_rim-66h";
    sealed class Clock { public double Next = 2; }
    static readonly ConditionalWeakTable<Aircraft, Clock> clocks = new();

    internal static void Tick(Aircraft pw)
    {
        if (pw == null || pw.IsDestroyed || pw._taskforce != Globals._playerTaskforce ||
            Globals._enemyTaskforce == null || string.IsNullOrEmpty(Globals.currentMissionFilePath)) return;
        var clock = clocks.GetOrCreateValue(pw);
        double now = GameTime.missionElapsedTime;
        if (now < clock.Next) return;
        clock.Next = now + 4;
        var file = System.IO.Path.GetFileName(Globals.currentMissionFilePath.Replace('\\','/'));
        if (!string.Equals(file, Mission, StringComparison.OrdinalIgnoreCase)) return;
        int orders = 0;
        foreach (var ship in Globals._enemyTaskforce._taskforceVessels)
        {
            if (ship == null || ship.IsDestroyed || ship._externalDestructionNotified ||
                ship._weaponStatus == ObjectBase.WeaponStatus.Hold ||
                ship.getObjectIniName().IndexOf("usn_cg_bunker_hill",StringComparison.OrdinalIgnoreCase)<0) continue;
            if (ship._currentEngageTasks.Exists(t=>t._targetObject==pw && t._ammoId==Missile)) continue;
            if (!ship._obp._weaponSystems.Exists(w=>w is WeaponSystemLauncher &&
                !w.Inoperable.Value && w.getMagazineAmmoCount(Missile)>0)) continue;
            ship.AddEngageTask(new EngageTask(Missile,pw,ship,6));
            orders++;
        }
        if (orders>0) Entry.Log?.LogInfo($"Aegis mission: {orders} cruisers ordered to launch six SM-2s each");
    }
}
