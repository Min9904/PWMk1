using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The glowing dots the PW-Mk1 leaves behind (13:50 and 17:10 in source.mp4). Measured there: two strings side by side, one dot
/// about every 15 m, each 6 - 14 m across with its glow; they hardly move along, but drift apart, so that the string is 10 m wide
/// at the aircraft and a loose cloud of 120 - 200 m some seconds later. Orange with a pale yellow core, flickering.
/// </summary>
internal sealed class EmberTrail : MonoBehaviour
{
    const float M = Fx.M, Step = 18, Life = 7, Slowest = 60;        // metres between pairs, seconds, m/s
    const int Most = 900;
    const float Seen = .0021f;                                      // smallest size on screen, radians

    struct Ember { public Vector3 At, Drift; public double Born; public float Size, Life, Phase; }

    static readonly ConditionalWeakTable<Aircraft, EmberTrail> trails = new();
    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Most];

    readonly Ember[] embers = new Ember[Most];
    int next, seed;
    Aircraft owner;
    Vector3 last, home;
    Anchor anchor;
    ParticleSystem dots;

    /// <summary>Called for every PW-Mk1 in the air, once per physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (ac == null || !ac._isInFlight || ac.IsDestroyed) return;
        if (trails.TryGetValue(ac, out var trail) && trail) return;
        trails.Remove(ac);
        var go = SvEffects.Track(new GameObject("PW ember trail"));
        trail = go.AddComponent<EmberTrail>();
        trail.owner = ac;
        trail.last = trail.home = ac.transform.position;
        trail.anchor = Anchor.At(trail.home);
        trail.dots = Fx.Particles(go.transform, Fx.Dot, Most);
        trails.Add(ac, trail);
    }

    void Shed(Vector3 at, double born)
    {
        var body = owner.transform;
        for (int side = -1; side <= 1; side += 2)
        {
            int h = seed++ * 31;
            Vector3 loose = new Vector3(Fx.Hash(h) - .5f, Fx.Hash(h + 1) - .5f, Fx.Hash(h + 2) - .5f);
            embers[next] = new Ember
            {
                At = at + (body.right * (side * 3.2f) + loose * 5) * M,
                Drift = (loose * 34 + body.right * (side * 3)) * M,
                Born = born,
                Size = 2.6f + 5 * Fx.Hash(h + 3) * Fx.Hash(h + 4),
                Life = Life * (.45f + .55f * Fx.Hash(h + 5)),
                Phase = 6.28f * Fx.Hash(h + 6)
            };
            next = (next + 1) % Most;
        }
    }

    void LateUpdate()
    {
        double now = Fx.Now;
        if (anchor.Moved(out var place))
        {
            Vector3 shift = place - home;
            home = place;
            last += shift;
            for (int i = 0; i < Most; i++) embers[i].At += shift;
        }

        bool flying = owner && !owner.IsDestroyed && owner.gameObject.activeInHierarchy;
        if (flying)
        {
            Vector3 at = owner.transform.position - owner.transform.forward * (9 * M);
            float gone = Vector3.Distance(at, last) / M;
            if (gone > 4000) last = at;                                                 // moved by a mission or a test, not flown
            else if (owner._velocityInKnots * .5144f < Slowest) last = at;
            else
                for (int n = 0; gone >= Step && n < 60; n++, gone -= Step)
                {
                    last = Vector3.MoveTowards(last, at, Step * M);
                    Shed(last, now);
                }
        }

        var eye = Fx.Eye;
        Vector3 from = eye ? eye.transform.position : home;
        int count = 0;
        for (int i = 0; i < Most; i++)
        {
            ref var e = ref embers[i];
            float age = (float)(now - e.Born);
            if (e.Life <= 0 || age < 0 || age >= e.Life) continue;
            float left = 1 - age / e.Life, slow = 1.6f * (1 - Mathf.Exp(-age / 1.6f));  // the push dies down in the air
            Vector3 p = e.At + e.Drift * slow - Vector3.up * (.9f * age * age * M);
            float flicker = .74f + .26f * Mathf.Sin(age * 13 + e.Phase);
            float size = Mathf.Max(e.Size * 1.7f * M, Seen * Vector3.Distance(from, p));
            shown[count++] = new ParticleSystem.Particle
            {
                position = p,
                startColor = Fx.Lit(1, .4f + .22f * left, .07f + .13f * left, Mathf.Clamp01(left * 2.2f) * flicker),
                startSize = size * (.55f + .45f * left),
                startLifetime = e.Life, remainingLifetime = e.Life - age
            };
        }
        dots.SetParticles(shown, count);
        if (!flying && count == 0) Destroy(gameObject);
    }
}
