using System;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Moves the PW-Mk1's control surfaces (0.25.0): ailerons, flaps, canards, four rudders and both tailplanes, parts of their own
/// since tools/surfaces.py. The game's own surface animation follows the stick, and the stick stays still on this aircraft (it turns
/// directly, AgileTurnPatch and Supermanoeuvre); so the deflections follow what the airframe really does: its turning speed about its
/// three axes. Hinge lines and limits are from the v10 package (hinges.json), there in metres, +X nose, +Y up, +Z right wing.
/// </summary>
internal sealed class Surfaces
{
    enum Kind { Aileron, Flap, Canard, RudderTop, RudderLow, Elevator }

    /// <summary>Positive = trailing edge down, rudders: to the left. Side: -1 left, 1 right.</summary>
    readonly struct Hinge
    {
        internal readonly string Part; internal readonly Kind Kind; internal readonly int Side; internal readonly Vector3 Pivot, Axis; internal readonly float Low, High;
        internal Hinge(string part, Kind kind, int side, Vector3 pivot, Vector3 axis, float low, float high) { Part = part; Kind = kind; Side = side; Pivot = pivot * BossWeapons.M; Axis = axis; Low = low; High = high; }
    }

    static readonly Hinge[] hinges =
    {
        new("pwmk1_sf_aileron_l", Kind.Aileron, -1, new Vector3(-7.3334f, 0.1327f, -5.9947f), new Vector3(0.9341f, 0f, 0.357f), -25, 25),
        new("pwmk1_sf_aileron_r", Kind.Aileron, 1, new Vector3(7.3291f, 0.1318f, -5.9955f), new Vector3(0.9341f, -0f, -0.3569f), -25, 25),
        new("pwmk1_sf_flap_l", Kind.Flap, -1, new Vector3(-4.1672f, 0.1327f, -4.5916f), new Vector3(0.943f, 0f, 0.3328f), -20, 40),
        new("pwmk1_sf_flap_r", Kind.Flap, 1, new Vector3(4.1585f, 0.1318f, -4.6092f), new Vector3(0.9431f, -0f, -0.3326f), -20, 40),
        new("pwmk1_sf_canard_l", Kind.Canard, -1, new Vector3(-2.0362f, 0.1002f, 2.0075f), new Vector3(0.9311f, -0.3648f, 0f), -25, 25),
        new("pwmk1_sf_canard_r", Kind.Canard, 1, new Vector3(2.0221f, 0.1002f, 2.0075f), new Vector3(0.9311f, 0.3648f, -0f), -25, 25),
        new("pwmk1_sf_rudder_upper_l", Kind.RudderTop, -1, new Vector3(-3.5845f, 2.0865f, -10.144f), new Vector3(0.5871f, -0.7675f, -0.2573f), -30, 30),
        new("pwmk1_sf_rudder_upper_r", Kind.RudderTop, 1, new Vector3(3.5769f, 2.08f, -10.1105f), new Vector3(0.5874f, 0.7673f, 0.2575f), -30, 30),
        new("pwmk1_sf_rudder_lower_l", Kind.RudderLow, -1, new Vector3(-2.7821f, 1.0324f, -9.6489f), new Vector3(-0.435f, 0.5752f, -0.6927f), -30, 30),
        new("pwmk1_sf_rudder_lower_r", Kind.RudderLow, 1, new Vector3(2.7798f, 1.0315f, -9.6504f), new Vector3(0.4345f, 0.5756f, -0.6927f), -30, 30),
        new("pwmk1_sf_elevator_l", Kind.Elevator, -1, new Vector3(-2.7398f, 0.136f, -7.9063f), new Vector3(0.992f, 0.1263f, -0f), -25, 25),
        new("pwmk1_sf_elevator_r", Kind.Elevator, 1, new Vector3(2.7475f, 0.1349f, -7.9175f), new Vector3(0.9924f, -0.1231f, 0f), -25, 25),
    };

    const float Speed = 300;                                        // degrees per second a surface can move
    static readonly ConditionalWeakTable<Aircraft, Surfaces> all = new();

    readonly Transform[] parts = new Transform[hinges.Length];
    readonly float[] now = new float[hinges.Length];
    Quaternion before;
    Vector2 flameL, flameR;                                          // where the flames point, degrees: up, right
    internal const float Vector = 22;                               // degrees the thrust swings at most

    /// <summary>Thrust vectoring, only to be seen (0.30.0): how far the flame of
    /// the left (-1) or right engine is turned up and to the right.</summary>
    internal static Vector2 Thrust(Aircraft ac, int side) => ac && all.TryGetValue(ac, out var s) ? side < 0 ? s.flameL : s.flameR : Vector2.zero;
    float jerk;                                                    // how the pull changes
    Vector3 rate;                                                   // degrees per second: nose up, nose right, right wing down
    bool any;

    /// <summary>Every physics step in the air.</summary>
    internal static void Tick(Aircraft ac, float knots)
    {
        if (!all.TryGetValue(ac, out var s))
        {
            s = new Surfaces { before = ac.transform.rotation };
            foreach (var r in ac.GetComponentsInChildren<Renderer>(true))
                for (int i = 0; i < hinges.Length; i++)
                    if (r.name == hinges[i].Part) { s.parts[i] = r.transform; s.any = true; }
            if (!s.any) Entry.Log?.LogWarning("no control surfaces in the model");
            all.Add(ac, s);
        }
        if (s.any) s.Move(ac, knots);
    }

    void Move(Aircraft ac, float knots)
    {
        float dt = GameTime.fixedDeltaTime;
        if (dt <= 0) return;
        var turned = Quaternion.Inverse(before) * ac.transform.rotation;
        before = ac.transform.rotation;
        turned.ToAngleAxis(out float angle, out Vector3 about);
        if (angle > 180) angle -= 360;
        Vector3 w = float.IsNaN(about.x) || float.IsInfinity(about.x) ? Vector3.zero : about * (angle / dt);
        float was = rate.x;
        rate = Vector3.Lerp(rate, new Vector3(-w.x, w.y, -w.z), 1 - Mathf.Exp(-12 * dt));

        jerk = Mathf.Lerp(jerk, (rate.x - was) / dt, 1 - Mathf.Exp(-10 * dt));
        // the tailplanes work hard (0.30.0): they answer to half the turn the others need, kick at the start and end of a
        // pull, help in a flat turn, and hold the nose up when the aircraft is slow
        float pull = rate.x / 38 + Mathf.Clamp(jerk / 260, -.5f, .5f) + Mathf.Abs(rate.y) / 90 + .28f * Mathf.InverseLerp(600, 220, knots);

        // full deflection at a brisk turn; in calm air the surfaces still work a little against the bumps
        float t = (float)(GameTime.missionElapsedTime % 1000), up = rate.x / 80 + .035f * Mathf.Sin(t * 5.1f), right = rate.y / 45 + .03f * Mathf.Sin(t * 3.7f + 1), roll = rate.z / 130 + .035f * Mathf.Sin(t * 4.3f + 2);
        bool wild = Supermanoeuvre.Now(ac) != null;
        float slow = Mathf.InverseLerp(290, 190, knots);
        // nose up: the flames push the tail down, so they point up; a roll turns the two against each other
        float tilt = Mathf.Clamp(rate.x / 45 + Mathf.Clamp(jerk / 300, -.5f, .5f) + Mathf.Abs(rate.y) / 120, -1, 1), swing = Mathf.Clamp(rate.y / 40, -1, 1), twist = Mathf.Clamp(rate.z / 150, -.6f, .6f);
        flameL = Vector2.MoveTowards(flameL, Vector * Vector2.ClampMagnitude(new Vector2(tilt - twist, swing), 1), 160 * dt);
        flameR = Vector2.MoveTowards(flameR, Vector * Vector2.ClampMagnitude(new Vector2(tilt + twist, swing), 1), 160 * dt);
        for (int i = 0; i < hinges.Length; i++)
        {
            if (!parts[i]) continue;
            ref readonly var h = ref hinges[i];
            float want = h.Kind switch
            {
                Kind.Elevator => 25 * -pull - 13 * h.Side * roll,   // nose up: trailing edge up
                Kind.Canard => 25 * up,                             // and the canards the other way
                Kind.Aileron => 25 * -h.Side * roll,
                // the inner ones on the wing: flaps when slow, and in every turn too (0.31.1): with the ailerons in a roll, down in a pull
                Kind.Flap => wild ? 40 : Mathf.Max(32 * slow, 0) + 20 * -h.Side * roll + 18 * Mathf.Clamp(rate.x / 45, -.6f, 1),
                Kind.RudderTop => 30 * -right + (wild ? -16 * h.Side : 0),   // spread as an air brake while it swings round
                _ => 30 * -right
            };
            now[i] = Mathf.MoveTowards(now[i], Mathf.Clamp(want, h.Low, h.High), Speed * dt);
            var q = Quaternion.AngleAxis(-now[i], h.Axis);          // the package counts right-handed, Unity left-handed
            parts[i].localRotation = q;
            parts[i].localPosition = h.Pivot - q * h.Pivot;
        }
    }
}
