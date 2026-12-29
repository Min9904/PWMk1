using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The camera shakes with the PW-Mk1's weapons (0.29.0). The game's own shaker turns the picture by
/// a twentieth of a degree per point of strength for 0.8 s: at the 4 points the EUFB asked for nobody could see it. After the Calamity hits in source2.mp4 (11:12, 14:07, 14:09)
/// the picture jerks for a quarter of a second and then trembles for about 2.5 s; that shape is kept, several shakes add up, and the strength is turned up from there.
/// The game's setting "camera shake" switches it off as well.
/// </summary>
internal static class Shake
{
    internal static float Most = 7;                     // degrees, however much goes on at once
    sealed class Jolt { public double Start; public float Power, Seconds; }
    static readonly List<Jolt> all = new();
    static double last;
    static float clock;

    const float Least = .3f;                            // degrees: weaker than this it only looks like a fault

    /// <summary>power = degrees close by; reach = metres at which half of it is left; from twice as far nothing is felt.</summary>
    internal static void At(Vector3 place, float power, float reach, float seconds)
    {
        if (!Fx.Eye) return;
        float away = Vector3.Distance(Fx.Eye.transform.position, place) / Fx.M;
        power *= (1 - Fx.Smooth(1.2f * reach, 2 * reach, away)) / (1 + Mathf.Pow(away / reach, 1.5f));
        if (power >= Least) Now(power, seconds);
    }

    internal static void Now(float power, float seconds)
    {
        if (power < .04f) return;
        if (all.Count >= 40) all.RemoveAt(0);
        all.Add(new Jolt { Start = Fx.Now, Power = power, Seconds = seconds });
    }

    internal static float Strength()
    {
        double now = Fx.Now;
        all.RemoveAll(j => now < j.Start || now - j.Start > j.Seconds);
        float sum = 0;
        foreach (var j in all)
        {
            float t = (float)(now - j.Start), left = 1 - t / j.Seconds;
            float p = j.Power * left * left * (.55f + .45f * Mathf.Exp(-t / .25f));      // the jerk, then the trembling
            sum += p * p;
        }
        return Most * (float)System.Math.Tanh(Mathf.Sqrt(sum) / Most);
    }

    static float Wave(float row, float speed) => Mathf.PerlinNoise(clock * speed, row) * 2 - 1;

    internal static void Add(ref Vector3 place, ref Vector3 turn)
    {
        if (all.Count == 0) return;
        double now = Fx.Now;
        if (now != last) { clock += Mathf.Min(.05f, Time.unscaledDeltaTime); last = now; }         // stands still with the game
        float p = Strength();
        if (p <= .002f) return;
        turn += new Vector3(Wave(3.3f, 23) + .5f * Wave(8.1f, 47), .8f * Wave(17.7f, 21) + .4f * Wave(22.9f, 43), .7f * Wave(31.5f, 17)) * (1.6f * p);        // noise seldom reaches its full 1
        place += new Vector3(Wave(41.2f, 19), Wave(47.9f, 23), 0) * (.0025f * p);
    }
}

[HarmonyPatch(typeof(CameraShaker), nameof(CameraShaker.Update))]
internal static class ShakePatch
{
    static void Postfix(ref Vector3 __1, ref Vector3 __2)
    {
        if (Singleton<OptionsManager>.Instance.CameraShakeEnabled) Shake.Add(ref __1, ref __2);
    }
}
