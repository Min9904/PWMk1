using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The ball of short gold arcs with a wide red bloom around the aircraft while the railgun works (5:28, 5:35, 6:23 in the
/// footage): the arcs jump to new places about 18 times a second, with a white-gold flash at each shot. Follows the aircraft
/// for as long as the burst runs, from the second of charging before it (0.30.0) to the last shot.
/// </summary>
internal sealed class RailCharge : MonoBehaviour
{
    const float M = Fx.M;
    const int Arcs = 26, Bends = 5;
    const float Radius = 13, Jump = .055f, FadeOut = .35f;

    Transform carrier;
    Vector3 offset;
    double born, shot = -1;
    float seconds;
    int step = -1;
    LineRenderer[] arcs;
    Billboard bloom, flash;
    readonly Vector3[] path = new Vector3[Bends];

    internal static RailCharge Attach(Transform carrier, Vector3 offset, float seconds, float size = 1, bool silent = false, int arcs = Arcs)
    {
        var go = SvEffects.Track(new GameObject("PW rail charge"));
        var c = go.AddComponent<RailCharge>();
        go.transform.localScale = Vector3.one * size;
        c.carrier = carrier;
        c.offset = offset;
        c.seconds = seconds;
        c.born = Fx.Now;
        c.bloom = Billboard.Create(go.transform, Fx.Glow, 210, 210, .02f);
        c.flash = Billboard.Create(go.transform, Fx.Dot, 90, 90, .014f);
        c.arcs = new LineRenderer[arcs];
        for (int i = 0; i < arcs; i++)
        {
            c.arcs[i] = Fx.Line(go.transform, ArcLight, Bends, (1 + .9f * Fx.Hash(i)) * size);
            c.arcs[i].numCornerVertices = 1;
        }
        if (!silent) Sfx.Ride(carrier, default, "pwmk1/rail_arcs", .5f, 5, false, 90);
        c.LateUpdate();
        return c;
    }

    internal void Shot() => shot = Fx.Now;

    void LateUpdate()
    {
        double now = Fx.Now;
        float age = (float)(now - born);
        if (!carrier || age < 0 || age > seconds + FadeOut) { Destroy(gameObject); return; }
        transform.position = carrier.TransformPoint(offset);
        float power = Fx.Smooth(0, .16f, age) * (1 - Fx.Smooth(seconds, seconds + FadeOut, age));
        int next = Mathf.FloorToInt(age / Jump);
        float flicker = .8f + .2f * Fx.Hash(next * 13 + 5);
        bloom.Tint(Fx.Lit(1, .07f, .015f, .85f * power * flicker));
        float since = shot < 0 ? 9 : (float)(now - shot);
        flash.Tint(Fx.Lit(1, .86f, .6f, Mathf.Exp(-since * 11)));

        if (next == step) return;
        step = next;
        float ball = Radius * (.55f + .5f * Fx.Smooth(0, .3f, age));
        for (int i = 0; i < arcs.Length; i++)
        {
            int h = next * 101 + i * 17;
            bool on = Fx.Hash(h + 90) < .3f + .65f * power;
            arcs[i].enabled = on;
            if (!on) continue;
            // walk over the ball's surface, turning sharply at each bend
            Vector3 p = Random(h).normalized * ball * Mathf.Lerp(.72f, 1.12f, Fx.Hash(h + 3));
            Vector3 run = Vector3.Cross(p, Random(h + 4)).normalized;
            for (int b = 0; b < Bends; b++)
            {
                path[b] = p * M;
                run = Quaternion.AngleAxis((Fx.Hash(h + 20 + b) - .5f) * 150, p) * run;
                p = (p + run * (ball * Mathf.Lerp(.12f, .36f, Fx.Hash(h + 30 + b)))).normalized * p.magnitude;
            }
            arcs[i].SetPositions(path);
        }
    }

    static Vector3 Random(int h) => new Vector3(Fx.Hash(h) - .5f, Fx.Hash(h + 1) - .5f, Fx.Hash(h + 2) - .5f);

    static Material arcLight;
    static Material ArcLight => arcLight ? arcLight : arcLight = Fx.Make(Fx.Paint(32, 32, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1), ends = Mathf.Clamp01(Mathf.Min(x, 1 - x) * 8), core = Mathf.Exp(-9 * v * v);
        return new Color(1, .5f + .42f * core, .02f + .16f * core, Mathf.Clamp01((1 - v) * 4) * Mathf.Exp(-2.4f * v * v) * ends);
    }), 2.6f, 3106);
}
