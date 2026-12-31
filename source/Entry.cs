using System;
using AnchorChain;
using BepInEx.Logging;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Flight rules the ini cannot express, for the PW-Mk1 only (unit ini name usaf_pw-mk1*):
/// - engines keep full thrust at every altitude (no ThrustLapse), so 0 -> full speed takes ~10 s everywhere;
/// - top speed is a flat 3200 km/h (1728 kn) at every altitude (the game's cap is Mach x speed of sound,
///   which rises again above ~82,000 ft).
/// Everything else (thrust, drag, G, turn rates, ceiling) is plain ini in aircraft/usaf_pw-mk1.ini.
/// </summary>
[ACPlugin(Entry.Guid, "PW-Mk1", Entry.Version)]
public class Entry : IAnchorChainMod
{
    public const string Guid = "local.pwmk1";
    public const string Version = "0.48.3";

    internal const float MaxSpeedKnots = 1728f;                 // 3200 km/h
    internal const float MaxSpeedMs = MaxSpeedKnots * 0.514444f;

    internal static ManualLogSource Log;

    public void TriggerEntryPoint()
    {
        try
        {
            Log = BepInEx.Logging.Logger.CreateLogSource("PWMk1");
            var harmony = new Harmony(Guid);
            harmony.CreateClassProcessor(typeof(ThrustLapsePatch)).Patch();
            harmony.CreateClassProcessor(typeof(SpeedClampPatch)).Patch();
            harmony.CreateClassProcessor(typeof(MaxSpeedDisplayPatch)).Patch();
            harmony.CreateClassProcessor(typeof(AgileTurnPatch)).Patch();
            harmony.CreateClassProcessor(typeof(WaypointPatch)).Patch();
            harmony.CreateClassProcessor(typeof(HitPointsPatch)).Patch();
            harmony.CreateClassProcessor(typeof(LaunchMassPatch)).Patch();
            harmony.CreateClassProcessor(typeof(LateEvasionPatch)).Patch();
            harmony.CreateClassProcessor(typeof(SwarmSpreadPatch)).Patch();
            try { harmony.CreateClassProcessor(typeof(SwarmRibbonPatch)).Patch(); } catch (Exception e) { Log.LogWarning("Swarm ribbons off: " + e.Message); }
            harmony.CreateClassProcessor(typeof(NotchPatch)).Patch();
            harmony.CreateClassProcessor(typeof(NoDropPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsAcquirePatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsTrackPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsRangePatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsTracerPatch)).Patch();
            harmony.CreateClassProcessor(typeof(PwTargetPatch)).Patch();
            harmony.CreateClassProcessor(typeof(PwSeekerPatch)).Patch();
            harmony.CreateClassProcessor(typeof(TsarBombaPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsResolvePatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsShellPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsLeadPatch)).Patch();
            harmony.CreateClassProcessor(typeof(SfxPatch)).Patch();
            harmony.CreateClassProcessor(typeof(SfxAsyncPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ManualOrbPatch)).Patch();
            harmony.CreateClassProcessor(typeof(BarrelPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ReactionPatch)).Patch();
            harmony.CreateClassProcessor(typeof(FlatShellPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ReadyPatch)).Patch();
            harmony.CreateClassProcessor(typeof(BeamAimPatch)).Patch();
            harmony.CreateClassProcessor(typeof(SensorLimitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(AirLimitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CrewLimitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(VisionLimitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CallPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CoursePatch)).Patch();
            harmony.CreateClassProcessor(typeof(BurstPatch)).Patch();
            foreach (var look in new[] { typeof(SupermanoeuvrePatch), typeof(MomentumPatch), typeof(SteerPatch), typeof(RedLightPatch), typeof(RedFogPatch) })
                try { harmony.CreateClassProcessor(look).Patch(); } catch (Exception e) { Log.LogWarning(look.Name + " off: " + e.Message); }
            harmony.CreateClassProcessor(typeof(InterceptPatch)).Patch();
            harmony.CreateClassProcessor(typeof(EufbInvinciblePatch)).Patch();
            foreach (var quiet in new[] { typeof(EufbGunPatch), typeof(EufbBlastPatch) })
                try { harmony.CreateClassProcessor(quiet).Patch(); } catch (Exception e) { Log.LogWarning(quiet.Name + " off: " + e.Message); }
            foreach (var stdm in new[] { typeof(StdmChasePatch), typeof(StdmSpeedPatch), typeof(StdmAnglePatch), typeof(StdmOwnPatch), typeof(StdmOddsPatch) })
                try { harmony.CreateClassProcessor(stdm).Patch(); } catch (Exception e) { Log.LogWarning(stdm.Name + " off: " + e.Message); }
            foreach (var ping in new[] { typeof(PingOnPatch), typeof(PingPlacePatch), typeof(PingPatch), typeof(ListenPatch) })
                try { harmony.CreateClassProcessor(ping).Patch(); } catch (Exception e) { Log.LogWarning(ping.Name + " off: " + e.Message); }
            foreach (var brain in new[] { typeof(BrainCoursePatch), typeof(BrainOnlyPatch), typeof(BrainNeverPatch), typeof(BrainStayPatch) })
                try { harmony.CreateClassProcessor(brain).Patch(); } catch (Exception e) { Log.LogWarning(brain.Name + " off: " + e.Message); }
            foreach (var fury in new[] { typeof(FuryTurretPatch), typeof(FuryReachPatch) })
                try { harmony.CreateClassProcessor(fury).Patch(); } catch (Exception e) { Log.LogWarning(fury.Name + " off: " + e.Message); }
            foreach (var page in new[] { typeof(ReferenceRadiusPatch), typeof(ReferenceDamagePatch) })
                try { harmony.CreateClassProcessor(page).Patch(); } catch (Exception e) { Log.LogWarning(page.Name + " off: " + e.Message); }
            harmony.CreateClassProcessor(typeof(QuietContactPatch)).Patch();
            harmony.CreateClassProcessor(typeof(StrikeTargetPatch)).Patch();
            harmony.CreateClassProcessor(typeof(Storm)).Patch();
            harmony.CreateClassProcessor(typeof(StormSave)).Patch();
            harmony.CreateClassProcessor(typeof(StormLoad)).Patch();
            harmony.CreateClassProcessor(typeof(RestoreSky)).Patch();
            harmony.CreateClassProcessor(typeof(StormEnd)).Patch();
            harmony.CreateClassProcessor(typeof(JamMarker)).Patch();
            foreach (var loud in new[] { typeof(ShakePatch), typeof(SteadyEnginePatch), typeof(ReadyCountPatch), typeof(HushPatch), typeof(HushMotorPatch), typeof(HushBlastPatch), typeof(HushEndPatch), typeof(NeedleAimPatch), typeof(NeedleOddsPatch), typeof(SalvoPatch) })
                try { harmony.CreateClassProcessor(loud).Patch(); } catch (Exception e) { Log.LogWarning(loud.Name + " off: " + e.Message); }
            foreach (var depth in new[] { typeof(DryPatch), typeof(DepthGunPatch), typeof(DepthAimPatch), typeof(DepthTargetPatch), typeof(DepthShellPatch) })
                try { harmony.CreateClassProcessor(depth).Patch(); } catch (Exception e) { Log.LogWarning(depth.Name + " off: " + e.Message); }
            foreach (var instant in new[] { typeof(InstantNamePatch), typeof(InstantCrewPatch) })
                try { harmony.CreateClassProcessor(instant).Patch(); } catch (Exception e) { Log.LogWarning(instant.Name + " off: " + e.Message); }
            try { harmony.CreateClassProcessor(typeof(JumpButtonPatch)).Patch(); } catch (Exception e) { Log.LogWarning("teleport button off: " + e.Message); }
            foreach (var course in new[] { typeof(NoApproachPatch), typeof(ApproachTaskPatch) })
                try { harmony.CreateClassProcessor(course).Patch(); } catch (Exception e) { Log.LogWarning(course.Name + " off: " + e.Message); }
            foreach (var radar in new[] { typeof(NeedleSeekPatch), typeof(NeedleHeardPatch), typeof(NeedleSignalPatch) })
                try { harmony.CreateClassProcessor(radar).Patch(); } catch (Exception e) { Log.LogWarning(radar.Name + " off: " + e.Message); }
            foreach (var deck in new[] { typeof(DeckLoadPatch), typeof(DeckSpotPatch), typeof(DeckHoldPatch), typeof(DeckApproachPatch), typeof(DeckClearPatch), typeof(NozzlePatch), typeof(DeckListPatch) })
                try { harmony.CreateClassProcessor(deck).Patch(); } catch (Exception e) { Log.LogWarning(deck.Name + " off: " + e.Message); }
            try { harmony.CreateClassProcessor(typeof(EndlessFuelPatch)).Patch(); } catch (Exception e) { Log.LogWarning("endless fuel off: " + e.Message); }
            try { harmony.CreateClassProcessor(typeof(GearPatch)).Patch(); } catch (Exception e) { Log.LogWarning("landing gear off: " + e.Message); }
            try { ReloadBar.Launch(); } catch (Exception e) { Log.LogWarning("reload bar not started: " + e.Message); }
            try { SensorViewPoller.Launch(); } catch (Exception e) { Log.LogWarning("Sensor View link not started: " + e.Message); }
            Log.LogInfo($"PW-Mk1 {Version} ready");
        }
        catch (Exception e)
        {
            Debug.LogError($"[PWMk1] failed to initialize: {e}");
            try { Log?.LogError("Failed to initialize: " + e); } catch { }
        }
    }

    internal static bool IsPw(ObjectBaseParameters p)
    {
        string n = p?._objectIniName;
        return n != null && n.StartsWith("usaf_pw-mk1", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Full thrust at any altitude (also used by the drag set-up, which build.py's numbers assume).</summary>
[HarmonyPatch(typeof(AircraftParameters), nameof(AircraftParameters.ThrustLapse))]
internal static class ThrustLapsePatch
{
    static void Postfix(AircraftParameters __instance, ref float __result)
    {
        if (Entry.IsPw(__instance))
            __result = 1f;
    }
}

/// <summary>Flat 1728 kn cap after the game's own speed step.</summary>
[HarmonyPatch(typeof(FixedWingFlightPhysics), nameof(FixedWingFlightPhysics.OnFixedUpdate))]
internal static class SpeedClampPatch
{

    static void Postfix(FixedWingFlightPhysics __instance)
    {
        AircraftParameters ap = __instance._aircraftParameters;
        if (!Entry.IsPw(ap))
            return;
        if (__instance.Velocity > Entry.MaxSpeedMs)
            __instance.Velocity = Entry.MaxSpeedMs;
        try { Brain.Tick(__instance._aircraft); }
        catch (Exception e) { Entry.Log?.LogWarning("computer pilot: " + e); }
        Fury.Tick(__instance._aircraft);
        try { AegisMission.Tick(__instance._aircraft); }
        catch (Exception e) { Entry.Log?.LogWarning("Aegis mission: " + e.Message); }
        try { EmberTrail.Tick(__instance._aircraft); }
        catch (Exception e) { Entry.Log?.LogWarning("ember trail: " + e.Message); }
        try { Surfaces.Tick(__instance._aircraft, __instance.Velocity * 1.94384f); }
        catch (Exception e) { Entry.Log?.LogWarning("control surfaces: " + e.Message); }
        try { Burner.Tick(__instance._aircraft); }
        catch (Exception e) { Entry.Log?.LogWarning("afterburners: " + e.Message); }
        try { Racks.Tick(__instance._aircraft); }
        catch (Exception e) { Entry.Log?.LogWarning("racks: " + e.Message); }
    }
}

/// <summary>
/// Follow AI steering at up to 240 degrees/s, easing off near alignment.
/// Normal physics stay for manual control (player override), control overrides, landing and when not in flight.
/// </summary>
[HarmonyPatch(typeof(FixedWingFlightPhysics), "CalculateQuaternionControls")]
internal static class AgileTurnPatch
{
    static readonly AccessTools.FieldRef<FixedWingFlightPhysics, Vector3> EffectiveInput =
        AccessTools.FieldRefAccess<FixedWingFlightPhysics, Vector3>("effectiveInput");

    const float Build = 700;                    // degrees per second, each second
    sealed class Turn { public float Rate; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FixedWingFlightPhysics, Turn> Turns = new();

    internal static bool Steers(FixedWingFlightPhysics body)
    {
        Aircraft ac = body._aircraft;
        // loitering (no waypoint left) is the game's flying, but not when the AI pilot has a target: it flew on straight through 90 missiles (0.48.0)
        return Entry.IsPw(body._aircraftParameters) && !body.controlOverride && ac != null && ac._isInFlight && !ac.isLanding && (!ac.isLoitering || Brain.Target(ac)) && !ac._playerCommandOverride;
    }

    static bool Prefix(FixedWingFlightPhysics __instance)
    {
        if (!Steers(__instance))
            return true;
        if (Brain.Fly(__instance))
        {
            __instance.PitchRate = __instance.YawRate = __instance.BankRate = 0f;
            EffectiveInput(__instance) = Vector3.zero;
            return false;
        }
        Vector3 err = __instance.PositionError;
        if (err.sqrMagnitude < 1e-8f)
            return true;
        float calm = Supermanoeuvre.Calm(__instance._aircraft), rate = Mathf.Lerp(40, 240, calm), bank = __instance.DesiredBankAngle;
        if (Outbound.Now(__instance, err, Mathf.Max(rate, 60)))
        {
            Vector3 ahead = Vector3.ProjectOnPlane(__instance.transform.forward, Vector3.up).normalized;
            err = ahead * Mathf.Max(5, new Vector2(err.x, err.z).magnitude) + Vector3.up * err.y;
            bank = 0;
        }
        err = Climb.Way(__instance, err);
        Vector3 dir = err.normalized;
        if (Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.995f)  // straight up/down: keep heading, avoid a degenerate look rotation
            return true;
        Vector3 up = Quaternion.AngleAxis(bank, dir) * Vector3.up;
        var tr = __instance.transform;
        var goal = Quaternion.LookRotation(dir, up);
        float angle = Quaternion.Angle(tr.rotation, goal);
        float dt = GameTime.fixedDeltaTime;
        if (dt > 0)
        {
            // the turn builds up and runs out softly (0.28.0); it used to start at the full 240 degrees a second and look like a twitch
            var turn = Turns.GetOrCreateValue(__instance);
            if (calm < .02f) turn.Rate = 0;
            float step = angle > .15f ? Mathf.Min(rate * dt, angle * (1f - Mathf.Exp(-9f * dt)), (turn.Rate + Build * dt) * dt) : 0;
            turn.Rate = step / dt;
            if (step > 0) tr.rotation = Quaternion.RotateTowards(tr.rotation, goal, step);
        }
        __instance.PitchRate = 0f;
        __instance.YawRate = 0f;
        __instance.BankRate = 0f;
        EffectiveInput(__instance) = Vector3.zero;
        return false;
    }
}

/// <summary>
/// A waypoint beside the aircraft (0.28.0). The game takes the turning circle from MaxG, 1.4 km at 870 kn, and sends an aircraft whose waypoint
/// lies inside it to the other side first. The PW-Mk1 turns in a tenth of that, had the point in the circle of the other side at once and changed sides for ever without getting
/// there; a dodge often ended like that. That rule is left out here (WaypointPatch). With a waypoint too close beside or behind it flies straight on until there is room, then turns
/// back: in the simulation (tools/orbit.py) every waypoint is reached.
/// </summary>
internal static class Outbound
{
    sealed class Leg { public bool On; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FixedWingFlightPhysics, Leg> all = new();

    internal static bool Now(FixedWingFlightPhysics body, Vector3 way, float rate)
    {
        var leg = all.GetOrCreateValue(body);
        way.y = 0;
        float round = body.Velocity / (rate * Mathf.Deg2Rad) * BossWeapons.M, far = way.magnitude;
        if (leg.On) leg.On = far < 3 * round;
        else leg.On = far < 2 * round && Vector3.Angle(Vector3.ProjectOnPlane(body.transform.forward, Vector3.up), way) > 50;
        return leg.On;
    }
}

[HarmonyPatch(typeof(FixedWingFlightPhysics), "AdjustCommandPositionForTurnRadius")]
internal static class WaypointPatch
{
    static bool Prefix(FixedWingFlightPhysics __instance) => !AgileTurnPatch.Steers(__instance);
}

/// <summary>
/// Takes 15 hits (was 500): in the game any missile / bomb / shell hit on an aircraft (Aircraft.notifyOfHit) disables every
/// system and destroys it. The PW-Mk1 ignores the first 14 of those and goes down on the 15th. Gun / CIWS fire
/// uses its own durability model ([General] Health in the aircraft ini); crashes and fuel-out are unchanged.
/// Known side effect: the game still logs a kill / "shot down" alert for each absorbed hit.
/// </summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.notifyOfHit))]
internal static class HitPointsPatch
{
    internal static int HitsToKill = 15;

    /// <summary>Seconds after a hit in which no other one counts: Godzilla's breath hits 4 times a second and took 9 of 15 in one go, now 3.
    /// Game time, so time compression changes nothing. Guns and CIWS (the durability in the ini) and crashes do not come through here.</summary>
    internal const float Untouchable = 1;

    sealed class Counter { public int Hits; public float Last = float.NegativeInfinity; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Aircraft, Counter> Hits = new();

    /// <summary>Hits it can still take.</summary>
    internal static int Left(Aircraft ac) => ac && Hits.TryGetValue(ac, out var c) ? Math.Max(0, HitsToKill - c.Hits) : HitsToKill;

    /// <summary>What is left of it: 1 unhurt, 0 gone.</summary>
    internal static float Health(Aircraft ac) => ac && Hits.TryGetValue(ac, out var c) ? Mathf.Clamp01(1 - c.Hits / (float)HitsToKill) : 1;

    static bool Prefix(Aircraft __instance)
    {
        if (__instance == null || !Entry.IsPw(__instance.Ap) || __instance.IsDestroyed)
            return true;
        Counter c = Hits.GetOrCreateValue(__instance);
        if (Time.time - c.Last < Untouchable)
            return false;
        c.Last = Time.time;
        c.Hits++;
        if (c.Hits >= HitsToKill)
        {
            Entry.Log?.LogInfo($"PW-Mk1 {__instance.name}: hit {c.Hits}/{HitsToKill} - going down");
            return true;
        }
        Entry.Log?.LogInfo($"PW-Mk1 {__instance.name}: absorbed hit {c.Hits}/{HitsToKill}");
        return false;
    }
}

/// <summary>
/// Weight fix: every launched weapon takes its mass off the aircraft's loadout mass (WeaponBase.CommonLaunchSettings),
/// but only hardpoint stores were ever added to it. The PW-Mk1's ship-style swarm launcher fired 82 x 540 kg, the
/// mass went negative and thrust became a brake (stuck at the 80 kn stall floor). Give back the mass of anything the
/// PW-Mk1 launches from a non-hardpoint system.
/// </summary>
[HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.CommonLaunchSettings))]
internal static class LaunchMassPatch
{
    static void Postfix(WeaponBase __instance, WeaponSystem weaponSystem, bool isSubmunition)
    {
        if (isSubmunition || weaponSystem is WeaponSystemHardpoint || __instance._ap == null)
            return;
        if (__instance._launchPlatform?._obp is AircraftParameters ap && Entry.IsPw(ap))
            ap._loadoutMass += __instance._ap._massInKg;
    }
}

/// <summary>
/// Last-second evasion: both of the game's evasion modes (default and advanced) go through
/// Aircraft.CanEvadeMissiles(). The PW-Mk1 only says yes once the incoming missile is within EvadeSeconds of impact,
/// so it keeps flying its task until then.
/// </summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.CanEvadeMissiles))]
internal static class LateEvasionPatch
{
    internal const float EvadeSeconds = 2.5f;

    internal static readonly bool NeverEvade = true;   // no dodging at all. false = notch (NotchPatch) only in the last EvadeSeconds

    static void Postfix(Aircraft __instance, ref bool __result)
    {
        if (!__result || !Entry.IsPw(__instance.Ap))
            return;
        if (NeverEvade)
        {
            __result = false;
            return;
        }
        Missile m = __instance.ThreateningMissile ?? __instance._missileToEvade;
        if (m == null || m.IsDestroyed)
        {
            __result = false;
            return;
        }
        Vector3 d = __instance.transform.position - m.transform.position;
        float closing = Vector3.Dot(m._velocityVecInUnity - __instance._velocityVecInUnity, d.normalized);
        __result = closing > 1e-4f && d.magnitude / closing <= EvadeSeconds;
    }
}

/// <summary>
/// Self-refilling stores: every RefillEverySeconds of game time each PW-Mk1 magazine (nose guns, swarm, STDM rails,
/// CIWS, chaff) gains RefillFraction of its starting load. What is in the magazine and what is loaded are together never
/// more than that load (0.28.0; before, the loaded rounds were left out: 4 STDMs, 246 BML-U). Launchers and guns reload from them as usual.
/// </summary>
internal static class Refill
{
    internal const double RefillEverySeconds = 5.0;
    internal const float RefillFraction = 0.10f;

    sealed class Clock { public double Next = -1; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AircraftParameters, Clock> Clocks = new();

    /// <summary>How many rounds are missing; below 0: that many too many.</summary>
    internal static int Room(WeaponMagazineSystem mag, Ammunition ammo)
    {
        if (ammo?._ap == null || !mag._initialAmmoCount.TryGetValue(ammo, out int full)) return 0;
        string name = ammo._ap._ammunitionFileName;
        full = Math.Min(full, name switch { "pwmk1_railgun" or "pwmk1_superrail" => 1, Stdm.Ammo => 2, SwarmSpreadPatch.SwarmAmmo => 82, _ => int.MaxValue });       // saves from before 0.28.0 still have more
        int have = mag.getAmmunitionCount(name);
        foreach (var w in mag._associatedWeaponSystems)
            have += w is WeaponSystemGun ? 0                                              // a gun's loaded rounds stay in the magazine's count until they are fired
                : w is WeaponSystemLauncher l ? l.getNumberOfAmmunitionInAllContainers() : w.getLoadedAmmoCount(name);
        return full - have;
    }

    internal static void Add(WeaponMagazineSystem mag, int most = int.MaxValue)
    {
        foreach (Ammunition ammo in mag._ammunitionList)
        {
            string name = ammo?._ap?._ammunitionFileName;
            if (name == null || name == Eufb.Ammo) continue;                              // two bombs, no more
            int room = Room(mag, ammo);
            if (room < 0) room = -Math.Min(-room, mag.getAmmunitionCount(name));
            else room = Math.Min(room, most > 0 ? most : Math.Max(1, (int)(mag._initialAmmoCount[ammo] * RefillFraction)));
            if (room != 0) mag.increaseAmmunitionCount(name, room);
        }
    }

    internal static void Tick(AircraftParameters ap)
    {
        Clock c = Clocks.GetOrCreateValue(ap);
        double now = GameTime.missionElapsedTime;
        if (c.Next < 0) { c.Next = now + RefillEverySeconds; return; }
        if (now < c.Next && c.Next - now <= RefillEverySeconds) return;
        c.Next = now + RefillEverySeconds;
        foreach (WeaponMagazineSystem mag in ap._magazineSystems)
            if (mag != null) Add(mag, 0);
    }
}

/// <summary>
/// Swarm spread: a fire order sends the whole salvo at one target. For PW-Mk1 swarm missiles, each launch of a salvo
/// is re-aimed round-robin over hostile units and in-flight weapons inside the 60 deg cone
/// ahead (30 deg off the nose), within the missile's range including airborne weapons;
/// a new salvo (more than SalvoGapSeconds since the last launch) rebuilds the list.
/// </summary>
[HarmonyPatch(typeof(Missile), nameof(Missile.Container_Launch))]
internal static class SwarmSpreadPatch
{
    internal const string SwarmAmmo = "pwmk1_swarm";
    internal const float ConeHalfAngle = 30f;
    internal const double SalvoGapSeconds = 4.0;

    sealed class Salvo { public double Last = -1; public int Fired; public readonly System.Collections.Generic.List<ObjectBase> Targets = new(); }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ObjectBase, Salvo> Salvos = new();

    static void Prefix(Missile __instance, ref ObjectBase targetObject, ref Vector3 bearingOnlyTargetPosition, WeaponSystem weaponSystem)
    {
        try
        {
            ObjectBase pw = weaponSystem?._baseObject;
            if (pw == null || __instance._ap == null || __instance._ap._ammunitionFileName != SwarmAmmo || !Entry.IsPw(pw._obp))
                return;
            Salvo s = Salvos.GetOrCreateValue(pw);
            double now = GameTime.missionElapsedTime;
            int count=weaponSystem._vwp._salvoFireAmount;
            if (s.Last < 0 || now < s.Last || now - s.Last > SalvoGapSeconds || s.Fired>=count)
            {
                s.Targets.Clear();
                s.Fired = 0;
                Collect(pw, targetObject, __instance._ap._launchRangesInUnity.y, s.Targets);
                int all = s.Targets.Count, real = s.Targets.FindIndex(t => t is WeaponBase);
                if (real < 0) real = all;
                var deal = Deal(real, all - real, count).ConvertAll(i => s.Targets[i]);
                s.Targets.Clear();
                s.Targets.AddRange(deal);
                Entry.Log?.LogInfo($"PW swarm starting: {count} rounds, {real} targets, {all - real} weapons in the air; {deal.FindAll(t => t is not WeaponBase).Count} go for the targets");
            }
            s.Last = now;
            s.Fired++;
            // Weapons can be destroyed or returned to the pool during a salvo.
            // Never pass a dead contact to CommonLaunchSettings.
            // One whose target is gone by now takes the next that is left, and a dealt one goes to the back: the list serves a salvo of any size.
            while(s.Targets.Count>0)
            {
                var t=s.Targets[0];
                s.Targets.RemoveAt(0);
                if(!PwTargets.Live(t) || !Beam.Eligible(t,pw._taskforce)) continue;
                s.Targets.Add(t);
                targetObject=t;
                bearingOnlyTargetPosition=t.transform.position;
                return;
            }
            if(!PwTargets.Live(targetObject) || !Beam.Eligible(targetObject,pw._taskforce))
                targetObject=null;
        }
        catch (Exception e) { Entry.Log?.LogWarning("swarm spread: " + e.Message); }
    }

    static void Postfix(Missile __instance,WeaponSystem weaponSystem)
    {
        if(__instance._ap?._ammunitionFileName!=SwarmAmmo || weaponSystem?._baseObject==null) return;
        try { if (Entry.IsPw(weaponSystem._baseObject._obp)) Needles.Launched(__instance); }
        catch (Exception e) { Entry.Log?.LogWarning("needles: " + e.Message); }
        if(Salvos.TryGetValue(weaponSystem._baseObject,out var first) && first.Fired==1)
            Sfx.Ride(weaponSystem._baseObject.transform,default,"pwmk1/swarm_launch",1,6,false,40);
        if(Salvos.TryGetValue(weaponSystem._baseObject,out var s) && (s.Fired==1 || s.Fired==weaponSystem._vwp._salvoFireAmount))
            Entry.Log?.LogInfo($"PW swarm launched {s.Fired}/{weaponSystem._vwp._salvoFireAmount}, airborne={__instance._isTargetAirborne}, proximity={__instance._proximityFuse}");
    }

    internal const float Vicinity = 10;         // nm round the ordered target

    internal const int Each = 4;                // BML-Us for every ship, aircraft and land target before the first one goes for a missile in the air
    internal const float Least = .5f;           // and never less than this share of a salvo

    /// <summary>
    /// Who gets the missiles of a salvo (0.48.0; it was one each in turn, and with 80 missiles
    /// in the air two of 82 went for the ships). First Each for every real target, at least the share Least; then one for every weapon in the air; all the rest for the real targets again.
    /// Returns places in the list: real targets are 0 to real - 1, weapons follow.
    /// </summary>
    internal static System.Collections.Generic.List<int> Deal(int real, int weapons, int count)
    {
        var deal = new System.Collections.Generic.List<int>(count);
        int first = real == 0 ? 0 : Math.Min(count, Math.Max(real * Each, (int)Math.Ceiling(count * Least)));
        for (int i = 0; i < first; i++) deal.Add(i % real);
        for (int i = 0; i < weapons && deal.Count < count; i++) deal.Add(real + i);
        if (real + weapons > 0)
            for (int i = first; deal.Count < count; i++) deal.Add(real > 0 ? i % real : (i - first) % weapons);
        return deal;
    }

    /// <summary>
    /// Everybody the salvo can go for: the ordered target, every enemy round it, nearest first, wherever the nose points (0.41.0), then the others in the cone ahead. Ships, aircraft,
    /// submarines and land targets come before weapons in the air.
    /// </summary>
    static void Collect(ObjectBase pw, ObjectBase ordered, float rangeUnity, System.Collections.Generic.List<ObjectBase> into)
    {
        Vector3 fwd = pw.transform.forward, here = pw.transform.position, middle = ordered != null ? ordered.transform.position : here + fwd * 1e6f;
        float near = Vicinity * 1852 * BossWeapons.M;
        var found = new System.Collections.Generic.List<(float cost, ObjectBase unit)>();
        foreach (var o in Beam.Units())
        {
            if (o == null || o == pw || o == ordered || !PwTargets.Hostile(pw, o)) continue;
            Vector3 d = o.transform.position - here;
            float aside = (o.transform.position - middle).magnitude;
            if (d.magnitude > rangeUnity || aside > near && Vector3.Angle(fwd, d) > ConeHalfAngle) continue;
            found.Add((aside + (aside > near ? 1e5f : 0) + (o is WeaponBase ? 1e6f : 0), o));
        }
        found.Sort((a, b) => a.cost.CompareTo(b.cost));
        if (ordered != null && !ordered.IsDestroyed) found.Insert(0, (0, ordered));
        foreach (var f in found) if (f.unit is not WeaponBase) into.Add(f.unit);
        foreach (var f in found) if (f.unit is WeaponBase) into.Add(f.unit);
    }
}

/// <summary>
/// Notch: when the PW-Mk1 does dodge (last EvadeSeconds, see LateEvasionPatch), both of the game's evasion states
/// (EvadeMissile weaves +-85 deg, AdvancedMissileEvasion) are overridden after they run: the aircraft steers exactly
/// 90 deg off the incoming missile's line of sight, on the side nearer its current heading; instant turning snaps it
/// there. The game has no Doppler/notch radar model, so this is the manoeuvre only (the missile must out-turn it).
/// </summary>
[HarmonyPatch]
internal static class NotchPatch
{
    static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(AircraftStates.EvadeMissile), "onFixedUpdate");
        yield return AccessTools.Method(typeof(AircraftStates.AdvancedMissileEvasion), "onFixedUpdate");
    }

    static void Postfix(AircraftStates.StateTemplate __instance)
    {
        Aircraft ac = __instance?._aircraft;
        if (ac == null || !Entry.IsPw(ac.Ap) || ac.Motioncontroller == null)
            return;
        Missile m = ac.ThreateningMissile ?? ac._missileToEvade;
        if (m == null || m.IsDestroyed)
            return;
        Vector3 los = ac.transform.position - m.transform.position;
        los.y = 0f;
        if (los.sqrMagnitude < 1e-8f)
            return;
        Vector3 beam = Vector3.Cross(Vector3.up, los.normalized);
        if (Vector3.Dot(beam, ac.transform.forward) < 0f)
            beam = -beam;
        ac.Motioncontroller.CommandPosition = ac.transform.position + beam * 148.80937f;   // 10 km out along the beam
    }
}

/// <summary>
/// No drop: every missile launched by an aircraft first enters DropFromAircraft, and a missile coming out of that
/// state does not get the launching platform's motion in its first 2 s (Launch.takeAction), so at 3200 km/h the
/// PW-Mk1 "pooped" its swarm out behind it. Missiles from the PW-Mk1's launchers (swarm, AIM-9X rails - not
/// hardpoints) skip the drop: straight into Launch (motor lit, platform motion carried over), no drop velocity.
/// </summary>
[HarmonyPatch(typeof(Missile), nameof(Missile.Container_Launch))]
internal static class NoDropPatch
{
    static readonly System.Reflection.MethodInfo ChangeState = AccessTools.Method(typeof(Missile), "changeState");
    static readonly System.Type LaunchState = AccessTools.Inner(typeof(Missile), "Launch");
    static readonly AccessTools.FieldRef<WeaponBase, WeaponBase.FlightStage> PrevStage =
        AccessTools.FieldRefAccess<WeaponBase, WeaponBase.FlightStage>("_prevflightState");
    static readonly AccessTools.FieldRef<Missile, Vector3> DropVelocity = AccessTools.FieldRefAccess<Missile, Vector3>("_dropVelocity");

    static void Postfix(Missile __instance, WeaponSystem weaponSystem)
    {
        try
        {
            if (!(weaponSystem is WeaponSystemLauncher) || weaponSystem._baseObject == null || !Entry.IsPw(weaponSystem._baseObject._obp))
                return;
            if (__instance._flightStage != WeaponBase.FlightStage.DropFromAircraft || ChangeState == null || LaunchState == null)
                return;
            DropVelocity(__instance) = Vector3.zero;
            PrevStage(__instance) = WeaponBase.FlightStage.None;
            object launch = AccessTools.Constructor(LaunchState, new[] { typeof(Missile) })?.Invoke(new object[] { __instance });
            if (launch == null)
                return;
            ChangeState.Invoke(__instance, new[] { launch });
        }
        catch (Exception e) { Entry.Log?.LogWarning("no-drop: " + e.Message); }
    }
}

/// <summary>
/// Tsar Bomba on death: when a PW-Mk1 is destroyed, a 50 Mt surface burst goes off under it - Euromod's
/// 500 kt effect x4.64 (assets/pwmk1/pwmk1_death.ini), every ship / aircraft / helicopter / land unit / shallow sub of
/// any side within KillRadiusKm is destroyed (another PW-Mk1 caught in it detonates too), and a black crater disc with
/// a dark rim is laid on the sea / ground at ground zero ("a hole in the map").
/// </summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.notifyOfExternalDestruction))]
internal static class TsarBombaPatch
{
    internal const float KillRadiusKm = 35f;     // Tsar Bomba: severe destruction out to ~35 km
    internal const float CraterRadiusKm = 3f;
    internal const float RimRadiusKm = 3.4f;
    const float UnitsPerKm = 1000f / 67.200066f;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ObjectBase, object> Detonated = new();

    static void Prefix(ObjectBase __instance, out bool __state)
    {
        __state = false;
        if (!(__instance is Aircraft ac) || !Entry.IsPw(ac.Ap) || ac.IsDestroyed || Detonated.TryGetValue(ac, out _))
            return;
        Detonated.Add(ac, new object());
        __state = true;
    }

    static void Postfix(ObjectBase __instance, bool __state)
    {
        if (!__state)
            return;
        try { Detonate((Aircraft)__instance); }
        catch (Exception e) { Entry.Log?.LogWarning("tsar bomba: " + e); }
    }

    static void Detonate(Aircraft ac)
    {
        Vector3 p = ac.transform.position;
        float surface = 0f;
        try { surface = Mathf.Max(0f, ac.SurfaceHeightInUnity); } catch { }
        Vector3 gz = new Vector3(p.x, surface, p.z);
        Entry.Log?.LogInfo($"PW-Mk1 {ac.name}: TSAR BOMBA at {gz}");

        // the blast effect
        IniHandler ini = Utils.openIniFile("", "assets/pwmk1/pwmk1_death.ini");
        if (ini != null)
        {
            var fx = new Effect(ini, "Particles", "Nuke");
            if (fx._isAvailable)
                SvEffects.Track(Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(fx, gz, Quaternion.identity, true, 1f)), 180);
        }

        DeathSun.Spawn(p);

        // the hole
        Disc("pwmk1_crater_rim", gz + Vector3.up * 0.02f, RimRadiusKm, "assets/pwmk1/pwmk1_crater_rim_mat.ini");
        Disc("pwmk1_crater", gz + Vector3.up * 0.03f, CraterRadiusKm, "assets/pwmk1/pwmk1_crater_mat.ini");

        // everything in range goes
        float r = KillRadiusKm * UnitsPerKm;
        int killed = 0;
        foreach (Taskforce tf in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
        {
            if (tf == null) continue;
            var victims = new System.Collections.Generic.List<ObjectBase>();
            victims.AddRange(tf._taskforceVessels);
            victims.AddRange(tf._taskforceAircraft);
            victims.AddRange(tf._taskforceHelicopters);
            victims.AddRange(tf._taskforceLandUnits);
            foreach (ObjectBase o in victims)
            {
                if (o == null || o == ac || o.IsDestroyed) continue;
                if ((o.transform.position - gz).magnitude > r) continue;
                try { Ruin.Kill(o); killed++; } catch { }
            }
        }
        killed += Depth.Nuke(gz, KillRadiusKm);
        Entry.Log?.LogInfo($"PW-Mk1 tsar bomba: {killed} units destroyed within {KillRadiusKm} km");
    }

    static void Disc(string name, Vector3 pos, float radiusKm, string material)
    {
        GameObject d = SvEffects.Track(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
        d.name = name;
        var col = d.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);
        float dia = 2f * radiusKm * UnitsPerKm;
        d.transform.position = pos;
        d.transform.localScale = new Vector3(dia, 0.01f, dia);
        Material m = Singleton<ResourceLoader>.Instance.getMaterialResource(material);
        var mr = d.GetComponent<MeshRenderer>();
        if (m != null && mr != null)
        {
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}

/// <summary>
/// The pack's own sounds: the game loads unit sounds only from its built-in resources. Names starting with "pwmk1/"
/// (e.g. EngineAudioClip=pwmk1/engine_idle2 in the aircraft ini) are served from assets/pwmk1/sfx/&lt;name&gt;.wav
/// (16-bit PCM, made by tools/build.py from the pack's ogg files), built into AudioClips once.
/// </summary>
internal static class Sfx
{
    static readonly System.Collections.Generic.Dictionary<string, AudioClip> Clips = new();

    internal static bool Mine(string name) => name != null && name.StartsWith("pwmk1/", StringComparison.OrdinalIgnoreCase);

    internal static AudioClip Get(string name)
    {
        if (Clips.TryGetValue(name, out AudioClip c) && c != null)
            return c;
        c = null;
        try
        {
            string file = Singleton<FileManager>.Instance.GetFile("assets/pwmk1/sfx/" + name.Substring(6) + ".wav");
            if (!string.IsNullOrEmpty(file) && System.IO.File.Exists(file))
                c = FromWav(System.IO.File.ReadAllBytes(file), name);
            else
                Entry.Log?.LogWarning("sound not found: " + name);
        }
        catch (Exception e) { Entry.Log?.LogWarning($"sound {name}: {e.Message}"); }
        Clips[name] = c;
        return c;
    }

    static AudioClip FromWav(byte[] b, string name)
    {
        int ch = 1, rate = 44100, bits = 16, pos = 12, dataAt = -1, dataLen = 0;
        while (pos + 8 <= b.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
            int len = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
            else if (id == "data") { dataAt = pos + 8; dataLen = Math.Min(len, b.Length - dataAt); break; }
            pos += 8 + len + (len & 1);
        }
        if (dataAt < 0 || bits != 16)
            throw new Exception("not 16-bit PCM wav");
        int n = dataLen / 2;
        var f = new float[n];
        for (int i = 0; i < n; i++)
            f[i] = BitConverter.ToInt16(b, dataAt + 2 * i) / 32768f;
        AudioClip clip = AudioClip.Create(name, n / ch, ch, rate, false);
        clip.SetData(f, 0);
        return clip;
    }

    static AudioSource emitter;
    static UnityEngine.Audio.AudioMixerGroup group;

    /// <summary>name1 .. nameN, one of them at random.</summary>
    internal static string Any(string name, int n) => name + UnityEngine.Random.Range(1, n + 1);

    /// <summary>
    /// A sound out in the world through the game's own player: it arrives with the speed of sound, gets duller with distance,
    /// varies its pitch and follows the effects volume. near = full volume up to here, in game units (67 m).
    /// Not for the PW-Mk1's own guns: a camera that follows a supersonic aircraft outruns them (use Ride).
    /// </summary>
    internal static void PlayAt(string name, Vector3 pos, float volume = 1f, float near = 1f)
    {
        AudioClip c = Get(name);
        if (c == null) return;
        try { World(c, pos, volume, near); }
        catch (Exception) { AudioSource.PlayClipAtPoint(c, pos, volume); }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void World(AudioClip clip, Vector3 pos, float volume, float near)
    {
        if (!emitter)
        {
            var go = new GameObject("PW-Mk1 sound template") { hideFlags = HideFlags.HideAndDontSave };
            emitter = go.AddComponent<AudioSource>();
            emitter.playOnAwake = false;
        }
        emitter.transform.position = pos;
        emitter.clip = clip;
        emitter.volume = volume;
        emitter.spatialBlend = 1;
        emitter.rolloffMode = AudioRolloffMode.Logarithmic;
        emitter.minDistance = near;
        emitter.maxDistance = 500;
        Singleton<EffectsManager>.Instance.PlayWorldSound(emitter);
    }

    static readonly System.Collections.Generic.Dictionary<string, AudioSource> theirs = new();

    /// <summary>
    /// The sound of one of the game's effects without its picture (0.30.1), on the carrier. Not through the game's player: that one leaves
    /// the sound where it began and lets it travel at 343 m/s, and a camera at a supersonic jet never hears it (measured with the STDM).
    /// </summary>
    internal static void Game(string effect, Transform carrier, int priority, float near = 0)
    {
        if (!theirs.TryGetValue(effect, out var from) || !from)
        {
            var prefab = Singleton<ResourceLoader>.Instance.getGameObjectResource(effect);
            theirs[effect] = from = prefab ? prefab.GetComponent<AudioSource>() : null;
            if (!from || !from.clip) Entry.Log?.LogWarning("the game has no sound at " + effect);
        }
        if (!from || !from.clip) return;
        var go = new GameObject("PW-Mk1 game sound");
        go.transform.position = carrier.position;
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        Like(from, s);
        if (near > s.minDistance) s.minDistance = near;
        try { s.outputAudioMixerGroup = Group(); } catch (Exception) { }
        s.priority = priority;
        go.AddComponent<Carried>().Follow(carrier, s);
        s.Play();
    }

    static void Like(AudioSource from, AudioSource to)
    {
        to.clip = from.clip;
        to.loop = from.loop;
        to.volume = from.volume;
        to.pitch = from.pitch;
        to.priority = from.priority;
        to.spatialBlend = from.spatialBlend;
        to.dopplerLevel = from.dopplerLevel;
        to.spread = from.spread;
        to.rolloffMode = from.rolloffMode;
        to.minDistance = from.minDistance;
        to.maxDistance = from.maxDistance;
        if (from.rolloffMode == AudioRolloffMode.Custom) to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, from.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
    }

    internal static int Playing;                        // for tests: booms started

    /// <summary>
    /// An explosion or a sonic boom (0.29.0). At once, not with the speed of sound:
    /// the camera beside a jet at 1700 kn outran every one of them, so that only the game's own effects were heard. Full strength up to "near" metres, and the volume may be
    /// more than 1: then two or three voices play it together. In source2.mp4 a Calamity hit is 13 dB louder than everything else.
    /// </summary>
    internal static void Boom(string name, Vector3 pos, float volume, float near, int priority = 10, float pitch = 1)
    {
        float away = Fx.Eye ? Vector3.Distance(Fx.Eye.transform.position, pos) / Fx.M : 0;
        volume = volume / Mathf.Max(1, away / near) * (1 - Fx.Smooth(60000, 160000, away));
        if (volume < .01f) return;
        Playing++;
        pitch *= UnityEngine.Random.Range(.96f, 1.04f);
        for (float left = Mathf.Min(volume, 3); left > .01f; left -= 1)
        {
            var s = Ride(null, pos, name, Mathf.Min(1, left), 1e5f, false, priority);
            if (!s) return;
            s.spatialBlend = .55f;
            s.pitch = pitch;
        }
    }

    /// <summary>A sound that starts at once and stays with carrier (or at pos without one); ends itself, a loop ends with its carrier.</summary>
    internal static AudioSource Ride(Transform carrier, Vector3 pos, string name, float volume = 1f, float near = 1.5f, bool loop = false, int priority = 100)
    {
        AudioClip c = Get(name);
        if (c == null) return null;
        var go = new GameObject("PW-Mk1 sound");
        go.transform.position = carrier ? carrier.position : pos;
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.clip = c;
        s.volume = volume;
        s.loop = loop;
        s.priority = priority;
        s.spatialBlend = 1;
        s.dopplerLevel = 0;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = near;
        s.maxDistance = 500;
        if (!loop) s.pitch = UnityEngine.Random.Range(.95f, 1.05f);
        try { s.outputAudioMixerGroup = Group(); } catch (Exception) { }
        go.AddComponent<Carried>().Follow(carrier, s);
        s.Play();
        return s;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static UnityEngine.Audio.AudioMixerGroup Group()
        => group ? group : group = Singleton<EnvironmentAudioManager>.Instance.getMixer().FindMatchingGroups("Sfx")[0];
}

/// <summary>Moves a sound with its carrier, holds it while the game is paused and removes it when it is over.</summary>
internal sealed class Carried : MonoBehaviour
{
    Transform carrier;
    AudioSource source;
    float left, going = -1;
    bool held;
    internal Func<bool> Lives;                          // missiles are used again: their transform goes on when they are gone

    internal void Follow(Transform with, AudioSource sound)
    {
        carrier = with;
        source = sound;
        left = sound.clip.length / sound.pitch + .2f;
    }

    void LateUpdate()
    {
        bool paused = GameTime.IsPaused();
        if (paused != held)
        {
            held = paused;
            if (paused) source.Pause(); else source.UnPause();
        }
        if (going < 0 && Lives != null && !Lives()) going = source.volume;
        if (going >= 0)                                 // out within 70 ms, a loop that is cut clicks
        {
            source.volume -= going * Time.unscaledDeltaTime / .07f;
            if (source.volume <= 0) Destroy(gameObject);
            return;
        }
        if (carrier) transform.position = carrier.position;
        else if (source.loop) { Destroy(gameObject); return; }
        if (paused || source.loop) return;
        left -= Time.unscaledDeltaTime;
        if (left <= 0) Destroy(gameObject);
    }
}

[HarmonyPatch(typeof(ResourceLoader), nameof(ResourceLoader.getAudioClipResource))]
internal static class SfxPatch
{
    static bool Prefix(string resourceName, ref AudioClip __result)
    {
        if (!Sfx.Mine(resourceName))
            return true;
        __result = Sfx.Get(resourceName);
        return false;
    }
}

[HarmonyPatch(typeof(ResourceLoader), nameof(ResourceLoader.getAudioClipResourceAsync))]
internal static class SfxAsyncPatch
{
    static bool Prefix(string resourceName, Action<AudioClip> result, ref ResourceRequest __result)
    {
        if (!Sfx.Mine(resourceName))
            return true;
        result?.Invoke(Sfx.Get(resourceName));
        __result = null;
        return false;
    }
}

// The railgun fires immediately. Only the Railgun Spheres need a manual deployment order.
[HarmonyPatch(typeof(WeaponSystemGun), nameof(WeaponSystemGun.fire))]
internal static class ManualOrbPatch
{
    static bool Prefix(WeaponSystemGun __instance)
    {
        if (Spheres.Of(__instance._vwp?._systemName) == null || !__instance._isAutoEngaging)
            return true;
        __instance.EndEngageTask();
        return false;
    }
}

internal static class BossWeapons
{
    internal const float ShellFuzeM = 150f;
    internal const float M = 1f / 67.200066f;
}

/// <summary>Speed orders and the interface see the same flat top speed.</summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.MaxForwardSpeedInKnots), MethodType.Getter)]
internal static class MaxSpeedDisplayPatch
{
    static void Postfix(Aircraft __instance, ref float __result)
    {
        if (Entry.IsPw(__instance.Ap))
            __result = Entry.MaxSpeedKnots;
    }
}
