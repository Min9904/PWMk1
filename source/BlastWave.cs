using System;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The shock wave of the EUFB. Fireball and cloud are Euromod's 500 kt surface burst (Eufb.Cloud); everything here is what runs outwards from it, in mission seconds:
///   0        double flash, the first within a fifth of a second, the second and longer one after a second
///   0 - 30   the front, 1300 m/s at first and 430 m/s later, out to 17 km: a clear dome whose edge meets the ring on the ground; fireball, sun and cloud stay behind it (0.30.0): a clear dome with a bright rim, and at its foot a wall of
///            spray (dust on land) up to 700 m high that leans outwards and breaks up behind
///   1.5 - 11 condensation: a white shell of cloud that flashes into being behind the front, higher and higher, and dries up again
///   2 s on   a second, lower front behind the first (the one the surface throws back)
///   - 45     the sea behind it is torn white in long streaks away from the middle
///   0 - 32   burning pieces in high arcs
///   0 - 12   a soft-edged golden sun over the place, as after the nuclear missile in source4.mp4 (72 s): it swells behind the front and thins out as the cloud takes over
/// When the front passes the camera it hits a second time, with sound and shake; the bang of the bomb itself comes with the flash. Looks only; damage: Eufb.cs.
/// </summary>
internal sealed class BlastWave : MonoBehaviour
{
    const float M = Fx.M, End = 46, Echo = 2.1f, Sun = 8400;       // seconds; the second front starts that much later; metres
    const int Shell = 420, Rain = 260, Around = 120, Wall = 260, Foot = 90;

    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Shell];
    double born;
    int seed;
    bool heard, again, land;
    Anchor anchor;
    Billboard flash, bloom, sun, dome;
    ParticleSystem sparks, shell, wall, foot;
    Sheet front, torn;
    Light lamp;

    internal static GameObject Spawn(Vector3 at, bool loud = true)
    {
        var go = SvEffects.Track(new GameObject("PW EUFB shock wave"));
        go.transform.position = at;
        var c = go.AddComponent<BlastWave>();
        c.born = Fx.Now;
        c.seed = go.GetInstanceID() & 0xFFFF;
        c.land = TerrainUtils.GetHeightAt(new GeoPosition(at)) > 0;
        c.anchor = Anchor.At(at);
        c.bloom = Billboard.Create(go.transform, CordiumBlast.Dawn, 64000, 64000);
        c.sun = Billboard.Create(go.transform, DeathSun.SunLight, 1, 1);
        c.torn = new Sheet(go.transform, Torn, false);
        c.front = new Sheet(go.transform, Spray, false);
        c.dome = Billboard.Create(go.transform, Dome, 1, 1);
        c.foot = Fx.Particles(go.transform, Vapour, Foot);
        c.wall = Fx.Particles(go.transform, Vapour, Wall);
        c.shell = Fx.Particles(go.transform, Vapour, Shell);
        c.sparks = Fx.Particles(go.transform, Fx.Dot, Rain);
        c.flash = Billboard.Create(go.transform, Fx.Dot, 30000, 30000, .08f);
        c.lamp = go.AddComponent<Light>();
        c.lamp.type = LightType.Point;
        c.lamp.range = 45000 * M;
        c.LateUpdate();
        // the bang itself comes with the flash (0.29.0): a camera beside a fast jet never met the front, and heard nothing of the bomb
        if (loud) Sfx.Boom("pwmk1/eufb_blast", at, 3, 40000, 0);
        if (loud) Shake.At(at, 6, 40000, 9);
        return go;
    }

    /// <summary>How far the front is, in metres: it starts fast and slows down to a little over the speed of sound.</summary>
    internal static float Reach(float t) => t <= 0 ? 0 : 500 + 430 * t + 3600 * (1 - Mathf.Exp(-t / 4));

    ParticleSystem.Particle Lump(Vector3 metres, float size, Color c, float spin) => new ParticleSystem.Particle
    {
        position = metres * M, startSize = size * M, startColor = c, rotation = spin, startLifetime = 10, remainingLifetime = 5
    };

    void LateUpdate()
    {
        float t = (float)(Fx.Now - born);
        if (t < 0 || t > End) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;
        var eye = Fx.Eye;
        if (!eye) return;
        float away = Vector3.Distance(eye.transform.position, transform.position) / M;

        float pulse = Mathf.Exp(-t * 9) + .95f * Mathf.Exp(-Mathf.Pow((t - 1.15f) / (t < 1.15f ? .35f : 1.5f), 2));
        flash.Size = Vector2.one * Mathf.Lerp(14000, 34000, pulse);
        flash.Tint(Fx.Lit(1, .95f, .8f, pulse));
        bloom.Tint(Fx.Lit(1, .3f, .06f, Mathf.Clamp01(t * 8) * (.95f * Mathf.Exp(-t / 9) + .14f * (1 - Fx.Smooth(20, End, t)))));
        // across. At first its edge is the front itself; at 4 s it stops growing and the front breaks away from it
        float wide = Mathf.Min(Sun * (1 + .014f * t), 2.2f * Reach(t));
        sun.Size = Vector2.one * wide;
        sun.transform.localPosition = Vector3.up * (Mathf.Max(0, wide - .75f * Sun) * .3f * M);                     // half a ball on the ground, that lifts off when it is full
        sun.Tint(new Color(1, 1 - .02f * t, 1 - .035f * t, Mathf.Clamp01(t * 6) * (1 - Fx.Smooth(4.5f, 13, t))));
        lamp.color = Color.Lerp(new Color(1, .3f, .08f), new Color(1, .93f, .8f), Mathf.Exp(-t / 3));
        lamp.intensity = (9 * pulse + 5 * Mathf.Exp(-t / 14)) * (1 - Fx.Smooth(30, End, t));

        Arrive(t, away);
        Domes(t, away);
        Front(t);
        Condense(t);
        Debris(t, away);
        Base(t);
    }

    /// <summary>The front, and then its echo, reach the camera.</summary>
    void Arrive(float t, float away)
    {
        float near = 1 / (1 + away / 22000);
        if (!heard && Reach(t) >= away)
        {
            heard = true;
            Sfx.Boom("pwmk1/cordium_shockwave", transform.position, Mathf.Clamp(3 * near, 1, 3), 1e6f, 0, .8f);
            Shake.Now(Mathf.Clamp(9 * near, 2, 8), 7);
        }
        if (!again && Reach(t - Echo) >= away) { again = true; Shake.Now(Mathf.Clamp(5 * near, 1, 4.5f), 4); }
    }

    /// <summary>One dome. A flat circle stands in for the ball, so it gets the size at which a ball of that radius is seen from here: only then its edge meets the ring on the ground.</summary>
    void Domes(float t, float away)
    {
        float r = Reach(t), k = Mathf.Clamp01(r / Mathf.Max(1, away));
        dome.Size = Vector2.one * (2 / .955f * r / Mathf.Sqrt(Mathf.Max(.2f, 1 - k * k)));
        dome.Tint(new Color(1, .93f, .86f, .5f * Fx.Smooth(2.5f, 5, t) * (1 - Fx.Smooth(7, 20, t)) * (1 - Fx.Smooth(.7f, .92f, k))));
    }

    /// <summary>Dust and spray that rolls round the foot of the cloud: its flat pictures end in a straight line where they meet the ground.</summary>
    void Base(float t)
    {
        int n = 0;
        float seen = Fx.Smooth(4, 9, t) * (1 - Fx.Smooth(36, End, t)), wide = Mathf.Min(3600, .34f * Reach(t));
        if (seen > 0)
            for (int i = 0; i < Foot; i++)
            {
                int h = seed * 7 + i * 41;
                float a = i * 2.39996f + t * .03f * (Fx.Hash(h + 4) - .5f), own = Fx.Hash(h), r = wide * (.25f + .85f * Mathf.Sqrt((i + .5f) / Foot));
                Color c = Color.Lerp(new Color(1, .62f, .36f), new Color(.62f, .47f, .4f), Fx.Smooth(8, 22, t) * (.6f + .4f * own));
                c.a = seen * (.55f + .35f * Fx.Hash(h + 1));
                shown[n++] = Lump(new Vector3(Mathf.Cos(a) * r, wide * (.05f + .16f * own * (1 - r / wide * .6f)), Mathf.Sin(a) * r), wide * (.36f + .3f * Fx.Hash(h + 2)), c, own * 360 + t * 6 * (own - .5f));
            }
        foot.SetParticles(shown, n);
    }

    void Front(float t)
    {
        // the wall at the foot of the front, and the same again, lower, for the echo
        Sheet.Begin();
        float far = Reach(t);
        for (int wave = 0; wave < 2; wave++)
        {
            float age = t - wave * Echo, r = Reach(age);
            if (age <= 0) continue;
            float fade = (wave == 0 ? .95f : .6f) * Mathf.Clamp01(age * 3) * (1 - Fx.Smooth(12, 31, age)), high = (wave == 0 ? 1 : .5f) * (170 + 560 * (1 - Mathf.Exp(-age / 7)));
            if (fade <= .004f) continue;
            Color c = land ? new Color(.66f, .5f, .38f, fade) : new Color(1, .92f, .87f, fade), clear = new Color(c.r * .8f, c.g * .75f, c.b * .7f, 0);
            for (int i = 0; i < Around; i++)
            {
                float a = i * 2 * Mathf.PI / Around, b = (i + 1) * 2 * Mathf.PI / Around, u = i / (float)Around * 24, w = u + 24f / Around;
                float ha = high * (.7f + .6f * Mathf.PerlinNoise(i * .43f + wave * 31, age * .7f)), hb = high * (.7f + .6f * Mathf.PerlinNoise((i + 1) % Around * .43f + wave * 31, age * .7f));
                Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)), up = Vector3.up;
                void Strip(float r0, float y0, Color c0, float r1, float ya, float yb, Color c1)
                {
                    int n = Sheet.Count;
                    Sheet.Vertex((p * r0 + up * y0) * M, u, 0, c0); Sheet.Vertex((q * r0 + up * y0) * M, w, 0, c0);
                    Sheet.Vertex((q * r1 + up * yb) * M, w, 1, c1); Sheet.Vertex((p * r1 + up * ya) * M, u, 1, c1);
                    Sheet.Face(n, n + 1, n + 2, n + 3);
                }
                Strip(Mathf.Max(0, r - high * .35f), 4, c, r, ha, hb, c);                      // the face of the wall, leaning outwards up to the edge of the dome
                Strip(Mathf.Max(0, r - high * .35f), 8, c, Mathf.Max(0, r - high * 1.9f), ha * .35f, hb * .35f, clear);                  // what trails behind it
            }
        }
        front.Finish(Vector3.forward, -far - 900, far + 900);

        // the surface behind the front, torn into streaks
        Sheet.Begin();
        float seen = Mathf.Clamp01(t * 2) * (1 - Fx.Smooth(18, End, t)) * (land ? .35f : .7f), inner = Mathf.Max(300, far - 5200);
        Color edge = land ? new Color(.6f, .42f, .3f, seen) : new Color(1, .9f, .84f, seen), gone = new Color(edge.r, edge.g, edge.b, 0), mid = new Color(edge.r, edge.g, edge.b, seen * .45f);
        for (int i = 0; i < Around; i++)
        {
            float a = i * 2 * Mathf.PI / Around, b = (i + 1) * 2 * Mathf.PI / Around, u = i / (float)Around * 10, w = u + 10f / Around, half = Mathf.Lerp(inner, far, .55f);
            Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)), low = Vector3.up * 7;
            int n = Sheet.Count;
            Sheet.Vertex((p * inner + low) * M, u, inner / 4000, gone); Sheet.Vertex((q * inner + low) * M, w, inner / 4000, gone);
            Sheet.Vertex((q * half + low) * M, w, half / 4000, mid); Sheet.Vertex((p * half + low) * M, u, half / 4000, mid);
            Sheet.Vertex((q * far + low) * M, w, far / 4000, edge); Sheet.Vertex((p * far + low) * M, u, far / 4000, edge);
            Sheet.Face(n, n + 1, n + 2, n + 3);
            Sheet.Face(n + 3, n + 2, n + 4, n + 5);
        }
        torn.Finish(Vector3.forward, -far - 100, far + 100);

        // ragged spray on top of the wall
        int k = 0;
        float left = Mathf.Clamp01(t * 2) * (1 - Fx.Smooth(10, 27, t)), tall = 170 + 560 * (1 - Mathf.Exp(-t / 7));
        if (left > 0)
            for (int i = 0; i < Wall; i++)
            {
                int h = seed + i * 29;
                float a = i * 2 * Mathf.PI / Wall + .01f * Fx.Hash(h), own = Fx.Hash(h + 1), back = own * own * tall * 3.4f, r = Mathf.Max(0, far - back - .5f * tall);
                Color c = land ? new Color(.6f, .45f, .34f) : new Color(1, .9f, .85f);
                c.a = left * (.62f - .4f * own);
                shown[k++] = Lump(new Vector3(Mathf.Cos(a) * r, tall * (.25f + .75f * Fx.Hash(h + 2)) * (1 - .4f * own), Mathf.Sin(a) * r), tall * (1.1f + 1.3f * Fx.Hash(h + 3)) + back * .35f, c, Fx.Hash(h + 4) * 360 + t * 20 * (own - .5f));
            }
        wall.SetParticles(shown, k);
    }

    /// <summary>The Wilson cloud: a half shell of mist that appears a little behind the front and dries up from the foot upwards.</summary>
    void Condense(float t)
    {
        int n = 0;
        if (t < 13)
            for (int i = 0; i < Shell; i++)
            {
                int h = seed * 3 + i * 31;
                float up = (i + .5f) / Shell, a = i * 2.39996f, own = Fx.Hash(h), flat = Mathf.Sqrt(1 - up * up), r = Reach(t) * (.80f + .05f * own);
                float seen = Fx.Smooth(1.3f + 1.2f * own, 2.6f + 1.6f * own, t) * (1 - Fx.Smooth(4.6f + 4 * up, 7.6f + 5 * up, t)) * Mathf.Clamp01(up * 9);
                if (seen <= .01f) continue;
                shown[n++] = Lump(new Vector3(Mathf.Cos(a) * flat, up * .92f, Mathf.Sin(a) * flat) * r, r * (.2f + .12f * Fx.Hash(h + 1)), new Color(1, .95f, .92f, .5f * seen * (.55f + .45f * own)), own * 360);
            }
        shell.SetParticles(shown, n);
    }

    void Debris(float t, float away)
    {
        int n = 0;
        float seen = away * .0017f;
        if (t < 32)
            for (int i = 0; i < Rain; i++)
            {
                int k = seed * 13 + i * 47;
                float a = Fx.Hash(k) * 6.283f, up = .25f + .75f * Fx.Hash(k + 1), life = 10 + 21 * Fx.Hash(k + 2), speed = 330 + 620 * Fx.Hash(k + 3);
                if (t >= life) continue;
                float slow = (1 - Mathf.Exp(-t * .16f)) / .16f, flat = Mathf.Sqrt(1 - up * up), left = 1 - t / life;
                Vector3 p = new Vector3(Mathf.Cos(a) * flat, up, Mathf.Sin(a) * flat) * (speed * slow);
                p.y += 300 - 4.2f * t * t * (.55f + .45f * Mathf.Exp(-t * .05f));
                if (p.y < 0) continue;
                shown[n++] = Lump(p, Mathf.Max(48 * (.5f + Fx.Hash(k + 4)), seen), Fx.Lit(1, .3f + .5f * left * left, .06f + .3f * left * left * left, Mathf.Clamp01(left * 1.8f) * (.75f + .25f * Mathf.Sin(t * 9 + i))), 0);
            }
        sparks.SetParticles(shown, n);
    }

    void OnDestroy() { front?.Free(); torn?.Free(); }

    static Material spray, vapour, domeLight, tornFoam;

    /// <summary>Upright rags of spray: dense at the foot, torn open at the top.</summary>
    static Material Spray => spray ? spray : spray = Fx.Make(Fx.Paint(512, 128, (x, y) =>
    {
        float n = Loop(x, y, 22, 2.2f, 3) * .55f + Loop(x, y, 57, 6, 11) * .45f, side = Mathf.Clamp01(1.25f - y - 1.1f * Mathf.Pow(1 - n, 2));
        return new Color(1, 1, 1, Mathf.Clamp01(side * (.45f + 1.1f * n)) * Mathf.Clamp01((1 - y) * 5));
    }, true), 1, 3096);

    /// <summary>Long streaks away from the middle.</summary>
    static Material Torn => tornFoam ? tornFoam : tornFoam = Fx.Make(Fx.Paint(512, 256, (x, y) =>
    {
        float n = Loop(x, y, 70, 3, 5) * .6f + Loop(x, y, 160, 7, 19) * .4f, patch = Loop(x, y, 9, 5, 41);
        return new Color(1, 1, 1, Mathf.Clamp01((n - .47f) * 4.5f) * (.35f + .65f * Mathf.SmoothStep(0, 1, patch)));
    }, true), 1, 3084);

    static Material Vapour => vapour ? vapour : vapour = Fx.Make(Fx.Paint(128, 128, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v), n = Mathf.PerlinNoise(x * 5 + 3, y * 5) * .6f + Mathf.PerlinNoise(x * 12, y * 12 + 7) * .4f;
        return new Color(1, 1, 1, Mathf.Clamp01((1 - r) * 1.5f) * Mathf.Clamp01(.2f + 1.1f * n));
    }), 1, 3100);

    /// <summary>The air inside the front: clear in the middle, thicker towards a sharp edge.</summary>
    static Material Dome => domeLight ? domeLight : domeLight = Fx.Make(Fx.Paint(512, 512, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
        return new Color(1, 1, 1, r > .99f ? 0 : .05f + .3f * Mathf.Pow(r, 6) + .65f * Mathf.Exp(-Mathf.Pow((r - .955f) / .03f, 2)));
    }), 1.5f, 3101);

    /// <summary>Noise that closes at x = 0 / 1.</summary>
    static float Loop(float x, float y, float across, float up, float at)
    {
        float a = Mathf.PerlinNoise(x * across + at, y * up + at), b = Mathf.PerlinNoise((x - 1) * across + at + 400, y * up + at);
        return Mathf.Lerp(a, b, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.9f, 1, x)));
    }
}
