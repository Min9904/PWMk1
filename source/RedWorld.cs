using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The world after a Cordium strike (source2.mp4 from 14:36): everything goes white, and when that clears the sky is a dark rust-red
/// with bands of smoke and lightning out of the clouds. The pale light the video has on the horizon is left out: over the sea it
/// looked like a sunrise.
/// Nothing is laid over the picture: it is a sky dome far behind everything plus the game's
/// own fog, sunlight, clouds, sea and hull lighting, tinted right after the game has set them for the frame. So it ends by itself
/// when it is switched off. Measured in the video at 15:24 (sRGB): 151,62,28 in the middle, 148,51,11 low down, 129,38,13 at the
/// sides; white until 1.5 s, 45 % white after 5 s, clear after 7 s.
/// </summary>
internal sealed class RedWorld : MonoBehaviour
{
    const float Radius = 2700, Low = -8;                          // game units (the camera sees 3300), degrees
    const int Around = 72, Up = 20;

    static RedWorld now;
    internal static float Weight, White;                          // 0..1: how red, how white (0 = the game's own world)
    const float FrontAfter = 15, Wind = .32f;                     // seconds from the white-out to its shock front (source2.mp4 14:36.5 - 14:51.5); loudness of the storm
    internal static float Lit;                                    // 0..1: a Calamity went off a moment ago, the sky flares up red (0.30.0)
    const float Flare = .75f, Rise = .12f, Fall = .9f;            // how red one hit makes the sky, seconds up, seconds down
    static float thin = -1, thick;                                // fog density: the game's own, and what was made of it
    double born, flashed, hit = -1000, seen;
    bool lasting;                                                 // false = only flares up for one hit
    float peak;
    bool old;                                                     // from a saved game: no white
    bool front;                                                   // the shock front is still to come
    AudioSource storm;
    Vector3 struck;
    Lightning lightning;
    MeshRenderer dome;
    readonly List<Renderer> hidden = new();                      // the game's own sky and high clouds: nearer than the dome, so they would cover it
    Mesh mesh;
    readonly Vector3[] ways = new Vector3[(Around + 1) * (Up + 1)];
    readonly Color[] tints = new Color[(Around + 1) * (Up + 1)];

    /// <summary>at = where the strike went off. restored = the storm was already there when the game was saved.
    /// bomb = after an EUFB: goes white again even if the world is red already, and the bomb brings its own sound.</summary>
    internal static void Begin(Vector3 at, bool restored = false, bool bomb = false)
    {
        Storm.Active = true;
        if (now && now.lasting) { if (bomb) { now.flashed = Fx.Now; Calm(); } return; }
        Create();
        now.lasting = true;
        now.born = now.flashed = Fx.Now;
        now.old = restored;
        now.lightning = Lightning.Create(now.transform);
        now.Step();
        if (restored) now.flashed = -1000;
        if (restored) return;
        Calm();
        now.front = !bomb;                                        // the bomb's own front has its own sound (BlastWave)
        now.struck = at;
    }

    static void Create()
    {
        if (now) return;
        now = SvEffects.Track(new GameObject("PW Cordium world")).AddComponent<RedWorld>();
        now.seen = Fx.Now;
        now.Dome();
    }

    /// <summary>One Calamity went off (0.30.0):
    /// the sky, the sea and the light go red for a moment. In the red world that has come to stay the sky flares up instead. Hits close together keep it red, it does not flicker.</summary>
    internal static void Flash(Vector3 at, float power)
    {
        var eye = Fx.Eye;
        if (!eye) return;
        power *= 1 - Fx.Smooth(50000, 160000, Vector3.Distance(eye.transform.position, at) / Fx.M);
        if (power < .05f) return;
        Create();
        now.peak = Fx.Now - now.hit < 1 ? Mathf.Max(now.peak, power) : power;
        if (Fx.Now - now.hit > .4) now.hit = Fx.Now;
    }

    /// <summary>A second of nothing, then the swell that comes in waves (tools/heard.py).</summary>
    static void Calm()
    {
        var s = Sfx.Ride(null, default, "pwmk1/white_out", 1, 400, false, 0);
        if (s) { s.spatialBlend = 0; s.pitch = 1; }
        Shake.Now(1.6f, 6);
    }

    void Sounds()
    {
        float age = (float)(Fx.Now - born);
        if (front && age >= FrontAfter)
        {
            front = false;
            Sfx.Boom("pwmk1/death_boom", struck, 3, 1e6f, 0, .95f);
            Shake.Now(5, 5);
        }
        if (!storm)
        {
            storm = Sfx.Ride(transform, default, "pwmk1/storm_wind", 0, 400, true, 20);
            if (!storm) return;
            storm.spatialBlend = 0;
        }
        float since = (float)(Fx.Now - flashed), want = since is >= 0 and < 6 ? 0 : Wind;     // silent while the world is white
        if (Singleton<CameraManager>.Instance._isCameraUnderWater) want *= .15f;
        storm.volume = Mathf.MoveTowards(storm.volume, want, Time.unscaledDeltaTime * (want < storm.volume ? .8f : .06f));
    }

    void Dome()
    {
        var go = new GameObject(SvEffects.SkyName);                // Sensor View draws its own sky
        go.transform.SetParent(transform, false);
        mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mesh.MarkDynamic();
        var at = new Vector3[ways.Length];
        var uv = new Vector2[ways.Length];
        var index = new int[Around * Up * 6];
        for (int j = 0, n = 0; j <= Up; j++)
            for (int i = 0; i <= Around; i++, n++)
            {
                float a = i * 2 * Mathf.PI / Around, k = j / (float)Up, e = Mathf.Lerp(Low, 90, Mathf.Pow(k, 1.6f)) * Mathf.Deg2Rad;   // finer near the horizon
                ways[n] = new Vector3(Mathf.Cos(e) * Mathf.Sin(a), Mathf.Sin(e), Mathf.Cos(e) * Mathf.Cos(a));
                at[n] = ways[n] * Radius;
                uv[n] = new Vector2(i / (float)Around * 2, k);
            }
        for (int j = 0, n = 0; j < Up; j++)
            for (int i = 0; i < Around; i++)
            {
                int a = j * (Around + 1) + i, b = a + 1, c = a + Around + 1, d = c + 1;
                index[n++] = a; index[n++] = c; index[n++] = b;
                index[n++] = b; index[n++] = c; index[n++] = d;
            }
        mesh.vertices = at;
        mesh.uv = uv;
        mesh.triangles = index;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (Radius * 3));
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        dome = go.AddComponent<MeshRenderer>();
        dome.sharedMaterial = Haze;
        dome.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dome.receiveShadows = false;
    }

    /// <summary>The colour of the red sky at a height above the horizon (0..1).</summary>
    static Color Sky(float up)
    {
        Color c = Color.Lerp(new Color(.50f, .175f, .065f), new Color(.40f, .125f, .05f), Mathf.Sqrt(Mathf.Clamp01(up)));
        c = Color.Lerp(c, new Color(.95f, .2f, .06f), .5f * Lit * (1 - .6f * up));
        return Color.Lerp(c, Color.white, White);
    }

    void Step()
    {
        double time = Fx.Now;
        float dt = (float)(time - seen);
        seen = time;
        if (dt < 0) { Destroy(gameObject); return; }
        Lit = time - hit < Rise + .08 ? Mathf.MoveTowards(Lit, peak, dt / Rise) : Mathf.MoveTowards(Lit * Mathf.Exp(-dt / Fall), 0, dt * .05f);
        if (!lasting)
        {
            White = 0;
            Weight = Flare * Lit;
            if (Lit <= 0 && time - hit > 1) Destroy(gameObject);
            return;
        }
        float age = old ? 1000 : (float)(time - born);
        if (age < 0) { Destroy(gameObject); return; }
        float since = (float)(time - flashed);
        White = since < 0 ? 0 : Bright(since);
        Weight = old ? 1 : Mathf.Max(Mathf.Clamp01(age / .3f), Flare * Lit);
    }

    static float Bright(float age) => Mathf.Clamp01(age / .3f) * (age < 1.5f ? 1 : Mathf.Pow(1 - Mathf.Clamp01((age - 1.5f) / 5.5f), 1.6f));

    void LateUpdate()
    {
        if (lasting && !Storm.Active) { Destroy(gameObject); return; }
        Step();
        if (lasting) Sounds();
        var eye = Fx.Eye;
        if (!eye) return;
        bool under = Singleton<CameraManager>.Instance._isCameraUnderWater;
        dome.enabled = !under;
        if (lasting && hidden.Count == 0)
            foreach (string name in new[] { "Skybox", "High Altitude Clouds" })
            {
                var r = GameObject.Find(name)?.GetComponent<MeshRenderer>();
                if (r && r.enabled) { r.enabled = false; hidden.Add(r); }
            }
        dome.transform.position = eye.transform.position;
        if (lasting && !under) lightning.Tick(eye, Fx.Now);
        bool flash = lasting && lightning.LightLevel > .01f;
        for (int i = 0; i < ways.Length; i++)
        {
            Color c = Sky(ways[i].y);
            if (flash) c = Color.Lerp(c, new Color(1, .34f, .08f), .4f * lightning.Glow(ways[i]));     // the haze lights up around the bolts
            c.a = Weight;
            tints[i] = c;
        }
        mesh.colors = tints;
        Haze.mainTextureOffset = new Vector2((float)(Fx.Now % 4000) * .0005f, 0);
        if (lasting) Hulls(false);                                  // too slow for a flash
    }

    void OnDestroy()
    {
        if (now != this) return;
        now = null;
        Weight = White = Lit = 0;
        if (thin >= 0 && Mathf.Approximately(RenderSettings.fogDensity, thick)) RenderSettings.fogDensity = thin;
        thin = -1;
        foreach (var r in hidden) if (r) r.enabled = true;
        Hulls(true);
        if (mesh) Destroy(mesh);
    }

    // ---- the game's own light. DynamicSky sets all of it anew every frame; the patches below run right after it.

    static readonly AccessTools.FieldRef<DynamicSky, Light> Sun = AccessTools.FieldRefAccess<DynamicSky, Light>("_sunLight");
    static readonly AccessTools.FieldRef<DynamicSky, Light> Moon = AccessTools.FieldRefAccess<DynamicSky, Light>("_moonLight");
    static readonly AccessTools.FieldRef<DynamicSky, Material> SunDisc = AccessTools.FieldRefAccess<DynamicSky, Material>("_sunFlareMaterial");
    static readonly AccessTools.FieldRef<DynamicSky, Material> MoonDisc = AccessTools.FieldRefAccess<DynamicSky, Material>("_moonFlareMaterial");
    static readonly int Intensity = Shader.PropertyToID("_Intensity"), Base = Shader.PropertyToID("_BaseColor"), Shade = Shader.PropertyToID("_ShadingColor");

    static Color Toward(Color from, float r, float g, float b, float white = 1)
    {
        Color c = Color.Lerp(from, new Color(r, g, b), Weight);
        c = Color.Lerp(c, new Color(white, white, white), White);
        c.a = from.a;
        return c;
    }

    internal static void Fog(DynamicSky sky)
    {
        var eye = Fx.Eye;
        if (Weight <= 0 || !eye || Singleton<CameraManager>.Instance._isCameraUnderWater) return;
        float bolt = now && now.lightning ? now.lightning.LightLevel * (1 - White) : 0;
        RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, Sky(0) + new Color(.05f, .015f, .004f, 0) * bolt, Weight);
        eye.backgroundColor = RenderSettings.fogColor;
    }

    internal static float Murk = 4, Least = .0125f;            // the storm's fog: times the game's own density, and at least this (0.003 on a clear day)

    /// <summary>The red world that stays is thick with smoke (0.30.0). It rolls in while the white clears.</summary>
    static void Thicken()
    {
        if (!now || !now.lasting || Singleton<CameraManager>.Instance._isCameraUnderWater) return;
        float found = RenderSettings.fogDensity;
        if (thin < 0 || !Mathf.Approximately(found, thick)) thin = found;          // the game has set it anew
        float age = now.old ? 1000 : (float)(Fx.Now - now.born);
        thick = Mathf.Lerp(thin, Mathf.Max(thin * Murk, Least), Fx.Smooth(1, 9, age));
        RenderSettings.fogDensity = thick;
    }

    internal static void Tint(DynamicSky sky)
    {
        if (Weight <= 0) return;
        Fog(sky);
        Thicken();
        float bolt = now && now.lightning ? now.lightning.LightLevel : 0;
        RenderSettings.ambientLight = Toward(RenderSettings.ambientLight, .42f + .1f * bolt, .16f + .04f * bolt, .075f + .01f * bolt);
        var sun = Sun(sky);
        sun.color = Toward(sun.color, 1, .36f, .12f);
        sun.intensity = Mathf.Lerp(sun.intensity, sun.intensity * (now && now.lasting ? .4f : 1) + 1.8f * White, Weight);      // the sun is behind the smoke now
        var moon = Moon(sky);
        moon.color = Toward(moon.color, .95f, .36f, .1f);
        SunDisc(sky).SetFloat(Intensity, SunDisc(sky).GetFloat(Intensity) * (1 - Weight));
        MoonDisc(sky).SetFloat(Intensity, MoonDisc(sky).GetFloat(Intensity) * (1 - Weight));
        var clouds = Singleton<CloudsManager>.Instance.getCloudMaterial();
        if (clouds)
        {
            clouds.SetColor(Base, Toward(clouds.GetColor(Base), .47f + .1f * bolt, .17f + .06f * bolt, .075f + .02f * bolt));
            clouds.SetColor(Shade, Toward(clouds.GetColor(Shade), .17f + .08f * bolt, .052f + .025f * bolt, .026f + .006f * bolt));
        }
        var sea = Ceto.Ocean.Instance;
        if (!sea) return;
        sea.foamTint = Toward(sea.foamTint, .85f, .5f, .32f);
        sea.defaultSkyColor = Toward(sea.defaultSkyColor, .45f, .15f, .06f);
        var under = sea.GetComponent<Ceto.UnderWater>();
        if (under) under.aboveInscatterModifier.color = Toward(under.aboveInscatterModifier.color, .22f, .06f, .025f, .8f);
    }

    static float hullWeight = -1;

    /// <summary>Hulls take their fill light from the sky's stored light (Marmoset), not from the ambient colour: tinted there, once a step.</summary>
    static void Hulls(bool back)
    {
        float want = back ? 0 : Weight * (1 - .6f * White);
        if (Mathf.Abs(want - hullWeight) < .03f && !(back && hullWeight != 0)) return;
        hullWeight = want;
        var sky = Singleton<DynamicSky>.Instance;
        if (!sky) return;
        foreach (var set in new[] { sky._skies, sky._overcastSkies })
        {
            if (set == null) continue;
            foreach (var one in set)
            {
                if (!one || one.SH == null) continue;
                one.SH.copyToBuffer();                              // the untouched values
                for (int i = 0; i < 9; i++)
                {
                    Vector4 v = one.SH.cBuffer[i];
                    float grey = (v.x + v.y + v.z) / 3;
                    one.SH.cBuffer[i] = new Vector4(Mathf.Lerp(v.x, grey * 1.15f, want), Mathf.Lerp(v.y, grey * .5f, want), Mathf.Lerp(v.z, grey * .22f, want), v.w);
                }
                one.Dirty = true;
            }
        }
        if (sky._skyManager) sky._skyManager.ForceUpdate();
    }

    static Material haze;

    /// <summary>Smoke in long level bands; it only shades the colours of the dome.</summary>
    static Material Haze
    {
        get
        {
            if (haze) return haze;
            haze = Fx.Make(Fx.Paint(512, 256, (x, y) =>
            {
                float n = Loop(x, y, 3, 5, 0) * .5f + Loop(x, y, 7, 13, 40) * .3f + Loop(x, y, 17, 27, 90) * .2f;
                float k = .52f + .92f * Mathf.SmoothStep(0, 1, n);          // dark smoke bands, clearly drawn
                return new Color(k, k * (.92f + .16f * n), k * (.85f + .3f * n), 1);
            }, true), 1, 2110);                                    // after the game's sky and high clouds, before sea and smoke
            return haze;
        }
    }

    /// <summary>Noise without a seam at x = 0 / 1.</summary>
    static float Loop(float x, float y, float across, float up, float at)
    {
        float a = Mathf.PerlinNoise(x * across + at, y * up + at), b = Mathf.PerlinNoise((x - 1) * across + at, y * up + at);
        return Mathf.Lerp(a, b, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f, 1, x)));
    }
}

[HarmonyPatch(typeof(DynamicSky), "updateLightParameters")]
internal static class RedLightPatch
{
    static bool failed;
    static void Postfix(DynamicSky __instance)
    {
        if (failed || RedWorld.Weight <= 0) return;
        try { RedWorld.Tint(__instance); }
        catch (System.Exception e) { failed = true; Entry.Log?.LogWarning("red world: " + e); }
    }
}

[HarmonyPatch(typeof(DynamicSky), nameof(DynamicSky.updateSurfaceFogValues))]
internal static class RedFogPatch
{
    static void Postfix(DynamicSky __instance) => RedWorld.Fog(__instance);
}
