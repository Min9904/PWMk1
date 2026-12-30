using UnityEngine;

namespace PWMk1;

/// <summary>
/// One of the Railgun Spheres, the railgun lights the PW-Mk1 leaves in the air (9:22 - 9:27 and 17:14 in the footage): a light, and since 0.30.0 a faint blue shell far round it
/// for the first seconds (source4.mp4 44 - 50 s, where the name comes from).
/// Measured there with r = the radius of half brightness: warm white inside, orange at 1.3 r, dim red out to 5 r, a thin pale
/// streak 10 r to each side. When it fires it flares up violet-white and is gone within a second.
/// </summary>
internal sealed class Glower : MonoBehaviour
{
    const float Wide = 760, Streak = 1250, StreakHigh = 24, Seen = .04f, Gone = .9f;     // metres; Seen = smallest size on screen, radians

    const float ShellWide = 620, ShellSeen = 2.2f, ShellGone = 4.2f;                      // metres across, seconds: begins to fade, gone

    Billboard glow, streak, shell;
    float phase, size = 1;
    double fired = -1, placed;
    Anchor anchor;

    internal static Glower Create(Transform parent, Vector3 offset, float phase, float size = 1)
    {
        var go = new GameObject("glower");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = offset;
        var g = go.AddComponent<Glower>();
        g.phase = phase;
        g.size = size;
        g.glow = Billboard.Create(go.transform, Light, Wide * size, Wide * size, Seen);
        g.streak = Billboard.Create(go.transform, Fx.Streak, Streak * size, StreakHigh * size, Seen * StreakHigh / Wide);
        g.shell = Billboard.Create(go.transform, Shell, ShellWide * size, ShellWide * size);
        g.placed = Fx.Now;
        return g;
    }

    /// <summary>The light has fired: it leaves its group and flares out where it is.</summary>
    internal void Fire()
    {
        transform.SetParent(null, true);
        SvEffects.Track(gameObject);
        anchor = Anchor.At(transform.position);
        fired = Fx.Now;
    }

    void LateUpdate()
    {
        double now = Fx.Now;
        if (fired < 0)
        {
            float t = (float)(now % 1000) + phase, shine = .9f + .07f * Mathf.Sin(t * 8.3f) + .03f * Mathf.Sin(t * 21);
            glow.Tint(Fx.Lit(1, 1, 1, shine));
            streak.Tint(Fx.Lit(1, .84f, .74f, .8f * shine));
            float old = (float)(now - placed);
            shell.Tint(new Color(1, 1, 1, .8f * Fx.Smooth(.3f, 1.4f, old) * (1 - Fx.Smooth(ShellSeen, ShellGone, old))));
            return;
        }
        float age = (float)(now - fired);
        if (age < 0 || age > Gone) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;
        shell.Tint(Color.clear);
        float left = 1 - age / Gone, flare = 1 + .8f * Mathf.Exp(-age * 7);
        glow.Size = Vector2.one * (Wide * size * flare);
        glow.Tint(Fx.Lit(1, .8f + .2f * left, .75f + .5f * left, left * left));
        streak.Tint(Fx.Lit(.9f, .75f, 1, left * left));
    }

    static Material light, shellLight;

    /// <summary>Clear blue air with a brighter edge and short pale flecks in it.</summary>
    static Material Shell => shellLight ? shellLight : shellLight = Fx.Make(Fx.Paint(256, 256, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
        if (r > .985f) return Color.clear;
        float rim = Mathf.Exp(-Mathf.Pow((r - .95f) / .018f, 2)), n = Mathf.PerlinNoise(x * 34 + 5, y * 34) * .55f + Mathf.PerlinNoise(x * 71, y * 71 + 9) * .45f, fleck = Fx.Smooth(.62f, .74f, n);
        return new Color(.16f + .4f * fleck + .2f * rim, .36f + .4f * fleck + .4f * rim, 1, .14f + .1f * r * r + .3f * fleck + .5f * rim);
    }), 1.3f, 3087);

    static Material Light => light ? light : light = Fx.Make(Fx.Paint(256, 256, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v) * 5.6f;            // in half-brightness radii
        Color c = Fx.Ramp(r, new[,] { { 0, 1, .98f, .92f }, { .35f, 1, .88f, .7f }, { .8f, 1, .55f, .38f }, { 1.4f, 1, .28f, .28f }, { 2.6f, 1, .14f, .22f }, { 5.6f, .75f, .08f, .22f } });
        float edge = Mathf.Clamp01(1 - r / 5.6f);
        c.a = (.5f * Mathf.Exp(-2.6f * r * r) + .72f * Mathf.Exp(-.8f * r)) * edge;     // a sharp peak on a long soft slope: never a flat disc
        return c;
    }), 1.9f, 3115);
}
