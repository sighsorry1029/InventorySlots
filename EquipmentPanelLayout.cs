using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // These lists describe presentation only. SlotDefinitions and its storage
    // indices must never be reordered when a YAML slot changes size.
    private static readonly List<SlotDefinition> FullEquipmentPanelSlots = new();
    private static readonly List<SlotDefinition> SmallEquipmentPanelSlots = new();
    private const float SmallEquipmentSlotScale = 0.5f;
    private static int _equipmentPanelColumns = 1;
    private static int _equipmentPanelRows = CustomSlotPanelRows;
    private static int _standaloneQuickCount = -1;

    private static bool IsSmallEquipmentPanelSlot(SlotDefinition slot) =>
        IsPathOfValheimanRingSlot(slot) ||
        slot.SmallSlot && IsEquipmentPanelSlot(slot) &&
        slot.Id is not ("helmet" or "chest" or "legs" or "cape");

    private static void UpdateInventoryPanelSlots(Player player, Inventory inventory, int quickCount)
    {
        var visible = GetCustomPanelSlots(player, inventory);
        // Keep discovery and external unlock checks live. Reuse the partition
        // only when the actual slots, order, and full/small sizes still match.
        if (_pov == null && _standaloneQuickCount == quickCount && MatchesEquipmentPanelSlots(visible)) return;
        UpdatePathOfValheimanActionSlots(player, inventory, quickCount);
        UpdateEquipmentPanelSlots(player, inventory, visible);
        _standaloneQuickCount = _pov == null ? quickCount : -1;
    }

    private static bool MatchesEquipmentPanelSlots(List<SlotDefinition> visible)
    {
        if (visible.Count != FullEquipmentPanelSlots.Count + SmallEquipmentPanelSlots.Count) return false;
        int full = 0, small = 0;
        foreach (var slot in visible)
        {
            bool isSmall = IsSmallEquipmentPanelSlot(slot);
            var panel = isSmall ? SmallEquipmentPanelSlots : FullEquipmentPanelSlots;
            int index = isSmall ? small++ : full++;
            if (index >= panel.Count || !ReferenceEquals(panel[index], slot)) return false;
        }
        return true;
    }

    private static void UpdateEquipmentPanelSlots(Player player, Inventory inventory, List<SlotDefinition>? visible = null)
    {
        FullEquipmentPanelSlots.Clear();
        SmallEquipmentPanelSlots.Clear();
        // Apply the existing discovery and occupied-slot recovery rules before
        // partitioning the visible cells. Smallness must not unlock equipment.
        foreach (SlotDefinition slot in visible ?? GetCustomPanelSlots(player, inventory))
        {
            (IsSmallEquipmentPanelSlot(slot) ? SmallEquipmentPanelSlots : FullEquipmentPanelSlots).Add(slot);
        }
        UpdatePathOfValheimanRingSlots(player, inventory);
        SmallEquipmentPanelSlots.AddRange(PovVisibleRings);
        _equipmentPanelColumns = Math.Max(1, GetCustomPanelColumns(FullEquipmentPanelSlots.Count));
        _equipmentPanelRows = FullEquipmentPanelSlots.Count > 0 ? CustomSlotPanelRows : 0;
    }

    private static float GetSmallEquipmentPanelRows() =>
        Mathf.CeilToInt(SmallEquipmentPanelSlots.Count / (float)(_equipmentPanelColumns * 2)) * SmallEquipmentSlotScale;

    private static Vector3 GetSmallEquipmentPanelPosition(int index, float spacing, Rect cellRect) =>
        new Vector3(index % (_equipmentPanelColumns * 2) * spacing * SmallEquipmentSlotScale,
            -(_equipmentPanelRows + index / (_equipmentPanelColumns * 2) * SmallEquipmentSlotScale) * spacing, 0f) +
        new Vector3(cellRect.xMin, cellRect.yMax, 0f) * (1f - SmallEquipmentSlotScale);

    private static Vector3 GetQuickSlotPanelDisplayOffset(float spacing)
    {
        Vector3 offset = InventoryPanels.QuickSlotsPanelRuntimeOffset;
        // Only the default pose makes room for small rows. User-placed panels
        // retain their absolute saved position, including while being dragged.
        if (IsQuickSlotPanelAtDefaultPosition() && !InventoryPanels.DraggingQuickSlotsPanelOffset)
            offset.y -= GetSmallEquipmentPanelRows() * spacing;
        return offset;
    }

    private static bool IsQuickSlotPanelAtDefaultPosition() =>
        !InventoryClient.ClientState.Inventory.QuickSlotsPanelManuallyPlaced &&
        InventoryPanels.QuickSlotsPanelRuntimeOffset == QuickSlotsPanelFixedOffset;

    internal static void ClearEquipmentPanelLayout()
    {
        _standaloneQuickCount = -1;
        FullEquipmentPanelSlots.Clear();
        SmallEquipmentPanelSlots.Clear();
        _equipmentPanelColumns = 1;
        _equipmentPanelRows = CustomSlotPanelRows;
        _quickHudLayoutVersion = -1;
    }
}
