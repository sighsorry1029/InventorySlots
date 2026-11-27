using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string AdmGuid = "sighsorry.AdditiveDamageModifier";
    private delegate bool AdmResistance(HitData.DamageType type, HitData.DamageModifier modifier, out float multiplier);
    private delegate bool AdmFall(out float cap, out float distance);
    private static AdmResistance? _admResistance;
    private static AdmFall? _admFall;

    // Soft dependency: bind once after ADM starts. Its live answers (including false) are
    // deliberately not cached: server settings can change, and PoV hands off resistance only.
    private static void InitializeAdmStatsCompatibility()
    {
        if (!Chainloader.PluginInfos.TryGetValue(AdmGuid, out var plugin) || ReferenceEquals(plugin.Instance, null)) return;
        try
        {
            var api = plugin.Instance.GetType().Assembly.GetType("AdditiveDamageModifier.StatsApi", false);
            if (api?.IsPublic != true) return; // Older ADM has no read API.
            _admResistance = BindAdmQuery<AdmResistance>(api, "TryGetPlayerResistance");
            _admFall = BindAdmQuery<AdmFall>(api, "TryGetFallDamageStats");
        }
        catch (Exception e) { Log.LogWarning($"ADM Stats API unavailable: {e.Message}"); }
    }

    private static T? BindAdmQuery<T>(Type api, string name) where T : Delegate
    {
        try
        {
            var args = typeof(T).GetMethod("Invoke")!.GetParameters();
            var method = api.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, null,
                args.Select(p => p.ParameterType).ToArray(), null);
            if (method == null || method.ReturnType != typeof(bool) ||
                !method.GetParameters().Select(p => p.IsOut).SequenceEqual(args.Select(p => p.IsOut))) return null;
            return (T)Delegate.CreateDelegate(typeof(T), method);
        }
        catch (Exception e) { Log.LogWarning($"ADM Stats: cannot bind {name}: {e.Message}"); return null; }
    }

    private static bool TryGetAdmPlayerResistance(HitData.DamageType type, HitData.DamageModifier modifier, out float damageTakenMultiplier)
    {
        try
        {
            if (_admResistance != null && _admResistance(type, modifier, out damageTakenMultiplier) &&
                damageTakenMultiplier >= 0f && damageTakenMultiplier <= float.MaxValue) return true;
        }
        catch (Exception e) { _admResistance = null; Log.LogWarning($"ADM resistance display disabled: {e.Message}"); }
        damageTakenMultiplier = 1f;
        return false;
    }

    private static bool TryGetAdmFallDamageStats(out float maxBaseDamage, out float capDistanceMeters)
    {
        try
        {
            if (_admFall != null && _admFall(out maxBaseDamage, out capDistanceMeters) &&
                maxBaseDamage > 0f && maxBaseDamage <= float.MaxValue && capDistanceMeters > 0f && capDistanceMeters <= float.MaxValue) return true;
        }
        catch (Exception e) { _admFall = null; Log.LogWarning($"ADM fall damage display disabled: {e.Message}"); }
        maxBaseDamage = capDistanceMeters = 0f;
        return false;
    }
}
