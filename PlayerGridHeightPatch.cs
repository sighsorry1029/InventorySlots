using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

[HarmonyPatch(typeof(InventoryGui), "UpdateInventory", typeof(Player))]
internal static class PlayerGridHeightScopePatch
{
    // Only this native call is followed by our viewport layout. A preview,
    // container, or third-party caller of InventoryGrid.UpdateInventory still
    // owns its native height, even while the player inventory is on screen.
    [ThreadStatic] internal static InventoryGrid? ViewportGrid;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var update = typeof(InventoryGrid).GetMethod(nameof(InventoryGrid.UpdateInventory),
            new[] { typeof(Inventory), typeof(Player), typeof(ItemDrop.ItemData) });
        const BindingFlags fields = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var playerGrid = typeof(InventoryGui).GetField("m_playerGrid", fields);
        var dragItem = typeof(InventoryGui).GetField("m_dragItem", fields);
        if (update == null || playerGrid == null || dragItem == null) return code;
        int call = code.FindIndex(i => i.Calls(update));
        if (call < 6 || code.FindLastIndex(i => i.Calls(update)) != call ||
            !code[call - 6].IsLdarg(0) || !code[call - 5].LoadsField(playerGrid) ||
            !code[call - 4].IsLdloc() || !code[call - 3].IsLdarg(1) || !code[call - 2].IsLdarg(0) ||
            !code[call - 1].LoadsField(dragItem))
            return code;

        code[call] = new CodeInstruction(code[call])
        {
            opcode = OpCodes.Call,
            operand = typeof(PlayerGridHeightScopePatch).GetMethod(nameof(UpdatePlayerGrid), BindingFlags.Static | BindingFlags.NonPublic)
        };
        return code;
    }

    private static void UpdatePlayerGrid(InventoryGrid grid, Inventory inventory, Player player, ItemDrop.ItemData dragItem)
    {
        InventoryGrid? previous = ViewportGrid;
        InventoryGui gui = InventoryGui.instance;
        ViewportGrid = grid != null && gui != null && ReferenceEquals(gui.m_playerGrid, grid) &&
                       player != null && ReferenceEquals(player, Player.m_localPlayer) &&
                       ReferenceEquals(inventory, player.GetInventory()) && InventoryGui.IsVisible() &&
                       !InventorySlotsPlugin.IsInventoryClosingLayoutPending(gui)
            ? grid : null;
        try
        {
            grid!.UpdateInventory(inventory, player, dragItem);
        }
        finally
        {
            ViewportGrid = previous;
        }
    }
}

[HarmonyPatch(typeof(InventoryGrid), "UpdateGui", typeof(Player), typeof(ItemDrop.ItemData))]
internal static class PlayerGridHeightPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var setter = typeof(RectTransform).GetMethod(nameof(RectTransform.SetSizeWithCurrentAnchors),
            new[] { typeof(RectTransform.Axis), typeof(float) });
        var root = typeof(InventoryGrid).GetField(nameof(InventoryGrid.m_gridRoot));
        if (setter == null || root == null) return code;
        int call = code.FindIndex(i => i.Calls(setter));
        if (call < 4 || call != code.Count - 2 || code[call + 1].opcode != OpCodes.Ret ||
            code.FindLastIndex(i => i.Calls(setter)) != call || !code[call - 4].IsLdarg(0) ||
            !code[call - 3].LoadsField(root) ||
            !code[call - 2].LoadsConstant((int)RectTransform.Axis.Vertical) || !code[call - 1].IsLdloc())
            return code;

        code[call] = new CodeInstruction(code[call])
        {
            opcode = OpCodes.Call,
            operand = typeof(PlayerGridHeightPatch).GetMethod(nameof(ApplyNativeHeight), BindingFlags.Static | BindingFlags.NonPublic)
        };
        return code;
    }

    private static void ApplyNativeHeight(RectTransform root, RectTransform.Axis axis, float height)
    {
        if (PlayerGridHeightScopePatch.ViewportGrid is { } grid && ReferenceEquals(root, grid.m_gridRoot) &&
            InventorySlotsPlugin.HasPlayerViewportCells(grid))
            return;

        root.SetSizeWithCurrentAnchors(axis, height);
    }
}

public sealed partial class InventorySlotsPlugin
{
    // UpdateInventoryGridUi yields sizing to vanilla until the native cell pool exists.
    internal static bool HasPlayerViewportCells(InventoryGrid grid) => ControllerGridElements(grid) is { Count: > 0 };
}
