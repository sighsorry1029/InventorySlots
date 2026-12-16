using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly ConditionalWeakTable<InventoryGrid, PlayerCellLayout> PlayerCellLayouts = new();

    private readonly record struct PlayerCellGeometry(RectTransform Root, RectTransform? Equipment, RectTransform? Quick,
        Player Player, Inventory Inventory, List<InventoryElement> Elements, int ElementVersion, int SlotVersion,
        int Width, int FixedRows, int UsableRows, int ViewportRows, float Spacing, Vector3 Origin);

    private readonly record struct PanelCell(InventoryElement Element, SlotDefinition Slot, Vector2i Position,
        bool Small, bool Equipment);

    private sealed class PlayerCellLayout
    {
        internal PlayerCellGeometry Geometry;
        internal bool Dirty = true;
        internal readonly Action Invalidate;
        internal readonly List<(InventoryElement Element, bool InGrid)> Hidden = new();
        internal readonly List<PanelCell> Specials = new();
        internal int WalletIndex = -1;
        internal readonly List<(RectTransform Rect, Vector3 Position, Vector3 Scale, bool Equipment)> Visible = new();
        internal readonly List<SlotDefinition> FullSlots = new(), SmallSlots = new(), QuickSlots = new(), Actions = new();
        internal readonly HashSet<Vector2i> Marked = new(), PreviousMarks = new();
        internal HashSet<Vector2i> RecoveryCells = new(), NextRecoveryCells = new();
        private int _nextCheck, _nextHiddenCheck;

        public PlayerCellLayout()
        {
            // A foreign panel may retain a reparented cell after this grid dies.
            var owner = new WeakReference<PlayerCellLayout>(this);
            Invalidate = () => { if (owner.TryGetTarget(out var layout)) layout.Dirty = true; };
        }

        internal bool OwnedPositionChanged()
        {
            // Unity sends callbacks for reparenting, resize and activation. A mod
            // can also write local coordinates directly without sending a callback.
            if (Hidden.Count != 0)
            {
                if (_nextHiddenCheck >= Hidden.Count) _nextHiddenCheck = 0;
                var hidden = Hidden[_nextHiddenCheck++];
                if (hidden.Element == null || hidden.Element.gameObject.activeSelf ||
                    hidden.InGrid && hidden.Element.transform.parent != Geometry.Root) return true;
            }
            if (Visible.Count == 0) return false;
            if (_nextCheck >= Visible.Count) _nextCheck = 0;
            var cell = Visible[_nextCheck++];
            return cell.Rect == null || (cell.Rect.localPosition - cell.Position).sqrMagnitude > .001f ||
                   cell.Rect.localScale != cell.Scale || cell.Equipment && cell.Rect.localRotation != Quaternion.identity;
        }
    }

    // Native grid rebuilds reuse the List. Its revision also catches a foreign
    // mod replacing just one middle element without changing the row count.
    private static readonly AccessTools.FieldRef<List<InventoryElement>, int>? GridElementVersion = BindGridElementVersion();

    private static AccessTools.FieldRef<List<InventoryElement>, int>? BindGridElementVersion()
    {
        try
        {
            var read = AccessTools.FieldRefAccess<List<InventoryElement>, int>("_version");
            var probe = new List<InventoryElement> { null! };
            int initial = read(probe);
            probe[0] = null!;
            return read(probe) != initial ? read : null;
        }
        catch (Exception) { return null; }
    }

    private static bool SyncPanelCellOrder(List<SlotDefinition> previous, List<SlotDefinition> current)
    {
        if (current.Count == previous.Count)
        {
            int i = 0;
            while (i < current.Count && ReferenceEquals(current[i], previous[i])) i++;
            if (i == current.Count) return false;
        }
        previous.Clear();
        previous.AddRange(current);
        return true;
    }

    private static void UpdatePlayerGridCells(InventoryGrid grid, Player player, Inventory inventory, Vector3 origin,
        int width, int fixedRows, int usableRows, int totalRows, int viewportRows, RectTransform? equipmentPanel,
        RectTransform? quickPanel, List<SlotDefinition> quickSlots)
    {
        var layout = PlayerCellLayouts.GetOrCreateValue(grid);
        int elementVersion = GridElementVersion != null ? GridElementVersion(grid.m_elements) : 0;
        var geometry = new PlayerCellGeometry(grid.m_gridRoot, equipmentPanel, quickPanel, player, inventory,
            grid.m_elements, elementVersion, InventoryDefinitions.SlotDefinitionVersion,
            width, fixedRows, usableRows, viewportRows, grid.m_elementSpace, origin);
        bool slotsChanged = SyncPanelCellOrder(layout.FullSlots, FullEquipmentPanelSlots);
        slotsChanged |= SyncPanelCellOrder(layout.SmallSlots, SmallEquipmentPanelSlots);
        slotsChanged |= SyncPanelCellOrder(layout.QuickSlots, quickSlots);
        slotsChanged |= SyncPanelCellOrder(layout.Actions, PovVisibleActions);
        bool recoveryChanged = SyncRecoveryCells(layout, player, inventory, width, usableRows, totalRows);
        bool rebind = layout.Dirty || slotsChanged || recoveryChanged || layout.Geometry != geometry ||
                      GridElementVersion == null || layout.OwnedPositionChanged();
        int pins = GetVisibleInventoryPinMask(grid);
        if (rebind)
        {
            layout.Dirty = true;
            BindPlayerGridCells(layout, grid, geometry, totalRows, pins);
            layout.Geometry = geometry;
            layout.Dirty = false;
        }
        else
        {
            // Vanilla resets m_used before our postfix even on inactive cells.
            foreach (var cell in layout.Hidden) cell.Element.m_used = true;
        }
        foreach (var cell in layout.Specials)
        {
            if (cell.Element == null) { layout.Dirty = true; continue; }
            if (IsPathOfValheimanWalletSlot(cell.Slot))
                LayoutPathOfValheimanWallet(grid, cell.Element, player, inventory, cell.Slot, origin, viewportRows, pins);
            else
                RefreshPanelCell(cell, player, inventory);
        }
        RefreshPlayerCellMarks(layout, grid, player, inventory, width, pins, rebind);
    }

    private static bool SyncRecoveryCells(PlayerCellLayout layout, Player player, Inventory inventory,
        int width, int usableRows, int totalRows)
    {
        if (totalRows == usableRows && layout.RecoveryCells.Count == 0) return false;
        var next = layout.NextRecoveryCells;
        next.Clear();
        if (totalRows > usableRows)
        {
            foreach (var item in inventory.GetAllItems())
            {
                var pos = item.m_gridPos;
                if (pos.y >= usableRows && pos.y < totalRows && (uint)pos.x < (uint)width &&
                    ShouldShowLockedInventoryCellForRecovery(player, inventory, pos)) next.Add(pos);
            }
            // BetterArchery can reserve an empty cell. Its API has no change
            // notification, so check the exposed interval while it is installed.
            if (TryGetBetterArcheryQuiverApi(out _))
                for (int y = usableRows; y < totalRows; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Vector2i pos = new(x, y);
                        if (IsExternalReservedCell(pos, includeRestockableSlots: true)) next.Add(pos);
                    }
        }
        bool changed = !next.SetEquals(layout.RecoveryCells);
        layout.NextRecoveryCells = layout.RecoveryCells;
        layout.RecoveryCells = next;
        return changed;
    }

    private static void BindPlayerGridCells(PlayerCellLayout layout, InventoryGrid grid, PlayerCellGeometry geometry,
        int totalRows, int pins)
    {
        layout.Hidden.Clear();
        layout.Specials.Clear();
        layout.Visible.Clear();
        layout.WalletIndex = -1;
        for (int i = 0; i < grid.m_elements.Count; i++)
        {
            var element = grid.m_elements[i];
            if (element == null) continue;
            int y = i / geometry.Width;
            Vector2i pos = new(i % geometry.Width, y);
            // Better Archery controls the three real quiver elements and their bindings.
            if (y >= geometry.FixedRows && IsManagedQuiverSlot(pos)) continue;
            var cache = GetInventoryGridElementUiCache(element);
            if (cache != null)
            {
                cache.PlayerGridLayoutChanged = layout.Invalidate;
                cache.WatchCellDimensions = false;
            }
            var rect = (RectTransform)element.transform;
            bool special = y >= geometry.FixedRows;
            Vector3 position, scale = Vector3.one;
            if (special)
            {
                int index = i - geometry.FixedRows * geometry.Width;
                SlotDefinition? slot = index < SlotDefinitions.Count ? SlotDefinitions[index] : null;
                if (slot != null && IsPathOfValheimanWalletSlot(slot))
                {
                    layout.WalletIndex = i;
                    layout.Specials.Add(new PanelCell(element, slot, pos, false, false));
                    continue;
                }
                bool small = slot != null && IsSmallEquipmentPanelSlot(slot);
                bool equipment = slot != null && IsEquipmentPanelSlot(slot);
                bool action = slot?.PovCell != null && !equipment;
                var panel = equipment ? geometry.Equipment : geometry.Quick;
                var slots = small ? layout.SmallSlots : equipment ? layout.FullSlots : action ? layout.Actions : layout.QuickSlots;
                int panelIndex = slot != null ? slots.IndexOf(slot) : -1;
                if (panel == null || panelIndex < 0)
                {
                    HidePlayerGridCell(element, clearBinding: true);
                    layout.Hidden.Add((element, false));
                    continue;
                }
                layout.Specials.Add(new PanelCell(element, slot!, pos, small, equipment));
                if (rect.parent != panel) rect.SetParent(panel, false);
                if (rect.localRotation != Quaternion.identity) rect.localRotation = Quaternion.identity;
                if (small)
                {
                    if (cache != null) cache.WatchCellDimensions = true;
                    scale *= SmallEquipmentSlotScale;
                }
                if (rect.localScale != scale) rect.localScale = scale;
                position = small ? GetSmallEquipmentPanelPosition(panelIndex, geometry.Spacing, rect.rect) :
                    equipment ? GetCustomSlotPanelElementPosition(panelIndex, geometry.Spacing) :
                    action ? GetPathOfValheimanActionPosition(panelIndex, geometry.Spacing) :
                    GetQuickSlotPanelElementPosition(panelIndex, geometry.Spacing);
            }
            else
            {
                bool locked = y >= geometry.UsableRows && !layout.RecoveryCells.Contains(pos);
                if (!locked)
                {
                    if (rect.localScale != Vector3.one) rect.localScale = Vector3.one;
                    if (rect.parent != geometry.Root) rect.SetParent(geometry.Root, false);
                }
                if (locked || y >= geometry.ViewportRows || y >= totalRows)
                {
                    HidePlayerGridCell(element);
                    layout.Hidden.Add((element, !locked));
                    continue;
                }
                position = geometry.Origin + new Vector3(pos.x * geometry.Spacing, -y * geometry.Spacing, 0f);
            }
            SetLocalPositionIfChanged(rect, position);
            SetInventoryCellActive(element.gameObject, true);
            layout.Visible.Add((rect, position, scale, special));
            // Cells may already carry markers from an earlier binding or clone.
            UpdateFavoriteBorder(element, geometry.Player, geometry.Inventory, pos);
            UpdateInventoryPinnedTooltipBorder(grid, element, pos, pins);
        }
    }

    private static void RefreshPanelCell(PanelCell cell, Player player, Inventory inventory)
    {
        var element = cell.Element;
        if (!element.m_used && element.m_tooltip != null)
        {
            element.m_tooltip.m_topic = "";
            element.m_tooltip.m_text = "";
        }
        if (cell.Small && element.m_icon != null && element.m_icon.rectTransform.localScale != Vector3.one)
            element.m_icon.rectTransform.localScale = Vector3.one;
        bool occupied = UpdateEquipmentSlotElementState(element, player, inventory, cell.Slot, cell.Position);
        if (cell.Equipment && cell.Slot.Kind == SlotKind.Quick) occupied = IsOccupiedSlot(inventory, cell.Slot);
        if (cell.Small && !occupied && element.m_tooltip != null) SetEmptySmallEquipmentSlotTooltip(element, cell.Slot);
        UpdateSlotBindingLabel(element, cell.Slot, cell.Small || cell.Equipment && occupied);
    }

    private static void RefreshPlayerCellMarks(PlayerCellLayout layout, InventoryGrid grid, Player player,
        Inventory inventory, int width, int pins, bool rebind)
    {
        if (FavoriteSlots.Count == 0 && pins == 0 && layout.PreviousMarks.Count == 0) return;
        var marked = layout.Marked;
        marked.Clear();
        foreach (var pos in FavoriteSlots) marked.Add(pos);
        for (int i = 0; i < PinnedTooltipSlotCount; i++)
            if ((pins & (1 << i)) != 0) marked.Add(PinnedTooltips.Inventory.Positions[i]);
        if (!rebind)
            foreach (var pos in layout.PreviousMarks)
                if (!marked.Contains(pos)) Refresh(pos);
        layout.PreviousMarks.Clear();
        foreach (var pos in marked)
        {
            if (!rebind) Refresh(pos);
            layout.PreviousMarks.Add(pos);
        }
        void Refresh(Vector2i pos)
        {
            if ((uint)pos.x >= (uint)width || (uint)pos.y >= (uint)inventory.GetHeight()) return;
            int index = pos.y * width + pos.x;
            if (index == layout.WalletIndex || (uint)index >= (uint)grid.m_elements.Count) return;
            var element = grid.m_elements[index];
            if (element == null || !element.gameObject.activeSelf) return;
            UpdateFavoriteBorder(element, player, inventory, pos);
            UpdateInventoryPinnedTooltipBorder(grid, element, pos, pins);
        }
    }
}
