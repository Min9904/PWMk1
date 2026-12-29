using UnityEngine;

namespace PWMk1;

/// <summary>
/// The end of the PW-Mk1 as at 18:02 in the footage: the picture goes white, clears over three seconds onto a soft-edged golden
/// sun where the aircraft was, with embers hanging around it; it swells, turns orange and thins out within twelve seconds.
/// The Tsar Bomba effect and damage underneath are unchanged.
/// </summary>
internal sealed class DeathSun : MonoBehaviour
{
    const float M = Fx.M, Life = 13, Size = 4600, FlashSeen = 90000;
    const int Embers = 260;
    const float Silence = 1.25f;                         // measured: that long after the flash the boom arrives
    static DeathSun quiet;
    float volume, loud;
    bool boomed;
    double born;
    Anchor anchor;
    Billboard sun, bloom;
    GameObject white;
    Mesh veil;
    readonly Color[] veilTint = new Color[4];
    ParticleSystem embers;
    static readonly ParticleSystem.Particle[] shown = new ParticleSystem.Particle[Embers];

    internal static void Spawn(Vector3 at)
    {
        var go = SvEffects.Track(new GameObject("PW death sun"));
        go.transform.position = at;
        var s = go.AddComponent<DeathSun>();
        s.anchor = Anchor.At(at);
        s.born = Fx.Now;
        s.bloom = Billboard.Create(go.transform, Fx.Glow, Size * 3, Size * 3);
        s.sun = Billboard.Create(go.transform, SunLight, Size, Size);
        s.embers = Fx.Particles(go.transform, Fx.Dot, Embers);
        s.white = GameObject.CreatePrimitive(PrimitiveType.Quad);
        s.white.name = SvEffects.SkyName;               // a 3D-view look, left out of Sensor View like the storm's haze
        Destroy(s.white.GetComponent<Collider>());
        s.white.transform.SetParent(go.transform, false);
        s.white.GetComponent<MeshRenderer>().sharedMaterial = Fx.Plain;
        s.veil = s.white.GetComponent<MeshFilter>().mesh;
        var ear = Fx.Eye;
        s.loud = ear ? Mathf.Clamp01(1.25f - Vector3.Distance(ear.transform.position, at) / (FlashSeen * M)) : 0;
        if (s.loud > 0 && !quiet)
        {
            quiet = s;
            s.volume = AudioListener.volume;
            AudioListener.volume = s.volume * .04f;
        }
        s.LateUpdate();
    }

    void Speak()
    {
        if (quiet == this) { AudioListener.volume = volume; quiet = null; }
    }

    void OnDestroy() { Speak(); if (veil) Destroy(veil); }

    void LateUpdate()
    {
        float age = (float)(Fx.Now - born);
        if (age < 0 || age > Life) { Destroy(gameObject); return; }
        if (anchor.Moved(out var place)) transform.position = place;
        if (!boomed && age >= Silence)
        {
            boomed = true;
            Speak();
            if (loud > 0) { Sfx.Boom("pwmk1/eufb_blast", transform.position, 3 * loud, 1e6f, 0); Shake.Now(7 * loud, 6); }
        }
        var eye = Fx.Eye;
        if (!eye) return;

        float swell = Mathf.Lerp(.72f, 1, 1 - Mathf.Exp(-age * 1.1f)) * (1 + .012f * age);
        sun.Size = Vector2.one * (Size * swell);
        float left = 1 - Fx.Smooth(5, Life, age);
        sun.Tint(new Color(1, 1 - .02f * age, 1 - .035f * age, left));
        bloom.Tint(Fx.Lit(1, .2f, .03f, .8f * left));

        int n = 0;
        for (int i = 0; i < Embers; i++)
        {
            int h = i * 53 + 7;
            float z = Fx.Hash(h) * 2 - 1, a = Fx.Hash(h + 1) * 6.283f, r = Mathf.Sqrt(1 - z * z);
            float reach = Size * (.4f + (.25f + 1.5f * Fx.Hash(h + 2)) * (1 - Mathf.Exp(-.45f * age)));
            shown[n++] = new ParticleSystem.Particle
            {
                position = new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a)) * (reach * M),
                startColor = Fx.Lit(1, .55f, .16f, left * (.6f + .4f * Mathf.Sin(age * 6 + i * 2.4f))),
                startSize = (90 + 100 * Fx.Hash(h + 3)) * M,
                startLifetime = Life, remainingLifetime = Life - age
            };
        }
        embers.SetParticles(shown, n);

        float flash = Vector3.Distance(eye.transform.position, transform.position) > FlashSeen * M ? 0 : 1 - Fx.Smooth(.45f, 3, age);
        white.SetActive(flash > 0);
        if (flash <= 0) return;
        float depth = eye.nearClipPlane * 1.1f;
        Vector3 low = eye.ViewportToWorldPoint(new Vector3(0, 0, depth)), high = eye.ViewportToWorldPoint(new Vector3(1, 1, depth));
        Vector3 span = Quaternion.Inverse(eye.transform.rotation) * (high - low);
        white.transform.SetPositionAndRotation((low + high) * .5f, eye.transform.rotation);
        white.transform.localScale = new Vector3(span.x * 1.02f, span.y * 1.02f, 1);
        for (int i = 0; i < 4; i++) veilTint[i] = new Color(1, 1, 1, flash * .96f);
        veil.colors = veilTint;
    }

    static Material sunLight;
    internal static Material SunLight => sunLight ? sunLight : sunLight = Fx.Make(Fx.Paint(256, 256, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
        Color c = Fx.Ramp(r, new[,] { { 0, 1, 1, .72f }, { .35f, 1, .95f, .35f }, { .62f, 1, .75f, .14f }, { .82f, 1, .4f, .05f }, { 1, .8f, .14f, .01f } });
        c.a = 1 - Fx.Smooth(.6f, .98f, r);
        return c;
    }), 1.5f, 3450);     // drawn late; the nuclear cloud still burns in front of it
}
