using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string SecondaryAttacksGuid = "sighsorry.SecondaryAttacks";
    private static Func<Attack, bool>? _secondaryAttacksCopiedThrow;
    private static Action? _unregisterCopiedSpearAppearance;

    private static bool IsSecondaryAttacksCopiedThrow(Attack attack) => _secondaryAttacksCopiedThrow?.Invoke(attack) == true;

    private static void InitializeCopiedSpearAppearance()
    {
        ShutdownCopiedSpearAppearance();
        if (!Chainloader.PluginInfos.TryGetValue(SecondaryAttacksGuid, out var info) || info.Instance == null) return;
        try { BindCopiedSpearAppearance(info.Instance.GetType().Assembly); }
        catch (Exception e) { Log.LogWarning("SecondaryAttacks spear appearance integration unavailable: " + e.GetBaseException().Message); }
    }

    private static void BindCopiedSpearAppearance(Assembly assembly)
    {
        var postfix = assembly.GetType("SecondaryAttacks.ProjectileSetupCopiedThrowVisualPatch")?
            .GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic, null,
                new[] { typeof(Projectile), typeof(ItemDrop.ItemData) }, null);
        var setup = AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.Setup),
            new[] { typeof(Character), typeof(UnityEngine.Vector3), typeof(float), typeof(HitData), typeof(ItemDrop.ItemData), typeof(ItemDrop.ItemData) });
        if (setup == null || postfix == null || Harmony.GetPatchInfo(setup)?.Postfixes.Any(
                p => p.owner == SecondaryAttacksGuid && p.PatchMethod == postfix) != true) return;

        var api = assembly.GetType("SecondaryAttacks.SpearThrowAppearance");
        var active = api?.GetMethod("IsCopiedThrow", new[] { typeof(Attack) });
        if (active?.IsStatic == true && active.ReturnType == typeof(bool))
            _secondaryAttacksCopiedThrow = (Func<Attack, bool>)active.CreateDelegate(typeof(Func<Attack, bool>));
        else
        {
            // Older SecondaryAttacks tracks copied bursts around their Setup calls. A cooldown fallback never enters this list.
            var visuals = assembly.GetType("SecondaryAttacks.CopiedThrowProjectileVisualSystem");
            var field = visuals?.GetField("ActiveCopiedThrowBursts", BindingFlags.Static | BindingFlags.NonPublic);
            var apply = visuals?.GetMethod("TryApplyToProjectileSetup", BindingFlags.Static | BindingFlags.NonPublic, null,
                new[] { typeof(Projectile), typeof(ItemDrop.ItemData) }, null);
            if (field?.FieldType == typeof(List<Attack>) && apply != null &&
                PatchProcessor.GetOriginalInstructions(postfix).Any(code => code.Calls(apply)) &&
                PatchProcessor.GetOriginalInstructions(apply).Any(code => code.LoadsField(field)) &&
                field.GetValue(null) is List<Attack> activeBursts)
                _secondaryAttacksCopiedThrow = activeBursts.Contains;
        }

        var register = api?.GetMethod("Register", new[] { typeof(Func<Player, ItemDrop.ItemData, int?>), typeof(Func<long, bool>) });
        if (_secondaryAttacksCopiedThrow == null || register?.IsStatic != true || register.ReturnType != typeof(Action)) return;
        _unregisterCopiedSpearAppearance = (Action)register.Invoke(null, new object[]
        {
            (Func<Player, ItemDrop.ItemData, int?>)CaptureCopiedSpearPreview,
            (Func<long, bool>)ShowOriginalCopiedSpear
        });
    }

    private static int? CaptureCopiedSpearPreview(Player player, ItemDrop.ItemData weapon) =>
        TryGetSpearThrowPreviewHash(player, weapon, out int hash) ? hash : null;

    private static bool ShowOriginalCopiedSpear(long throwerId) =>
        ShowOtherPlayersOriginalEquipment && NativeTransmogEnabled && Player.m_localPlayer is { } player &&
        player.GetPlayerID() != throwerId;

    private static void ShutdownCopiedSpearAppearance()
    {
        _secondaryAttacksCopiedThrow = null;
        var unregister = _unregisterCopiedSpearAppearance;
        _unregisterCopiedSpearAppearance = null;
        try { unregister?.Invoke(); }
        catch (Exception e) { Log.LogWarning("SecondaryAttacks spear appearance cleanup: " + e.GetBaseException().Message); }
    }
}
