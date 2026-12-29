using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The lightning of the red world (source2.mp4 14:41 - 15:24).
/// Up to nine discharges at a time leave the mission's clouds, of five kinds and no two alike: thin threads, forked trunks, rare
/// giants, long crawlers from cloud to cloud and glows inside a cloud without a bolt; colour, width, jags, forks and time vary.
/// Each comes up at once, dies down slowly with one soft second stroke and lights up its own cloud. The world around stays as it is
///: sky, sea and hulls no longer pulse with the bolts, LightLevel only warms them a little.
/// A bolt stays where it is in the world for its whole life.
/// </summary>
internal sealed class Lightning : MonoBehaviour
{
    const float M = BossWeapons.M;
    const int Bolts = 9, Forks = 5, Trunk = 38, Twig = 12;

    enum Kind { Glow, Thread, Trunk, Giant, Crawler }

    sealed class Bolt
    {
        public readonly LineRenderer[] Core = new LineRenderer[Forks + 1], Corona = new LineRenderer[Forks + 1];
        public Billboard Cloud, Belly, Foot;
        public double Start = -100;
        public float Life, Far, Phase, Level;
        public Vector3 Way;
        public Kind Type;
        public int Arms;
        public Color Hot, Halo;
        public bool Again;
        public readonly float[] Strength = new float[Forks + 1];
    }

    readonly Bolt[] bolts = new Bolt[Bolts];
    readonly System.Random random = new System.Random(9217);
    readonly Vector3[] trunk = new Vector3[Trunk], twig = new Vector3[Twig];
    readonly System.Collections.Generic.List<Vector3> clouds = new();
    double next, looked = -1000;

    /// <summary>0..1: how bright the world is lit by lightning just now.</summary>
    internal float LightLevel { get; private set; }

    internal static Lightning Create(Transform parent)
    {
        var obj = SvEffects.Track(new GameObject("Cordium lightning"));
        obj.transform.SetParent(parent, false);
        var storm = obj.AddComponent<Lightning>();
        for (int i = 0; i < Bolts; i++)
        {
            var b = storm.bolts[i] = new Bolt();
            // the light in the cloud, a wide one and a hot flat one, and the light on the sea where it strikes
            b.Cloud = Billboard.Create(obj.transform, Fx.Glow, 1, 1);
            b.Belly = Billboard.Create(obj.transform, Fx.Glow, 1, 1);
            b.Foot = Billboard.Create(obj.transform, CordiumBlast.Dawn, 1, 1);
            for (int j = 0; j <= Forks; j++)
            {
                b.Corona[j] = storm.Line();
                b.Core[j] = storm.Line();
            }
            storm.Show(b, 0);
        }
        return storm;
    }

    LineRenderer Line()
    {
        var line = Fx.Line(transform, Arc, 2, 1);
        line.useWorldSpace = true;
        line.numCornerVertices = 1;
        return line;
    }

    float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

    void Trace(LineRenderer corona, LineRenderer core, Vector3[] path, Vector3 from, Vector3 to, float width, float end, float jag)
    {
        Vector3 off = Vector3.zero;
        float step = Vector3.Distance(from, to) / path.Length;
        for (int i = 0; i < path.Length; i++)
        {
            float u = i / (path.Length - 1f);
            float kink = Range(0, 1) < .12f ? 2.4f : 1;                  // now and then a sharp corner
            off = off * .8f + new Vector3(Range(-1, 1), Range(-.35f, .35f), Range(-1, 1)) * (step * jag * kink);
            path[i] = Vector3.Lerp(from, to, u) + off * Mathf.Clamp01(Mathf.Min(u, 1 - u) * 7);
        }
        corona.positionCount = core.positionCount = path.Length;
        corona.SetPositions(path);
        core.SetPositions(path);
        corona.startWidth = width * 15; corona.endWidth = width * 15 * end;
        core.startWidth = width * 4.2f; core.endWidth = width * 4.2f * end;
    }

    /// <summary>One of the mission's clouds within 20 km, mostly ahead of the camera; false = no cloud there.</summary>
    bool Cloud(Vector3 eye, Vector3 forward, double now, out Vector3 at)
    {
        if (now - looked > 12 || now < looked)
        {
            looked = now;
            clouds.Clear();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial && r.sharedMaterial.shader.name == "Environment/ExperimentalCloud") clouds.Add(r.bounds.center);
        }
        bool ahead = Range(0, 1) < .8f;
        at = default;
        for (int i = 0; i < 60 && clouds.Count > 0; i++)
        {
            at = clouds[random.Next(clouds.Count)];
            var to = new Vector3(at.x - eye.x, 0, at.z - eye.z);
            float far = to.magnitude / M;
            if (far < 2500 || far > 20000 || Range(3000, 22000) < far || ahead && Vector3.Angle(forward, to) > 48) continue;
            at += new Vector3(Range(-1, 1), 0, Range(-1, 1)) * (700 * M);
            return true;
        }
        return false;
    }

    void Strike(Bolt b, Camera camera, double now)
    {
        var eye = camera.transform.position;
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        if (forward == Vector3.zero) forward = Vector3.forward;
        var bearing = Quaternion.AngleAxis(Range(0, 1) < .8f ? Range(-46, 46) : Range(-180, 180), Vector3.up) * forward;
        float near = Range(0, 1), distance = Mathf.Lerp(2800, 16000, near * near) * M;                 // most of them near enough to be big
        // out of the mission's own cloud layer; without clouds from where they would be
        var layer = Singleton<CloudsManager>.Instance;
        float low = layer ? layer.getCloudsMinHeight() : 0, high = layer ? layer.getCloudsMaxHeight() : 0;
        if (!(low > 300 * M) || low > 9000 * M) low = 1900 * M;
        if (!(high > low + 200 * M) || high > 12000 * M) high = low + 1500 * M;
        var side = Vector3.Cross(Vector3.up, bearing);
        var top = eye + bearing * distance;
        top.y = Mathf.Lerp(low, high, Range(.05f, .6f));
        if (Cloud(eye, forward, now, out var cloud))
        {
            top = cloud;
            bearing = Vector3.ProjectOnPlane(top - eye, Vector3.up);
            distance = bearing.magnitude;
            bearing /= distance;
            side = Vector3.Cross(Vector3.up, bearing);
            near = Mathf.Clamp01(distance / (16000 * M));
        }
        float die = Range(0, 1);
        b.Type = die < .17f ? Kind.Glow : die < .43f ? Kind.Thread : die < .75f ? Kind.Trunk : die < .83f ? Kind.Giant : Kind.Crawler;
        bool down = b.Type != Kind.Crawler;
        var end = top + side * (Range(-.35f, .35f) * top.y) + bearing * (Range(-.2f, .2f) * top.y);
        end.y = 0;
        if (!down)
        {
            end = top + side * (Range(2500, 9500) * (Range(0, 1) < .5f ? -1 : 1) * M);
            end.y = Mathf.Lerp(low, high, Range(0, .7f));
        }
        float width = Mathf.Max(5 * M, distance * .0012f) * b.Type switch
        {
            Kind.Thread => Range(.3f, .6f), Kind.Giant => Range(1.7f, 2.5f), Kind.Crawler => Range(.45f, 1.1f), _ => Range(.7f, 1.35f)
        };
        float jag = Range(.55f, 1.35f);
        b.Arms = b.Type switch { Kind.Glow => -1, Kind.Thread => random.Next(0, 3), Kind.Giant => Forks, Kind.Crawler => random.Next(3, Forks + 1), _ => random.Next(1, Forks + 1) };
        // from deep orange over yellow to nearly white
        float heat = Mathf.Clamp01(Range(0, 1) + (b.Type == Kind.Giant ? .45f : b.Type == Kind.Crawler ? -.25f : 0));
        b.Hot = Fx.Ramp(heat, new[,] { { 0, 1, .56f, .16f }, { .4f, 1, .82f, .32f }, { .75f, 1, .94f, .55f }, { 1, 1, .99f, .88f } });
        b.Halo = Color.Lerp(new Color(1, .1f, .015f), new Color(1, .36f, .06f), Range(0, 1));
        float reach = Vector3.Distance(top, end);
        if (b.Arms >= 0) Trace(b.Corona[0], b.Core[0], trunk, top, end, width, down ? Range(.5f, 1) : .25f, jag);
        b.Strength[0] = 1;
        for (int i = 1; i <= b.Arms; i++)
        {
            int k = random.Next(2, Trunk - 8);
            var way = (side * (Range(.25f, 1.3f) * (Range(0, 1) < .5f ? 1 : -1)) + bearing * Range(-.5f, .5f) + Vector3.down * (down ? 1 : Range(.05f, 1.1f))).normalized;
            float length = Range(.1f, .3f) + (Range(0, 1) < .3f ? .28f : 0);              // a few much longer than the rest
            Trace(b.Corona[i], b.Core[i], twig, trunk[k], trunk[k] + way * (reach * length), width * Range(.3f, .7f), .05f, jag * 1.2f);
            b.Strength[i] = Range(.35f, .95f);
        }
        b.Start = now;
        b.Life = b.Type switch
        {
            Kind.Glow => Range(.9f, 2.6f), Kind.Thread => Range(.45f, 1.2f), Kind.Giant => Range(2, 3.1f), Kind.Crawler => Range(1.3f, 2.8f), _ => Range(.9f, 2.1f)
        };
        b.Again = Range(0, 1) < .55f;
        b.Phase = Range(.18f, .6f);                                  // when the second stroke comes
        b.Far = distance / M;
        b.Way = (top - eye).normalized;
        float wide = Mathf.Lerp(4200, 9000, near) * (b.Type == Kind.Giant ? 1.35f : b.Type == Kind.Thread ? .6f : Range(.75f, 1.2f));
        b.Cloud.transform.position = top;
        b.Cloud.Size = Vector2.one * Mathf.Min(wide * Range(1, 1.5f), top.y / M * 2);       // never down to the sea, which would cut a line into it
        if (b.Type == Kind.Glow) b.Cloud.Size = new Vector2(b.Cloud.Size.x * Range(1.2f, 1.9f), b.Cloud.Size.y * Range(.22f, .4f));
        b.Belly.transform.position = top + Vector3.down * (150 * M);
        b.Belly.Size = new Vector2(wide * Range(.4f, 1), wide * Range(.09f, .24f));
        b.Foot.transform.position = end;
        b.Foot.Size = new Vector2(wide * .5f, wide * .3f);
    }

    void Show(Bolt b, float level)
    {
        b.Level = level;
        bool on = level > .01f;
        for (int j = 0; j <= Forks; j++)
        {
            bool arm = on && j <= b.Arms;
            b.Core[j].enabled = b.Corona[j].enabled = arm;
            if (!arm) continue;
            float k = b.Strength[j] * level;
            b.Corona[j].startColor = b.Corona[j].endColor = Fx.Lit(b.Halo.r, b.Halo.g, b.Halo.b, .5f * k);
            b.Core[j].startColor = b.Core[j].endColor = Fx.Lit(b.Hot.r, b.Hot.g, b.Hot.b, Mathf.Min(1, k * 1.6f));
        }
        bool inside = b.Type == Kind.Glow;                          // flat and dull: a round bright one looks like a sun
        b.Cloud.Tint(Fx.Lit(b.Halo.r, b.Halo.g, b.Halo.b, .5f * level));
        b.Belly.Tint(inside ? Fx.Lit(1, .3f, .05f, .5f * level) : Fx.Lit(1, .4f + .3f * b.Hot.g, .1f + .2f * b.Hot.b, .85f * level));
        b.Foot.Tint(b.Type == Kind.Glow || b.Type == Kind.Crawler ? Color.clear : Fx.Lit(1, .4f, .1f, .6f * level));
    }

    /// <summary>How much the sky glows in a direction: a red halo around every bolt.</summary>
    internal float Glow(Vector3 way)
    {
        float sum = 0;
        foreach (var b in bolts)
        {
            if (b.Level <= .01f) continue;
            float k = Mathf.Clamp01((Vector3.Dot(way, b.Way) - .93f) / .07f);
            sum += b.Level * k * k;
        }
        return Mathf.Min(1, sum);
    }

    internal void Tick(Camera camera, double now)
    {
        if (now < next - 30) next = now;                            // the clock went back: a loaded game
        if (now >= next)
        {
            Bolt free = null;
            foreach (var b in bolts) if (now - b.Start > b.Life || now < b.Start) { free = b; break; }
            if (free != null) Strike(free, camera, now);
                        float pause = Range(0, 1);                              // no beat to it: mostly one after the other, sometimes several at once, sometimes a lull
            next = now + (pause < .2f ? .02f : pause < .85f ? Range(.12f, .6f) : Range(.8f, 1.9f));
        }
        float light = 0;
        foreach (var b in bolts)
        {
            float u = (float)(now - b.Start) / b.Life, level = 0;
            if (u >= 0 && u < 1)
            {
                level = Mathf.Max(Mathf.Exp(-u * 2), b.Again && u > b.Phase ? .8f * Mathf.Exp(-(u - b.Phase) * 3) : 0) * Fx.Smooth(1, .55f, u) * Mathf.Clamp01(u * 25);
            }
            if (level > 0 || b.Level > 0) Show(b, level);
            light += level * Mathf.Clamp01(1.15f - b.Far / 24000);
        }
        light = Mathf.Min(1, light * .5f);
        LightLevel = Mathf.MoveTowards(LightLevel, light, Time.unscaledDeltaTime * .5f);      // slowly, so that it never flickers
    }

    static Material arc;
    /// <summary>Light across the line: hot in the middle, soft to the edge.</summary>
    static Material Arc => arc ? arc : arc = Fx.Make(Fx.Paint(8, 64, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1);
        return new Color(1, 1, 1, Mathf.Clamp01(1 - v) * (.35f * Mathf.Exp(-v * 3) + .65f * Mathf.Exp(-v * v * 14)));
    }), 5, 3116);
}
