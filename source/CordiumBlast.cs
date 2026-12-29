using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// A Cordium warhead going off, after source2.mp4 (11:20 - 11:31, 12:20, 13:16 - 13:20, 14:12). In the order seen there:
///   0 s        yellow-white flash and a wide red bloom that lights everything around
///   0 - 3 s    a thin clear shock sphere that runs out to about 2.5 fireball radii
///   0 - 9 s    a rolling fireball, yellow-white below and orange above, that rises and darkens to brown smoke
///   0 - 6 s    a flat fan of red-hot fragments, reaching about 4 fireball radii
///   after      the ground around it glows in red cracks (12:18, 13:12) and slowly goes out
/// Looks only: the game's own missile hits do the damage.
/// </summary>
internal sealed class CordiumBlast : MonoBehaviour
{
    const float M = Fx.M, FireLife = 9, Fireball = 560;              // seconds, metres
    const int Puffs = 48, Shards = 300, Cracks = 110, Burning = 46, Lights = 4;

    struct Grain { public Vector3 Way; public float Reach, Lift, Size, Late, Life, Turn; }

    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Shards];
    static readonly List<CordiumBlast> recent = new();
    static int lit;
    static double lastSound;

    readonly Grain[] puffs = new Grain[Puffs], shards = new Grain[Shards];
    int puffCount, shardCount, ticks;
    double born;
    float size, glowLife;
    bool air, hasLight;
    Anchor anchor;
    Billboard flash, bloom, sphere;
    ParticleSystem fire, sparks;
    Light lamp;
    Sheet ground;
    readonly List<Vector3> spots = new();
    readonly List<float> spotSize = new();

    /// <summary>air = shot down on the way: no ground glow, a round burst.</summary>
    /// <summary>scale: for the super railgun's big one; size 1 is a fireball of 285 m radius.</summary>
    internal static void Spawn(Vector3 at, bool air, float scale = 0)
    {
        recent.RemoveAll(b => !b || Fx.Now - b.born > 5 || Fx.Now < b.born);
        int near = 0;
        foreach (var b in recent) if ((b.transform.position - at).sqrMagnitude < 1100 * M * 1100 * M) near++;

        var go = SvEffects.Track(new GameObject("PW Cordium blast"));
        go.transform.position = at;
        var fx = go.AddComponent<CordiumBlast>();
        fx.born = Fx.Now;
        fx.air = air;
        fx.size = scale > 0 ? scale : (air ? .72f : 1) * (near == 0 ? 1 : near < 3 ? .8f : .6f);
        fx.anchor = Anchor.At(at);
        fx.puffCount = near < 3 || scale > 0 ? Puffs : Puffs / 2;
        fx.shardCount = near == 0 || scale > 0 ? Shards : near < 3 ? Shards / 2 : Shards / 4;
        fx.Scatter(go.GetInstanceID() & 0xFFFF);
        fx.bloom = Billboard.Create(go.transform, air ? Fx.Glow : Dawn, 6400 * Mathf.Min(fx.size, 2.6f), 6400 * Mathf.Min(fx.size, 2.6f));
        fx.sphere = Billboard.Create(go.transform, Fx.Bubble, 1, 1);
        fx.fire = Fx.Particles(go.transform, Smoke, Puffs);
        fx.sparks = Fx.Particles(go.transform, Fx.Dot, Shards);
        fx.flash = Billboard.Create(go.transform, Fx.Dot, 2600 * Mathf.Min(fx.size, 4), 2600 * Mathf.Min(fx.size, 4), .02f);
        if (!air && (near == 0 || scale > 0)) fx.Crack(at);
        if (lit < Lights)
        {
            lit++;
            fx.hasLight = true;
            fx.lamp = go.AddComponent<Light>();
            fx.lamp.type = LightType.Point;
            fx.lamp.color = new Color(1, .4f, .1f);
            fx.lamp.range = 6000 * M;
        }
        recent.Add(fx);
        fx.LateUpdate();

        if (scale > 0 || Math.Abs(Fx.Now - lastSound) < .12) return;    // the super railgun brings its own sound
        lastSound = Fx.Now;
        Sfx.Boom("pwmk1/cordium_boom2", at, air ? 2 : 3, air ? 12000 : 18000);
        Shake.At(at, air ? 1.8f : 3.2f, air ? 5000 : 10000, 2.6f);
    }

    void Scatter(int seed)
    {
        for (int i = 0; i < puffCount; i++)
        {
            int h = seed + i * 29;
            float a = Fx.Hash(h) * 6.283f, up = air ? Fx.Hash(h + 1) * 2 - 1 : Fx.Hash(h + 1) * .95f, r = Mathf.Sqrt(1 - up * up);
            puffs[i] = new Grain
            {
                Way = new Vector3(r * Mathf.Cos(a), up, r * Mathf.Sin(a)),
                Reach = Fireball * (.2f + .62f * Fx.Hash(h + 2)) * (1 + .35f * Mathf.Max(0, up)), Size = Fireball * (.55f + .5f * Fx.Hash(h + 3)),
                Late = .5f * Fx.Hash(h + 4) * Fx.Hash(h + 5), Life = FireLife * (.6f + .4f * Fx.Hash(h + 6)), Turn = 50 * (Fx.Hash(h + 7) - .5f),
                Lift = (62 + 70 * Fx.Hash(h + 8)) * (air ? .2f : .3f + .7f * up)
            };
        }
        for (int i = 0; i < shardCount; i++)
        {
            int h = seed * 3 + i * 37;
            float a = Fx.Hash(h) * 6.283f, k = Fx.Hash(h + 1), up = air ? Fx.Hash(h + 2) * 2 - 1 : .04f + .5f * k * k * k, r = Mathf.Sqrt(1 - up * up);
            shards[i] = new Grain
            {
                Way = new Vector3(r * Mathf.Cos(a), up, r * Mathf.Sin(a)),
                Reach = Fireball * (air ? 1 + 1.9f * Fx.Hash(h + 3) : 1 + 3.6f * Fx.Hash(h + 3)), Size = 15 + 24 * Fx.Hash(h + 4) * Fx.Hash(h + 5),
                Late = .15f * Fx.Hash(h + 6), Life = 1.8f + 4.4f * Fx.Hash(h + 7), Turn = 6.28f * Fx.Hash(h + 8)
            };
        }
    }

    /// <summary>Red cracks laid on the sea or the ground, each piece at the height that is there.</summary>
    void Crack(Vector3 at)
    {
        int seed = (gameObject.GetInstanceID() & 0xFFFF) * 7;
        bool land = TerrainUtils.GetHeightAt(new GeoPosition(at)) > 0;
        glowLife = land ? 90 : 26;                                    // ground goes on glowing, on the sea only burning patches are left
        for (int i = 0; i < (land ? Cracks : Burning); i++)
        {
            int h = seed + i * 17;
            float a = Fx.Hash(h) * 6.283f, k = Fx.Hash(h + 1), far = Fireball * size * 3.6f * Mathf.Pow(k, .72f);
            Vector3 p = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (far * M);
            float y = Mathf.Max(0, TerrainUtils.GetHeightAt(new GeoPosition(p)));
            p.y = y + (3 + 2 * Fx.Hash(h + 2)) * M;
            spots.Add(p - at);
            spotSize.Add((land ? 190 + 230 * Fx.Hash(h + 3) : 45 + 85 * Fx.Hash(h + 3)) * size * (1.15f - .5f * k));
        }
        ground = new Sheet(transform, CrackLight, false);
    }

    void Glow(float age)
    {
        if (age > glowLife) { ground.Free(); ground = null; return; }
        if (ticks++ % 5 != 0 && ground.Built) return;
        Sheet.Begin();
        float fade = 1 - Fx.Smooth(glowLife * .25f, glowLife, age), wave = age * 900;
        for (int i = 0; i < spots.Count; i++)
        {
            Vector3 p = spots[i];
            float far = new Vector2(p.x, p.z).magnitude / M, came = Mathf.Clamp01((wave - far) / 260);
            if (came <= 0) continue;
            float hot = Mathf.Exp(-(age - far / 900) * .16f), breath = .85f + .15f * Mathf.Sin(age * 1.3f + i * 1.7f);
            float near = 1 - far / (Fireball * size * 4.2f), w = spotSize[i] * M, turn = i * 2.39996f;
            Vector3 u = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * w, v = new Vector3(-u.z, 0, u.x);
            Color c = Fx.Lit(1, .07f + .5f * hot * near, .01f + .14f * hot * near, came * fade * breath * (.25f + .6f * near));
            Sheet.Quad(p - u - v, p + u - v, p + u + v, p - u + v, new Rect(0, 0, 1, 1), c);
        }
        ground.Finish(Vector3.forward, -Fireball * 4, Fireball * 4);
    }

    void LateUpdate()
    {
        float age = (float)(Fx.Now - born);
        if (age < 0 || age > Mathf.Max(FireLife + .6f, glowLife)) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;
        if (ground != null) Glow(age);
        if (age > FireLife + .6f)
        {
            if (fire) { Destroy(fire.gameObject); Destroy(sparks.gameObject); Destroy(flash.gameObject); Destroy(bloom.gameObject); Destroy(sphere.gameObject); fire = null; }
            return;
        }

        flash.Tint(Fx.Lit(1, .93f, .62f, Mathf.Exp(-age * 3.4f)));
        bloom.Tint(Fx.Lit(1, .2f, .03f, Mathf.Clamp01(age * 14) * (.75f * Mathf.Exp(-age * .9f) + .25f * (1 - Fx.Smooth(2, 6, age)))));
        float open = Fireball * (.5f + 4.6f * (1 - Mathf.Exp(-.75f * age)));
        sphere.Size = Vector2.one * (open * size);
        sphere.Tint(Fx.Lit(1, .74f, .52f, .3f * (1 - Fx.Smooth(.4f, 3.2f, age))));
        if (hasLight)
        {
            lamp.intensity = 7 * Mathf.Exp(-age * .85f);
            if (age > 4) { hasLight = false; lit--; Destroy(lamp); }
        }

        int n = 0;
        for (int i = 0; i < puffCount; i++)
        {
            ref var g = ref puffs[i];
            float t = (age - g.Late) / g.Life;
            if (t < 0 || t >= 1) continue;
            float grown = 1 - Mathf.Exp(-(age - g.Late) * 1.5f), low = Mathf.Clamp01(1 - g.Way.y);
            Color c = Fx.Ramp(Mathf.Clamp01(t + .16f * (1 - low) - .05f + .0024f * g.Turn), new[,] { { 0, 1, 1, .86f }, { .14f, 1, .95f, .6f }, { .34f, 1, .72f, .3f }, { .56f, .8f, .36f, .13f }, { .78f, .32f, .13f, .07f }, { 1, .11f, .06f, .045f } });
            c.r *= .88f + .12f * low; c.g *= .7f + .4f * low; c.b *= .7f + .4f * low;     // bright at its foot, dark on top
            c.a = Mathf.Clamp01(t * 26) * (1 - Fx.Smooth(.62f, 1, t));
            shown[n++] = new ParticleSystem.Particle
            {
                position = (g.Way * (g.Reach * grown) + Vector3.up * (g.Lift * age)) * (size * M),
                startColor = c,
                startSize = g.Size * (.3f + .7f * grown + .35f * t) * size * M,
                rotation = g.Turn * 8 + g.Turn * age * .35f,
                startLifetime = g.Life, remainingLifetime = g.Life * (1 - t)
            };
        }
        fire.SetParticles(shown, n);

        var eye = Fx.Eye;
        float seen = eye ? Vector3.Distance(eye.transform.position, transform.position) * .0026f : 0;   // still sparks from 10 km away
        n = 0;
        for (int i = 0; i < shardCount; i++)
        {
            ref var g = ref shards[i];
            float t = age - g.Late;
            if (t < 0 || t >= g.Life) continue;
            float left = 1 - t / g.Life;
            Vector3 p = g.Way * (g.Reach * (1 - Mathf.Exp(-t * .95f)));
            p.y -= 7 * t * t;
            if (!air && p.y < 0) p.y = 4;
            shown[n++] = new ParticleSystem.Particle
            {
                position = p * (size * M),
                startColor = Fx.Lit(1, .2f + .55f * left * left, .04f + .25f * left * left * left, Mathf.Clamp01(left * 1.7f) * (.72f + .28f * Mathf.Sin(t * 23 + g.Turn))),
                startSize = Mathf.Max(g.Size * size * M, seen) * (.6f + .4f * left),
                startLifetime = g.Life, remainingLifetime = g.Life - t
            };
        }
        sparks.SetParticles(shown, n);
    }

    void OnDestroy()
    {
        if (hasLight) lit--;
        ground?.Free();
        recent.Remove(this);
    }

    static Material crackLight, smoke, dawn;

    static float Head(float x, float y, float f, float at) => Mathf.Pow(Mathf.Abs(2 * Mathf.PerlinNoise(x * f + at, y * f + at * 1.7f) - 1), .8f);   // round heads, dark folds

    /// <summary>One lump of the rolling fire: bright round heads with dark folds between them, ragged at the edge.</summary>
    static Material Smoke => smoke ? smoke : smoke = Fx.Make(Fx.Paint(256, 256, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
        float a = x + .1f * (Mathf.PerlinNoise(x * 3 + 11, y * 3) - .5f), b = y + .1f * (Mathf.PerlinNoise(x * 3, y * 3 + 23) - .5f);
        float k = Mathf.Clamp01((.52f * Head(a, b, 3.2f, 3) + .3f * Head(a, b, 6.5f, 9) + .18f * Head(a, b, 13, 17) - .06f) / .52f);
        float edge = Mathf.Clamp01((.8f + .34f * (Mathf.PerlinNoise(x * 4 + 5, y * 4 + 40) - .5f) + .22f * (k - .5f) - r) * 4.5f), l = Mathf.Pow(k, .9f);
        return new Color(Mathf.Min(1, .5f + .6f * l), .2f + .8f * l, .05f + .8f * l * l, edge * (.55f + .45f * Mathf.Clamp01(k * 1.6f)));
    }), 1.3f, 3105);

    /// <summary>The red light over a burst on the ground: half a halo that ends softly at the horizon, so the sea cuts no edge into it.</summary>
    internal static Material Dawn => dawn ? dawn : dawn = Fx.Make(Fx.Paint(128, 128, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v), edge = Mathf.Clamp01(1 - r);
        return new Color(1, 1, 1, edge * edge * Mathf.Exp(-r * 2.2f) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.02f, .22f, v)));
    }), 1.8f, 3090);

    static Material CrackLight => crackLight ? crackLight : crackLight = Fx.Make(Fx.Paint(256, 256, (x, y) =>
    {
        // molten cracks in short broken pieces, dark ground between them, a dull red bed only here and there
        float u = x * 2 - 1, v = y * 2 - 1, edge = Mathf.Clamp01((1 - Mathf.Sqrt(u * u + v * v)) * 2.2f);
        float bend = Mathf.PerlinNoise(x * 4 + 9, y * 4 + 2) * .8f;
        float a = Mathf.Abs(Mathf.PerlinNoise(x * 6 + bend, y * 6 + 5) - .5f), b = Mathf.Abs(Mathf.PerlinNoise(x * 13 + 7, y * 13 + bend) - .5f);
        float whole = Fx.Smooth(.42f, .66f, Mathf.PerlinNoise(x * 7 + 31, y * 7 + 17)), bed = .2f * Fx.Smooth(.5f, .8f, Mathf.PerlinNoise(x * 3, y * 3 + 11));
        float crack = (Mathf.Clamp01(1 - a * 17) + .6f * Mathf.Clamp01(1 - b * 15)) * whole;
        float k = Mathf.Clamp01(crack);
        return new Color(1, .3f + .7f * k * k, .1f + .5f * k * k * k, edge * Mathf.Clamp01(bed + crack * .9f));
    }), 3, 3085);
}

/// <summary>
/// A Cordium missile on its way (10:26 - 11:06, 14:33): seen from afar only a pale gold light with a long level lens streak, and
/// behind it a thin brown smoke line that shows every turn it made.
/// </summary>
internal sealed class CordiumLight : MonoBehaviour
{
    const float M = Fx.M, Wide = 110, Seen = .017f, Streak = 900, StreakHigh = 13, Seconds = 11;

    Transform missile;
    Billboard glow, streak;
    TrailRenderer smoke;
    float phase;
    double gone = -1;

    internal static CordiumLight Attach(Transform missile, float phase)
    {
        var go = SvEffects.Track(new GameObject("PW Cordium light"));
        go.transform.position = missile.position;
        var l = go.AddComponent<CordiumLight>();
        l.missile = missile;
        l.phase = phase;
        l.streak = Billboard.Create(go.transform, Fx.Streak, Streak, StreakHigh, Seen * .13f);
        l.glow = Billboard.Create(go.transform, Pale, Wide, Wide, Seen);
        var t = l.smoke = go.AddComponent<TrailRenderer>();
        t.sharedMaterial = SmokeLine;
        t.time = Seconds;
        t.minVertexDistance = 60 * M;
        t.textureMode = LineTextureMode.Stretch;
        t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        t.receiveShadows = false;
        t.widthMultiplier = 26 * M;
        t.widthCurve = new AnimationCurve(new Keyframe(0, .2f), new Keyframe(.2f, .5f), new Keyframe(1, 1));
        Globals._trailRendererList.Add(t);
        l.LateUpdate();
        return l;
    }

    internal void End()
    {
        if (gone >= 0) return;
        gone = Fx.Now;
        smoke.emitting = false;
        glow.Tint(Color.clear);
        streak.Tint(Color.clear);
    }

    void LateUpdate()
    {
        double now = Fx.Now;
        if (gone < 0 && !missile) End();
        if (gone >= 0)
        {
            if (now < gone || now - gone > Seconds + .5f) Destroy(gameObject);
            return;
        }
        transform.position = missile.position;
        float shine = .92f + .08f * Mathf.Sin((float)(now % 1000) * 11 + phase);
        glow.Tint(Fx.Lit(1, 1, 1, shine));
        streak.Tint(Fx.Lit(1, .9f, .66f, .62f * shine));
    }

    void OnDestroy() => Globals._trailRendererList.Remove(smoke);

    static Material pale, smokeLine;

    static Material Pale => pale ? pale : pale = Fx.Make(Fx.Paint(128, 128, (x, y) =>
    {
        float u = x * 2 - 1, v = (y * 2 - 1) * 1.25f, r = Mathf.Sqrt(u * u + v * v);
        Color c = Fx.Ramp(r, new[,] { { 0, 1, 1, .93f }, { .2f, 1, .98f, .78f }, { .4f, 1, .84f, .42f }, { 1, 1, .6f, .2f } });
        c.a = Mathf.Clamp01(1 - r) * Mathf.Clamp01(1.25f * Mathf.Exp(-r * r * 19) + .42f * Mathf.Exp(-r * 4.6f));
        return c;
    }), 2.6f, 3114);

    static Material SmokeLine => smokeLine ? smokeLine : smokeLine = Fx.Make(Fx.Paint(256, 32, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1), n = Mathf.PerlinNoise(x * 60, y * 5 + 3);
        Color c = Fx.Ramp(x, new[,] { { 0, 1, .8f, .5f }, { .04f, .72f, .5f, .36f }, { .2f, .46f, .37f, .33f }, { 1, .36f, .31f, .29f } });
        c.a = (1 - v) * Mathf.Exp(-v * v * 2) * (.45f + .55f * n) * .6f * Mathf.Pow(1 - x, .7f);
        return c;
    }), 1, 3080);
}
