using System;
using System.Runtime.CompilerServices;
using SensorView;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Sensor View support (soft dependency): when Sensor View is installed and on, the PW-Mk1's effects are drawn in its view by a
/// Sensor View module (Mods tab: "PW-Mk1 effects", switch Show). Only this file uses Sensor View's types, and only after
/// SensorViewPoller saw its assembly loaded, so without Sensor View nothing here runs. Types stay internal (Anchor Chain scans
/// exported types only; Keel survives a type it cannot load).
/// </summary>
internal sealed class PwSensorViewModule : SensorViewModule
{
    SensorViewSetting<bool> show;

    public override string Name => "PW-Mk1 effects";
    public override string Description => "Draws the PW-Mk1's beams, orbs, flares, wakes, Cordium strike and crater in Sensor View's view.";

    public override void Settings(SensorViewSettings s)
    {
        show = s.Switch("Show", "Show PW-Mk1 effects", true,
            "The PW-Mk1 mod's own effects (railgun and gun beams, railgun spheres, flares, wakes, Cordium blasts, lightning, the Tsar Bomba " +
            "crater and the explosions it spawns), drawn where they are with their own colours. The red sky is left out.");
    }

    public override void DrawScreen(SensorViewScreen screen)
    {
        if (show != null && !show.Value) return;
        Camera cam = Camera.current;
        if (!cam) cam = screen.Info.Camera;
        SvEffects.Draw(cam);
    }

    /// <summary>The railgun's slugs on Sensor View's map (RailOnMap). In the view in the world their own effect is there.</summary>
    public override void Draw(SensorViewCanvas canvas)
    {
        if (RailOnMap.Count == 0 || show != null && !show.Value || !canvas.Camera || canvas.Camera == SensorViewApi.Info.Camera) return;
        foreach (var s in RailOnMap.Slugs)
        {
            if (!s.Shown) continue;
            Ribbon(canvas, s.From, s.To, RailOnMap.Tint(s, false), s.Size > 1 ? 4 : 2);
            if (s.Flying) Ribbon(canvas, s.Neck, s.To, RailOnMap.Tint(s, true), s.Size > 1 ? 8 : 4);
        }
    }

    static void Ribbon(SensorViewCanvas canvas, Vector3 a, Vector3 b, Color colour, float pixels)
    {
        canvas.Line(a, b, colour, colour);
        Vector3 side = Vector3.Cross(b - a, canvas.Camera.transform.forward).normalized * (pixels * .5f);
        if (side == Vector3.zero) return;
        Vector3 sa = side * canvas.PixelSize(a), sb = side * canvas.PixelSize(b);
        canvas.Triangle(a - sa, a + sa, b + sb, colour);
        canvas.Triangle(a - sa, b + sb, b - sb, colour);
    }

    public override void OnEvent(SensorViewEvent e)
    {
        if (e.Kind == SensorViewEventKind.MissionEnd) SvEffects.Forget();
    }
}

internal static class SensorViewLink
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Register() => SensorViewApi.RegisterModule("pwmk1.effects", new PwSensorViewModule());
}

/// <summary>Waits until every mod has started, then registers with Sensor View if it is loaded (any load order).</summary>
internal sealed class SensorViewPoller : MonoBehaviour
{
    int frames;

    internal static void Launch()
    {
        var go = new GameObject("PW-Mk1 Sensor View link") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<SensorViewPoller>();
    }

    void Update()
    {
        if (++frames < 3) return;
        bool loaded = false;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "SensorView") { loaded = true; break; }
        if (loaded)
        {
            try
            {
                SensorViewLink.Register();
                Entry.Log?.LogInfo("Sensor View found: PW-Mk1 effects show in its view (Mods tab, PW-Mk1 effects)");
            }
            catch (Exception e) { Entry.Log?.LogWarning("Sensor View link failed: " + e.Message); }
            Destroy(gameObject);
        }
        else if (frames > 600) Destroy(gameObject);
    }
}
