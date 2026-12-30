using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The look of one railgun shot, measured in the Project Wingman footage (5:23, 6:23, 7:44, 13:52, 17:16, 17:35).
/// Everything depends on the time since the tip passed a point (its age):
///   0 - 0.15 s   violet-white, thin and ragged
///   0.15 - 0.8 s two white-hot jagged strands with a pink, then orange-red bloom; violet rings open around the shaft
///   0.8 - 2 s    the strands calm down onto a straight gold line, loose hooks of lightning stay on it a little longer
///   later        straight gold line while the beam is still dangerous, then a thin orange smoke line that drifts and fades
/// Sizes are tied to the ring: ring 180 m wide, one every 480 m, strands wander up to 50 m, bloom about 120 m.
/// A shot thins out towards the muzzle so that it does not swallow the aircraft.
/// </summary>
internal sealed class RailShot : MonoBehaviour
{
    const float M = Fx.M;
    internal const float Hazard = 5;                    // the corridor stays deadly this long after the end (Pulse)
    const float SmokeLife = 4.5f;
    const float StrandAge = 2, GlowAge = 2.6f;
    const int GoldPoints = 40, SmokePoints = 150;
    const float Knot = 18;                              // metres between two kinks of the lightning, less near the muzzle
    const float RingRadius = 90, RingEvery = 480, RingLife = 1.1f;
    const float EmberEvery = 70;
    const float Taper = 1100;                           // full size this far from the muzzle

    static int alive, serial;
    readonly int turn = serial++;

    Vector3 direction, side, up;
    double launched, ended = -1;
    float size = 1, speed = Pulse.Speed, length = Pulse.Reach;      // size: everything below is worked out at 1 and shown that much bigger; speed and length in those small metres
    int seed;
    Anchor anchor;
    LineRenderer gold, smoke;
    readonly AnimationCurve fullWidth = Curve();
    Billboard tip;
    Sheet bloom, lightning, trim;
    static readonly Vector3[] points = new Vector3[SmokePoints];

    static AnimationCurve Curve() => new AnimationCurve(new Keyframe(0, 1), new Keyframe(.3f, 1), new Keyframe(.6f, 1), new Keyframe(1, 1));

    internal static RailShot Create(Vector3 origin, Vector3 direction, float size = 1, float speed = Pulse.Speed, float reach = Pulse.Reach)
    {
        var go = SvEffects.Track(new GameObject("PW rail shot"));
        go.transform.position = origin;
        var s = go.AddComponent<RailShot>();
        s.anchor = Anchor.At(origin);
        s.size = size;
        s.speed = speed / size;
        s.length = reach / size;
        go.transform.localScale = Vector3.one * size;
        s.direction = direction.normalized;
        s.side = Vector3.Cross(s.direction, Mathf.Abs(s.direction.y) > .9f ? Vector3.right : Vector3.up).normalized;
        s.seed = go.GetInstanceID() & 0xFFFF;
        float turn = Fx.Hash(s.seed) * 360;
        s.side = Quaternion.AngleAxis(turn, s.direction) * s.side;
        s.up = Vector3.Cross(s.direction, s.side);
        s.launched = Fx.Now;
        s.Build();
        s.LateUpdate();
        return s;
    }

    /// <summary>Where the shot starts now (follows the game's world shifts).</summary>
    internal Vector3 Origin => transform.position;

    /// <summary>The shot hit or burst this many metres out.</summary>
    internal void End(float metres)
    {
        if (ended >= 0) return;
        ended = Fx.Now;
        length = Mathf.Max(1, metres / size);
    }

    void OnEnable() => alive++;
    void OnDisable() => alive--;
    void OnDestroy() { bloom?.Free(); lightning?.Free(); trim?.Free(); }

    void Build()
    {
        bloom = new Sheet(transform, GlowLight, false);
        gold = Fx.Line(transform, GoldLight, GoldPoints, 17);
        lightning = new Sheet(transform, StrandLight);
        tip = Billboard.Create(transform, Fx.Dot, 70, 70, .0042f);
        tip.Tint(Fx.Lit(.72f, .6f, 1, .75f));
        trim = new Sheet(transform, TrimLight);
    }

    static float Thin(float metres) => Mathf.Lerp(.07f, 1, Mathf.Pow(Mathf.Clamp01(metres / Taper), .8f));

    void LateUpdate()
    {
        double now = Fx.Now;
        float after = ended < 0 ? 0 : (float)(now - ended);
        if (now < launched || after > Hazard + SmokeLife) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;
        var eye = Fx.Eye;
        if (!eye) return;

        float head = (float)(now - launched) * speed;                       // where the tip is, or would be by now
        float drawn = Mathf.Min(head, length);
        Vector3 view = (eye.transform.position - transform.position) / size;         // camera, from the muzzle
        float near = (view - direction * Mathf.Clamp(Vector3.Dot(view, direction), 0, drawn * M)).magnitude / M;

        bool flying = ended < 0;
        if (tip && !flying) { Destroy(tip.gameObject); tip = null; }
        if (tip) tip.transform.localPosition = direction * (drawn * M);


        // the straight gold line: whole length, until the corridor is safe again
        float cooled = 1 - Fx.Smooth(Hazard - .6f, Hazard + .3f, after);
        gold.enabled = cooled > 0;
        if (cooled > 0)
        {
            for (int i = 0; i < GoldPoints; i++)
            {
                float t = i / (GoldPoints - 1f);
                points[i] = direction * (t * t * drawn * M);                // denser at the muzzle, where the camera usually is
            }
            gold.SetPositions(points);
            Width(fullWidth, 0, drawn, gold, 17, near, .0011f);
            gold.startColor = gold.endColor = Fx.Lit(1, 1, 1, cooled);
        }

        // in an orb volley every beam is rebuilt in every second frame only
        bool rest = alive > 10 && ((Time.frameCount + turn) & 1) == 0 && bloom.Built;
        if (!rest)
        {
            Bloom(head, view, near, cooled);
            Lightning(head, view, near);
            Trim(head, view, near);
        }
        if (after > Hazard - .6f) Smoke(after - Hazard + .6f, near);
    }

    /// <summary>
    /// Muzzle taper as a width curve for a line whose first point is at metre a and last at metre b (b may lie before the muzzle);
    /// never thinner on the screen than angle.
    /// </summary>
    void Width(AnimationCurve curve, float a, float b, LineRenderer line, float metres, float near, float angle)
    {
        float span = Mathf.Abs(b - a) < 1 ? 1 : b - a, t1 = -a / span, t2 = (Taper - a) / span;
        if (t1 > t2) (t1, t2) = (t2, t1);
        t1 = Mathf.Clamp(t1, .002f, .99f);
        t2 = Mathf.Clamp(t2, t1 + .004f, .998f);
        Key(0, 0); Key(3, 1); Key(1, t1); Key(2, t2);
        line.widthCurve = curve;
        line.widthMultiplier = Mathf.Max(metres, near * angle) * M * size;
        void Key(int i, float t) => curve.MoveKey(i, new Keyframe(t, Thin(a + span * t), 0, 0));
    }

    // ---- red bloom around the shaft; keeps glowing faintly around the gold line ----

    static readonly List<float> rows = new();
    static readonly float[] taperRows = { 0, 25, 60, 110, 180, 270, 390, 540, 750, Taper };

    void Bloom(float head, Vector3 view, float near, float cooled)
    {
        bloom.Shown = cooled > 0;
        if (!bloom.Shown) return;
        float drawn = Mathf.Min(head, length);
        rows.Clear();
        foreach (float at in taperRows) if (at < drawn) rows.Add(at);
        for (int i = 0; i <= 40; i++)
        {
            float t = i / 40f, at = head - GlowAge * speed * t * Mathf.Sqrt(t);
            if (at > 0 && at < drawn) rows.Add(at);
        }
        rows.Add(drawn);
        rows.Sort();
        // seen from anywhere the strip of a straight line faces the camera the same way along its whole length
        Vector3 wide = Vector3.Cross(direction, view).normalized * (Mathf.Max(420, near * .008f) * .5f);
        Color full = Fx.Lit(1, 1, 1, cooled);
        Sheet.Begin();
        for (int i = 0; i < rows.Count; i++)
        {
            float at = rows[i], u = Mathf.Clamp((head - at) / (speed * GlowAge), .004f, .996f);
            Vector3 c = direction * at, w = wide * Thin(at);
            Color tint = i == 0 || i == rows.Count - 1 ? Color.clear : full;     // no hard cut at the muzzle and the tip
            int n = Sheet.Count;
            Sheet.Vertex((c - w) * M, u, 0, tint);
            Sheet.Vertex(c * M, u, .5f, tint);              // a row of its own on the axis keeps the light centred where the width changes
            Sheet.Vertex((c + w) * M, u, 1, tint);
            if (i == 0) continue;
            Sheet.Face(n - 3, n - 2, n + 1, n);
            Sheet.Face(n - 2, n - 1, n + 2, n + 1);
        }
        bloom.Finish(direction, 0, drawn);
    }

    // ---- lightning ----

    static readonly float[] strandWidth = { 19, 14, 8 };
    static float[] knots, knotThin, swings;

    /// <summary>Metre of every kink: their distance shrinks with the shot's thickness, so it is just as ragged beside the aircraft.</summary>
    static float[] Knots
    {
        get
        {
            if (knots != null) return knots;
            var all = new List<float>();
            for (float at = 0; at < Pulse.Reach + 200; at += Knot * Mathf.Max(.16f, Thin(at))) all.Add(at);
            knotThin = all.ConvertAll(Thin).ToArray();
            swings = new float[257];
            for (int i = 0; i < swings.Length; i++) swings[i] = Swing(i * StrandAge / 256);
            return knots = all.ToArray();
        }
    }

    /// <summary>A very fast slug has its lightning on a much longer piece at a time: fewer kinks there (1 for everything up to 44 nm).</summary>
    int Coarse => Mathf.Clamp(Mathf.RoundToInt(speed / 2000), 1, 8);

    static int KnotBefore(float metres)
    {
        int i = System.Array.BinarySearch(Knots, metres);
        return i >= 0 ? i : Mathf.Max(0, ~i - 1);
    }

    /// <summary>Off the axis in metres, before the muzzle taper.</summary>
    Vector3 Bend(int knot, int strand, float age)
    {
        var off = wander[strand][(knot + seed) & 2047];
        float swing = swings[Mathf.Clamp((int)(age * (256 / StrandAge)), 0, 256)], a = off.x * swing, b = off.y * swing;
        return new Vector3(side.x * a + up.x * b, side.y * a + up.y * b, side.z * a + up.z * b);
    }

    void Lightning(float head, Vector3 view, float near)
    {
        lightning.Shown = head - length < StrandAge * speed;
        if (!lightning.Shown) return;
        float drawn = Mathf.Min(head, length), tail = Mathf.Max(0, head - StrandAge * speed);
        int first = KnotBefore(tail), last = KnotBefore(drawn), skip = (alive > 10 ? near > 7000 ? 4 : 2 : 1) * Coarse, lines = alive > 10 ? 2 : 3, end = Knots.Length;
        Vector3 eye = view / M;
        Sheet.Begin();
        for (int k = 0; k < lines; k++)
        {
            float half = Mathf.Max(strandWidth[k], near * .00008f * strandWidth[k]) * .5f;
            Vector3 before = default;
            for (int i = first - first % skip; i <= last + skip; i += skip)
            {
                bool open = i < end && knots[i] < drawn;
                float at = open ? knots[i] : drawn, age = (head - at) / speed, thin = open ? knotThin[i] : Thin(drawn);
                Vector3 bend = Bend(i, k, age);
                var p = new Vector3(direction.x * at + bend.x * thin, direction.y * at + bend.y * thin, direction.z * at + bend.z * thin);
                Vector3 run = i == first - first % skip ? direction : p - before;
                Vector3 w = Vector3.Cross(run, eye - p);
                w *= Mathf.Max(half * thin, near * .0009f) / Mathf.Max(.0001f, w.magnitude);
                float u = Mathf.Clamp(age / StrandAge, .003f, .997f);
                int n = Sheet.Count;
                Sheet.Vertex((p - w) * M, u, 0, Color.white);
                Sheet.Vertex((p + w) * M, u, 1, Color.white);
                if (n > 0 && i > first) Sheet.Face(n - 2, n - 1, n + 1, n);
                before = p;
                if (at >= drawn) break;
            }
        }
        lightning.Finish(direction, tail, drawn);
    }

    static readonly Vector2[][] wander = { Jagged(11, 1), Jagged(97, 1), Jagged(53, 1.45f) };

    static Vector2[] Jagged(int salt, float wild)
    {
        var path = new Vector2[2048];
        for (int octave = 0; octave < 3; octave++)
        {
            int step = octave == 0 ? 11 : octave == 1 ? 4 : 1;
            float size = octave == 0 ? 19 : (octave == 1 ? 15 : 9) * wild;
            for (int i = 0; i < path.Length; i++)
            {
                int a = i / step, b = (a + 1) * step >= path.Length ? 0 : a + 1;
                path[i] += Vector2.Lerp(Kink(a, salt + octave * 7), Kink(b, salt + octave * 7), i % step / (float)step) * size;
            }
        }
        return path;
    }

    static Vector2 Kink(int n, int salt) => new Vector2(Fx.Hash(n * 31 + salt * 7919) * 2 - 1, Fx.Hash(n * 37 + salt * 104729) * 2 - 1);

    /// <summary>How much of the wander shows at an age: opens behind the tip, then settles onto the straight line.</summary>
    static float Swing(float age) => (.16f + .84f * Fx.Smooth(0, .22f, age)) * (1 + .2f * age) * (1 - .97f * Fx.Smooth(.75f, 1.9f, age));

    void Smoke(float age, float near)
    {
        if (!smoke)
        {
            smoke = Fx.Line(transform, SmokeLine, SmokePoints, 14, LineTextureMode.Stretch);
            for (int i = 0; i < SmokePoints; i++)
            {
                float at = length * i / (SmokePoints - 1), p = at * .0021f + seed;
                float sway = 13 * Thin(at);
                points[i] = (direction * at + side * (sway * (Mathf.Sin(p) + .5f * Mathf.Sin(p * 2.7f))) + up * (sway * Mathf.Cos(p * 1.6f))) * M;
            }
            smoke.SetPositions(points);
        }
        float life = age / (SmokeLife + .6f);
        Width(fullWidth, 0, length, smoke, 11 + 26 * life, near, .0009f);
        float a = Fx.Smooth(0, .12f, life) * (1 - Fx.Smooth(.35f, 1, life));
        smoke.startColor = smoke.endColor = new Color(1, 1 - .25f * life, 1 - .4f * life, .75f * a);
    }

    // ---- rings, hooks of lightning and embers ----

    void Trim(float head, Vector3 view, float near)
    {
        const float oldest = 2.6f;
        trim.Shown = head - length < oldest * speed;
        if (!trim.Shown) return;
        Sheet.Begin();

        for (int j = Mathf.FloorToInt(head / RingEvery); j >= 0; j--)
        {
            float at = (j + .35f * Fx.Hash(seed + j)) * RingEvery + 150, age = (head - at) / speed;
            if (age > RingLife) break;
            if (age < 0 || at > length) continue;
            float r = RingRadius * (.18f + .82f * (1 - Mathf.Exp(-3.1f * age))) * Thin(at) * M;
            float k = Mathf.Clamp01(age * 14) * (1 - Fx.Smooth(.35f, RingLife, age));
            var tilt = Quaternion.AngleAxis(9 * (Fx.Hash(seed - j) - .5f), side);
            Vector3 c = direction * (at * M), x = tilt * side * r, y = tilt * up * r;
            Sheet.Quad(c - x - y, c + x - y, c + x + y, c - x + y, RingCell, Fx.Lit(.78f + .2f * age, .5f, 1 - .25f * age, k));
        }

        if (near < 24000)
        {
            float lod = alive > 10 ? .35f : 1;
            int step = (alive > 10 ? 10 : 4) * Coarse;
            for (int j = KnotBefore(Mathf.Min(head, length)) / step * step; j >= 0; j -= step)
            {
                float at = Knots[j], age = (head - at) / speed;
                if (age > 2.4f) break;
                int h = seed * 3 + j * 17;
                float life = .9f + 1.5f * Fx.Hash(h);
                if (age < life && Fx.Hash(h + 1) < .6f) Hook(h, j, at, age, life, view);
            }
            for (int j = Mathf.FloorToInt(head / EmberEvery); j >= 0; j -= Coarse)
            {
                float at = j * EmberEvery, age = (head - at) / speed;
                if (age > oldest) break;
                int h = seed * 5 + j * 29;
                float life = 1.1f + 1.5f * Fx.Hash(h);
                if (at > length || age > life || Fx.Hash(h + 1) > lod) continue;
                float turn = Fx.Hash(h + 2) * 6.283f, out_ = (12 + (30 + 55 * Fx.Hash(h + 3)) * Mathf.Sqrt(age)) * Thin(at);
                Vector3 p = (direction * (at + 30 * age) + side * (Mathf.Cos(turn) * out_) + up * (Mathf.Sin(turn) * out_)) * M;
                Vector3 to = view - p;
                float s = Mathf.Max((6 + 8 * Fx.Hash(h + 4)) * Mathf.Lerp(.25f, 1, Thin(at)) * M, to.magnitude * .0017f);
                Vector3 x = Vector3.Cross(to, Vector3.up).normalized * s, y = Vector3.Cross(x, to).normalized * s;
                Sheet.Quad(p - x - y, p + x - y, p + x + y, p - x + y, DotCell, Fx.Lit(1, .68f, .2f, 1 - age / life));
            }
        }

        trim.Finish(direction, Mathf.Max(0, head - oldest * speed), Mathf.Min(head, length));
    }

    /// <summary>A short kinked branch that starts near the strand and leans away from it.</summary>
    void Hook(int h, int knot, float at, float age, float life, Vector3 view)
    {
        float turn = Fx.Hash(h + 2) * 6.283f, thin = Thin(at), swing = Mathf.Max(.22f, Swing(age));
        Vector3 away = side * Mathf.Cos(turn) + up * Mathf.Sin(turn);
        Vector3 bend = Bend(knot, h & 1, age) * thin, p = direction * at + bend;
        if (Vector3.Dot(away, bend) < 0) away = -away;      // outwards from the shaft
        float k = Mathf.Clamp01(age * 9) * (1 - age / life);
        Color tint = age < .3f ? Fx.Lit(.95f, .75f, 1, k) : age < .9f ? Fx.Lit(1, .82f, .7f, k) : Fx.Lit(1, .7f, .2f, k);
        for (int i = 0; i < 3; i++)
        {
            float lean = (i == 1 ? -.2f : .8f) + .6f * (Fx.Hash(h + 5 + i) - .5f);
            Vector3 q = p + (direction * ((7 + 15 * Fx.Hash(h + 9 + i)) * (Fx.Hash(h + 3) > .5f ? 1 : -1)) + away * (24 * lean * swing)) * thin;
            Vector3 wide = Vector3.Cross(q - p, view - p * M).normalized * (Mathf.Max(3.8f * thin, .0009f * view.magnitude / M) * (1 - .28f * i));
            Sheet.Quad((p - wide) * M, (p + wide) * M, (q + wide) * M, (q - wide) * M, StreakCell, tint);
            p = q;
        }
    }

    // ---- materials; x of the strand and bloom maps is the age ----

    static readonly Rect RingCell = new Rect(.004f, .004f, .492f, .992f), StreakCell = new Rect(.55f, .1f, .15f, .8f), DotCell = new Rect(.754f, .008f, .242f, .484f);
    static Material strandLight, glowLight, goldLight, smokeLine, trimLight;

    static Material StrandLight => strandLight ? strandLight : strandLight = Fx.Make(Fx.Paint(256, 32, (x, y) =>
    {
        float age = x * StrandAge, v = Mathf.Abs(y * 2 - 1) / (.4f + .6f * Fx.Smooth(0, .14f, age));
        Color core = Fx.Ramp(age, new[,] { { 0, .86f, .8f, 1 }, { .15f, 1, .9f, 1 }, { .5f, 1, .95f, .88f }, { 1, 1, .93f, .62f }, { 2, 1, .8f, .25f } });
        Color edge = Fx.Ramp(age, new[,] { { 0, .42f, .28f, 1 }, { .15f, .8f, .36f, .85f }, { .4f, 1, .34f, .3f }, { .9f, 1, .38f, .12f }, { 2, 1, .4f, .05f } });
        float inner = 1 - Fx.Smooth(.3f, .55f, v);
        Color c = Color.Lerp(edge, core, inner);
        c.a = Mathf.Max(inner, .8f * Mathf.Exp(-4.5f * v * v) * Mathf.Clamp01((1 - v) * 5)) * Mathf.Clamp01(age * 40) * (1 - Fx.Smooth(1.05f, 1.95f, age));
        return c;
    }), 3.2f, 3104);

    static Material GlowLight => glowLight ? glowLight : glowLight = Fx.Make(Fx.Paint(128, 64, (x, y) =>
    {
        float age = x * GlowAge, v = Mathf.Abs(y * 2 - 1), shape = Mathf.Clamp01(1 - v);
        Color c = Fx.Ramp(age, new[,] { { 0, .5f, .22f, .95f }, { .18f, .95f, .2f, .5f }, { .5f, 1, .2f, .26f }, { 1, 1, .24f, .2f }, { GlowAge, .95f, .18f, .15f } });
        float strength = Mathf.Lerp(.25f, .95f, Fx.Smooth(0, .25f, age)) * Mathf.Lerp(1, .2f, Fx.Smooth(.6f, GlowAge, age));
        c.a = strength * shape * (.5f * Mathf.Exp(-9 * v * v) * shape + .6f * Mathf.Exp(-55 * v * v));
        return c;
    }), 2, 3095);

    static Material GoldLight => goldLight ? goldLight : goldLight = Fx.Make(Fx.Paint(4, 32, (x, y) =>
    {
        // source4.mp4 at 28 - 30 s (0.30.0): cream-white over half the width, orange only at the edge; it was gold all the way across
        float v = Mathf.Abs(y * 2 - 1), core = Mathf.Exp(-5 * v * v);
        return new Color(1, .46f + .50f * core, .12f + .72f * core * core, Mathf.Clamp01((1 - v) * 4) * Mathf.Exp(-2.4f * v * v));
    }), 2.6f, 3100);

    static Material SmokeLine => smokeLine ? smokeLine : smokeLine = Fx.Make(Fx.Paint(1024, 32, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1 + .5f * (Mathf.PerlinNoise(x * 90, 3) - .5f));
        float puff = Mathf.PerlinNoise(x * 160, y * 3 + 9);
        return new Color(.95f, .33f + .18f * puff, .1f, Mathf.Clamp01((1 - v) * 2.2f) * (.45f + .55f * puff));
    }), 1.25f, 3090);

    /// <summary>Left half: ring. Third quarter: soft streak. Last quarter, lower half: round ember.</summary>
    static Material TrimLight => trimLight ? trimLight : trimLight = Fx.Make(Fx.Paint(512, 256, (x, y) =>
    {
        float a, white = 0;
        if (x < .5f)
        {
            float u = x * 4 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
            a = r > .99f ? 0 : Mathf.Exp(-Mathf.Pow((r - .92f) / .024f, 2)) + .3f * Mathf.Exp(-Mathf.Pow((r - .9f) / .07f, 2));
            white = .35f * a;
        }
        else if (x < .75f)
        {
            float u = (x - .625f) / .075f;
            a = Mathf.Exp(-2.6f * u * u) * Mathf.Clamp01((1 - Mathf.Abs(u)) * 5);
            white = Mathf.Exp(-7 * u * u);
        }
        else
        {
            float u = (x - .875f) * 8, v = y * 4 - 1, r = Mathf.Sqrt(u * u + v * v);
            a = Mathf.Clamp01(1 - r) * Mathf.Clamp01(Mathf.Exp(-r * r * 14) + .35f * Mathf.Exp(-r * 4));
            white = Mathf.Exp(-r * r * 26);
        }
        return new Color(Mathf.Lerp(.8f, 1, white), Mathf.Lerp(.8f, 1, white), Mathf.Lerp(.8f, 1, white), Mathf.Clamp01(a));
    }), 3.4f, 3108);
}
