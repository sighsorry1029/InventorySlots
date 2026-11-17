using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly int SpearFlightLookKey = "sighsorry.InventorySlots.Appearance.ThrownSpear".GetStableHashCode();
    private static readonly Dictionary<ZNetView, SpearFlight> SpearFlights = new();
    private static Harmony? _spearThrowHarmony;
    private static bool _spearDrawErrorReported;

    private sealed class SpearFlight
    {
        internal readonly int Source, Look;
        internal readonly bool OtherPlayer;
        internal int DrawnLook;
        internal ObjectDB? Database;
        internal Dictionary<string, NativeTransmogPricing.Override>? Rules;
        internal SpearProjectileVisual? Visual;

        internal SpearFlight(int source, int look, bool otherPlayer)
        {
            Source = source;
            Look = look;
            OtherPlayer = otherPlayer;
        }
    }

    private static void InitializeSpearThrowAppearance()
    {
        if (_nativeHandAppearanceHarmony == null) return;
        var hooks = new Harmony(ModGUID + ".Appearance.ThrownSpears");
        try
        {
            InstallSpearThrowCapture(hooks);
            hooks.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "Update", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(UpdateSpearFlight)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(ZNetView), "OnDestroy", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(ForgetSpearFlight)));
            _spearThrowHarmony = hooks;
        }
        catch (Exception error)
        {
            hooks.UnpatchSelf();
            Log.LogWarning("Thrown spear appearance unavailable: " + error.GetBaseException().Message);
        }
    }

    private static void ShutdownSpearThrowAppearance()
    {
        ShutdownCopiedSpearAppearance();
        _spearThrowHarmony?.UnpatchSelf();
        _spearThrowHarmony = null;
        ResetSpearThrowCapture();
        foreach (var flight in SpearFlights.Values) RestoreSpearFlight(flight);
        SpearFlights.Clear();
        _spearDrawErrorReported = false;
    }

    private static void PublishSpearThrowAppearance(Projectile projectile, ZNetView view, int weaponHash,
        int committedHash, int localDisplayHash)
    {
        if (!NativeTransmogEnabled || weaponHash == 0 || !view.IsOwner() || view.GetZDO() is not { } zdo) return;
        if (committedHash == weaponHash) committedHash = 0;
        if (localDisplayHash == weaponHash) localDisplayHash = 0;
        if (committedHash == 0 && localDisplayHash == 0) return;

        // A single write identifies both the actual spear and its registered look. An unpaid
        // preview, including a preview of the original over a paid look, exists on this client only.
        if (committedHash != 0) zdo.Set(SpearFlightLookKey, ((long)weaponHash << 32) | (uint)committedHash);
        ForgetSpearFlight(view);
        var flight = new SpearFlight(weaponHash, localDisplayHash, false);
        SpearFlights.Add(view, flight);
        DrawSpearFlight(projectile, flight);
    }

    private static void UpdateSpearFlight(Projectile __instance, ZNetView ___m_nview)
    {
        if (!__instance.m_respawnItemOnHit || ReferenceEquals(___m_nview, null)) return;
        if (!SpearFlights.TryGetValue(___m_nview, out var flight))
        {
            if (!NativeTransmogEnabled || ___m_nview.GetZDO() is not { } zdo) return;
            // A peer may create the projectile before its appearance arrives. Unmarked
            // projectiles do not allocate state or search for equipment prefabs.
            long packed = zdo.GetLong(SpearFlightLookKey);
            if (packed == 0) return;
            int source = (int)(packed >> 32), look = unchecked((int)packed);
            if (source == 0 || look == 0 || source == look) return;
            // CreateNewZDO assigns the original spawner's session ID, even if network
            // ownership later transfers or the object streams back into the scene.
            flight = new SpearFlight(source, look, zdo.m_uid.UserID != ZDOMan.GetSessionID());
            SpearFlights.Add(___m_nview, flight);
        }
        DrawSpearFlight(__instance, flight);
    }

    private static void DrawSpearFlight(Projectile projectile, SpearFlight flight)
    {
        int look = NativeTransmogEnabled && !(flight.OtherPlayer && ShowOtherPlayersOriginalEquipment) ? flight.Look : 0;
        ObjectDB? db = look == 0 ? null : ObjectDB.instance;
        if (flight.DrawnLook == look && ReferenceEquals(flight.Database, db) && ReferenceEquals(flight.Rules, _transmogOverrides)) return;
        RestoreSpearFlight(flight);
        flight.DrawnLook = look;
        flight.Database = db;
        flight.Rules = _transmogOverrides;
        if (look == 0 || db == null) return;
        try
        {
            var sourcePrefab = db.GetItemPrefab(flight.Source);
            var lookPrefab = db.GetItemPrefab(look);
            if (sourcePrefab == null || lookPrefab == null) return;
            var source = GetNativeAppearancePrefabItem(sourcePrefab);
            var candidate = GetNativeAppearancePrefabItem(lookPrefab);
            if (IsOrdinaryThrowSpear(source) && IsOrdinaryThrowSpear(candidate) && IsNativeTransmogCompatible(source, candidate))
                TryShowSpearProjectileLook(projectile, lookPrefab, out flight.Visual);
        }
        catch (Exception error) { ReportSpearDrawError(error); }
    }

    private static void ForgetSpearFlight(ZNetView __instance)
    {
        if (SpearFlights.Count == 0 || !SpearFlights.TryGetValue(__instance, out var flight)) return;
        SpearFlights.Remove(__instance);
        RestoreSpearFlight(flight);
    }

    private static void RestoreSpearFlight(SpearFlight flight)
    {
        try { flight.Visual?.Restore(); }
        catch (Exception error) { ReportSpearDrawError(error); }
        flight.Visual = null;
    }

    private static void ReportSpearDrawError(Exception error)
    {
        if (_spearDrawErrorReported) return;
        _spearDrawErrorReported = true;
        Log.LogWarning("Using the original thrown spear model: " + error.GetBaseException().Message);
    }
}
