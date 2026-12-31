using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The rounds of the PW-Mk1's two CIWS mounts (0.23.0). Every bolt
/// that can be seen is a real round: it leaves the muzzle at the ammunition's MuzzleVelocity on top of the aircraft's own speed, flies
/// straight, and hits only what it passes. The game aims where the target will be if it flies on as it does now, so the slow round
/// misses whatever turns in the meantime: a few hundred metres of flight are enough for an aircraft, hardly ever for a missile that
/// comes straight in. No dice are rolled for the hit, only for how much it breaks.
/// Ships and land units still take their damage from the game's own CIWS rounds, fired along the same line.
/// </summary>
[DefaultExecutionOrder(20000)]     // after everything has moved: the guns aim, and the rounds are checked, at places of one and the same moment
internal sealed class Shells : MonoBehaviour
{
    const float M = Fx.M;
    const int Most = 512;

    // ---- balance ----
    internal static float Rate = 30;            // rounds per second and mount, both mounts in step: twin bolts with gaps instead of one line (the game counts five rounds of ammunition for each)
    internal static float Spread = 20;          // milliradians, one standard deviation to each side (the game's sampleGauss has a third of it)
    internal static float MissileSize = 8;      // metres from the middle that still count as a hit: it bursts beside the missile (1.6 until 0.48.0)
    internal static float AircraftSize = 7;     // the same for a 12 t fighter; grows with the cube root of the empty weight
    // Mean damage of one hit in the game's gun durability. Missiles: set so that about 30 percent of the SM-2s of the Bunker Hill duel
    // are shot down: slow ones more, several at once less. SM-2 1.25, fighter about 2.
    internal static float Punch = 3, PunchAircraft = .7f;      // missiles .4 until 0.48.0
    internal static float Steer = 160;          // degrees a second a round bends after its missile (0.48.0): straight ones missed whatever turned, and the jet itself turns all the time
    internal static float TooLate = 45;         // metres: a missile hit this close still arrives

    // ---- look ----
    internal static float Glow = 4.2f, Wide = 1.1f, Long = 20;   // metres; Wide = 50 times a 20 mm round
    const float Seen = .0009f;                  // smallest width on screen, radians

    struct Shell { public Vector3 At, Dir, Push; public float Age, Life, Phase; public bool Surface; public ObjectBase Prey; }
    struct Flash { public Vector3 At; public Transform On; public double Born; public float Size, Life; }

    static readonly ConditionalWeakTable<WeaponSystemCIWS, Shells> all = new();
    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Most];
    static readonly RaycastHit[] struck = new RaycastHit[8];
    static readonly List<ObjectBase> near = new();

    readonly List<Shell> shells = new();
    readonly List<Flash> flashes = new();
    readonly Dictionary<ObjectBase, Vector3> before = new(), now = new();   // where they were one step ago: their real movement
    WeaponSystemCIWS gun;
    ObjectBase host;
    ParticleSystem bolts, halos, lights;
    ParticleSystemRenderer look;
    Anchor anchor;
    Vector3 home;
    Vector3 hostBefore, hostWay;
    double last;
    float due, speed;
    bool firing;

    internal static int Fired, Hits, Kills;     // for tests

    /// <summary>After every step of a PW-Mk1 mount.</summary>
    internal static void Tick(WeaponSystemCIWS gun)
    {
        if (all.TryGetValue(gun, out var s) && s) { s.firing = gun._isFiring; return; }
        if (!gun._isFiring) return;
        all.Remove(gun);
        s = SvEffects.Track(new GameObject("PW CIWS rounds")).AddComponent<Shells>();
        s.gun = gun;
        s.host = gun._baseObject;
        s.home = s.host.transform.position;
        s.anchor = Anchor.At(s.home);
        s.last = Fx.Now;
        s.hostBefore = s.home;
        s.firing = true;
        s.halos = Fx.Particles(s.transform, Fx.Glow, Most);
        s.bolts = Fx.Particles(s.transform, Bolt, Most);
        var look = s.look = s.bolts.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Stretch;
        look.velocityScale = look.cameraVelocityScale = 0;
        s.lights = Fx.Particles(s.transform, Fx.Dot, Most);
        all.Add(gun, s);
    }

    void Fire(float dt)
    {
        var ammo = gun._ammoForEngage?._ap;
        var target = gun._currentClosestTarget;
        if (!firing || ammo == null || target == null || gun._ciws?._gunObject == null || !host || host.IsDestroyed) { due = 1; return; }
        speed = ammo._muzzleVelocityInUnity;
        var muzzle = gun._ciws._gunObject.transform;
        Vector3 start = muzzle.position, push = hostWay / dt, aim = muzzle.forward;
        bool air = target is WeaponBase || target.IsAirUnit;
        if (air)
        {
            // The game's aim mixes places from before and after this step: at 900 kn some 15 m beside the target.
            Vector3 there = target.transform.position, move = before.TryGetValue(target, out var was) ? (there - was) / dt : target.UnityVelocityVector;
            aim = (Utils.CalculateInterceptPosition(start, speed, there, move - push).interceptPosition - start).normalized;
        }
        Vector3 right = Vector3.Cross(Mathf.Abs(aim.y) < .99f ? Vector3.up : Vector3.right, aim).normalized, up = Vector3.Cross(aim, right);
        for (due += Rate * dt; due >= 1; due--)
        {
            float a = Utils.sampleGauss(Globals._rnd) * Spread * .003f, b = Utils.sampleGauss(Globals._rnd) * Spread * .003f;
            if (shells.Count >= Most) shells.RemoveAt(0);
            shells.Add(new Shell
            {
                At = start, Dir = (aim + right * a + up * b).normalized, Push = push, Phase = UnityEngine.Random.value * 6.28f,
                Life = 1.12f * ammo._launchRangesInUnity.y / Mathf.Max(.01f, speed), Surface = !air, Prey = target is WeaponBase ? target : null
            });
            Fired++;
            Light(Vector3.zero, 8, .07f, muzzle);
        }
    }

    void Light(Vector3 at, float size, float life, Transform on = null)
    {
        if (flashes.Count < Most) flashes.Add(new Flash { At = at, On = on, Born = Fx.Now, Size = size, Life = life });
    }

    void FixedUpdate()
    {
        // Not the mission clock: that one moves once a frame, while several physics steps can run in between.
        float dt = GameTime.fixedDeltaTime;
        if (Fx.Now < last) { shells.Clear(); before.Clear(); }                          // another mission or save
        last = Fx.Now;
        if (dt <= 0) return;
        try
        {
            if (host)
            {
                hostWay = host.transform.position - hostBefore;
                hostBefore += hostWay;
                if (hostWay.magnitude > 3000 * M * dt) hostWay = host.UnityVelocityVector * dt;     // the world was moved, not the aircraft
            }
            now.Clear();
            if (firing || shells.Count > 0) Gather();
            if (shells.Count > 0) Fly(dt);
            Fire(dt);
            before.Clear();
            foreach (var pair in now) before[pair.Key] = pair.Value;
        }
        catch (Exception e) { shells.Clear(); firing = false; Entry.Log?.LogWarning("CIWS rounds: " + e); }
    }

    void Fly(float dt)
    {
        for (int i = shells.Count - 1; i >= 0; i--)
        {
            var s = shells[i];
            if (s.Prey && now.TryGetValue(s.Prey, out var prey) && s.Age > .04f)
            {
                Vector3 move = before.TryGetValue(s.Prey, out var was) && (prey - was).magnitude < 3000 * M * dt ? (prey - was) / dt : s.Prey.UnityVelocityVector;
                Vector3 want = Utils.CalculateInterceptPosition(s.At, speed, prey, move - s.Push).interceptPosition - s.At;
                if (want.sqrMagnitude > 1e-8f && Vector3.Dot(want, s.Dir) > 0) s.Dir = Vector3.RotateTowards(s.Dir, want.normalized, Steer * Mathf.Deg2Rad * dt, 0);
            }
            Vector3 from = s.At, way = (s.Dir * speed + s.Push) * dt, to = from + way;
            s.Age += dt;
            if (Strike(from, to, dt) || s.Surface && Ground(from, way)) { shells.RemoveAt(i); continue; }
            if (to.y < 0)
            {
                Splash(Vector3.Lerp(from, to, from.y <= 0 ? 0 : from.y / (from.y - to.y)));
                shells.RemoveAt(i);
                continue;
            }
            if (s.Age > s.Life) { Light(to, 9, .2f); shells.RemoveAt(i); continue; }
            s.At = to;
            shells[i] = s;
        }
    }

    /// <summary>Hostile missiles and aircraft the rounds of this step could reach.</summary>
    void Gather()
    {
        near.Clear();
        if (host == null || host._taskforce == null) return;
        float reach = 4500 * M;
        Vector3 here = hostBefore;
        foreach (var side in new[] { Globals._enemyTaskforce, Globals._playerTaskforce, Globals._neutralTaskforce })
        {
            if (side == null || side == host._taskforce || host._taskforce.RelationshipTo(side) != RelationsState.Hostile) continue;
            void Add<T>(List<T> list) where T : ObjectBase
            {
                foreach (var u in list)
                    if (u && (u.transform.position - here).sqrMagnitude < reach * reach && PwTargets.Live(u)) { near.Add(u); now[u] = u.transform.position; }
            }
            Add(side._taskforceWeapons);
            Add(side._taskforceAircraft);
            Add(side._taskforceHelicopters);
        }
    }

    static float Size(ObjectBase u)
    {
        if (u is WeaponBase) return MissileSize;
        float kg = u is Aircraft { Ap: not null } a ? a.Ap._emptyMass : u is Helicopter { _hp: not null } h ? h._hp._emptyMass : 12000;
        return AircraftSize * Mathf.Clamp(Mathf.Pow(Mathf.Max(kg, 100) / 12000, 1 / 3f), .6f, 2.4f);
    }

    /// <summary>The closest the round came to each target during the step, both moving.</summary>
    bool Strike(Vector3 from, Vector3 to, float dt)
    {
        for (int i = near.Count - 1; i >= 0; i--)
        {
            var u = near[i];
            Vector3 there = now[u], was = before.TryGetValue(u, out var p) && (there - p).magnitude < 3000 * M * dt ? p : there - u.UnityVelocityVector * dt;
            Vector3 a = from - was, b = to - there, ab = b - a;
            float t = Mathf.Clamp01(-Vector3.Dot(a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude)), size = Size(u) * M;
            if ((a + ab * t).sqrMagnitude > size * size) continue;
            Hit(u, Vector3.Lerp(from, to, t));
            if (!PwTargets.Live(u)) near.RemoveAt(i);
            return true;
        }
        return false;
    }

    void Hit(ObjectBase u, Vector3 at)
    {
        Hits++;
        Light(at, 22, .25f);
        if (u is WeaponBase && (u.transform.position - host.transform.position).sqrMagnitude < TooLate * M * TooLate * M) return;
        u._ciwsHitsTaken++;
        u._ciwsDamageTaken += -Mathf.Log(Mathf.Max(1e-4f, UnityEngine.Random.value)) * (u is WeaponBase ? Punch : PunchAircraft);
        if (u._ciwsDamageTaken >= CiwsBallistics.GetDurability(u)._health)
        {
            Kills++;
            Light(at, 80, .35f);
            gun.InterceptAirTarget(u);
        }
        else if (u.IsAirUnit) u.UpdateGunDamageState();
    }

    /// <summary>What the round looks like when it meets a hull or the ground; the damage there is the game's.</summary>
    bool Ground(Vector3 from, Vector3 way)
    {
        int n = Physics.RaycastNonAlloc(from, way, struck, way.magnitude, -131073, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 at = default;
        for (int i = 0; i < n; i++)
        {
            var h = struck[i];
            if (h.distance >= best || h.collider.name == "col_missile_proximity" || host && h.collider.transform.root == host.transform.root) continue;
            best = h.distance;
            at = h.point;
        }
        if (best == float.MaxValue) return false;
        if (at.y < .001f) Splash(at); else Light(at, 22, .25f);
        return true;
    }

    void Splash(Vector3 at)
    {
        at.y = 0;
        var effect = gun._ammoForEngage?._ap?._hitWaterSplashEffect;
        if (effect != null) Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(effect, null, at));
    }

    void LateUpdate()
    {
        double now = Fx.Now;
        if (anchor.Moved(out var place))
        {
            Vector3 shift = place - home;
            home = place;
            for (int i = 0; i < shells.Count; i++) { var s = shells[i]; s.At += shift; shells[i] = s; }
            for (int i = 0; i < flashes.Count; i++) { var f = flashes[i]; if (!f.On) f.At += shift; flashes[i] = f; }
        }
        var eye = Fx.Eye;
        Vector3 from = eye ? eye.transform.position : home;
        // Aircraft move only in physics steps, so between two steps the rounds move on only by their own speed: seen from the aircraft smooth.
        float ahead = Mathf.Clamp(Time.time - Time.fixedTime, 0, Time.fixedDeltaTime) * speed;
        int n = 0;
        for (; n < shells.Count; n++)
        {
            var s = shells[n];
            Vector3 at = s.At + s.Dir * ahead;
            float far = Vector3.Distance(from, at), fade = Mathf.Clamp01((s.Life - s.Age) / (.12f * s.Life));
            shown[n] = new ParticleSystem.Particle
            {
                position = at, velocity = s.Dir * .01f, startSize = Mathf.Max(Wide * M, Seen * far) * Grown(s.Age),
                startColor = Fx.Lit(1, .93f, .8f, fade), startLifetime = 1, remainingLifetime = .5f
            };
        }
        look.lengthScale = Long / Wide;
        bolts.SetParticles(shown, n);
        for (int i = 0; i < n; i++)
        {
            var s = shells[i];
            shown[i].position -= s.Dir * (Long * .4f * M * Grown(s.Age));
            shown[i].startSize *= Glow / Wide;
            shown[i].startColor = Fx.Lit(1, .5f, .14f, .55f * Mathf.Clamp01((s.Life - s.Age) / (.12f * s.Life)) * (.85f + .15f * Mathf.Sin(s.Age * 40 + s.Phase)));
        }
        halos.SetParticles(shown, n);

        n = 0;
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var f = flashes[i];
            float age = (float)(now - f.Born) / f.Life;
            if (age < 0 || age >= 1) { flashes.RemoveAt(i); continue; }
            if (n >= Most) continue;
            Vector3 at = f.On ? f.On.position + f.On.forward * (2 * M) : f.At;
            shown[n++] = new ParticleSystem.Particle
            {
                position = at, startSize = Mathf.Max(f.Size * M, .004f * Vector3.Distance(from, at)) * (.6f + .6f * age),
                startColor = Fx.Lit(1, .85f - .3f * age, .6f - .4f * age, 1 - age), startLifetime = 1, remainingLifetime = .5f
            };
        }
        lights.SetParticles(shown, n);
        if (shells.Count == 0 && flashes.Count == 0 && (!host || host.IsDestroyed)) Destroy(gameObject);
    }

    /// <summary>A bolt is as wide as the aircraft: it leaves small and is full-sized some 80 m out.</summary>
    static float Grown(float age) => Mathf.Lerp(.16f, 1, age / .15f);

    static Material bolt;
    /// <summary>White-hot bar with round ends in an orange skin.</summary>
    static Material Bolt => bolt ? bolt : bolt = Fx.Make(Fx.Paint(64, 128, (x, y) =>
    {
        float u = Mathf.Abs(x * 2 - 1), v = Mathf.Abs(y * 2 - 1), r = Mathf.Sqrt(u * u + Mathf.Pow(v, 6)), core = Mathf.Exp(-r * r * 5);
        return new Color(1, .5f + .5f * core, .12f + .88f * core, Mathf.Clamp01((1 - r) * 3));
    }), 4, 3112);
}
