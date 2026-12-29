using System;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWMk1;

/// <summary>
/// Materials, textures and small helpers shared by the effects that follow the Project Wingman "Kings" footage
/// (0.20.0, source.mp4). All of them use UI/Default: it is always in the build, blends premultiplied and keeps colours above 1.
/// Gain raises the colour and lowers the coverage by the same factor, so a gain of 6 is close to additive light without
/// needing an additive shader; 1 is normal blending (smoke).
/// </summary>
internal static class Fx
{
    internal const float M = BossWeapons.M;

    internal static double Now => GameTime.missionElapsedTime;
    internal static Camera Eye => Singleton<CameraManager>.Instance.getCurrentCamera()?.getCamera();

    /// <summary>0..1, the same for the same number: knots, rings and embers stay put without being stored.</summary>
    internal static float Hash(int n)
    {
        unchecked
        {
            uint x = (uint)n * 2654435761u;
            x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; x *= 3266489917u; x ^= x >> 16;
            return (x & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>A light of strength k: half of the fade in the colour, half in the coverage (the shader rounds alpha to 1/255).</summary>
    internal static Color Lit(float r, float g, float b, float k)
    {
        k = Mathf.Sqrt(Mathf.Clamp01(k));
        return new Color(r * k, g * k, b * k, k);
    }

    internal static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

    /// <summary>Colour at x between stops given as { x, r, g, b } rows.</summary>
    internal static Color Ramp(float x, float[,] stops)
    {
        int n = stops.GetLength(0), i = 0;
        while (i < n - 2 && x > stops[i + 1, 0]) i++;
        float t = Mathf.InverseLerp(stops[i, 0], stops[i + 1, 0], x);
        return new Color(Mathf.Lerp(stops[i, 1], stops[i + 1, 1], t), Mathf.Lerp(stops[i, 2], stops[i + 1, 2], t), Mathf.Lerp(stops[i, 3], stops[i + 1, 3], t), 1);
    }

    internal static Texture2D Paint(int w, int h, Func<float, float, Color> at, bool repeat = false)
    {
        var map = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
        map.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        map.anisoLevel = 4;
        var data = new Color[w * h];
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
                data[i + j * w] = at(i / (w - 1f), j / (h - 1f));
        map.SetPixels(data);
        map.Apply(true, true);
        return map;
    }

    internal static Material Make(Texture2D map, float gain, int queue = 3100)
    {
        var shader = Shader.Find("UI/Default");
        var m = new Material(shader ? shader : Shader.Find("Sprites/Default")) { mainTexture = map, renderQueue = queue, hideFlags = HideFlags.HideAndDontSave };
        m.color = new Color(gain, gain, gain, 1 / gain);
        m.SetVector("_TextureSampleAdd", Vector4.zero);
        m.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);     // behind hulls and terrain stays behind
        return m;
    }

    static Material dot, glow, streak, bubble, fire, plain;

    /// <summary>Small round light with a hot centre.</summary>
    internal static Material Dot => dot ? dot : dot = Make(Paint(64, 64, (x, y) =>
    {
        float r = Radius(x, y), core = Mathf.Exp(-r * r * 26);
        return new Color(1, .62f + .38f * core, .3f + .7f * core, Mathf.Clamp01(1 - r) * Mathf.Clamp01(core + .4f * Mathf.Exp(-r * 4)));
    }), 5);

    /// <summary>Wide soft halo.</summary>
    internal static Material Glow => glow ? glow : glow = Make(Paint(128, 128, (x, y) =>
    {
        float r = Radius(x, y), edge = Mathf.Clamp01(1 - r);
        return new Color(1, 1, 1, edge * edge * Mathf.Exp(-r * 2.2f));
    }), 1.8f, 3090);

    /// <summary>The horizontal lens streak on the orbs.</summary>
    internal static Material Streak => streak ? streak : streak = Make(Paint(256, 32, (x, y) =>
    {
        float u = Mathf.Abs(x * 2 - 1), v = Mathf.Abs(y * 2 - 1);
        return new Color(1, .93f, .88f, Mathf.Clamp01(1 - u) * Mathf.Exp(-u * 2.2f) * Mathf.Exp(-v * v * 9 * (1 + 5 * u)));
    }), 5, 3110);

    /// <summary>Thin bright rim, nearly clear inside: the shock sphere around a burst.</summary>
    internal static Material Bubble => bubble ? bubble : bubble = Make(Paint(256, 256, (x, y) =>
    {
        float r = Radius(x, y), rim = Mathf.Exp(-Mathf.Pow((r - .93f) / .022f, 2)) + .4f * Mathf.Exp(-Mathf.Pow((r - .87f) / .07f, 2));
        return new Color(1, 1, 1, r > .99f ? 0 : Mathf.Clamp01(rim + (r < .93f ? .07f : 0)));
    }), 3);

    /// <summary>Boiling fireball: white cells on yellow, dark cracks, broken edge.</summary>
    internal static Material Fire => fire ? fire : fire = Make(Paint(192, 192, (x, y) =>
    {
        float r = Radius(x, y);
        float big = Mathf.PerlinNoise(x * 5 + 3, y * 5 + 7), mid = Mathf.PerlinNoise(x * 11 + 31, y * 11 + 5), fine = Mathf.PerlinNoise(x * 24 + 2, y * 24 + 19);
        float cell = 1 - Mathf.Abs(2 * mid - 1), heat = Mathf.Clamp01(-.12f + .8f * cell * cell + .62f * fine);
        float a = Mathf.Clamp01((.62f + .5f * big + .14f * fine - r) * 5);
        return new Color(.8f + .2f * heat, .24f + .76f * heat, .02f + .8f * heat * heat * heat, a * (.8f + .2f * heat));
    }), 1.45f, 3105);

    /// <summary>Plain white, for the screen flash.</summary>
    internal static Material Plain => plain ? plain : plain = Make(Paint(4, 4, (x, y) => Color.white), 1, 3500);

    static float Radius(float x, float y) { x = x * 2 - 1; y = y * 2 - 1; return Mathf.Sqrt(x * x + y * y); }

    internal static LineRenderer Line(Transform parent, Material material, int points, float metres, LineTextureMode mode = LineTextureMode.Stretch)
    {
        var go = new GameObject("line");
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.textureMode = mode;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = points;
        line.widthMultiplier = metres * M;
        return line;
    }

    /// <summary>A ParticleSystem that only shows what SetParticles gives it (mission time drives it, so it stops with the clock).</summary>
    internal static ParticleSystem Particles(Transform parent, Material material, int most)
    {
        var go = new GameObject("particles");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.maxParticles = most;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = ps.emission;
        emission.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.maxParticleSize = 4;
        ps.Play();
        ps.Pause();
        return ps;
    }
}

/// <summary>Keeps an effect at its place on the globe when the game moves the world's origin (far camera moves).</summary>
internal struct Anchor
{
    GeoPosition place;
    Vector2 tile;

    internal static Anchor At(Vector3 position) => new Anchor { place = new GeoPosition(position), tile = Globals._currentCenterTile };

    /// <summary>True (and the new position) only in the frame after the world was moved.</summary>
    internal bool Moved(out Vector3 position)
    {
        position = default;
        if (tile == Globals._currentCenterTile) return false;
        tile = Globals._currentCenterTile;
        position = place.ToUnity();
        return true;
    }
}

/// <summary>A quad that faces the camera; Size in metres, never smaller on the screen than Angle (radians).</summary>
internal sealed class Billboard : MonoBehaviour
{
    internal Vector2 Size;
    internal float Angle;
    MeshRenderer shown;
    Mesh mesh;
    readonly Color[] tint = new Color[4];

    internal static Billboard Create(Transform parent, Material material, float width, float height, float angle = 0)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        var collider = go.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        go.transform.SetParent(parent, false);
        var b = go.AddComponent<Billboard>();
        b.shown = go.GetComponent<MeshRenderer>();
        b.shown.sharedMaterial = material;
        b.shown.shadowCastingMode = ShadowCastingMode.Off;
        b.mesh = go.GetComponent<MeshFilter>().mesh;
        b.Size = new Vector2(width, height);
        b.Angle = angle;
        b.Tint(Color.white);
        b.Face();
        return b;
    }

    internal void Tint(Color c)
    {
        for (int i = 0; i < 4; i++) tint[i] = c;
        mesh.colors = tint;
        shown.enabled = c.a > .004f;
    }

    void LateUpdate() => Face();

    void Face()
    {
        var eye = Fx.Eye;
        if (!eye) return;
        transform.rotation = eye.transform.rotation;
        float grow = Mathf.Max(1, Angle * Vector3.Distance(eye.transform.position, transform.position) / (Size.y * Fx.M));
        transform.localScale = new Vector3(Size.x, Size.y, 1) * (Fx.M * grow);
    }

    void OnDestroy() { if (mesh) Destroy(mesh); }
}

/// <summary>A mesh rebuilt every frame from flat pieces, in the space of its parent (game units). One is written at a time.</summary>
internal sealed class Sheet
{
    static Vector3[] verts = new Vector3[4096];
    static Vector2[] uvs = new Vector2[4096];
    static Color[] tints = new Color[4096];
    static int[] index = new int[12288];
    static int count, corners;
    readonly Mesh mesh;
    readonly MeshRenderer shown;

    /// <summary>mirrored = false: left out of the sea's reflection, where a wide soft glow only looks like a red smear.</summary>
    internal Sheet(Transform parent, Material material, bool mirrored = true)
    {
        var go = new GameObject("sheet");
        int hidden = mirrored ? -1 : LayerMask.NameToLayer("Exclude From Reflection Camera");
        if (hidden >= 0) go.layer = hidden;
        go.transform.SetParent(parent, false);
        mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        shown = go.AddComponent<MeshRenderer>();
        shown.sharedMaterial = material;
        shown.shadowCastingMode = ShadowCastingMode.Off;
        shown.receiveShadows = false;
    }

    internal bool Shown { get => shown.enabled; set => shown.enabled = value; }
    internal void Free() { if (mesh) UnityEngine.Object.Destroy(mesh); }

    internal bool Built { get; private set; }

    internal static int Count => count;
    internal static void Begin() => count = corners = 0;

    internal static void Vertex(Vector3 at, float u, float v, Color tint)
    {
        if (count == verts.Length)
        {
            Array.Resize(ref verts, count * 2);
            Array.Resize(ref uvs, count * 2);
            Array.Resize(ref tints, count * 2);
        }
        verts[count] = at;
        uvs[count].x = u;
        uvs[count].y = v;
        tints[count++] = tint;
    }

    internal static void Face(int a, int b, int c, int d)
    {
        if (corners + 6 > index.Length) Array.Resize(ref index, index.Length * 2);
        index[corners++] = a; index[corners++] = b; index[corners++] = c;
        index[corners++] = a; index[corners++] = c; index[corners++] = d;
    }

    internal static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect cell, Color tint)
    {
        int n = count;
        Vertex(a, cell.xMin, cell.yMin, tint); Vertex(b, cell.xMax, cell.yMin, tint);
        Vertex(c, cell.xMax, cell.yMax, tint); Vertex(d, cell.xMin, cell.yMax, tint);
        Face(n, n + 1, n + 2, n + 3);
    }

    /// <summary>Puts the pieces on the mesh; they lie along direction between two distances in metres.</summary>
    internal void Finish(Vector3 direction, float from, float to)
    {
        mesh.Clear();
        mesh.SetVertices(verts, 0, count);
        mesh.SetUVs(0, uvs, 0, count);
        mesh.SetColors(tints, 0, count);
        mesh.SetTriangles(index, 0, corners, 0, false);
        Built = true;
        mesh.bounds = new Bounds(direction * ((from + to) * .5f * Fx.M), Vector3.one * ((Mathf.Abs(to - from) + 500) * Fx.M));
    }
}
