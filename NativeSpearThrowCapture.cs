using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class SpearThrowLook
    {
        internal readonly Player Owner;
        internal readonly ItemData Weapon;
        internal readonly GameObject ProjectilePrefab;
        internal readonly int WeaponPrefab, Committed, Local;

        internal SpearThrowLook(Player owner, ItemData weapon, GameObject projectilePrefab, int weaponPrefab, int committed, int local)
        {
            Owner = owner;
            Weapon = weapon;
            ProjectilePrefab = projectilePrefab;
            WeaponPrefab = weaponPrefab;
            Committed = committed;
            Local = local;
        }
    }

    private static ConditionalWeakTable<Attack, SpearThrowLook> _spearThrows = new();
    private static readonly int CopiedSpearProjectileKey = "SecondaryAttacks_CopiedThrowProjectile".GetStableHashCode();
    private static bool _spearCaptureWarning;
    private static bool _spearLaunchHookAvailable;

    private static void InstallSpearThrowCapture(Harmony hooks)
    {
        MethodInfo start = AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.StartAttack), new[] { typeof(Character), typeof(bool) });
        MethodInfo burst = AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst", Type.EmptyTypes);
        if (start?.ReturnType != typeof(bool) || burst?.ReturnType != typeof(void))
            throw new MissingMethodException("Spear secondary attack and projectile burst");
        hooks.Patch(burst, transpiler: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(ObserveSpearProjectileCreation)) { priority = Priority.Last });
        hooks.Patch(start, postfix: new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(CaptureSpearThrow)));
    }

    private static void ResetSpearThrowCapture()
    {
        _spearThrows = new ConditionalWeakTable<Attack, SpearThrowLook>();
        _spearCaptureWarning = false;
        _spearLaunchHookAvailable = false;
    }

    private static bool IsOrdinaryThrowSpear(ItemData? item) =>
        item?.m_shared is { m_itemType: ItemData.ItemType.OneHandedWeapon, m_skillType: Skills.SkillType.Spears,
            m_animationState: ItemData.AnimationState.OneHanded, m_maxStackSize: 1 } && GetSpecialWeaponGroupId(item) == null;

    private static bool TryGetSpearThrowPreviewHash(Player player, ItemData weapon, out int hash)
    {
        hash = 0;
        if (!NativeTransmogEnabled || _nativeAppearanceShuttingDown || !ReferenceEquals(player.RightItem, weapon) ||
            FindNativeAppearancePreview(weapon) is not { } preview || preview.Channel != HandRuntime.Right ||
            preview.Cell != weapon.m_gridPos || !OwnsNativePreview(preview)) return false;
        if (preview.Key != NativeLookOriginal && preview.Hash != NativeTransmogKey(weapon).GetStableHashCode())
            hash = preview.Hash;
        return true;
    }

    private static void CaptureSpearThrow(Humanoid __instance, bool __1, bool __result, Attack? ___m_currentAttack,
        bool ___m_currentAttackIsSecondary)
    {
        // StartAttack sets both fields only after Attack.Start succeeds. The animation
        // trigger that consumes the real item happens later, possibly before its burst.
        if (!_spearLaunchHookAvailable || !__result || !__1 || !___m_currentAttackIsSecondary || ___m_currentAttack == null ||
            __instance is not Player player || !ReferenceEquals(player, Player.m_localPlayer) ||
            _nativeHandAppearanceHarmony == null || !NativeTransmogEnabled) return;
        try
        {
            Attack attack = ___m_currentAttack;
            _spearThrows.Remove(attack);
            ItemData weapon = player.RightItem;
            if (attack.m_attackType != Attack.AttackType.Projectile || !attack.m_consumeItem || !IsOrdinaryThrowSpear(weapon) ||
                attack.m_attackProjectile == null || weapon.m_dropPrefab == null || player.GetVisEquipment() is not { } visual ||
                GetLocalAppearanceZdo(visual, out _) == null) return;

            int original = NativeTransmogKey(weapon).GetStableHashCode();
            int committed = original, variant = 0;
            ResolveNativeAppearance(player, HandRuntime.Right, weapon, ref committed, ref variant);
            if (committed == original) committed = 0;
            int local = TryGetSpearThrowPreviewHash(player, weapon, out int preview) ? preview : committed;
            if (committed == 0 && local == 0) return;
            _spearThrows.Add(attack, new SpearThrowLook(player, weapon, attack.m_attackProjectile, original, committed, local));
        }
        catch (Exception error) { WarnSpearCapture(error); }
    }

    private static IEnumerable<CodeInstruction> ObserveSpearProjectileCreation(IEnumerable<CodeInstruction> instructions)
    {
        // Keep the original IProjectile.Setup call intact for the game and other mods.
        // Observe its completed root after vanilla writes it into the real weapon.
        var code = instructions.ToList();
        MethodInfo setup = AccessTools.DeclaredMethod(typeof(IProjectile), nameof(IProjectile.Setup));
        FieldInfo weapon = AccessTools.DeclaredField(typeof(Attack), "m_weapon");
        FieldInfo spawned = AccessTools.DeclaredField(typeof(ItemData), nameof(ItemData.m_lastProjectile));
        int setupIndex = code.FindIndex(i => i.Calls(setup));
        int store = code.FindIndex(setupIndex + 1, i => i.StoresField(spawned));
        _spearLaunchHookAvailable = setupIndex >= 0 && code.FindLastIndex(i => i.Calls(setup)) == setupIndex &&
            store >= setupIndex + 4 && code.FindLastIndex(i => i.StoresField(spawned)) == store &&
            code[store - 1].IsLdloc() && code[store - 2].LoadsField(weapon) && code[store - 3].opcode == OpCodes.Ldarg_0;
        if (!_spearLaunchHookAvailable)
        {
            WarnSpearCapture(new InvalidOperationException("Unrecognized FireProjectileBurst setup or projectile assignment"));
            return code;
        }
        code.InsertRange(store + 1, new[] {
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, weapon),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(OnSpearProjectileCreated)))
        });
        return code;
    }

    private static void OnSpearProjectileCreated(Attack attack, ItemData weapon)
    {
        if (weapon.m_shared?.m_skillType != Skills.SkillType.Spears ||
            !_spearThrows.TryGetValue(attack, out var look) || !ReferenceEquals(weapon, look.Weapon) ||
            !ReferenceEquals(Player.m_localPlayer, look.Owner)) return;
        try
        {
            if (!NativeTransmogEnabled || IsSecondaryAttacksCopiedThrow(attack) || weapon.m_lastProjectile == null ||
                !weapon.m_lastProjectile.TryGetComponent<Projectile>(out var projectile) || !projectile.m_respawnItemOnHit ||
                !ReferenceEquals(projectile.m_spawnItem, weapon) || !weapon.m_lastProjectile.TryGetComponent<ZNetView>(out var view) ||
                !view.IsOwner() || view.GetZDO() is not { } zdo || ZNetScene.instance == null ||
                ZNetScene.instance.GetPrefab(zdo.GetPrefab()) != look.ProjectilePrefab ||
                zdo.GetBool(CopiedSpearProjectileKey)) return;
            PublishSpearThrowAppearance(projectile, view, look.WeaponPrefab, look.Committed, look.Local);
        }
        catch (Exception error) { WarnSpearCapture(error); }
    }

    private static void WarnSpearCapture(Exception error)
    {
        if (_spearCaptureWarning) return;
        _spearCaptureWarning = true;
        Log.LogWarning("Could not capture thrown spear appearance: " + error.GetBaseException().Message);
    }
}
