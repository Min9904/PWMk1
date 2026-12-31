using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWMk1;

/// <summary>
/// PW-Mk1 effects in Sensor View's own view. Sensor View's camera renders no game layer (it draws its own terrain, models and
/// effects), so the plugin's beams, orbs, flares, wakes, lightning, crater and the game effects it spawns are invisible there.
/// Every effect registers its root here (Track); SensorViewLink's module calls Draw from Sensor View's screen pass (camera
/// matrices still current, before the labels are flushed) and each renderer is drawn by hand at its true world position:
/// lines and particles baked to a mesh, meshes as they are. Sprites/Default materials (all of the plugin's own) are drawn with
/// a UI/Default copy (same blend, but no per-renderer _RendererColor, which is zero in a direct draw); the game's particle
/// materials as they are. Nothing here references Sensor View, so the plugin runs the same without it.
/// </summary>
internal static class SvEffects
{
    internal const string SkyName = "PW Cordium sky";      // the red sky dome and the white flash: 3D-view looks, left out

    sealed class Root { public GameObject Go; public float Until; }

    static readonly List<Root> roots = new();
    static readonly List<Renderer> found = new();
    static readonly HashSet<Renderer> drawn = new();
    static readonly Dictionary<Material, Material> plain = new();
    static readonly List<Vector3> verts = new();
    static Mesh baked;
    static Shader ui;
    static bool uiTried;
    static int sweep;

    /// <summary>Registers an effect root. seconds: for pooled game effects, which are reused elsewhere once they end.</summary>
    internal static GameObject Track(GameObject go, float seconds = -1)
    {
        if (go) roots.Add(new Root { Go = go, Until = seconds > 0 ? Time.unscaledTime + seconds : float.MaxValue });
        return go;
    }

    internal static T Track<T>(T c) where T : Component
    {
        if (c) Track(c.gameObject);
        return c;
    }

    internal static void Forget()
    {
        roots.Clear();
        broken.Clear();
        failed.Clear();
        foreach (var m in plain.Values) if (m) Object.Destroy(m);
        plain.Clear();
    }

    /// <summary>Draws every tracked effect for cam. Returns how many renderers were drawn.</summary>
    internal static int Draw(Camera cam)
    {
        if (!cam || roots.Count == 0) return 0;
        if (++sweep % 600 == 0) Prune();
        drawn.Clear();
        int n = 0;
        float now = Time.unscaledTime;
        GL.PushMatrix();
        try
        {
            for (int i = roots.Count - 1; i >= 0; i--)
            {
                var root = roots[i];
                if (!root.Go || now > root.Until) { roots.RemoveAt(i); continue; }
                if (!root.Go.activeInHierarchy) continue;
                root.Go.GetComponentsInChildren(false, found);
                foreach (var r in found)
                    if (r && drawn.Add(r) && One(r, cam)) n++;
            }
        }
        finally { GL.PopMatrix(); }
        return n;
    }

    static bool One(Renderer r, Camera cam)
    {
        if (!r.enabled || r.name == SkyName) return false;
        if ((cam.cullingMask & (1 << r.gameObject.layer)) != 0) return false;   // the camera draws it itself (hybrid view)
        Material src = r.sharedMaterial;
        if (!src || broken.Contains(r.GetInstanceID())) return false;
        Mesh mesh;
        Matrix4x4 at = Matrix4x4.identity;
        switch (r)
        {
            case ParticleSystemRenderer p:
                var ps = p.GetComponent<ParticleSystem>();
                if (!ps || ps.particleCount == 0) return false;
                // a layer that shows nothing (the root of the nuclear cloud): Unity makes room for its corners, never fills them in, and reports an "abnormal mesh" every frame (0.46.1)
                if (p.renderMode == ParticleSystemRenderMode.None || p.renderMode == ParticleSystemRenderMode.Mesh && !p.mesh) return false;
                mesh = Baked();
                p.BakeMesh(mesh, cam, ParticleSystemBakeMeshOptions.BakeRotationAndScale | ParticleSystemBakeMeshOptions.BakePosition);
                break;
            case LineRenderer l:
                if (l.positionCount < 2) return false;
                mesh = Baked();
                l.BakeMesh(mesh, cam, true);
                at = LineMatrix(l.transform, l.useWorldSpace ? l.GetPosition(0) : l.transform.TransformPoint(l.GetPosition(0)), mesh);
                break;
            case TrailRenderer trail:
                if (trail.positionCount < 2) return false;
                mesh = Baked();
                trail.BakeMesh(mesh, cam, true);
                at = LineMatrix(trail.transform, trail.GetPosition(0), mesh);
                break;
            case MeshRenderer m:
                var f = m.GetComponent<MeshFilter>();
                mesh = f ? f.sharedMesh : null;
                at = m.localToWorldMatrix;
                break;
            default:
                return false;
        }
        if (!mesh) return false;
        if (mesh.vertexCount == 0) { if (mesh == baked) Failed(r); return false; }
        Material mat = r is ParticleSystemRenderer && !IsSprite(src) ? src : Plain(src);
        if (!mat || !mat.SetPass(0)) return false;
        Graphics.DrawMeshNow(mesh, at);
        return true;
    }

    static readonly HashSet<int> broken = new();
    static readonly Dictionary<int, int> failed = new();
    /// <summary>
    /// Something to draw, and yet no corners: that is how a shape Unity could not bake comes back (it logs an "abnormal mesh" error and empties the mesh, so its size says nothing). The game
    /// collects those errors and shows them on its next loading screen. After three such frames the renderer is left out; the log says which one it was.
    /// </summary>
    static void Failed(Renderer r)
    {
        int id = r.GetInstanceID();
        failed.TryGetValue(id, out int times);
        failed[id] = ++times;
        if (times < 3) return;
        broken.Add(id);
        string name = r.name;
        for (var t = r.transform.parent; t; t = t.parent) name = t.name + "/" + name;
        Entry.Log?.LogWarning($"Sensor View: broken shape left out: {r.GetType().Name} {name}{(r is ParticleSystemRenderer p ? $", {p.renderMode}, {p.GetComponent<ParticleSystem>().particleCount} particles" : "")}");
    }

    static Mesh Baked()
    {
        if (!baked) baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        return baked;
    }

    /// <summary>
    /// Where a baked line's vertices live (world, transform-relative, or local) is checked against the line's first point rather
    /// than assumed: of the three placements, the one that puts a baked vertex nearest that point is used.
    /// </summary>
    static Matrix4x4 LineMatrix(Transform t, Vector3 want, Mesh mesh)
    {
        mesh.GetVertices(verts);
        if (verts.Count == 0) return Matrix4x4.identity;
        Matrix4x4 best = Matrix4x4.identity, local = t.localToWorldMatrix, shift = Matrix4x4.Translate(t.position);
        float bestD = Near(best, want), d;
        if ((d = Near(shift, want)) < bestD) { bestD = d; best = shift; }
        if (Near(local, want) < bestD) best = local;
        return best;
    }

    static float Near(Matrix4x4 m, Vector3 want)
    {
        float best = float.MaxValue;
        for (int i = 0; i < verts.Count && i < 4; i++)
            best = Mathf.Min(best, (m.MultiplyPoint3x4(verts[i]) - want).sqrMagnitude);
        return best;
    }

    static bool IsSprite(Material m) => m.shader && m.shader.name == "Sprites/Default";

    static readonly int MainTex = Shader.PropertyToID("_MainTex");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int TintId = Shader.PropertyToID("_TintColor");

    /// <summary>A UI/Default copy of src with its texture and colour, refreshed each draw (the plugin animates its materials).</summary>
    static Material Plain(Material src)
    {
        if (!plain.TryGetValue(src, out var m) || !m)
        {
            if (!ui)
            {
                if (uiTried) return null;
                uiTried = true;
                ui = Shader.Find("UI/Default");
                if (!ui) { Entry.Log?.LogWarning("Shader UI/Default not found: PW-Mk1 effects stay hidden in Sensor View."); return null; }
            }
            m = new Material(ui) { hideFlags = HideFlags.HideAndDontSave };
            m.SetVector("_TextureSampleAdd", Vector4.zero);
            m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);   // as Sensor View's own fills: no depth test
            plain[src] = m;
        }
        if (src.HasProperty(MainTex))
        {
            m.mainTexture = src.mainTexture;
            m.mainTextureScale = src.mainTextureScale;
            m.mainTextureOffset = src.mainTextureOffset;
        }
        else m.mainTexture = null;
        m.color = src.HasProperty(ColorId) ? src.GetColor(ColorId) : src.HasProperty(TintId) ? src.GetColor(TintId) * 2f : Color.white;
        return m;
    }

    /// <summary>Copies made for materials the plugin has since destroyed (orb clusters destroy theirs).</summary>
    static void Prune()
    {
        List<Material> gone = null;
        foreach (var pair in plain)
            if (!pair.Key) (gone ??= new List<Material>()).Add(pair.Key);
        if (gone == null) return;
        foreach (var k in gone)
        {
            if (plain[k]) Object.Destroy(plain[k]);
            plain.Remove(k);
        }
    }
}
