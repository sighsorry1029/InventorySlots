using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

internal static class SpearThrowCaptureChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    internal static void CheckSnapshot(Type plugin, Player player, object view)
    {
        var prefab = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        ItemData Spear(string name) => new() { m_shared = new ItemData.SharedData
            { m_name = name, m_maxStackSize = 1, m_itemType = ItemData.ItemType.OneHandedWeapon,
              m_skillType = Skills.SkillType.Spears, m_animationState = ItemData.AnimationState.OneHanded }, m_dropPrefab = prefab };
        ItemData target = Spear("SmokeFlint"), applied = Spear("SmokeBronze"), draft = Spear("SmokeGold");
        var launch = AccessTools.DeclaredMethod(plugin, "CaptureSpearThrow");
        var table = AccessTools.DeclaredField(plugin, "_spearThrows").GetValue(null);
        var lookup = table.GetType().GetMethod("TryGetValue")!;
        object? Read(Attack attack)
        {
            object?[] args = { attack, null };
            return (bool)lookup.Invoke(table, args)! ? args[1] : null;
        }
        void Capture(Attack attack, bool secondary = true, bool success = true) =>
            launch.Invoke(null, new object[] { player, secondary, success, attack, secondary });
        Attack Throw()
        {
            var attack = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
            attack.m_attackType = Attack.AttackType.Projectile;
            attack.m_consumeItem = true;
            attack.m_attackProjectile = prefab;
            return attack;
        }
        var right = AccessTools.Field(typeof(Humanoid), "m_rightItem");
        var old = right.GetValue(player);
        var register = AccessTools.DeclaredMethod(plugin, "SaveNativeTransmogRegistration");
        var start = AccessTools.DeclaredMethod(plugin, "StartNativeAppearancePreview");
        var clear = AccessTools.DeclaredMethod(plugin, "ClearNativeAppearancePreview");
        void Stage(ItemData look, string? key)
        {
            AccessTools.Field(view.GetType(), "Target").SetValue(view, target);
            AccessTools.Field(view.GetType(), "TargetCell").SetValue(view, target.m_gridPos);
            Check(start.Invoke(null, new object?[] { view, look, false, key, null }) != null, "Spear preview staging failed");
        }
        var gear = player.GetInventory().GetAllItems();
        target.m_gridPos = new Vector2i(gear.Count, 1);
        gear.Add(target);
        right.SetValue(player, target);
        NativeHandVisualChecks.Looks[applied.m_shared.m_name] = applied;
        try
        {
            register.Invoke(null, new object?[] { player, target, target.m_shared.m_name, applied.m_shared.m_name, null });
            Stage(draft, draft.m_shared.m_name);
            var attack = Throw();
            Capture(attack);
            var recorded = Read(attack) ?? throw new InvalidOperationException("Missing native spear snapshot");
            int Hash(object record, string field) => (int)AccessTools.Field(record.GetType(), field).GetValue(record);
            int committed = applied.m_shared.m_name.GetStableHashCode(), local = draft.m_shared.m_name.GetStableHashCode();
            Check(Hash(recorded, "Committed") == committed && Hash(recorded, "Local") == local,
                "Staged spear appearance leaked to the published hash");
            right.SetValue(player, null);
            clear.Invoke(null, new object[] { target });
            Check(Hash(Read(attack)!, "Local") == local, "Unequip changed the airborne spear snapshot");

            right.SetValue(player, target);
            Stage(target, null);
            var original = Throw();
            Capture(original);
            Check(Hash(Read(original)!, "Committed") == committed && Hash(Read(original)!, "Local") == 0,
                "Explicit Original preview must suppress the committed local display");
            var rejected = Throw();
            Capture(rejected, secondary: false);
            Capture(rejected, success: false);
            rejected.m_consumeItem = false;
            Capture(rejected);
            Check(Read(rejected) == null, "Primary, failed or non-consuming attacks captured a throw");
        }
        finally
        {
            clear.Invoke(null, new object[] { target });
            register.Invoke(null, new object?[] { player, target, target.m_shared.m_name, "", null });
            gear.Remove(target);
            right.SetValue(player, old);
            NativeHandVisualChecks.Looks.Remove(applied.m_shared.m_name);
        }
        System.Console.WriteLine("PASS: spear capture distinguishes committed, local preview and explicit Original and survives unequip.");
    }

    internal static void Run(Type plugin)
    {
        var owner = new Harmony("appearance.smoke.spear-capture");
        var start = AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.StartAttack));
        var burst = AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst");
        var setup = AccessTools.DeclaredMethod(typeof(IProjectile), nameof(IProjectile.Setup));
        var store = AccessTools.DeclaredField(typeof(ItemData), nameof(ItemData.m_lastProjectile));
        var callback = AccessTools.DeclaredMethod(plugin, "OnSpearProjectileCreated");
        var rewrite = AccessTools.DeclaredMethod(plugin, "ObserveSpearProjectileCreation");
        try
        {
            AccessTools.DeclaredMethod(plugin, "InstallSpearThrowCapture").Invoke(null, new object[] { owner });
            Check(Harmony.GetPatchInfo(start)?.Owners.Contains(owner.Id) == true, "Missing successful secondary attack observer");
            var code = PatchProcessor.GetCurrentInstructions(burst);
            int site = code.FindIndex(i => i.Calls(setup));
            int assignment = code.FindIndex(site + 1, i => i.StoresField(store));
            int observer = code.FindIndex(i => i.Calls(callback));
            Check(site >= 0 && assignment > site && observer == assignment + 4 && code.Count(i => i.Calls(callback)) == 1 &&
                code.Count(i => i.Calls(setup)) == 1, "Spear observer must follow native setup and the emitted projectile store");

            foreach (bool extra in new[] { false, true })
            {
                var ambiguous = PatchProcessor.GetOriginalInstructions(burst);
                if (extra) ambiguous.Add(new CodeInstruction(OpCodes.Callvirt, setup));
                else ambiguous.RemoveAt(ambiguous.FindIndex(i => i.Calls(setup)));
                var observed = (IEnumerable<CodeInstruction>)rewrite.Invoke(null, new object[] { ambiguous })!;
                Check(observed.SequenceEqual(ambiguous), "Unknown burst instructions were changed");
            }
        }
        finally
        {
            owner.UnpatchSelf();
            AccessTools.DeclaredMethod(plugin, "ResetSpearThrowCapture").Invoke(null, null);
        }
        System.Console.WriteLine("PASS: original Mono spear launch observes only the completed burst root and rejects unknown IL.");
    }
}
