using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // Process lifetime, like the InventorySlots player inventory patches. Better
    // Archery chooses a new harmony-auto owner on each run, so match actual hooks.
    private static readonly Harmony QuiverHooks = new(ModGUID + ".BetterArchery");
    private static MethodInfo? _quiverBaseRows;

    private static void InitializeBetterArcheryCompatibility()
    {
        if (IsDedicatedServer || !TryGetBetterArcheryQuiverApi(out var api) || api == null) return;
        try
        {
            Type plugin = api.PluginType;
            Assembly assembly = plugin.Assembly;
            MethodInfo Require(string type, string name, Type result, params Type[] args)
            {
                Type owner = assembly.GetType("BetterArchery." + type, true)!;
                var method = AccessTools.DeclaredMethod(owner, name, args);
                if (method == null || !method.IsStatic || method.ReturnType != result)
                    throw new MissingMethodException(owner.FullName, name);
                return method;
            }

            void CheckHook(Type target, string name, MethodInfo method, params Type[] args)
            {
                var original = AccessTools.DeclaredMethod(target, name, args);
                var patches = original == null ? null : Harmony.GetPatchInfo(original);
                if (patches == null || !(method.Name == "Prefix" ? patches.Prefixes : patches.Postfixes)
                        .Any(p => p.PatchMethod == method))
                    throw new InvalidOperationException($"Missing {method.DeclaringType?.Name} on {target.Name}.{name}");
            }

            void Guard(MethodInfo method, string name) =>
                QuiverHooks.Patch(method, prefix: new HarmonyMethod(typeof(InventorySlotsPlugin), name));

            // This hook runs even with the quiver disabled and would otherwise
            // remove everything below the native limit on grave recovery.
            var cleanup = Require("Tombstone+TombStone_OnTakeAllSuccess_Patch", "Postfix", typeof(void));
            CheckHook(typeof(TombStone), "OnTakeAllSuccess", cleanup);
            if (!api.Enabled)
            {
                Guard(cleanup, nameof(AllowBetterArcheryGraveCleanup));
                return;
            }

            var expansion = Require("BetterArchery", "get_isInventoryExpansionModPresent", typeof(bool));
            if ((bool)expansion.Invoke(null, null)!) return;
            var local = Require("Player_SetLocalPlayer_Patch", "Postfix", typeof(void), typeof(Player));
            var spawn = Require("ModifyOnSpawned", "Postfix", typeof(void), typeof(Player));
            CheckHook(typeof(Player), "SetLocalPlayer", local);
            CheckHook(typeof(Player), "OnSpawned", spawn, typeof(bool));
            var resize = Require("Player_SetInventorySize_Patch", "Prefix", typeof(bool), typeof(Player), typeof(int));
            var grave = Require("Player_CreateTombStone_Patch", "Prefix", typeof(bool), typeof(Player));
            var repair = Require("QuiverInventoryRepair", "RecoverHiddenRowItems", typeof(void), typeof(Player));
            var capacity = Require("QuiverCapacity", "Applies", typeof(bool), typeof(Inventory));
            var canAdd = Require("Inventory_CanAddItem_Patch", "Prefix", typeof(bool), typeof(Inventory),
                typeof(ItemData), typeof(int), typeof(bool).MakeByRefType());
            var find = Require("Inventory_FindEmptySlot_Patch", "Prefix", typeof(bool), typeof(Inventory),
                typeof(Vector2i).MakeByRefType(), typeof(bool), typeof(int), typeof(int));
            var empty = Require("Inventory_HaveEmptySlot_Patch", "Prefix", typeof(bool), typeof(Inventory),
                typeof(bool).MakeByRefType());
            CheckHook(typeof(Player), "SetInventorySize", resize, typeof(int));
            CheckHook(typeof(Player), "CreateTombStone", grave);
            CheckHook(typeof(Inventory), "CanAddItem", canAdd, typeof(ItemData), typeof(int));
            CheckHook(typeof(Inventory), "FindEmptySlot", find, typeof(bool));
            CheckHook(typeof(Inventory), "HaveEmptySlot", empty);
            foreach (var method in new[] { canAdd, find, empty })
                if (!PatchProcessor.GetOriginalInstructions(method).Any(i => i.Calls(capacity)))
                    throw new InvalidOperationException($"Unverified quiver capacity in {method.DeclaringType?.Name}");

            const string ui = "InventoryGrid_UpdateGui_Patch";
            var elements = typeof(List<InventoryElement>);
            var update = Require(ui, "Postfix", typeof(void), typeof(InventoryGrid), typeof(Player), typeof(ItemData), elements);
            CheckHook(typeof(InventoryGrid), "UpdateGui", update, typeof(Player), typeof(ItemData));
            var create = Require(ui, "CreateQuiverSlots", typeof(void), typeof(InventoryGrid), elements);
            var placed = Require(ui, "QuiverSlotsInPlace", typeof(bool), typeof(InventoryGrid), elements, typeof(int), typeof(Vector2));
            _quiverBaseRows = Require("BetterArchery", "GetBaseInventoryRows", typeof(int));
            if (!PatchProcessor.GetOriginalInstructions(resize).Any(i => i.Calls(repair)) ||
                !PatchProcessor.GetOriginalInstructions(spawn).Any(i => i.Calls(repair)) ||
                !PatchProcessor.GetOriginalInstructions(local).Any(i => i.StoresField(api.RowField)) ||
                !PatchProcessor.GetOriginalInstructions(update).Any(i => i.Calls(create)) ||
                !PatchProcessor.GetOriginalInstructions(create).Any(i => i.Calls(placed)))
                throw new InvalidOperationException("Unverified quiver resize or grid layout");

            Guard(resize, nameof(UseNativePlayerOperation));
            Guard(grave, nameof(UseNativePlayerOperation));
            Guard(repair, nameof(AllowBetterArcheryRepair));
            Guard(capacity, nameof(UseSlotCapacity));
            Guard(cleanup, nameof(AllowBetterArcheryGraveCleanup));
            var display = new HarmonyMethod(typeof(InventorySlotsPlugin), nameof(UseQuiverDisplayRows));
            QuiverHooks.Patch(placed, transpiler: display);
            QuiverHooks.Patch(create, transpiler: display);
            _managedQuiver = api;
            Log.LogInfo("Better Archery compatibility active. Quiver slots follow equipment and quick slots.");
        }
        catch (Exception error)
        {
            QuiverHooks.UnpatchSelf();
            _quiverBaseRows = null;
            Log.LogWarning($"Better Archery row integration unavailable. Keeping existing reservations. {error.GetBaseException().Message}");
        }
    }

    private static IEnumerable<CodeInstruction> UseQuiverDisplayRows(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        int calls = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (!instruction.Calls(_quiverBaseRows)) continue;
            calls++;
            yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(InventorySlotsPlugin), nameof(QuiverDisplayRows)));
        }
        if (calls != (__originalMethod.Name == "CreateQuiverSlots" ? 2 : 1))
            throw new InvalidOperationException("Quiver screen position calculation changed");
    }
}
