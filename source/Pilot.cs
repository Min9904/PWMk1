using System;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// How the computer's PW-Mk1 flies (0.48.0). It comes in with the nose on its target, breaks away hard to a side, up or down
/// to the water, and comes back from somewhere else; it chases aircraft and stays on their tail, flies like mad while anybody aims at it, and gives itself and its target less and
/// less rest the more hits it has taken. It rolls into its turns and pulls, as a pilot does, where the player's jet is turned by the autopilot.
/// Plain mathematics in metres, relative to the aircraft, without a call into the engine: tools/pilot flies it without the game. Brain picks the target and the weapons.
/// </summary>
internal sealed class Pilot
{
    internal enum Move { Run, Break, Shake }

    /// <summary>What it sees at this step. Metres and m/s, the target relative to the aircraft; Height above the sea.</summary>
    internal struct View
    {
        internal Vector3 Ahead, Up, Target, TargetSpeed;
        internal float Speed, Height, Top, Health, Threat, Keep;          // Top: its highest speed; Health 1 to 0; Threat: seconds until the next missile is here, infinite = none; Keep: no nearer than this to a ship that shoots at aircraft
        internal bool Air, Targeted, Ready, Close;                         // the target flies; somebody aims at it or has fired; a BML-U salvo waits for the nose to point at the target; Close: near the fight, or a missile is nearly here
        internal Func<Vector3, float> Ground;                       // height of the surface at this place relative to the aircraft, over the sea
        internal double Now;
        internal float Step;
    }

    // ---- balance ----
    internal const float Turn = 120, Build = 420, Roll = 320;       // degrees a second; how fast a turn builds up, each second; roll
    internal const float Wild = 140, WildBuild = 550, WildRoll = 380;          // the same while it dodges
    internal const float Guns = 9000;                               // from here on the nose stays on a ship
    const float PullOut = 2.2f, Spare = 2600, Clear = 110, Deck = 150;                            // never lower over the ground; height of a run-out at the water
    const float Slow = 150;                                         // slower than this an aircraft is attacked like a ship

    internal Move Now { get; private set; } = Move.Run;
    internal float Wanted { get; private set; }                     // the speed it wants, m/s
    internal int Passes;                                            // for tests

    readonly System.Random dice;
    double since = -1, circling = -1, hunted = -1, turned = -1;
    float away, heading, slope, level;                              // of the break: how far, which way (degrees), how steep, at which height it levels off
    float run = 2500;                                               // height of the next run at a ship
    float rate, side = 1;
    double jinked = -1, pointed = -1, free = -1;                    // since when: this swerve, the nose on the target for a salvo; until when no salvo is waited for
    float swerve, turnedBy, round; bool wild, resting;                       // length of this swerve in seconds, how far off its way, and to which side
    internal bool Dodging => wild;

    internal Pilot(int seed) { dice = new System.Random(seed); }
    float Pick(float a, float b) => a + (b - a) * (float)dice.NextDouble();

    internal void Reset() { Now = Move.Run; circling = since = hunted = turned = jinked = pointed = free = -1; }

    /// <summary>One physics step: the new nose and top of the aircraft.</summary>
    internal void Fly(in View v, float calm, out Vector3 ahead, out Vector3 up)
    {
        if (since > v.Now) Reset();                                 // an older save
        Vector3 way = v.Air && v.TargetSpeed.magnitude > Slow ? Chase(v) : Strike(v);
        way = Dodge(v, way);
        way = OverGround(v, Around(v, way));
        Steer(v, way, calm, out ahead, out up);
    }

    static float Flat(Vector3 a) => Mathf.Sqrt(a.x * a.x + a.z * a.z);
    static Vector3 Level(Vector3 a) { a.y = 0; return a.sqrMagnitude > 1e-6f ? a.normalized : new Vector3(0, 0, 1); }
    static float Angle(Vector3 a, Vector3 b) => Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized, b.normalized), -1, 1)) * Mathf.Rad2Deg;
    static Vector3 Way(float heading, float slope)
    {
        float h = heading * Mathf.Deg2Rad, s = slope * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(h) * Mathf.Cos(s), Mathf.Sin(s), Mathf.Cos(h) * Mathf.Cos(s));
    }

    // ---- ships, land targets, helicopters ----

    Vector3 Strike(in View v)
    {
        circling = -1;
        float flat = Flat(v.Target);
        Wanted = v.Top;
        if (Now == Move.Break)
        {
            if (flat < away && v.Now - since < 25) return Leave(v);
            Now = Move.Run;
            run = Pick(700, 3800);
        }
        float pass = Mathf.Max(v.Keep, Mathf.Lerp(700, 1300, v.Health));
        bool past = flat < 3 * Mathf.Min(pass, 1300) && Vector3.Dot(Level(v.Ahead), Level(v.Target)) < 0;
        if (flat < pass || past)
        {
            Begin(v, v.Keep + Pick(6000, 10000) * Mathf.Lerp(.5f, 1, v.Health));
            return Leave(v);
        }
        if (flat < v.Keep + Guns) return v.Target.normalized;                // nose on it, down to the pass
        float slopeTo = Mathf.Atan2(run + v.Target.y, 4000) * Mathf.Rad2Deg;
        return Way(Mathf.Atan2(v.Target.x, v.Target.z) * Mathf.Rad2Deg, Mathf.Clamp(slopeTo, -35, 40));
    }

    // ---- aircraft ----

    Vector3 Chase(in View v)
    {
        float far = v.Target.magnitude, off = Angle(v.Ahead, v.Target), his = v.TargetSpeed.magnitude;
        Wanted = v.Top;
        // somebody sits on its tail: it brakes and throws itself from side to side until he has gone past
        bool behind = far < 3500 && Hunted(v);
        if (!behind) hunted = -1;
        else if (hunted < 0 || hunted > v.Now) hunted = v.Now;
        if (Now != Move.Shake && behind && v.Now - hunted > 1.2) { Now = Move.Shake; since = v.Now; turned = -1; Passes++; }
        if (Now == Move.Shake)
        {
            if (v.Now - since < 5 && off > 70) return Scissors(v);
            Now = Move.Run;
            hunted = circling = -1;
        }
        if (Now == Move.Break)
        {
            if (far < away && v.Now - since < 6 && !(v.Now - since > .7 && off < 35 && far > 700)) return Leave(v);      // it has come round in front of the nose: no need to go any farther
            Now = Move.Run;
            circling = -1;
        }
        // too close, or it has just gone past: out, and back in
        if (far < 350 || far < 1500 && off > 75) { Begin(v, Pick(3500, 7500) * Mathf.Lerp(.6f, 1, v.Health)); return Leave(v); }
        // going round and round with it: out of the circle
        if (off < 40 || far > 8000) circling = -1;
        else if (circling < 0 || circling > v.Now) circling = v.Now;
        else if (v.Now - circling > 7) { Begin(v, Pick(5000, 8000)); return Leave(v); }

        // on its tail: no faster than needed to stay 700 m behind it
        if (far < 5000 && off < 60 && Vector3.Dot(v.Ahead, v.TargetSpeed / his) > .4f) Wanted = Mathf.Clamp(his + (far - 700) * .22f, 180, v.Top);
        float lead = Mathf.Min(far / Mathf.Max(v.Speed, 200) * .5f, 4);
        Vector3 aim = v.Target + v.TargetSpeed * lead;
        if (far < 2000 && Vector3.Dot(v.Ahead, v.TargetSpeed / his) < -.5f) aim += Vector3.Cross(Vector3.up, Level(v.Target)) * 90;      // nose to nose: past it on the right, not through it
        return aim.normalized;
    }

    Vector3 Scissors(in View v)
    {
        Wanted = 230;
        if (turned < 0 || turned > v.Now || v.Now - turned > 1.3)
        {
            turned = v.Now;
            side = -side;
            heading = Mathf.Atan2(v.Ahead.x, v.Ahead.z) * Mathf.Rad2Deg + side * Pick(80, 140);
            slope = Pick(-20, 45);
        }
        return Way(heading, slope);
    }

    // ---- the break ----

    void Begin(in View v, float distance)
    {
        Now = Move.Break;
        Passes++;
        since = v.Now;
        away = distance;
        side = dice.Next(2) == 0 ? 1 : -1;
        heading = Mathf.Atan2(v.Ahead.x, v.Ahead.z) * Mathf.Rad2Deg + side * Pick(25, 110);
        float surface = v.Ground(Vector3.zero);
        switch (dice.Next(3))
        {
            case 0: slope = Pick(35, 65); level = surface + Pick(3000, 6500); break;                    // up, and over
            case 1: slope = v.Height - surface > 600 ? -30 : -10; level = surface + Deck; break;         // down to the water
            default: slope = Pick(5, 15); level = v.Height + Pick(100, 600); break;                      // a flat, hard turn
        }
    }

    Vector3 Leave(in View v)
    {
        float left = level - v.Height, rise = Mathf.Clamp(left / (Mathf.Max(v.Speed, 100) * 1.2f), -1, 1), most = Mathf.Abs(slope);
        return Way(heading, Mathf.Clamp(Mathf.Asin(rise) * Mathf.Rad2Deg, -most, most));
    }

    // ---- being shot at ----

    /// <summary>A fighter is behind it with the nose on it.</summary>
    static bool Hunted(in View v) => v.Air && v.TargetSpeed.magnitude > Slow && v.Target.magnitude < 6000 && Vector3.Dot(v.Ahead, v.Target) < 0 && Angle(v.TargetSpeed, -v.Target) < 30;

    /// <summary>
    /// Somebody aims at it: it swerves to another side every one to three seconds, 11 to 29 degrees off its way (a quarter
    /// of what it was at first: every half second, up to 115 degrees, nothing ever hit it). All in all it still gets where it wants to go, and its railguns, spheres and STDMs fire in any direction meanwhile. For a BML-U salvo the nose comes round
    /// to the target for a moment, unless a missile is about to hit.
    /// </summary>
    Vector3 Dodge(in View v, Vector3 way)
    {
        wild = v.Targeted || v.Threat < 25 || Hunted(v);
        if (!wild) { jinked = pointed = -1; return way; }
        if (Now == Move.Shake) return way;
        if (free > v.Now + 4) free = -1;
        if (v.Ready && v.Threat > 2.5f && v.Now > free)
        {
            if (pointed < 0 || pointed > v.Now) pointed = v.Now;
            if (v.Now - pointed < 1.6) { jinked = -1; return v.Target.normalized; }
            free = v.Now + 3;                                       // it does not get the shot off: on with the dodging
        }
        pointed = -1;
        if (jinked < 0 || jinked > v.Now || v.Now - jinked > swerve)
        {
            // Far from the fight it swerves a quarter as often: one swerve, then three times as long straight on.
            // The dodge that counts is the one at the last moment (Supermanoeuvre).
            jinked = v.Now;
            resting = !v.Close && !resting;
            if (resting) { swerve = 3 * Mathf.Max(swerve, 1.2f); turnedBy = 0; }
            else { swerve = Pick(1.2f, 2.6f); turnedBy = Pick(11, 29); }
            round += Pick(100, 260);                                // never the same side twice
            if (round > 360) round -= 360;
        }
        Vector3 a = Vector3.Cross(way, Mathf.Abs(way.y) < .95f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(way, a);
        float r = round * Mathf.Deg2Rad, t = turnedBy * Mathf.Deg2Rad;
        return (way * Mathf.Cos(t) + (a * Mathf.Cos(r) + b * (Mathf.Sin(r) * .8f)) * Mathf.Sin(t)).normalized;
    }

    // ---- the ground ----

    /// <summary>
    /// A turn straight back goes the short way, and that can be nose down through the vertical. With height to spare it may (a split S); lower down it goes round the side, 80 degrees at a time.
    /// </summary>
    static Vector3 Around(in View v, Vector3 way)
    {
        if (v.Height - v.Ground(Vector3.zero) > Spare) return way;
        Vector3 on = Level(v.Ahead), to = Level(way);
        float turn = Angle(on, to);
        if (turn < 80) return way;
        float hand = on.z * to.x - on.x * to.z >= 0 ? 1 : -1, flat = Mathf.Sqrt(Mathf.Max(0, 1 - way.y * way.y));
        on = Spin(on, Vector3.up, hand * 80);
        return new Vector3(on.x * flat, way.y, on.z * flat);
    }

    static readonly float[] Seconds = { 0, .5f, 1, 1.75f, 2.5f, 4, 6 };

    static Vector3 OverGround(in View v, Vector3 way)
    {
        Vector3 on = Level(v.Ahead), to = Level(way);
        float speed = Mathf.Max(v.Speed, 100), least = -.95f;
        foreach (float t in Seconds)
        {
            float far = speed * t, high = Mathf.Max(v.Ground(on * far), v.Ground(to * far));
            // How steep it must fly to be Clear above that place. A dive counts with PullOut seconds at least: that long it takes to roll upright, pull and level off.
            float need = high + Clear - v.Height;
            least = Mathf.Max(least, need / (speed * Mathf.Max(t, need > 0 ? 1 : PullOut)));
        }
        least = Mathf.Min(least, .95f);
        if (way.y >= least) return way;
        float flat = Mathf.Sqrt(1 - least * least);
        return new Vector3(to.x * flat, least, to.z * flat);
    }

    // ---- stick ----

    static Vector3 Spin(Vector3 a, Vector3 axis, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return a * c + Vector3.Cross(axis, a) * s + axis * (Vector3.Dot(axis, a) * (1 - c));
    }

    /// <summary>It rolls until the top of the aircraft points into the turn and pulls the harder the closer it is to that. With the nose on its way the wings come level.</summary>
    void Steer(in View v, Vector3 way, float calm, out Vector3 ahead, out Vector3 up)
    {
        ahead = v.Ahead.normalized;
        up = (v.Up - ahead * Vector3.Dot(v.Up, ahead)).normalized;
        float dt = v.Step;
        if (dt <= 0) return;
        float off = Angle(ahead, way);
        Vector3 into = way - ahead * Vector3.Dot(way, ahead);
        into = into.sqrMagnitude > 1e-8f ? into.normalized : up;

        Vector3 sky = Vector3.up - ahead * ahead.y;                 // short when it flies straight up or down: then it keeps its bank
        Vector3 top = sky * 1.2f + into * Mathf.Min(off / 7, 6) + up * .05f;
        top -= ahead * Vector3.Dot(top, ahead);
        if (top.sqrMagnitude > 1e-6f)
        {
            top = top.normalized;
            float bank = Angle(up, top);
            if (Vector3.Dot(Vector3.Cross(up, top), ahead) < 0) bank = -bank;
            up = Spin(up, ahead, Mathf.Clamp(bank * (1 - Mathf.Exp(-7 * dt)), -(wild ? WildRoll : Roll) * dt, (wild ? WildRoll : Roll) * dt));
        }

        float pull = Mathf.Lerp(.4f, 1, Mathf.Clamp01(Vector3.Dot(up, into) * 1.2f));
        float most = (wild ? Wild : Turn) * pull * Mathf.Lerp(.25f, 1, calm);
        rate = Mathf.Min(rate + (wild ? WildBuild : Build) * dt, most);
        float step = Mathf.Min(rate * dt, off * (1 - Mathf.Exp(-6 * dt)));
        rate = step / dt;
        if (step < 1e-4f) return;
        Vector3 axis = Vector3.Cross(ahead, into);
        if (axis.sqrMagnitude < 1e-8f) return;
        axis = axis.normalized;
        ahead = Spin(ahead, axis, step).normalized;
        up = Spin(up, axis, step);
        up = (up - ahead * Vector3.Dot(up, ahead)).normalized;
    }
}
