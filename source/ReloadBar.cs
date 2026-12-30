using System;
using System.Collections.Generic;
using HarmonyLib;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace PWMk1;

/// <summary>
/// Reloads on the weapon bar (0.26.0). The game
/// shows them only as a text in the tooltip. Here each cell of the PW-Mk1's bar fills from left to right while its weapon reloads,
/// with the seconds left in front of the name, and fades when it is ready. Two parts are added to the cell the game has made; the
/// name moves aside if there is no room for the timer. Nothing of the game's own is replaced.
/// </summary>
internal sealed class ReloadBar : MonoBehaviour
{
    const float FadeIn = .15f, FadeOut = .45f;        // real seconds
    const float Gap = 4, Edge = 5, Info = 14;         // Info: the (i) at the right end

    const string Mine = "PwReloadPart";

    sealed class Cell
    {
        internal WeaponEntry Entry;
        internal Noesis.Grid Box;
        internal Border Fill;
        internal ScaleTransform Width;
        internal TextBlock Timer;
        internal FrameworkElement Label;                // the game's row with the number and the name
        internal TranslateTransform Aside;
        internal float Shown, Part;
        internal int Seconds = -1;
    }

    static readonly List<Cell> cells = new();
    static object model;
    static ContentControl host;
    static float look;

    internal static void Launch()
    {
        var go = new GameObject("PW-Mk1 reload bar") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<ReloadBar>();
    }

    void LateUpdate()
    {
        try { Tick(); }
        catch (Exception e)
        {
            Entry.Log?.LogWarning("reload bar off: " + e);
            enabled = false;
        }
    }

    static void Tick()
    {
        var view = MainGameView.Instance;
        if (view == null || Singleton<RenderPosition>.Instance?.getSelectedObject() is not Aircraft pw || !Entry.IsPw(pw.Ap)) { Forget(); return; }
        if (host == null || !host.IsLoaded) host = FindHost(view);
        if (host?.Content is not ObjectEffectorsViewModel now) { Forget(); return; }
        // a new selection brings a new model; the game can also rebuild single cells
        if (now != model || cells.Count != Weapons(now) && Time.unscaledTime > look || cells.Exists(c => !c.Box.IsLoaded))
        {
            Forget();
            model = now;
            look = Time.unscaledTime + .5f;
            Collect(host);
        }
        foreach (var c in cells) Draw(c);
    }

    /// <summary>Only entries with ammunition get a bar. Teleport has none: counted in, the bar was built again on top of itself twice a second (0.45.1).</summary>
    static int Weapons(ObjectEffectorsViewModel list)
    {
        int n = 0;
        foreach (var e in list.WeaponEntries) if (e is WeaponEntry { IsAmmoEntry: true }) n++;
        return n;
    }

    static void Forget()
    {
        cells.Clear();
        model = null;
    }

    static ContentControl FindHost(DependencyObject from)
    {
        if (from is ContentControl c && c.Content is ObjectEffectorsViewModel) return c;
        if (from is not Visual v) return null;
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(v); i < n; i++)
            if (FindHost(VisualTreeHelper.GetChild(v, i)) is { } found) return found;
        return null;
    }

    static void Collect(Visual from)
    {
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(from); i < n; i++)
        {
            if (VisualTreeHelper.GetChild(from, i) is not Visual child) continue;
            if (child is Noesis.Grid g && g.DataContext is WeaponEntry { IsAmmoEntry: true } entry) Add(g, entry);
            else Collect(child);
        }
    }

    static void Add(Noesis.Grid box, WeaponEntry entry)
    {
        for (int i = box.Children.Count - 1; i >= 0; i--)                                       // never two bars in one cell
            if (box.Children[i] is FrameworkElement { Name: Mine }) box.Children.RemoveAt(i);
        var c = new Cell { Entry = entry, Box = box, Width = new ScaleTransform(0, 1), Aside = new TranslateTransform(0, 0) };
        c.Fill = new Border
        {
            Name = Mine,
            Background = new SolidColorBrush(Noesis.Color.FromArgb(120, 0x27, 0x7d, 0xcd)),       // the game's own blue
            BorderBrush = new SolidColorBrush(Noesis.Color.FromArgb(255, 0x9c, 0xd2, 0xff)),
            BorderThickness = new Thickness(0, 0, 0, 2),
            RenderTransform = c.Width,
            IsHitTestVisible = false,
            Opacity = 0
        };
        c.Timer = new TextBlock
        {
            Name = Mine,
            HorizontalAlignment = Noesis.HorizontalAlignment.Left,
            VerticalAlignment = Noesis.VerticalAlignment.Center,
            Margin = new Thickness(Edge, 0, 0, 0),
            Foreground = new SolidColorBrush(Noesis.Color.FromArgb(255, 255, 255, 255)),
            IsHitTestVisible = false,
            Opacity = 0
        };
        c.Label = Row(box, entry);
        if (c.Label != null) c.Label.RenderTransform = c.Aside;
        box.Children.Insert(0, c.Fill);
        box.Children.Add(c.Timer);
        cells.Add(c);
    }

    /// <summary>The game's row in the cell that holds the number and the name.</summary>
    static FrameworkElement Row(Visual from, WeaponEntry entry)
    {
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(from); i < n; i++)
        {
            if (VisualTreeHelper.GetChild(from, i) is not Visual child) continue;
            if (child is TextBlock t && t.Text == entry.Label as string) return VisualTreeHelper.GetParent(t) as FrameworkElement;
            if (Row(child, entry) is { } row) return row;
        }
        return null;
    }

    /// <summary>How far the name has to move to the right to leave room for the timer, without reaching the (i).</summary>
    static float Room(Cell c)
    {
        if (c.Label is not Panel row) return 0;
        float text = 5;                                                                          // the gap between number and name
        for (int i = 0; i < row.Children.Count; i++) if (row.Children[i] is TextBlock t) text += t.ActualWidth;
        float free = (c.Box.ActualWidth - text) / 2;
        return Mathf.Clamp(Edge + c.Timer.ActualWidth + Gap - free, 0, Mathf.Max(0, free - Info));
    }

    /// <summary>
    /// What can be fired now (0.31.1). The game adds up what is loaded and what is in the magazine, and the
    /// PW-Mk1's magazines are full again at once. -1: a weapon whose stores do run out; there the game's number is right.
    /// </summary>
    internal static int Ready(WeaponEntry entry)
    {
        int sum = 0;
        bool ours = false;
        foreach (var s in entry.WeaponSystems)
        {
            if (s is not WeaponSystem w || w._vwp?._systemName is not ("PWMk1_AAM" or "PWMk1_VLS" or "PWMk1_RAILGUN" or "PWMk1_ORB" or Spheres.BlameId or "PWMk1_406" or SuperRail.Id)) continue;
            ours = true;
            if (w is WeaponSystemLauncher l) sum += l.getNumberOfAmmunitionInAllContainers();
            else if (w is WeaponSystemGun g && !g._isReloading) sum += g._sharedLoadedAmmoCount * (Spheres.Of(w._vwp._systemName)?.Count ?? 1);
        }
        return ours ? sum : -1;
    }

    static void Draw(Cell c)
    {
        int ready = Ready(c.Entry);
        if (ready >= 0 && c.Entry.AmmoAmount != ready) c.Entry.AmmoAmount = ready;
        bool on = Left(c.Entry, out float left, out float whole);
        if (on)
        {
            c.Part = 1 - Mathf.Clamp01(left / whole);
            int s = Mathf.Max(1, Mathf.CeilToInt(left));
            if (s != c.Seconds) c.Timer.Text = (c.Seconds = s) + "s";
        }
        else if (c.Shown > 0) c.Part = Mathf.MoveTowards(c.Part, 1, Time.unscaledDeltaTime * 4);   // full while it fades
        else return;
        c.Shown = Mathf.MoveTowards(c.Shown, on ? 1 : 0, Time.unscaledDeltaTime / (on ? FadeIn : FadeOut));
        c.Width.ScaleX = c.Part;
        c.Fill.Opacity = c.Shown;
        c.Timer.Opacity = on ? c.Shown : c.Shown * c.Shown;
        c.Aside.X = Room(c) * Mathf.SmoothStep(0, 1, c.Shown);
    }

    /// <summary>The reload that is over first among the entry's launchers or guns.</summary>
    static bool Left(WeaponEntry entry, out float left, out float whole)
    {
        left = float.MaxValue;
        whole = 1;
        foreach (var s in entry.WeaponSystems)
        {
            if (s is not WeaponSystem w || w._vwp == null || w.Inoperable.Value || w._isOffline || w._isEmpty) continue;
            float all = w._vwp._magazineReloadTime, rest = w._remainingReloadTime;
            if (w._vwp._systemName == "PWMk1_EUFB") continue;          // nothing is reloaded: the second bomb hangs there already (0.29.0)
            if (!w._isReloading || all <= 0 || rest <= 0 || rest >= left) continue;
            left = rest;
            whole = all;
        }
        return left < float.MaxValue;
    }
}

[HarmonyPatch(typeof(WeaponEntry), nameof(WeaponEntry.AmmoAmount), MethodType.Setter)]
internal static class ReadyCountPatch
{
    static void Prefix(WeaponEntry __instance, ref int value)
    {
        if (__instance.objectBase is not Aircraft pw || !Entry.IsPw(pw.Ap) || __instance.WeaponSystems == null) return;
        int ready = ReloadBar.Ready(__instance);
        if (ready >= 0) value = ready;
    }
}
