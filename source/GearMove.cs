using UnityEngine;

namespace PWMk1;

/// <summary>
/// How the parts of the landing gear move (0.31.0): one number p from 0 (up, doors shut) to 1 (down) gives the place of every part. Only sums here, nothing of the
/// game, so that tools/gear_poses can run exactly this code for the pictures and clearance numbers of tools/gear_check.py.
/// Same numbers as tools/gear.py. Metres, x to the right wing, y up, z nose; the legs move in planes of equal x, there a point is (height, forward).
/// </summary>
internal static class GearMove
{
    /// <summary>On = where the leg is hung up, Lean / Fold = its angle on the ground and folded (degrees from straight down, + = aft), Length = to the axle with the
    /// piston out, Travel = how far weight presses it in. Links by distance along and across the leg. Brace A (bay) - B (leg), jack C (bay) - D (leg).</summary>
    sealed class Leg
    {
        internal Vector2 On, A, B, C, D, H1, H2;
        internal float Length, Radius, Lean, Fold, Travel, Link, Knee, From, To;

        internal Vector2 Way => new(-Mathf.Cos(Lean * Mathf.Deg2Rad), -Mathf.Sin(Lean * Mathf.Deg2Rad));
        internal Vector2 Side => new Vector2(Mathf.Sin(Lean * Mathf.Deg2Rad), -Mathf.Cos(Lean * Mathf.Deg2Rad)) * (Fold > 0 ? 1 : -1);
        internal Vector2 At(Vector2 q) => On + q.x * Way + q.y * Side;
        internal Leg Later(float from, float to) { var l = (Leg)MemberwiseClone(); l.From = from; l.To = to; return l; }
    }

    static readonly Leg nose = new()
    {
        On = new(-.30f, 2.70f), Length = 2.14f, Radius = .28f, Lean = 0, Fold = -91.6f, Travel = .12f, Link = .245f, Knee = 1, From = .15f, To = .72f,
        A = new(-.40f, 4.15f), B = new(1.05f, .085f), C = new(0, 4.35f), D = new(.55f, .085f), H1 = new(1.40f, -.07f), H2 = new(1.86f, -.05f)
    };
    static readonly Leg left = new()
    {
        On = new(-.50f, -3.30f), Length = 1.874f, Radius = .39f, Lean = 7, Fold = 100, Travel = .15f, Link = .275f, Knee = -1, From = .17f, To = .79f,
        A = new(-.72f, -4.50f), B = new(.85f, .10f), C = new(-.10f, -4.90f), D = new(.60f, .10f), H1 = new(1.235f, .085f), H2 = new(1.755f, .06f)
    };
    static readonly Leg right = left.Later(.21f, .83f);             // the right leg follows a moment later

    /// <summary>A door of the right side; the left one is its mirror picture. Big = it shuts again when the wheels are out.</summary>
    readonly struct Door
    {
        internal readonly string Name; internal readonly Vector3 Pivot, Axis; internal readonly float Angle; internal readonly bool Big;
        internal Door(string name, Vector3 pivot, Vector3 axis, float angle, bool big) { Name = name; Pivot = pivot; Axis = axis; Angle = angle; Big = big; }
    }
    static readonly Door[] doors =
    {
        new("door_nose", new(.345f, -.4499f, 2.3f), new(0, -.0015f, 1), 100, false),
        new("door_bay", new(.345f, -.4532f, 4.305f), new(0, -.0918f, .9958f), 100, true),
        new("door_strip", new(1.93f, -.9375f, -4.615f), new(0, -.0371f, .9993f), -95, false),
        new("door_low", new(1.94f, -1.0698f, -5.64f), new(0, .1287f, .9917f), -97, true),
        new("door_up", new(2.4018f, -0.4943f, -5.64f), new(-0.084f, 0.0435f, 0.9955f), 52, true),
    };

    internal const float Seconds = 5;                               // for the whole way
    internal const float NoseRadius = .28f, MainRadius = .39f;
    const float Opened = .17f, Shutting = .84f;                     // the doors are open from here on; the big ones begin to shut there

    /// <summary>Where a part is, seen from its place in the model file: turned by Turn about the aircraft's origin, then shifted (metres).</summary>
    internal struct Pose { internal Quaternion Turn; internal Vector3 Shift; internal bool Shown; }

    static readonly string[] legParts = { "leg", "piston", "wheel", "link_up", "link_low", "brace_up", "brace_low", "jack", "rod" };
    internal const int LegParts = 9, DoorLeg = 27, FirstDoor = 29, Bays = 39, Count = 42;
    internal const int Shut = 41;                                   // all doors in one piece, shown while the gear is up
    internal static readonly string[] Names = MakeNames();

    static string[] MakeNames()
    {
        var n = new string[Count];
        for (int i = 0; i < LegParts; i++) { n[i] = "nose_" + legParts[i]; n[LegParts + i] = "main_" + legParts[i] + "_l"; n[2 * LegParts + i] = "main_" + legParts[i] + "_r"; }
        n[DoorLeg] = "door_leg_l"; n[DoorLeg + 1] = "door_leg_r";
        for (int i = 0; i < doors.Length; i++) { n[FirstDoor + 2 * i] = doors[i].Name + "_l"; n[FirstDoor + 2 * i + 1] = doors[i].Name + "_r"; }
        n[Bays] = "bay_legs"; n[Bays + 1] = "bay_wheels"; n[Shut] = "shut";
        return n;
    }

    static float Soft(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
    static Vector2 Turned(Vector2 v, float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return new(c * v.x - s * v.y, s * v.x + c * v.y); }

    /// <summary>The joint of two bars of equal length between a and b.</summary>
    static Vector2 Joint(Vector2 a, Vector2 b, float bar, float side)
    {
        Vector2 d = b - a;
        float r = d.magnitude;
        d /= r;
        return a + d * (r / 2) + side * Mathf.Sqrt(Mathf.Max(0, bar * bar - r * r / 4)) * new Vector2(-d.y, d.x);
    }

    static Pose Make(float angle, Vector2 shift) => new() { Turn = new Quaternion(Mathf.Sin(angle / 2), 0, 0, Mathf.Cos(angle / 2)), Shift = new Vector3(0, shift.x, shift.y), Shown = true };

    /// <summary>What was the line p0 - q0 starts in p1 now and points to q1.</summary>
    static Pose Line(Vector2 p0, Vector2 q0, Vector2 p1, Vector2 q1)
    {
        float a = Mathf.Atan2(q1.y - p1.y, q1.x - p1.x) - Mathf.Atan2(q0.y - p0.y, q0.x - p0.x);
        return Make(a, p1 - Turned(p0, a));
    }

    /// <summary>The places of all parts. weight 0 .. 1 = how far the pistons are pressed in, spin = how far the wheels have turned (radians, forward).</summary>
    internal static void Place(float p, float noseWeight, float mainWeight, float noseSpin, float mainSpin, Pose[] into)
    {
        Swing(nose, p, noseWeight, noseSpin, into, 0);
        Swing(left, p, mainWeight, mainSpin, into, LegParts);
        Swing(right, p, mainWeight, mainSpin, into, 2 * LegParts);
        into[DoorLeg] = into[LegParts];                             // these two doors sit on the legs
        into[DoorLeg + 1] = into[2 * LegParts];
        float small = Soft(p / Opened), big = Mathf.Min(small, 1 - Soft((p - Shutting) / (1 - Shutting)));
        for (int i = 0; i < doors.Length; i++)
        {
            ref readonly var d = ref doors[i];
            // in the file the small doors are open and the big ones shut
            float a = d.Angle * Mathf.Deg2Rad * (d.Big ? big : small - 1), s = Mathf.Sin(a / 2), c = Mathf.Cos(a / 2);
            into[FirstDoor + 2 * i] = Hinge(new Vector3(-d.Pivot.x, d.Pivot.y, d.Pivot.z), new Quaternion(d.Axis.x * s, -d.Axis.y * s, -d.Axis.z * s, c));
            into[FirstDoor + 2 * i + 1] = Hinge(d.Pivot, new Quaternion(d.Axis.x * s, d.Axis.y * s, d.Axis.z * s, c));
        }
        into[Bays] = into[Bays + 1] = into[Shut] = Make(0, default);
        if (p <= 0) for (int i = 0; i < Count; i++) into[i].Shown = false;
        into[Bays + 1].Shown = big > 0;
        into[Shut].Shown = p <= 0;
    }

    static Pose Hinge(Vector3 pivot, Quaternion q) => new() { Turn = q, Shift = pivot - q * pivot, Shown = true };

    static void Swing(Leg g, float p, float weight, float spin, Pose[] into, int at)
    {
        float a = (g.Fold - g.Lean) * Mathf.Deg2Rad * (1 - Soft((p - g.From) / (g.To - g.From)));
        Vector2 Moved(Vector2 q) => g.On + Turned(q - g.On, a);
        Vector2 still = g.On - Turned(g.On, a), rest = -g.Travel * g.Way;      // the file has the pistons pressed in
        Vector2 slide = Turned((1 - weight) * g.Travel * g.Way, a);
        into[at] = Make(a, still);
        into[at + 1] = Make(a, still + slide);
        Vector2 axle = g.At(new Vector2(g.Length, 0)) + rest;
        into[at + 2] = Make(a + spin, Moved(axle) + slide - Turned(axle, a + spin));
        // the two links that keep the piston from turning
        float side = Mathf.Sign(g.H1.y) * (g.Fold > 0 ? 1 : -1);
        Vector2 up = g.At(g.H1), low = g.At(g.H2) + rest, knee = Joint(up, low, g.Link, side), up1 = Moved(up), low1 = Moved(low) + slide, knee1 = Joint(up1, low1, g.Link, side);
        into[at + 3] = Line(up, knee, up1, knee1);
        into[at + 4] = Line(low, knee, low1, knee1);
        // the brace folds in its middle, straight when the leg is down
        Vector2 b = g.At(g.B), b1 = Moved(b), d = g.At(g.D), d1 = Moved(d);
        float half = (b - g.A).magnitude / 2 * 1.0005f;
        knee = Joint(g.A, b, half, g.Knee);
        knee1 = Joint(g.A, b1, half, g.Knee);
        into[at + 5] = Line(g.A, knee, g.A, knee1);
        into[at + 6] = Line(b, knee, b1, knee1);
        into[at + 7] = Line(g.C, d, g.C, d1);
        into[at + 8] = Line(d, g.C, d1, g.C);
    }
}
