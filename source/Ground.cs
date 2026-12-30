using SeaPower;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Where a railgun slug meets the ground (0.45.1). Until then it flew its whole 81.6 km whatever was in the way, through hills, the sea and the sea floor. All lengths here are in the
/// game's units; land units stand exactly on the height the game gives (measured: 0.2 m at most).
/// </summary>
internal static class Ground
{
    const float M = BossWeapons.M;
    internal const float Slack = 12 * M;                // so deep under the surface it still flies on: a flat shot at something on the ground would end short of it
    const float Fine = 100 * M, Coarse = 3000 * M;      // steps along the line; the game's own height grid is much wider than the fine one
    const float Unknown = -1000 * M;                    // sea floor where the game has no heights

    /// <summary>The ground or the sea floor under this point.</summary>
    internal static float Floor(Vector3 at)
    {
        float h = TerrainUtils.GetHeightAt(Utils.worldPositionFromUnityToLongLat(at, Globals._currentCenterTile));
        return h < -9000 ? Unknown : h;
    }

    internal static float Surface(Vector3 at, bool dive) => dive ? Floor(at) : Mathf.Max(0, Floor(at));

    /// <summary>
    /// Follows the line from <paramref name="safe"/>, which is known to be free, up to <paramref name="end"/>. True: it goes into the ground (or, without dive, the water) at
    /// <paramref name="stop"/>. The steps are as long as the height over the ground allows.
    /// </summary>
    internal static bool Meets(Vector3 from, Vector3 way, ref float safe, float end, bool dive, out float stop)
    {
        stop = end;
        for (int n = 0; safe < end && n < 4000; n++)
        {
            Vector3 at = from + way * safe;
            float high = at.y - Surface(at, dive);
            if (high >= -Slack) { safe += Mathf.Clamp(high * .7f, Fine, Coarse); continue; }
            float a = Mathf.Max(0, safe - Fine), b = safe;                                  // the last step may have been a long one, but then it began that high above the ground
            for (int i = 0; i < 8; i++)
            {
                float mid = (a + b) / 2;
                Vector3 p = from + way * mid;
                if (p.y - Surface(p, dive) < -Slack) b = mid; else a = mid;
            }
            stop = Mathf.Max(0, b - Mathf.Min(150 * M, Slack / Mathf.Max(.001f, Mathf.Abs(way.y))));       // back up to the surface, on a flat shot 150 m at most
            return true;
        }
        return false;
    }

    /// <summary>No hill between here and the target.</summary>
    internal static bool Clear(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float far = way.magnitude, safe = 0;
        return far < 300 * M || !Meets(from, way / far, ref safe, far - 200 * M, true, out _);
    }
}
