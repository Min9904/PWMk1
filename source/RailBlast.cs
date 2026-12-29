using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Where a railgun shot hits or bursts (2:52 and 10:28 in the footage): white-gold flash with a red bloom, a thin shock sphere
/// that runs outwards, a boiling fireball that goes from white over yellow and orange to dark red, and gold sparks.
/// </summary>
internal sealed class RailBlast : MonoBehaviour
{
    const float M = Fx.M, Life = 3;
    const int Puffs = 30, Sparks = 70;

    double born;
    float size, pace = 1;                               // pace: how much slower than the small one
    int seed;
    Anchor anchor;
    Billboard flash, bloom, sphere;
    ParticleSystem fire, sparks;
    static double lastSound;
    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Sparks];

    internal static void Spawn(Vector3 at, float size = 1, bool silent = false)
    {
        var go = SvEffects.Track(new GameObject("PW rail burst"));
        go.transform.position = at;
        var b = go.AddComponent<RailBlast>();
        b.anchor = Anchor.At(at);
        b.born = Fx.Now;
        latest = b;
        b.size = size;
        b.seed = go.GetInstanceID() & 0xFFFF;
        b.bloom = Billboard.Create(go.transform, Fx.Glow, 1500 * size, 1500 * size);
        b.sphere = Billboard.Create(go.transform, Fx.Bubble, 1, 1);
        b.flash = Billboard.Create(go.transform, Fx.Dot, 700 * size, 700 * size, .012f);
        b.fire = Fx.Particles(go.transform, Fx.Fire, Puffs);
        b.sparks = Fx.Particles(go.transform, Fx.Dot, Sparks);
        b.LateUpdate();
        if (silent) return;
        // a volley ends in dozens of bursts at nearly the same time: a few are enough for the ear
        if (System.Math.Abs(Fx.Now - lastSound) < .09) return;
        lastSound = Fx.Now;
        if (size > 2) return;                                        // Big has a sound of its own
        Sfx.Boom(Sfx.Any("pwmk1/rail_blast", 2), at, Mathf.Lerp(.9f, 2.5f, size), 10000, 30);
        Shake.At(at, 1.7f * Mathf.Sqrt(size), 4000, 1.2f);
    }

    /// <summary>The super railgun's: flash, gold sparks and a shock sphere of this radius in metres round the big rolling fireball of a Calamity.</summary>
    internal static void Big(Vector3 at, float radius)
    {
        CordiumBlast.Spawn(at, at.y > 600 * M, radius / 285);        // measured in the game: size 1 is a fireball of 285 m radius
        Spawn(at, radius / 485);                        // the shock sphere of size 1 reaches 485 m
        var b = latest;
        b.pace = 2.2f;
        Sfx.Boom("pwmk1/death_boom", at, 3, 15 * radius, 2, .6f);
        Shake.At(at, 5, 12 * radius, 4);
    }

    static RailBlast latest;

    static Vector3 Way(int h)
    {
        float z = Fx.Hash(h) * 2 - 1, a = Fx.Hash(h + 1) * 6.283f, r = Mathf.Sqrt(1 - z * z);
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    void LateUpdate()
    {
        float age = (float)(Fx.Now - born) / pace;
        if (age < 0 || age > Life) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;

        flash.Tint(Fx.Lit(1, .9f, .7f, Mathf.Exp(-age * 9)));
        bloom.Tint(Fx.Lit(1, .16f, .03f, .9f * Mathf.Clamp01(age * 25) * (1 - Fx.Smooth(.1f, 1.5f, age))));
        float open = 70 + 900 * (1 - Mathf.Exp(-2.6f * age));
        sphere.Size = Vector2.one * (open * size);
        sphere.Tint(Fx.Lit(1, .56f, .4f, .26f * (1 - Fx.Smooth(.15f, 1.15f, age))));

        int n = 0;
        for (int i = 0; i < Puffs; i++)
        {
            int h = seed + i * 23;
            float life = 1 + 1.2f * Fx.Hash(h + 4), t = (age - .1f * Fx.Hash(h + 5)) / life;
            if (t < 0 || t >= 1) continue;
            float reach = (i == 0 ? 0 : 35 + 105 * Fx.Hash(h + 2)) * (1 - Mathf.Exp(-5 * t));
            Color c = Fx.Ramp(t, new[,] { { 0, 1, 1, 1 }, { .2f, 1, .97f, .85f }, { .42f, 1, .7f, .4f }, { .65f, .7f, .26f, .1f }, { 1, .16f, .05f, .03f } });
            c.a = Mathf.Clamp01(t * 20) * (1 - Fx.Smooth(.55f, 1, t));
            shown[n++] = new ParticleSystem.Particle
            {
                position = (Way(h) * reach + Vector3.up * (18 * age)) * (size * M),
                startColor = c,
                startSize = (75 + 70 * Fx.Hash(h + 3)) * (.35f + .65f * Mathf.Sqrt(t)) * size * M,
                rotation = 360 * Fx.Hash(h + 6) + 40 * (Fx.Hash(h + 7) - .5f) * age,
                startLifetime = life, remainingLifetime = life * (1 - t)
            };
        }
        fire.SetParticles(shown, n);

        n = 0;
        for (int i = 0; i < Sparks; i++)
        {
            int h = seed * 3 + i * 41;
            float life = .8f + 2 * Fx.Hash(h + 4), t = age / life;
            if (t >= 1) continue;
            float reach = (180 + 420 * Fx.Hash(h + 2)) * (1 - Mathf.Exp(-1.9f * age));
            shown[n++] = new ParticleSystem.Particle
            {
                position = (Way(h) * reach - Vector3.up * (9 * age * age)) * (size * M),
                startColor = Fx.Lit(1, .72f, .24f, (1 - t) * (.7f + .3f * Mathf.Sin(age * 31 + i))),
                startSize = (9 + 13 * Fx.Hash(h + 3)) * size * M,
                startLifetime = life, remainingLifetime = life - age
            };
        }
        sparks.SetParticles(shown, n);
    }
}
