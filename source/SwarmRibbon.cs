using HarmonyLib;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWMk1;

/// <summary>
/// The PW-Mk1's missiles in the footage (source.mp4 5:56, 7:46, 17:14): a short white-gold streak at the front, behind it an orange
/// ribbon that starts as a thin line and frays out as it gets older. Since 0.30.0 that ribbon is white smoke, as in source4.mp4 at 16 - 27 s, orange only right behind the flame
/// and in the red world. Used by the BML-U; the STDM flies without any effect (0.28.0).
/// </summary>
internal sealed class SwarmRibbon : MonoBehaviour
{
    const float M = Fx.M, Seconds = 6.5f, Streak = 42, Dart = 2.4f, Wide = 6.5f;     // metres; 13 until 0.30.0,
    Missile missile;
    TrailRenderer ribbon;
    LineRenderer tip;
    double gone = -1;
    float red = -1;                                      // how red the world was when the smoke was last coloured

    internal static void Attach(Missile missile)
    {
        var go = SvEffects.Track(new GameObject("PW swarm ribbon"));
        go.transform.position = missile.transform.position;
        var r = go.AddComponent<SwarmRibbon>();
        r.missile = missile;
        var t = r.ribbon = go.AddComponent<TrailRenderer>();
        t.sharedMaterial = RibbonLine;
        t.time = Seconds;
        t.minVertexDistance = 65 * M;
        t.textureMode = LineTextureMode.Stretch;
        t.shadowCastingMode = ShadowCastingMode.Off;
        t.receiveShadows = false;
        t.widthMultiplier = Wide * M;
        t.widthCurve = new AnimationCurve(new Keyframe(0, .1f), new Keyframe(.1f, .25f), new Keyframe(1, 1));
        Globals._trailRendererList.Add(t);              // the game moves these along when it shifts the world
        r.tip = Fx.Line(go.transform, TipLight, 2, Dart);
        r.tip.useWorldSpace = true;
        r.LateUpdate();
    }

    void LateUpdate()
    {
        if (Mathf.Abs(RedWorld.Weight - red) > .04f)
        {
            red = RedWorld.Weight;
            ribbon.startColor = ribbon.endColor = Color.Lerp(Color.white, new Color(1, .5f, .3f), red);
        }
        if (gone < 0 && (!missile || missile.IsDestroyed || !missile.gameObject.activeInHierarchy))
        {
            gone = Fx.Now;
            ribbon.emitting = false;
            tip.enabled = false;
        }
        if (gone >= 0)
        {
            double since = Fx.Now - gone;
            if (since < 0 || since > Seconds + .5f) Destroy(gameObject);
            return;
        }
        Vector3 at = missile.transform.position;
        transform.position = at;
        tip.SetPosition(0, at + missile.transform.forward * (2 * M));
        var eye = Fx.Eye;
        float grow = eye ? Mathf.Max(1, Vector3.Distance(eye.transform.position, at) * .0018f / (Dart * M)) : 1;   // still a dart from far away
        tip.widthMultiplier = Dart * M * grow;
        tip.SetPosition(1, at - missile.transform.forward * (Streak * M * grow));
    }

    void OnDestroy()
    {
        Globals._trailRendererList.Remove(ribbon);
    }

    static Material ribbonLine, tipLight;

    static Material TipLight => tipLight ? tipLight : tipLight = Fx.Make(Fx.Paint(64, 32, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1), core = Mathf.Exp(-8 * v * v) * (1 - x);
        return new Color(1, .55f + .43f * core, .1f + .75f * core * core, Mathf.Clamp01((1 - v) * 3) * Mathf.Exp(-2 * v * v) * Mathf.Clamp01(x * 12) * (1 - x));
    }), 2.4f, 3112);

    static Material RibbonLine => ribbonLine ? ribbonLine : ribbonLine = Fx.Make(Fx.Paint(512, 64, (x, y) =>
    {
        // hairs that lean outwards with age, denser along the middle
        float v = Mathf.Abs(y * 2 - 1), lean = x * 26 - v * 5;
        float hair = Mathf.PerlinNoise(lean * 3, y * 4 + 2) * .6f + Mathf.PerlinNoise(lean * 9, y * 9 + 40) * .4f;
        float body = Mathf.Exp(-v * v * Mathf.Lerp(3, 5.5f, x)) * Mathf.Clamp01((1 - v) * 3);
        float a = body * Mathf.Lerp(.95f, .6f + .4f * hair, Mathf.Clamp01(x * 3)) * Mathf.Pow(1 - x, .8f);
        Color c = Fx.Ramp(x, new[,] { { 0, 1, .74f, .36f }, { .025f, 1, .8f, .62f }, { .07f, .93f, .94f, .97f }, { .5f, .84f, .88f, .95f }, { 1, .78f, .83f, .92f } });
        c.a = Mathf.Clamp01(a * .6f);
        return c;
    }), 1.05f, 3088);
}

/// <summary>
/// The game's own smoke of a BML-U at half its width: its trail grows to 17 m, the puffs of the launch are 13 - 17 m, and they stay
/// longer than the ribbon. The scale of an effect reaches neither. Given back when the effect is put away: another missile may get it next.
/// </summary>
internal sealed class Thin : MonoBehaviour
{
    const float Part = .5f;
    TrailRenderer trail;
    AnimationCurve width;
    ParticleSystem smoke;
    ParticleSystem.MinMaxCurve size;
    bool on;

    internal static void Make(GameObject effect)
    {
        if (!effect || effect.TryGetComponent<Thin>(out var t) && t.on) return;
        if (!t) t = effect.AddComponent<Thin>();
        t.on = true;
        if (effect.TryGetComponent(out t.trail))
        {
            t.width = t.trail.widthCurve;
            var keys = t.width.keys;
            for (int i = 0; i < keys.Length; i++) { keys[i].value *= Part; keys[i].inTangent *= Part; keys[i].outTangent *= Part; }
            t.trail.widthCurve = new AnimationCurve(keys);
        }
        if (effect.TryGetComponent(out t.smoke))
        {
            var main = t.smoke.main;
            var s = t.size = main.startSize;
            s.constantMin *= Part;
            s.constantMax *= Part;
            s.curveMultiplier *= Part;
            main.startSize = s;
        }
    }

    void OnDisable()
    {
        if (!on) return;
        on = false;
        if (trail) trail.widthCurve = width;
        if (smoke) { var main = smoke.main; main.startSize = size; }
    }
}

[HarmonyPatch(typeof(Missile), nameof(Missile.Container_Launch))]
internal static class SwarmRibbonPatch
{
    static void Postfix(Missile __instance, WeaponSystem weaponSystem)
    {
        try
        {
            string id = __instance._ap?._ammunitionFileName;
            if (weaponSystem?._baseObject == null || !Entry.IsPw(weaponSystem._baseObject._obp)) return;
            if (id == Stdm.Ammo) Stdm.Launched(__instance);
            else if (id == SwarmSpreadPatch.SwarmAmmo) SwarmRibbon.Attach(__instance);
        }
        catch (System.Exception e) { Entry.Log?.LogWarning("swarm ribbon: " + e.Message); }
    }
}
