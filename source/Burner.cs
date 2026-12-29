using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The afterburners, always on (0.30.0, with a picture from source4.mp4): a white-hot core that turns pink and then
/// pink-red to the edge, as wide as the nozzle where it leaves and twice as wide where it fades, one and a half aircraft lengths behind (three until 0.30.1). A ribbon that faces the camera, and a light in each
/// nozzle for the view from behind, where a ribbon has no width. The flames swing with the turn (Surfaces.Thrust); the nozzles are fixed.
/// Out while it taxis or is parked; on again for the take-off run (0.31.0).
/// </summary>
internal sealed class Burner : MonoBehaviour
{
    const float M = Fx.M, Side = 1.775f, High = .08f, Back = -10.6f;          // metres: the middle of the nozzles
    const float Glow = 31, Core = 17;                                         // metres long
    const int Points = 14;
    static readonly ConditionalWeakTable<Aircraft, Burner> all = new();

    Aircraft owner;
    MotionController known;
    bool taxi;
    float power = -1;                                                         // 0 = out, 1 = full; -1 = not yet drawn
    readonly LineRenderer[] glow = new LineRenderer[2], core = new LineRenderer[2];
    readonly Billboard[] halo = new Billboard[2], heart = new Billboard[2];
    readonly Vector3[] path = new Vector3[Points];

    internal static bool Lit(Aircraft ac) => all.TryGetValue(ac, out var b) && b && !b.taxi;

    /// <summary>Called for every PW-Mk1 with its engines running, once per physics step.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (ac == null || ac.IsDestroyed) return;
        if (all.TryGetValue(ac, out var b) && b) return;
        all.Remove(ac);
        var go = SvEffects.Track(new GameObject("PW afterburners"));
        b = go.AddComponent<Burner>();
        b.owner = ac;
        for (int i = 0; i < 2; i++)
        {
            b.glow[i] = Fx.Line(go.transform, Outer, Points, 1);
            b.core[i] = Fx.Line(go.transform, Inner, Points, 1);
            b.glow[i].widthCurve = AnimationCurve.Linear(0, 1.7f, 1, 3.6f);
            b.core[i].widthCurve = AnimationCurve.Linear(0, .95f, 1, 1.7f);
            b.halo[i] = Billboard.Create(go.transform, Halo, 5.2f, 5.2f);
            b.heart[i] = Billboard.Create(go.transform, Halo, 1.7f, 1.7f);
            b.halo[i].transform.localPosition = b.heart[i].transform.localPosition = new Vector3(i == 0 ? -Side : Side, High, Back - .7f) * M;
        }
        all.Add(ac, b);
        b.LateUpdate();
    }

    void LateUpdate()
    {
        if (!owner || owner.IsDestroyed) { Destroy(gameObject); return; }
        var mc = owner.Motioncontroller;
        if (!ReferenceEquals(mc, known) || power < 0)
        {
            known = mc;
            string kind = mc ? mc.GetType().Name : "";                        // these classes are not public
            taxi = kind is "GroundTaxiPhysics" or "EditorStandPhysics" || !mc && !owner._isInFlight;
        }
        power = power < 0 ? taxi ? 0 : 1 : GameTime.IsPaused() ? power : Mathf.MoveTowards(power, taxi ? 0 : 1, Time.deltaTime / .7f);
        bool shown = owner.gameObject.activeInHierarchy && power > 0;
        transform.SetPositionAndRotation(owner.transform.position, owner.transform.rotation);
        float t = (float)(Fx.Now % 1000);
        var eye = Fx.Eye;
        Vector3 from = eye ? transform.InverseTransformPoint(eye.transform.position) / M : Vector3.forward * 100;       // the camera, metres
        for (int i = 0; i < 2; i++)
        {
            glow[i].enabled = core[i].enabled = shown;
            // the flame trembles, each engine for itself
            float shake = .93f + .07f * Mathf.PerlinNoise(t * 17, i * 9 + .5f) + .04f * Mathf.Sin(t * 53 + i * 2);
            Vector3 at = new Vector3(i == 0 ? -Side : Side, High, Back);
            var turn = Surfaces.Thrust(owner, i == 0 ? -1 : 1);
            Vector3 way = Quaternion.Euler(turn.x, -turn.y, 0) * Vector3.back;
            // a camera behind the aircraft stands in the flame: it ends before it gets there, or the ribbon would fold over the picture
            Vector3 to = from - at;
            float behind = Vector3.Dot(to, way), aside = (to - way * behind).magnitude, most = Glow;
            if (behind > 0) most = Mathf.Lerp(Mathf.Min(Glow, behind * .55f), Glow, Fx.Smooth(7 + .12f * behind, 14 + .3f * behind, aside));
            Lay(glow[i], at, way, most * shake * power);
            Lay(core[i], at, way, Mathf.Min(Core, most * .8f) * shake * power);
            heart[i].transform.localPosition = (at + way * .7f) * M;
            halo[i].transform.localPosition = (at + way * .7f) * M;
            glow[i].startColor = glow[i].endColor = new Color(1, 1, 1, .92f * shake * power);
            halo[i].Tint(shown ? Fx.Lit(1, .16f, .42f, .8f * shake * power) : Color.clear);
            heart[i].Tint(shown ? Fx.Lit(1, .86f, .93f, shake * power) : Color.clear);
        }
    }

    void Lay(LineRenderer line, Vector3 from, Vector3 way, float metres)
    {
        // the stream leaves the nozzle straight back and bends into its direction within the first two metres, then the wind lays it back again a little
        for (int k = 0; k < Points; k++)
        {
            float far = metres * k / (Points - 1);
            path[k] = (from + Vector3.Lerp(Vector3.back, Vector3.Slerp(way, Vector3.back, .35f * far / Glow), Fx.Smooth(0, 2.5f, far)) * far) * M;
        }
        line.SetPositions(path);
    }

    static Material outer, inner, light;

    static Material Outer => outer ? outer : outer = Fx.Make(Fx.Paint(256, 64, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1), hot = Mathf.Exp(-7 * v * v) * (1 - Fx.Smooth(.25f, .95f, x));      // pale in the middle, pink-red to the edge
        float a = Mathf.Exp(-2.6f * v * v) * Mathf.Clamp01((1 - v) * 3) * Mathf.Pow(1 - x, 1.15f) * Mathf.Clamp01(x * 60);
        return new Color(1, .10f + .62f * hot, .36f + .46f * hot, .85f * a);
    }), 1.7f, 3107);

    static Material Inner => inner ? inner : inner = Fx.Make(Fx.Paint(256, 32, (x, y) =>
    {
        float v = Mathf.Abs(y * 2 - 1), a = Mathf.Exp(-3.2f * v * v) * Mathf.Clamp01((1 - v) * 3) * Mathf.Pow(1 - x, 1.4f) * Mathf.Clamp01(x * 60);
        return new Color(1, .80f - .25f * x, .92f - .15f * x, a);
    }), 2.2f, 3108);

    static Material Halo => light ? light : light = Fx.Make(Fx.Paint(64, 64, (x, y) =>
    {
        float u = x * 2 - 1, v = y * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
        return new Color(1, 1, 1, Mathf.Clamp01(1 - r) * Mathf.Exp(-r * r * 4));
    }), 1.6f, 3109);
}

/// <summary>
/// A steady engine sound (0.31.1). The game ties the pitch and the afterburner's roar to the throttle, and with this much
/// thrust the throttle jumps between idle and full many times a second to hold a speed. Here the pitch follows the speed, slowly, and the afterburner roars as long as its flames are lit.
/// </summary>
[HarmonyLib.HarmonyPatch(typeof(Aircraft), "UpdateEngineSound")]
internal static class SteadyEnginePatch
{
    sealed class Held { public float Power = -1; }
    static readonly ConditionalWeakTable<Aircraft, Held> all = new();
    const float Idle = .25f, Full = .7f, Seconds = 8;                         // share of the game's pitch range standing and at top speed; seconds from one to the other

    static bool Prefix(Aircraft __instance, bool ___engineOn)
    {
        var ap = __instance.Ap;
        if (!Entry.IsPw(ap) || !___engineOn || __instance._externalDestructionNotified) return true;
        var held = all.GetOrCreateValue(__instance);
        float want = Mathf.Lerp(Idle, Full, __instance._velocityInKnots / Entry.MaxSpeedKnots);
        held.Power = held.Power < 0 ? want : Mathf.MoveTowards(held.Power, want, (Full - Idle) / Seconds * Time.deltaTime);
        if (ap._engineAudioSource) ap._engineAudioSource.pitch = Mathf.Lerp(ap._engineAudioPitchRange.x, ap._engineAudioPitchRange.y, held.Power);
        if (ap._exhaustAudioSource) ap._exhaustAudioSource.pitch = Mathf.Lerp(ap._exhaustAudioPitchRange.x, ap._exhaustAudioPitchRange.y, held.Power);
        if (ap._farAudioSource) ap._farAudioSource.pitch = ap._farAudioPitch;
        if (ap._afterburnerAudioSource)
        {
            bool lit = Burner.Lit(__instance);
            if (lit && !ap._afterburnerAudioSource.isPlaying && !GameTime.IsPaused()) ap._afterburnerAudioSource.Play();
            else if (!lit && ap._afterburnerAudioSource.isPlaying) ap._afterburnerAudioSource.Stop();
        }
        return false;
    }
}
