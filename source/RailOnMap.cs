using System;
using System.Collections.Generic;
using MapControl;
using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// The slugs of the railguns on the maps (0.38.0): a line from the muzzle to the slug with a bright tip, which stays as long as the trail is deadly. On the game's tactical displays it is one
/// of the map's own lines (MapRenderable), on Sensor View's map it is drawn by our module (SensorViewLink.cs). A slug of the other side shows only while its aircraft is on the player's chart.
/// </summary>
internal static class RailOnMap
{
    const float Tip = 900 * BossWeapons.M;                  // length of the bright end

    internal sealed class Slug : MapRenderable
    {
        internal Vector3 From, To;
        internal float Size, Left = 1;                      // Left: 1 while it flies, down to 0 at the end of the trail
        internal bool Flying, Ours, Shown;
        internal readonly List<MapSourceSet> On = new();
        readonly List<GeoPosition> line = new() { default, default }, tip = new() { default, default };

        internal Vector3 Neck => Vector3.MoveTowards(To, From, Tip * Mathf.Sqrt(Size));

        internal void Place()
        {
            line[0] = new GeoPosition(From);
            line[1] = tip[1] = new GeoPosition(To);
            tip[0] = new GeoPosition(Neck);
            MarkDirty();
        }

        protected override void Render(MapRenderContext ctx)
        {
            var c = Tint(this, false);
            var stroke = Stroke(c, Size > 1 ? 4 : 2);
            ctx.Polyline(128).Pickable(false).Stroke(in stroke).Vertices(line);
            c = Tint(this, true);
            stroke = Stroke(c, Size > 1 ? 8 : 4);
            ctx.Polyline(128).Pickable(false).Stroke(in stroke).Vertices(tip).Visible(Flying);
        }

        static MapStroke Stroke(Color c, float wide) => new()
        {
            R = c.r, G = c.g, B = c.b, A = c.a, NightR = c.r, NightG = c.g, NightB = c.b, NightA = c.a, Thickness = wide, RoundCaps = true
        };
    }

    static readonly Dictionary<object, Slug> all = new();
    static bool failed;

    internal static IEnumerable<Slug> Slugs => all.Values;
    internal static int Count => all.Count;

    internal static Color Tint(Slug s, bool tip)
    {
        var c = s.Ours ? tip ? new Color(1, .97f, .75f) : new Color(1, .78f, .2f) : tip ? new Color(1, .8f, .75f) : new Color(1, .33f, .27f);
        c.a = tip ? 1 : .9f * s.Left;
        return c;
    }

    /// <summary>Every frame of a slug's life, places in the game's world. left: see Slug.Left.</summary>
    internal static void Show(object key, Vector3 from, Vector3 to, float size, Aircraft owner, bool flying, float left)
    {
        if (failed) return;
        try
        {
            if (!all.TryGetValue(key, out var s)) all.Add(key, s = new Slug { Size = size });
            if (owner)
            {
                s.Ours = owner._taskforce == Globals._playerTaskforce;
                s.Shown |= s.Ours || owner.GetMapVehicle(Globals._playerTaskforce) != null;
            }
            s.From = from;
            s.To = to;
            s.Flying = flying;
            s.Left = Mathf.Clamp01(left);
            if (!s.Shown) return;
            s.Place();
            var maps = Globals._mainGameViewModel?.Maps?.All;
            if (maps == null) return;
            foreach (var map in maps)
            {
                var set = map.DisplayMap?.Sources;
                if (set == null || !set.Add(s)) continue;   // false: it is there already
                if (!s.On.Contains(set)) s.On.Add(set);
            }
        }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("railgun on the map off: " + e); Clear(); }
    }

    internal static void Gone(object key)
    {
        if (!all.TryGetValue(key, out var s)) return;
        all.Remove(key);
        foreach (var set in s.On) try { set.Remove(s); } catch (Exception e) { Entry.Log?.LogWarning("railgun line: " + e.Message); }
    }

    static void Clear() { foreach (var key in new List<object>(all.Keys)) Gone(key); }
}
