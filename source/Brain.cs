using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The computer's PW-Mk1 (0.32.0; a pilot instead of an autopilot since 0.48.0: Pilot flies it, this picks targets and weapons). It keeps after one target until that is gone: first another
/// PW-Mk1, then whoever shoots at it, then what could shoot at it, then the rest, the nearer the better. It knows no unit by name: what a unit can do is read from the weapons and the
/// ammunition it has left (Rate), so units of any mod are judged like the game's own. Everything that is ready goes at the target, STDMs at the nearest aircraft in the meantime.
/// The player's jet is handed to it while its weapons are free; on Tight or Hold the player has it back. What the player orders to fire meanwhile is left alone.
/// Never the EUFB, the Super Rail Beam, the Calamity or Blame Monarch. With no target it flies on along its waypoints; with weapons on hold, landing or on its way home it does what the
/// game says. The game's own choice of targets and weapons is left out for it. The CIWS and the dodge work by themselves, as for the player.
/// </summary>
internal static class Brain
{
    const float Nm = 27.559496f, Look = 1;                          // units in a nautical mile; seconds between two looks
    const float M = BossWeapons.M;

    const float Again = 60, Soonest = 10; const int Gone = 41;     // the next BML-U salvo: this many seconds after no more than this many of the last one still fly, that is after most of them hit
    const double Grudge = 60;                                       // seconds it remembers who shot at it

    /// <summary>Seconds between two BML-U salvos: a minute unhurt, less with every hit it has taken, 10 s with two left (five minutes before).</summary>
    internal static float Pause(Aircraft ac) => Mathf.Max(Soonest, Again * HitPointsPatch.Health(ac));

    /// <summary>Missiles and railguns, nothing else. A weapon it uses: orders at a time (one BML-U order is a whole salvo), range in nm (0 = the weapon's own), most of them in the air at once (0 = any number).</summary>
    readonly struct Arm { internal readonly string Ammo; internal readonly int Shots, Most; internal readonly float Reach; internal Arm(string ammo, int shots, float reach = 0, int most = 0) { Ammo = ammo; Shots = shots; Reach = reach; Most = most; } }
    static readonly Dictionary<string, Arm> arms = new()
    {
        ["PWMk1_AAM"] = new(Stdm.Ammo, 1, 0, 8),
        ["PWMk1_VLS"] = new(SwarmSpreadPatch.SwarmAmmo, 1, 15),            // it comes close before it fires (30 and 44 nm before)
        ["PWMk1_RAILGUN"] = new("pwmk1_railgun", 1, 10),
        ["PWMk1_ORB"] = new("pwmk1_orb", 1, 10),
    };
    internal static bool Never(string ammo) => ammo is "pwmk1_cordium" or "pwmk1_superrail" or Spheres.BlameAmmo || ammo == Eufb.Ammo;

    sealed class Mind { internal double Next, Swarm = double.MinValue; internal ObjectBase Target, Side; internal Pilot Pilot;        // Side: an aircraft for the STDMs while the target is none; Swarm: when most of the last BML-Us were still flying
        internal float Threat = float.PositiveInfinity; internal bool Targeted, Ready; internal float Health = 1; internal double Hurt = double.MinValue; internal readonly Dictionary<ObjectBase, double> Shooters = new(); internal bool Flies;
        internal readonly HashSet<EngageTask> Orders = new(); internal readonly Dictionary<WeaponSystem, ObjectBase> Given = new(); }      // its own orders; all others are the player's
    static readonly ConditionalWeakTable<Aircraft, Mind> minds = new();

    /// <summary>A PW-Mk1 that no player commands.</summary>
    internal static bool Computer(ObjectBase u) => u is Aircraft && Entry.IsPw(u._obp) && u._taskforce != null && !u.IsPlayerObject;

    /// <summary>A PW-Mk1 that this pilot flies: the computer's, and the player's while its weapons are free.</summary>
    internal static bool Crewed(ObjectBase u) => Computer(u) || u is Aircraft ac && Entry.IsPw(u._obp) && u._taskforce != null && ac._weaponStatus == ObjectBase.WeaponStatus.Free;

    static bool Free(Aircraft ac) => Crewed(ac) && ac._isInFlight && !ac.IsDestroyed && !ac._externalDestructionNotified && !ac.isLanding && ac.IsControllable &&
        ac._weaponStatus != ObjectBase.WeaponStatus.Hold && ac.CurrentOrder.Value.OrderType != Order.Type.ReturnToBase;

    /// <summary>What it flies at now, or null.</summary>
    internal static ObjectBase Target(Aircraft ac) => Free(ac) && minds.TryGetValue(ac, out var m) && Fits(ac, m.Target) ? m.Target : null;

    /// <summary>One physics step of its flight. False: no target, the autopilot flies.</summary>
    internal static bool Fly(FixedWingFlightPhysics body)
    {
        var ac = body._aircraft;
        var target = Target(ac);
        if (!target || !minds.TryGetValue(ac, out var mind)) return false;
        var t = body.transform;
        Vector3 here = t.position;
        var pilot = mind.Pilot ??= new Pilot(Random.Range(1, int.MaxValue));
        double now = GameTime.missionElapsedTime;
        Vector3 to = target.transform.position - here;
        if (here.y + to.y < 0) to.y = -here.y;                      // a submerged submarine: at the water above it
        var view = new Pilot.View
        {
            Ahead = t.forward, Up = t.up, Target = to / M, TargetSpeed = target.UnityVelocityVector / M,
            Speed = body.Velocity, Height = here.y / M, Top = Entry.MaxSpeedMs, Health = HitPointsPatch.Health(ac), Threat = mind.Threat, Air = target.IsAirUnit, Targeted = mind.Targeted, Ready = mind.Ready, Close = mind.Threat < 8 || Far(ac, target) < 10 * Nm,
            Ground = at => Needles.Surface(here + at * M) / M, Now = now, Step = GameTime.fixedDeltaTime
        };
        pilot.Fly(view, Supermanoeuvre.Calm(ac), out var ahead, out var up);
        if (float.IsNaN(ahead.x + ahead.y + ahead.z + up.x + up.y + up.z)) { pilot.Reset(); return false; }
        t.rotation = Quaternion.LookRotation(ahead, up);
        return true;
    }

    /// <summary>The speed its pilot wants, m/s.</summary>
    internal static float Speed(Aircraft ac) => minds.TryGetValue(ac, out var m) && m.Pilot is { Wanted: > 0 } p ? p.Wanted : Entry.MaxSpeedMs;

    static bool Fits(Aircraft ac, ObjectBase u) => PwTargets.Hostile(ac, u) && u is not WeaponBase && !Harmless(u) && u is not (Aircraft { _isInFlight: false } or Helicopter { _isInFlight: false }) &&
        u.GetMapVehicle(ac._taskforce) != null;

    static bool Harmless(ObjectBase u) => u._obp?._unitRoles is { } r && (r.Contains(ObjectBaseParameters.UnitRoles.LifeRaft) || r.Contains(ObjectBaseParameters.UnitRoles.Deco) || r.Contains(ObjectBaseParameters.UnitRoles.SeaMine));

    // ---- what a unit is worth and how dangerous it is ----

    sealed class Rate
    {
        internal double Seen = double.MinValue; internal bool Missiles, Guns, Armed;    // can it hit this aircraft with missiles, with guns; has it any weapon at all
        internal double Since = -1, Tough = -1; internal float State;                   // attacked since when without its state changing; left alone until then
    }
    static readonly ConditionalWeakTable<ObjectBase, Rate> rates = new();
    const double Fresh = 6, Patience = 60, Leave = 60;              // seconds: a rating holds; an attack without any effect goes on; such a target is then left for others

    /// <summary>By the game's own test whether a weapon can be used against this aircraft: with it come all changes that other mods have made to it.</summary>
    static Rate Rated(Aircraft ac, ObjectBase u, double now)
    {
        var r = rates.GetOrCreateValue(u);
        if (now >= r.Seen && now - r.Seen < Fresh) return r;
        r.Seen = now;
        r.Missiles = r.Guns = r.Armed = false;
        try
        {
            bool works = false;
            foreach (var w in u._obp._weaponSystems) if (w != null && !w.Inoperable.Value && !w._isOffline) { works = true; if (w is WeaponSystemCIWS) r.Guns = r.Armed = true; }
            if (works)
                foreach (var pair in u.AmmunitionAmountDictionary)
                {
                    if (pair.Value < 1 || u.getAmmunitionByName(pair.Key)?._ap is not { } ap || ap._type is Ammunition.Type.Chaff or Ammunition.Type.Noisemaker) continue;
                    r.Armed = true;
                    if (r.Missiles && r.Guns || !u.DoesAmmoMatchTarget(ap, ac, out _, true)) continue;
                    if (ap._type == Ammunition.Type.Projectile) r.Guns = true; else r.Missiles = true;
                }
        }
        catch (System.Exception e) { r.Armed = true; if (!told) { told = true; Entry.Log?.LogInfo("AI: a unit could not be rated, taken for an armed one: " + e.Message); } }
        return r;
    }
    static bool told;

    /// <summary>How little it matters: 1 for a unit with weapons that cannot reach an aircraft.</summary>
    static float Weight(Rate r, ObjectBase u, double now) =>
        (r.Missiles ? .5f : r.Guns ? .7f : r.Armed ? 1 : u is LandUnit ? 3 : 1.6f) * (u.isSubmerged() ? 2 : 1) * (now < r.Tough ? 5 : 1);

    /// <summary>Hull, systems and flooding in one number: it changes with any damage.</summary>
    static float State(ObjectBase u)
    {
        float sum = u._overallDamage * 1000;
        if (u.Compartments is { } c) sum += c._limitIntegrity;
        foreach (var x in u._obp._systems) if (x != null && x.Inoperable.Value) sum += 7;
        return sum;
    }

    /// <summary>A target that a minute of fire from close by does nothing to (a shield, armour, a mod's own rules) is left alone for a minute if there are others.</summary>
    static void Judge(Aircraft ac, ObjectBase target, double now)
    {
        var r = Rated(ac, target, now);
        float state = State(target);
        if (r.Since < 0 || r.Since > now || Mathf.Abs(state - r.State) > .01f || Far(ac, target) > 20 * Nm) { r.Since = now; r.State = state; return; }
        if (now - r.Since < Patience) return;
        r.Since = -1;
        r.Tough = now + Leave;
        Entry.Log?.LogInfo($"PW-Mk1 {ac.getUIDAndName()}: nothing gets through to {target.getUIDAndName()}, others first");
    }

    /// <summary>Every physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (!Free(ac)) { if (minds.TryGetValue(ac, out var past) && past.Flies) Hand(ac, past); return; }
        var mind = minds.GetOrCreateValue(ac);
        if (!mind.Flies) { mind.Flies = true; mind.Pilot?.Reset(); if (!Computer(ac)) Entry.Log?.LogInfo($"PW-Mk1 {ac.getUIDAndName()}: weapons free, the AI has the aircraft"); }
        double now = GameTime.missionElapsedTime;
        if (now < mind.Next && mind.Next - now <= Look) return;     // the second part: an older save was loaded
        mind.Next = now + Look;
        if (mind.Swarm > now) mind.Swarm = double.MinValue;
        if (Flying(ac, SwarmSpreadPatch.SwarmAmmo) > Gone) mind.Swarm = now;
        Watch(ac, mind, now);
        var target = Best(ac, mind, false, now);
        if (target != mind.Target) mind.Pilot?.Reset();
        if (target != mind.Target && target) Entry.Log?.LogInfo($"PW-Mk1 {ac.getUIDAndName()} goes for {target.getUIDAndName()}, {Far(ac, target) / Nm:0.0} nm, against aircraft: {(Rated(ac, target, now) is { } q ? q.Missiles ? q.Guns ? "missiles and guns" : "missiles" : q.Guns ? "guns" : q.Armed ? "nothing" : "unarmed" : "")}");
        mind.Target = target;
        if (target) Judge(ac, target, now);
        mind.Side = target && !target.IsAirUnit ? Best(ac, mind, true, now) : null;
        bool all = Computer(ac);
        mind.Orders.RemoveWhere(t => !ac._currentEngageTasks.Contains(t));
        ac._currentEngageTasks.RemoveAll(t => (all || mind.Orders.Contains(t)) && t._targetObject != target && !(mind.Side && t._targetObject == mind.Side && t._ammoId == Stdm.Ammo));
        mind.Ready = false;
        if (!target) return;
        foreach (var system in ac._obp._weaponSystems) Use(ac, mind, system, system._vwp?._systemName == "PWMk1_AAM" && mind.Side ? mind.Side : target, now);
    }

    /// <summary>The player takes the aircraft back: it goes on along its waypoints, and what the AI had ordered is dropped.</summary>
    static void Hand(Aircraft ac, Mind mind)
    {
        mind.Flies = mind.Ready = mind.Targeted = false;
        mind.Target = mind.Side = null;
        ac._currentEngageTasks.RemoveAll(mind.Orders.Contains);
        mind.Orders.Clear();
        foreach (var g in mind.Given)
            if (g.Key != null && g.Value && g.Key._executingEngageTask && g.Key._targetObject == g.Value && !(g.Key is WeaponSystemLauncher l && SalvoPatch.Launching(l))) g.Key.ClearEngageTask();
        mind.Given.Clear();
        if (!Computer(ac)) Entry.Log?.LogInfo($"PW-Mk1 {ac.getUIDAndName()}: the player has the aircraft");
    }

    /// <summary>How many of its own shots of this kind are in the air.</summary>
    static int Flying(Aircraft ac, string ammo)
    {
        int n = 0;
        foreach (var u in ac._taskforce._taskforceWeapons)
            if (u is WeaponBase b && b && !b.IsDestroyed && b._launchPlatform == ac && b.isLaunched() && b._ap?._ammunitionFileName == ammo) n++;
        return n;
    }

    static float Far(Aircraft ac, ObjectBase u) => Vector3.Distance(ac.transform.position, u.transform.position);

    /// <summary>Who shoots at it, and when the first missile will be here.</summary>
    static void Watch(Aircraft ac, Mind mind, double now)
    {
        mind.Threat = float.PositiveInfinity;
        foreach (var w in ac._incomingWeapons)
        {
            if (w is not WeaponBase b || !b || b.IsDestroyed || !b.isLaunched() || b._taskforce == ac._taskforce) continue;
            Vector3 way = ac.transform.position - b.transform.position;
            float far = way.magnitude, closing = Vector3.Dot(b.UnityVelocityVector - ac.UnityVelocityVector, way / Mathf.Max(far, 1e-4f));
            if (closing > 0) mind.Threat = Mathf.Min(mind.Threat, far / closing);
            if (b._launchPlatform) mind.Shooters[b._launchPlatform] = now;
        }
        // Hit by something that was never on its way as a missile (a beam, a mod's own weapon): the nearest enemy that can do such a thing is to blame.
        float health = HitPointsPatch.Health(ac);
        if (health < mind.Health && mind.Shooters.Count == 0 && Nearest(ac, now) is { } who) { mind.Shooters[who] = now; mind.Hurt = now; }
        mind.Health = health;
        mind.Targeted = mind.Threat < 60 || now >= mind.Hurt && now - mind.Hurt < 15 || Aimed(ac);
        List<ObjectBase> old = null;
        foreach (var s in mind.Shooters) if (!s.Key || now - s.Value > Grudge || s.Value > now) (old ??= new()).Add(s.Key);
        if (old != null) foreach (var u in old) mind.Shooters.Remove(u);
    }

    static ObjectBase Nearest(Aircraft ac, double now)
    {
        ObjectBase best = null; float least = 40 * Nm;
        foreach (var u in Beam.Units())
        {
            if (!Fits(ac, u)) continue;
            float far = Far(ac, u) * (Rated(ac, u, now).Armed ? 1 : 3);
            if (far < least) { least = far; best = u; }
        }
        return best;
    }

    /// <summary>A gun or a launcher of somebody else that reaches this far has an order to shoot at it, or a CIWS follows it.</summary>
    static bool Aimed(Aircraft ac)
    {
        bool By<T>(List<T> units) where T : ObjectBase
        {
            foreach (var u in units)
            {
                if (!u || u.IsDestroyed || u._obp?._weaponSystems == null || Far(ac, u) > 60 * Nm) continue;
                foreach (var w in u._obp._weaponSystems)
                    if (w != null && (w._executingEngageTask && w._targetObject == ac && (w._ammoForEngage?._ap is not { } ap || Far(ac, u) < ap._launchRangesInUnity.y * 1.15f) ||
                        w is WeaponSystemCIWS c && c._currentClosestTarget == ac)) return true;
            }
            return false;
        }
        foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
            if (side != null && side != ac._taskforce && (By(side._taskforceVessels) || By(side._taskforceAircraft) || By(side._taskforceHelicopters) || By(side._taskforceLandUnits) || By(side._taskforceSubmarines))) return true;
        return false;
    }

    /// <summary>The target that is worth most: distance, times how much it cares. air: aircraft only, the nearest one the STDMs reach.</summary>
    static ObjectBase Best(Aircraft ac, Mind mind, bool air, double now)
    {
        ObjectBase best = null; float least = float.MaxValue, reach = air ? ac.getAmmunitionByName(Stdm.Ammo)?._ap?._launchRangesInUnity.y ?? 0 : float.MaxValue;
        void Scan<T>(List<T> units) where T : ObjectBase
        {
            foreach (var u in units)
            {
                if (!Fits(ac, u)) continue;
                float far = Far(ac, u);
                if (far > reach) continue;
                float cost = air ? far : (far + 3 * Nm) * (Entry.IsPw(u._obp) ? .15f : 1) * (mind.Shooters.ContainsKey(u) ? .5f : 1) * (u == mind.Target ? .5f : 1) * Weight(Rated(ac, u, now), u, now);
                if (cost < least) { least = cost; best = u; }
            }
        }
        foreach (var side in new[] { Globals._playerTaskforce, Globals._enemyTaskforce, Globals._neutralTaskforce })
        {
            if (side == null || side == ac._taskforce) continue;
            Scan(side._taskforceAircraft); Scan(side._taskforceHelicopters);
            if (air) continue;
            Scan(side._taskforceVessels); Scan(side._taskforceSubmarines); Scan(side._taskforceLandUnits);
        }
        return best;
    }

    static void Use(Aircraft ac, Mind mind, WeaponSystem w, ObjectBase target, double now)
    {
        if (w._vwp == null || !arms.TryGetValue(w._vwp._systemName, out var arm) || w.Inoperable.Value || w._isOffline) return;
        if (w._executingEngageTask)
        {
            if (w._targetObject != target && (Computer(ac) || mind.Given.TryGetValue(w, out var given) && given == w._targetObject) && !(w is WeaponSystemLauncher l && SalvoPatch.Launching(l))) w.ClearEngageTask();
            return;
        }
        if (w._isReloading || ac._currentEngageTasks.Exists(t => t._ammoId == arm.Ammo)) return;
        var ammo = ac.getAmmunitionByName(arm.Ammo);
        float reach = arm.Reach > 0 ? arm.Reach * Nm : ammo?._ap?._launchRangesInUnity.y ?? 0;
        if (Far(ac, target) > reach) return;
        if (arm.Ammo == SwarmSpreadPatch.SwarmAmmo && now >= mind.Swarm + Pause(ac)) mind.Ready = true;           // its pilot brings the nose round
        if (!w.targetIsInFiringArc(target.transform.position)) return;
        if (arm.Most > 0 && Flying(ac, arm.Ammo) >= arm.Most) return;
        if (arm.Ammo == SwarmSpreadPatch.SwarmAmmo)
        {
            if (now < mind.Swarm + Pause(ac)) return;
            mind.Swarm = now;
            mind.Ready = false;
        }
        var order = new EngageTask(arm.Ammo, target, ac, arm.Shots);
        mind.Orders.Add(order);
        mind.Given[w] = target;
        ac.AddEngageTask(order);
    }
}

/// <summary>For the game its pilot goes where its nose points, at the speed the pilot wants (the game's air combat slows it to 900 kn). The turning itself is in Brain.Fly.</summary>
[HarmonyPatch(typeof(FixedWingFlightPhysics), "AdjustCommandPositionForTurnRadius")]
internal static class BrainCoursePatch
{
    [HarmonyPriority(Priority.First)]
    static void Prefix(FixedWingFlightPhysics __instance)
    {
        var ac = __instance._aircraft;
        if (!ac || !Entry.IsPw(__instance._aircraftParameters) || !Brain.Target(ac)) return;
        __instance.CommandVelocity = Brain.Speed(ac);
        var t = __instance.transform;
        __instance.CommandPosition = AgileTurnPatch.Steers(__instance) ? t.position + t.forward * 50 : Brain.Target(ac).transform.position;       // while the game itself steers it (loitering): at the target
        __instance.CommandAltitude = Mathf.Max(t.position.y, 1);
    }
}

/// <summary>The game does not pick targets and weapons for it ...</summary>
[HarmonyPatch]
internal static class BrainOnlyPatch
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(AI), "AutoAttackOpponentInRange");
        yield return AccessTools.Method(typeof(AI), "AutoFireGunsInRange");
    }
    static bool Prefix(ObjectBase ____baseObject) => !Brain.Crewed(____baseObject);
}

/// <summary>... and no order of the computer's side, such as an air strike, uses the three big ones.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.AddEngageTask))]
internal static class BrainNeverPatch
{
    static bool Prefix(ObjectBase __instance, EngageTask __0) => __0 == null || !Brain.Never(__0._ammoId) || !Brain.Computer(__instance);
}

/// <summary>Its magazines fill up by themselves, so it never goes home for more.</summary>
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.CheckWinchester))]
internal static class BrainStayPatch
{
    static void Postfix(Aircraft __instance, ref bool __result) { if (__result && Brain.Crewed(__instance)) __result = false; }
}
