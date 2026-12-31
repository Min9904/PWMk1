using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using SeaPower;

namespace PWMk1;

/// <summary>
/// How many hits a PW-Mk1 can still take, behind its name: "PW-Mk.I [14/15]" (0.48.0). It stands wherever the game or another
/// mod prints the name: labels, lists, alerts, Sensor View. The names are the unit's own copy; the game writes them the same way when a mission names a unit.
/// </summary>
internal static class HpTag
{
    sealed class Shown { public int Left = -1; }
    static readonly ConditionalWeakTable<Aircraft, Shown> all = new();
    static readonly Regex tag = new(@"( \[\d+/\d+\])+$");           // a loaded save brings the old one along
    static readonly System.Reflection.MethodInfo changed = AccessTools.Method(typeof(ObjectBase), "NotifyPropertyChanged");
    static readonly System.Reflection.PropertyInfo formation = AccessTools.Property(typeof(UnitFormation), "InternalName");
    static readonly string[] names = { "ClassNameShort", "DisplayNameShort", "DisplayNameFull", "ClassName" };
    static bool failed;

    /// <summary>Every frame; it does something only after a hit.</summary>
    internal static void Tick(Aircraft ac)
    {
        if (failed || ac._obp == null) return;
        int left = HitPointsPatch.Left(ac);
        var s = all.GetOrCreateValue(ac);
        if (s.Left == left) return;
        s.Left = left;
        try
        {
            string With(string name) => string.IsNullOrEmpty(name) ? name : tag.Replace(name, "") + $" [{left}/{HitPointsPatch.HitsToKill}]";
            ac._obp._shortName = With(ac._obp._shortName);
            ac._obp._objectName = With(ac._obp._objectName);
            ac._obp._className = With(ac._obp._className);
            ac.Name.Value = With(ac.Name.Value);
            if (ac.Formation is { } group && group.LeaderStation?.UnitObject == ac) formation?.SetValue(group, With((string)formation.GetValue(group)));     // the list of formations has a copy of its leader's name
            if (changed != null) foreach (var n in names) changed.Invoke(ac, new object[] { n });
        }
        catch (Exception e) { failed = true; Entry.Log?.LogWarning("hit points at the name off: " + e); }
    }
}
