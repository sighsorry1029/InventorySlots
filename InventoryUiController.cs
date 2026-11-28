using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static InventoryGui? _inventoryClosingLayoutGui;
    private static CanvasGroup? _inventoryClosingInputGroup;
    private static bool _inventoryClosingBlocksRaycasts;

    internal static bool IsInventoryClosingLayoutPending(InventoryGui? gui) =>
        gui != null && _inventoryClosingLayoutGui == gui;

    internal static void CancelInventoryClosingLayout(InventoryGui gui)
    {
        if (_inventoryClosingLayoutGui == gui) ClearInventoryClosingLayout();
    }

    private static void ClearInventoryClosingLayout()
    {
        if (_inventoryClosingInputGroup != null)
            _inventoryClosingInputGroup.blocksRaycasts = _inventoryClosingBlocksRaycasts;
        _inventoryClosingInputGroup = null;
        _inventoryClosingLayoutGui = null;
    }

    private static void DeferInventoryClosingLayoutRestore()
    {
        // Hide stops input/crafting immediately, but the animator still renders
        // these panels. Restore their native layout only once the root is hidden.
        InventoryGui? gui = InventoryGui.instance;
        if (IsInventoryClosingLayoutPending(gui)) return;
        ClearInventoryClosingLayout();
        _inventoryClosingLayoutGui = gui;
        if (gui != null && gui.m_inventoryRoot != null && gui.m_inventoryRoot.gameObject.activeInHierarchy)
        {
            // Preserve visuals, not interaction. Reuse a root-local group without
            // changing alpha/interactable (which would tint the closing controls).
            _inventoryClosingInputGroup = gui.m_inventoryRoot.GetComponent<CanvasGroup>() ??
                gui.m_inventoryRoot.gameObject.AddComponent<CanvasGroup>();
            _inventoryClosingBlocksRaycasts = _inventoryClosingInputGroup.blocksRaycasts;
            _inventoryClosingInputGroup.blocksRaycasts = false;
        }
        CraftingUi.SearchInput?.DeactivateInputField();
        _craftingCountInput?.DeactivateInputField();
        UpdateInventoryClosingLayout();
    }

    private static void UpdateInventoryClosingLayout()
    {
        InventoryGui? gui = _inventoryClosingLayoutGui;
        if (gui == null || gui != InventoryGui.instance)
        {
            ClearInventoryClosingLayout();
            return;
        }
        if (gui.m_inventoryRoot != null && gui.m_inventoryRoot.gameObject.activeInHierarchy) return;

        ClearInventoryClosingLayout();
        RestorePlayerStatPanels();
        HideCraftingPanelRedesign();
    }

    internal static void UpdateInventoryGridUi(InventoryGrid playerGrid, Player player)
    {
        if (playerGrid == null || player == null || playerGrid.m_gridRoot == null || playerGrid.m_elements == null)
        {
            return;
        }

        if (IsInventoryClosingLayoutPending(InventoryGui.instance)) return;

        if (!InventoryGui.IsVisible())
        {
            return;
        }

        int usableRows = GetUsableRegularRows(player);
        int fixedRows = GetFixedRegularRows();
        Inventory inventory = ((Humanoid)player).GetInventory();
        if (inventory == null)
        {
            return;
        }

        int width = inventory.GetWidth();
        int totalRegularRows = usableRows;
        foreach (ItemData item in inventory.GetAllItems())
        {
            if (item.m_gridPos.y >= usableRows && item.m_gridPos.y < fixedRows)
            {
                totalRegularRows = InventorySlotSafetyCore.GetRecoveryDisplayRows(totalRegularRows, item.m_gridPos.y);
            }
        }
        int viewportRows = GetInventoryViewportRows(totalRegularRows);
        viewportRows = UpdatePlayerInventoryScroll(playerGrid, viewportRows, totalRegularRows);
        // Occupied locked rows must remain reachable; empty locked cells are
        // still hidden and all insertion policies use usableRows, not this extent.
        if (totalRegularRows > usableRows)
        {
            viewportRows = totalRegularRows;
        }
        if (playerGrid.m_elements.Count == 0)
        {
            HideInventorySideHints();
            return;
        }

        Vector3 origin = GetGridOrigin(playerGrid);
        List<SlotDefinition> quickPanelSlots = GetQuickPanelSlots(player);
        UpdateInventoryPanelSlots(player, inventory, quickPanelSlots.Count);
        List<SlotDefinition> customPanelSlots = FullEquipmentPanelSlots;
        float displayHeight = viewportRows * playerGrid.m_elementSpace;
        if (!Mathf.Approximately(playerGrid.m_gridRoot.rect.height, displayHeight))
            playerGrid.m_gridRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, displayHeight);
        bool hideSlotPanels = AreAppearanceSlotPanelsHidden(InventoryGui.instance);
        if (!hideSlotPanels && UpdateInventoryPanelDragging() && TryUpdateDraggedInventoryPanelPositionOnly(playerGrid, origin, width))
        {
            UpdateItemRuleUi(InventoryGui.instance, origin, viewportRows);
            return;
        }

        UpdatePlayerInventoryPanelBackground(viewportRows);
        UpdateContainerPanelPosition(viewportRows, playerGrid.m_elementSpace);
        bool hasEquipmentPanel = !hideSlotPanels && customPanelSlots.Count + SmallEquipmentPanelSlots.Count > 0;
        RectTransform? customPanel = hasEquipmentPanel ? EnsureSlotPanel(playerGrid, CustomSlotPanelName, InventoryPanels.CustomSlotPanels) : DisableSlotPanel(playerGrid, CustomSlotPanelName, InventoryPanels.CustomSlotPanels);
        bool hasQuickPanel = !hideSlotPanels && quickPanelSlots.Count + PovVisibleActions.Count > 0;
        RectTransform? quickPanel = hasQuickPanel ? EnsureSlotPanel(playerGrid, QuickSlotPanelName, InventoryPanels.QuickSlotPanels) : DisableSlotPanel(playerGrid, QuickSlotPanelName, InventoryPanels.QuickSlotPanels);
        PrepareWalletFrame(playerGrid);
        EnsureFavoritesLoaded(player);
        UpdatePlayerGridCells(playerGrid, player, inventory, origin, width, fixedRows, usableRows,
            totalRegularRows, viewportRows, customPanel, quickPanel, quickPanelSlots);

        if (customPanel != null)
        {
            int columns = _equipmentPanelColumns;
            Vector3 sidePanelBasePosition = GetSidePanelBasePosition(origin, width, playerGrid.m_elementSpace);
            SetLocalPositionIfChanged(customPanel, sidePanelBasePosition + (Vector3)InventoryPanels.EquipmentSlotsPanelRuntimeOffset);
            UpdateVanillaPanelBackground(customPanel, columns * playerGrid.m_elementSpace,
                (_equipmentPanelRows + GetSmallEquipmentPanelRows()) * playerGrid.m_elementSpace);
            UpdatePlayerStatPanels(customPanel, columns, playerGrid.m_elementSpace);
        }
        else
        {
            RestorePlayerStatPanels();
        }

        if (quickPanel != null)
        {
            Vector3 sidePanelBasePosition = GetSidePanelBasePosition(origin, width, playerGrid.m_elementSpace);
            Vector3 quickPanelTargetPosition =
                sidePanelBasePosition +
                GetQuickSlotPanelDisplayOffset(playerGrid.m_elementSpace);
            PositionQuickSlotPanel(playerGrid, quickPanel, quickPanelTargetPosition, playerGrid.m_elementSpace);
            UpdateVanillaPanelBackground(quickPanel, _povQuickColumns * playerGrid.m_elementSpace, _povQuickContentRows * playerGrid.m_elementSpace);
        }

        UpdateInventorySideHints(playerGrid, origin, playerGrid.m_elementSpace, totalRegularRows);
        UpdateInventoryActionPanels(playerGrid, player, origin, viewportRows);
        EnsureInventoryPinnedTooltipHandlers(InventoryGui.instance?.m_playerGrid);
        EnsureInventoryPinnedTooltipHandlers(InventoryGui.instance?.m_containerGrid);
        UpdateInventoryPinnedTooltipGridBorders(InventoryGui.instance?.m_containerGrid);
        UpdateContainerWeightPanelPosition();
    }

    private static void SetInventoryCellActive(GameObject cell, bool visible)
    {
        if (cell.activeSelf != visible) cell.SetActive(visible);
    }

    private static void HidePlayerGridCell(InventoryElement element, bool clearBinding = false)
    {
        // Native UpdateGui resets m_used every frame. Child visuals can wait
        // until a visible bind, but clear them once when hiding a reused cell.
        element.m_used = true;
        if (!element.gameObject.activeSelf) return;
        element.gameObject.SetActive(false);
        if (clearBinding) UpdateSlotBindingLabel(element, null);
        HideFavoriteBorder(element);
        HideInventoryPinnedTooltipBorder(element);
    }

    private static void SetEmptySmallEquipmentSlotTooltip(InventoryElement element, SlotDefinition slot)
    {
        // A nonempty slot-name tooltip must not reuse the previous item's
        // custom hover source (including Jewelcrafting gem details).
        InventoryHoverTooltipItems.Remove(element.m_tooltip);
        element.m_tooltip.m_topic = "";
        element.m_tooltip.m_text = slot.Name;
    }

}
