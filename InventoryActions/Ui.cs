using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using ItemData = ItemDrop.ItemData;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    private const float SortButtonOutsideGap = 1f;
    private const float TrashPanelGap = 8f;
    private static readonly Vector2 InventorySortButtonFixedOffset = new(2f, 2f);
    private const string PlayerActionPanelName = "InventoryActions_PlayerActionPanel";
    private const string TrashPanelName = "InventoryActions_TrashPanel";
    private const string TrashButtonName = "InventoryActions_TrashButton";
    private const string TrashIconName = "InventoryActions_TrashIcon";
    private const string TrashConfirmDialogName = "InventoryActions_TrashConfirmDialog";

    internal static void UpdateInventoryActionsUi(InventoryGui gui)
    {
        if (gui == null || !InventoryGui.IsVisible())
        {
            HideInventoryActionPanels(preservePlayerButtons: IsInventoryPanelClosing(gui));
            return;
        }

        Player? player = Player.m_localPlayer;
        if (player == null || player.m_isLoading || gui.m_playerGrid == null)
        {
            HideInventoryActionPanels();
            return;
        }

        UpdateContainerActionButtons(gui);
        UpdatePlayerActionPanel(gui, gui.m_playerGrid, player);
        UpdateTrashPanel(gui, gui.m_playerGrid, player);
        UpdateItemRuleUi(gui, GetGridOrigin(gui.m_playerGrid), GetDisplayedPlayerRows(gui.m_playerGrid));
        UpdateFavoriteBorders(gui.m_playerGrid, player);
    }

    internal static void HideInventoryActionPanels(bool preservePlayerButtons = false)
    {
        if (preservePlayerButtons) _itemRuleEditor?.Close();
        else _itemRuleEditor?.Hide();
        SetActionPanelActive(Runtime.PlayerActionPanel, false);
        if (!preservePlayerButtons) SetActionPanelActive(Runtime.TrashPanel, false);
        ReleaseContainerActionButtonLayout();
        HideContainerActionButtons();
        CloseInventoryTrashConfirmDialog();
    }

    private static void UpdateContainerActionButtons(InventoryGui gui)
    {
        if (gui.m_currentContainer == null ||
            InventoryCompatibility.PathOfValheimanActions.IsSpecialContainer(gui.m_currentContainer) ||
            gui.m_takeAllButton == null ||
            gui.m_stackAllButton == null)
        {
            RestoreContainerActionButtonLayout();
            HideContainerActionButtons();
            return;
        }

        Container currentContainer = gui.m_currentContainer;
        RectTransform? takeAllRect = gui.m_takeAllButton.transform as RectTransform;
        RectTransform? stackRect = gui.m_stackAllButton.transform as RectTransform;
        RectTransform? takeAllParent = takeAllRect?.parent as RectTransform;
        RectTransform? stackParent = stackRect?.parent as RectTransform;
        if (takeAllRect == null || stackRect == null || takeAllParent == null || stackParent == null)
        {
            RestoreContainerActionButtonLayout();
            HideContainerActionButtons();
            return;
        }

        if (Runtime.ContainerButtonLayoutGui != gui ||
            Runtime.TakeAllButtonOriginal?.Rect != takeAllRect || Runtime.StackAllButtonOriginal?.Rect != stackRect)
        {
            ReleaseContainerActionButtonLayout();
            Runtime.ContainerButtonLayoutGui = gui;
        }
        CaptureRectTransformSnapshot(ref Runtime.TakeAllButtonOriginal, takeAllRect);
        CaptureRectTransformSnapshot(ref Runtime.StackAllButtonOriginal, stackRect);

        if (!CanMutateContainerDirectly(currentContainer, allowLocalWithoutZNetView: true))
        {
            RestoreContainerActionButtonLayout();
            HideContainerActionButtons();
            return;
        }

        // Resolve current controls before matching: another UI mod may have renamed or replaced one.
        Runtime.ContainerStoreAllButton = EnsureActionButton(takeAllParent, gui.m_takeAllButton, "InventoryActions_StoreAllButton", LocalizeUi("$inventoryactions_button_place_all", "Place all"), () => StoreAllToCurrentContainer(Player.m_localPlayer));
        Runtime.ContainerRestockButton = EnsureActionButton(stackParent, gui.m_stackAllButton, "InventoryActions_RestockButton", LocalizeUi("$inventoryactions_button_take_stacks", "Take stacks"), () => RestockFromCurrentContainer(Player.m_localPlayer));
        RectTransform sortAnchor = SortButtonsOnLeft ? takeAllRect : stackRect;
        RectTransform sortParent = SortButtonsOnLeft ? takeAllParent : stackParent;
        // The native left/right controls may belong to different parents. Move
        // our existing S before resolving by name so changing sides cannot clone it.
        if (Runtime.ContainerSortButton != null && Runtime.ContainerSortButton.transform.parent != sortParent)
        {
            Runtime.ContainerSortButton.transform.SetParent(sortParent, false);
        }
        Runtime.ContainerSortButton = EnsureActionButton(sortParent, gui.m_takeAllButton, "InventoryActions_ContainerSortButton", "S", () => SortCurrentContainer(Player.m_localPlayer));
        bool layoutChanged = Runtime.ContainerButtonLayout?.Matches(takeAllRect, stackRect,
            Runtime.ContainerStoreAllButton, Runtime.ContainerRestockButton, Runtime.ContainerSortButton) != true;
        const float gap = 4f;
        if (layoutChanged)
        {
            RestoreContainerActionButtonLayout();
            AlignContainerActionButtonRows(takeAllRect, stackRect);
            float buttonHeight = Mathf.Clamp(Mathf.Max(GetRectHeight(takeAllRect), GetRectHeight(stackRect)), 24f, 36f);
            float takeAllWidth = GetRectWidth(takeAllRect);
            float stackAllWidth = GetRectWidth(stackRect);
            LayoutButtonPair(takeAllRect, Runtime.ContainerStoreAllButton, takeAllWidth, buttonHeight, gap, addedButtonOnRight: true);
            LayoutButtonPair(stackRect, Runtime.ContainerRestockButton, stackAllWidth, buttonHeight, gap, addedButtonOnRight: false);
            LayoutContainerSortButton(sortAnchor, Runtime.ContainerSortButton, buttonHeight);
        }

        SetTooltip(Runtime.ContainerStoreAllButton, LocalizeUi("$inventoryactions_button_place_all", "Place all"), "Move all non-favorited regular inventory items into the current container.");
        SetTooltip(Runtime.ContainerRestockButton, LocalizeUi("$inventoryactions_button_take_stacks", "Take stacks"), "Fill matching non-favorited partial stacks from the current container.");
        RegisterControllerSortButton(gui, true, Runtime.ContainerSortButton);
        SetTooltip(Runtime.ContainerSortButton, LocalizeUi("$inventoryactions_action_sort", "Sort"), "Sort the current container.");
        SetButtonActive(Runtime.ContainerStoreAllButton, true);
        SetButtonActive(Runtime.ContainerRestockButton, true);
        SetButtonActive(Runtime.ContainerSortButton, true);
        SetButtonInteractable(Runtime.ContainerStoreAllButton, true);
        SetButtonInteractable(Runtime.ContainerRestockButton, true);
        SetButtonInteractable(Runtime.ContainerSortButton, true);
        if (layoutChanged && Runtime.ContainerStoreAllButton != null && Runtime.ContainerRestockButton != null && Runtime.ContainerSortButton != null)
        {
            Runtime.ContainerButtonLayout = new ContainerButtonLayoutSnapshot(takeAllRect, stackRect,
                Runtime.ContainerStoreAllButton, Runtime.ContainerRestockButton, Runtime.ContainerSortButton);
        }
    }

    private static void AlignContainerActionButtonRows(RectTransform takeAllRect, RectTransform stackAllRect)
    {
        if (takeAllRect == null || stackAllRect == null)
        {
            return;
        }

        float rowY = Mathf.Max(takeAllRect.localPosition.y, stackAllRect.localPosition.y);
        takeAllRect.localPosition = new Vector3(takeAllRect.localPosition.x, rowY, takeAllRect.localPosition.z);
        stackAllRect.localPosition = new Vector3(stackAllRect.localPosition.x, rowY, stackAllRect.localPosition.z);
    }

    private static void UpdatePlayerActionPanel(InventoryGui gui, InventoryGrid playerGrid, Player player)
    {
        if (playerGrid.m_gridRoot == null || gui.m_takeAllButton == null)
        {
            SetActionPanelActive(Runtime.PlayerActionPanel, false);
            return;
        }

        Runtime.PlayerActionPanel = EnsureActionPanel(playerGrid.m_gridRoot, PlayerActionPanelName, Runtime.PlayerActionPanel);
        if (Runtime.PlayerActionPanel == null)
        {
            return;
        }

        float buttonSize = GetContainerSortButtonSize(gui);
        int rows = GetDisplayedPlayerRows(playerGrid);
        Runtime.PlayerActionPanel.sizeDelta = new Vector2(buttonSize, buttonSize);
        Runtime.PlayerActionPanel.localScale = Vector3.one;
        Runtime.PlayerActionPanel.localRotation = Quaternion.identity;

        Vector3 position = GetInventorySortPanelPosition(playerGrid, buttonSize, rows) + (Vector3)GetSortButtonPositionOffset();
        Runtime.PlayerActionPanel.localPosition = position;
        Button? sortButton = EnsureActionButton(Runtime.PlayerActionPanel, gui.m_takeAllButton, "InventoryActions_PlayerSortButton", "S", () => SortPlayerInventory(Player.m_localPlayer));
        RegisterControllerSortButton(gui, false, sortButton);
        DisableActionPanelChildren(Runtime.PlayerActionPanel, sortButton);
        LayoutActionButton(sortButton, buttonSize, buttonSize);
        UpdateTidyPackSortButton(sortButton);
        SetActionPanelActive(Runtime.PlayerActionPanel, true);
    }

    private static void UpdateTrashPanel(InventoryGui gui, InventoryGrid playerGrid, Player player)
    {
        if (!IsInventoryTrashButtonEnabled() ||
            gui == null ||
            playerGrid == null ||
            playerGrid.m_gridRoot == null ||
            gui.m_takeAllButton == null ||
            !InventoryGui.IsVisible())
        {
            SetActionPanelActive(Runtime.TrashPanel, false);
            CloseInventoryTrashConfirmDialog();
            return;
        }

        Runtime.TrashPanel = EnsureActionPanel(EnsureInventoryButtonSlide(gui, GetGridOrigin(playerGrid), GetDisplayedPlayerRows(playerGrid)), TrashPanelName, Runtime.TrashPanel);
        if (Runtime.TrashPanel == null)
        {
            return;
        }

        float elementSpace = Mathf.Max(1f, playerGrid.m_elementSpace);
        float buttonSize = Mathf.Clamp(elementSpace * 0.72f, 42f, 58f);
        Runtime.TrashPanel.sizeDelta = new Vector2(buttonSize, buttonSize);
        Runtime.TrashPanel.localScale = Vector3.one;
        Runtime.TrashPanel.localRotation = Quaternion.identity;

        Runtime.TrashPanel.localPosition = GetInventoryBottomButtonPosition(playerGrid, buttonSize, 0);

        Button? trashButton = EnsureActionButton(Runtime.TrashPanel, gui.m_takeAllButton, TrashButtonName, "", TryClickInventoryTrashPanel);
        DisableActionPanelChildren(Runtime.TrashPanel, trashButton);
        RectTransform? trashRect = LayoutActionButton(trashButton, buttonSize, buttonSize);
        if (trashButton != null && trashRect != null)
        {
            RegisterControllerInventoryButton(gui, InventorySlideButton.Trash, trashButton);
            ConfigureInventoryTrashButton(trashButton, buttonSize);
            bool canTrash = CanStartInventoryTrash(gui, player, showMessage: false);
            SetButtonInteractable(trashButton, true);
            SetInventoryActionButtonBackground(trashButton, gui.m_takeAllButton.image?.sprite, HasHeldTrashCandidate(gui));
            SetInventoryActionIconVisual(trashButton, canTrash);
        }

        SetActionPanelActive(Runtime.TrashPanel, true);
        if (Runtime.TrashPanel.parent != null && Runtime.TrashPanel.GetSiblingIndex() != Runtime.TrashPanel.parent.childCount - 1)
        {
            Runtime.TrashPanel.SetAsLastSibling();
        }
    }

    private static Vector3 GetGridOrigin(InventoryGrid grid)
    {
        if (grid == null)
        {
            return Vector3.zero;
        }

        if (grid.transform is RectTransform gridTransform)
        {
            float width = grid.m_inventory != null ? grid.m_inventory.GetWidth() : grid.m_width;
            return new Vector3(gridTransform.rect.width / 2f - width * grid.m_elementSpace / 2f, 0f, 0f);
        }

        return new Vector3(
            -((grid.m_inventory != null ? grid.m_inventory.GetWidth() : PlayerInventoryWidth) - 1) * grid.m_elementSpace * 0.5f,
            0f,
            0f);
    }

    private static int GetDisplayedPlayerRows(InventoryGrid playerGrid)
    {
        int rows = Mathf.Max(1, playerGrid.m_inventory != null ? playerGrid.m_inventory.GetHeight() : VanillaPlayerRows);
        bool isLocalPlayerInventory = Player.m_localPlayer != null &&
                                      playerGrid.m_inventory == GetPlayerInventory(Player.m_localPlayer);
        if (isLocalPlayerInventory && TryGetPathOfValheimanRows(playerGrid.m_inventory, out int povRows))
        {
            return povRows > 0 ? povRows : rows;
        }
        if (isLocalPlayerInventory && _equipmentAndQuickSlotsVisibleRows != null)
        {
            return GetRegularPlayerRowsOrInventoryHeight(playerGrid.m_inventory);
        }

        // AzuEPI only removes its special rows from the player grid when its separate
        // equipment panel is enabled. Automatic item actions always use regular rows.
        if (isLocalPlayerInventory && _azuEpiGetSlotGridLinearIndex != null)
        {
            return GetAzuEpiDisplayedPlayerRows(playerGrid.m_inventory);
        }

        // ExtraSlots appends hidden equipment/storage rows to the same inventory.
        // Use its public display height only for the local player's UI.
        if (_extraSlotsPlugin != null && _extraSlotsPlayerRows != null && isLocalPlayerInventory)
        {
            try { return Mathf.Clamp(_extraSlotsPlayerRows(), 1, rows); }
            catch (Exception error)
            {
                _extraSlotsPlayerRows = null; // Report once; do not throw on every UI frame.
                Log.LogWarning($"ExtraSlots inventory row lookup failed: {error.Message}");
            }
        }
        return rows;
    }

    private static int GetAzuEpiDisplayedPlayerRows(Inventory? inventory)
    {
        int rows = Mathf.Max(1, inventory != null ? inventory.GetHeight() : VanillaPlayerRows);
        return _azuEpiDisplaysEquipmentInSeparatePanel == true
            ? GetRegularPlayerRowsOrInventoryHeight(inventory)
            : rows;
    }

    private static Vector3 GetInventoryBottomButtonPosition(InventoryGrid grid, float buttonSize, int columnsFromRight) =>
        GetGridOrigin(grid) + CalculateInventoryBottomButtonPosition(GetInventoryGridWidth(grid), GetDisplayedPlayerRows(grid),
            Mathf.Max(1f, grid.m_elementSpace), buttonSize, columnsFromRight);

    private static int GetInventoryGridWidth(InventoryGrid playerGrid) =>
        Mathf.Max(1, playerGrid.m_inventory != null ? playerGrid.m_inventory.GetWidth() : PlayerInventoryWidth);

    private static Vector3 GetInventorySortPanelPosition(InventoryGrid playerGrid, float buttonSize, int rows)
    {
        float elementSpace = Mathf.Max(1f, playerGrid.m_elementSpace);
        float edgeOffset = SortButtonOutsideGap + InventorySortButtonFixedOffset.x;
        float x = SortButtonsOnLeft ? -buttonSize - edgeOffset : GetInventoryGridWidth(playerGrid) * elementSpace + edgeOffset;
        return GetGridOrigin(playerGrid) + new Vector3(
            x, -Mathf.Max(1, rows) * elementSpace + buttonSize + InventorySortButtonFixedOffset.y, 0f);
    }

    private static void OnSortButtonSideChanged(object sender, EventArgs args)
    {
        Runtime.ContainerButtonLayout = null;
        ResetInventoryButtonNavigation();
    }

    private static void LayoutButtonPair(RectTransform vanillaButton, Button? addedButton, float originalWidth, float buttonHeight, float gap, bool addedButtonOnRight)
    {
        if (vanillaButton == null || addedButton == null)
        {
            return;
        }

        RectTransform addedRect = (RectTransform)addedButton.transform;
        CopyRectTransformFrame(vanillaButton, addedRect);
        float width = Mathf.Max(1f, (originalWidth - gap) * 0.5f);
        float shift = (width + gap) * 0.5f;
        Vector3 origin = vanillaButton.localPosition;
        Vector3 vanillaPosition = origin + new Vector3(addedButtonOnRight ? -shift : shift, 0f, 0f);
        Vector3 addedPosition = origin + new Vector3(addedButtonOnRight ? shift : -shift, 0f, 0f);

        LayoutButtonRect(vanillaButton, width, buttonHeight, vanillaPosition);
        LayoutButtonRect(addedRect, width, buttonHeight, addedPosition);
    }

    private static void LayoutContainerSortButton(RectTransform anchorButton, Button? sortButton, float buttonHeight)
    {
        if (sortButton == null)
        {
            return;
        }

        RectTransform sortRect = (RectTransform)sortButton.transform;
        float sortWidth = buttonHeight;
        CopyRectTransformFrame(anchorButton, sortRect);
        float direction = SortButtonsOnLeft ? -1f : 1f;
        LayoutButtonRect(sortRect, sortWidth, buttonHeight, anchorButton.localPosition + new Vector3(direction * (GetRectWidth(anchorButton) * 0.5f + SortButtonOutsideGap + sortWidth * 0.5f), 0f, 0f));
    }

    private static void LayoutButtonRect(RectTransform rect, float width, float height, Vector3 localPosition)
    {
        rect.sizeDelta = new Vector2(width, height);
        rect.localPosition = localPosition;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private static RectTransform? LayoutActionButton(Button? button, float buttonWidth, float buttonHeight)
    {
        if (button == null)
        {
            return null;
        }

        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(buttonWidth, buttonHeight);
        rect.anchoredPosition = Vector2.zero;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        SetButtonActive(button, true);
        return rect;
    }

    private static Button? EnsureActionButton(RectTransform panel, Button template, string name, string label, UnityAction action)
    {
        Transform existing = panel.Find(name);
        Button? button = existing != null ? existing.GetComponent<Button>() : null;
        if (button == null)
        {
            button = Object.Instantiate(template, panel, false);
            button.name = name;
        }

        InventoryActionButtonMarker buttonMarker = button.gameObject.GetComponent<InventoryActionButtonMarker>() ?? button.gameObject.AddComponent<InventoryActionButtonMarker>();
        if (!buttonMarker.Initialized)
        {
            RemoveClonedControllerShortcuts(button);
            if (name == TrashButtonName) button.onClick = new Button.ButtonClickedEvent();
            else button.onClick.RemoveAllListeners();
            button.onClick.AddListener(action);
            buttonMarker.Initialized = true;
        }

        SetActionButtonLabel(button, buttonMarker, label);
        return button;
    }

    private static RectTransform? EnsureActionPanel(RectTransform parent, string name, RectTransform? cached)
    {
        RectTransform? panel = cached;
        if (panel == null || IsUnityNull(panel))
        {
            Transform existing = parent.Find(name);
            panel = existing as RectTransform;
        }

        if (panel == null || IsUnityNull(panel))
        {
            GameObject go = new(name, typeof(RectTransform));
            panel = (RectTransform)go.transform;
        }

        if (panel.parent != parent)
        {
            panel.SetParent(parent, false);
        }

        panel.name = name;
        panel.anchorMin = new Vector2(0f, 1f);
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.localScale = Vector3.one;
        panel.localRotation = Quaternion.identity;
        return panel;
    }

    private static void SetActionButtonLabel(Button button, InventoryActionButtonMarker marker, string label)
    {
        string signature = label;
        if (marker.AutoSizeInitialized && string.Equals(marker.LabelSignature, signature, StringComparison.Ordinal))
        {
            return;
        }

        foreach (TMP_Text text in GetInventoryButtonCaptionTexts<TMP_Text>(button))
        {
            Localization.instance?.RemoveTextFromCache(text);
            text.enableAutoSizing = true;
            text.fontSizeMin = 10f;
            text.fontSizeMax = Mathf.Min(Mathf.Max(text.fontSize, 14f), 16f);
            text.alignment = TextAlignmentOptions.Center;
            text.text = label;
            text.enabled = true;
        }

        foreach (UnityEngine.UI.Text text in GetInventoryButtonCaptionTexts<UnityEngine.UI.Text>(button))
        {
            Localization.instance?.RemoveTextFromCache(text);
            text.text = label;
            text.enabled = true;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = 16;
        }

        marker.AutoSizeInitialized = true;
        marker.LabelSignature = signature;
    }

    private static void SetTooltip(Button? button, string topic, string text)
    {
        if (button == null)
        {
            return;
        }

        UITooltip tooltip = button.GetComponent<UITooltip>() ?? button.gameObject.AddComponent<UITooltip>();
        EnsureTooltipPrefab(tooltip);
        tooltip.m_topic = topic;
        tooltip.m_text = text;
    }

    private static void EnsureTooltipPrefab(UITooltip? tooltip)
    {
        if (tooltip == null || tooltip.m_tooltipPrefab != null)
        {
            return;
        }

        UITooltip? source = InventoryGui.instance?.m_playerGrid?.m_elementPrefab != null
            ? InventoryGui.instance.m_playerGrid.m_elementPrefab.GetComponent<UITooltip>()
            : null;
        if (source?.m_tooltipPrefab != null)
        {
            tooltip.m_tooltipPrefab = source.m_tooltipPrefab;
            return;
        }

        InventoryGrid? playerGrid = InventoryGui.instance?.m_playerGrid;
        if (playerGrid == null)
        {
            return;
        }

        foreach (InventoryElement element in playerGrid.m_elements)
        {
            source = element != null ? element.gameObject.GetComponent<UITooltip>() : null;
            if (source?.m_tooltipPrefab != null)
            {
                tooltip.m_tooltipPrefab = source.m_tooltipPrefab;
                return;
            }
        }
    }

    internal static bool ShouldAllowTooltipHoverStart(UITooltip tooltip)
    {
        if (tooltip == null || IsUnityNull(tooltip) || tooltip.m_tooltipPrefab != null)
        {
            return true;
        }

        GameObject tooltipObject = tooltip.gameObject;
        if (tooltipObject == null ||
            !tooltipObject.name.StartsWith("InventoryActions_", StringComparison.Ordinal) ||
            tooltipObject.GetComponent<InventoryActionButtonMarker>() == null)
        {
            return true;
        }

        if (UITooltip.m_current == tooltip)
        {
            UITooltip.m_current = null;
        }

        if (UITooltip.m_hovered == tooltip.gameObject)
        {
            UITooltip.m_hovered = null;
        }

        tooltip.m_topic = "";
        tooltip.m_text = "";
        return false;
    }

    private static void CopyRectTransformFrame(RectTransform source, RectTransform target)
    {
        target.anchorMin = source.anchorMin;
        target.anchorMax = source.anchorMax;
        target.pivot = source.pivot;
        target.offsetMin = source.offsetMin;
        target.offsetMax = source.offsetMax;
        target.localScale = Vector3.one;
        target.localRotation = Quaternion.identity;
        target.localPosition = source.localPosition;
    }

    private static void DisableActionPanelChildren(RectTransform panel, Button? activeButton)
    {
        Transform? activeChild = activeButton != null ? activeButton.transform : null;
        for (int i = 0; i < panel.childCount; i++)
        {
            Transform child = panel.GetChild(i);
            if (child != activeChild && child.gameObject.activeSelf &&
                child.name.StartsWith("InventoryActions_", StringComparison.Ordinal))
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    private static void SetActionPanelActive(RectTransform? panel, bool active)
    {
        if (panel != null && !IsUnityNull(panel) && panel.gameObject.activeSelf != active)
        {
            panel.gameObject.SetActive(active);
        }
    }

    private static void HideContainerActionButtons()
    {
        SetButtonActive(Runtime.ContainerStoreAllButton, false);
        SetButtonActive(Runtime.ContainerRestockButton, false);
        SetButtonActive(Runtime.ContainerSortButton, false);
    }

    private static void CaptureRectTransformSnapshot(ref RectTransformSnapshot? snapshot, RectTransform rect)
    {
        if (rect == null)
        {
            return;
        }

        if (snapshot == null || snapshot.Rect != rect)
        {
            snapshot = new RectTransformSnapshot(rect);
        }
    }

    private static void RestoreContainerActionButtonLayout()
    {
        Runtime.ContainerButtonLayout = null;
        Runtime.TakeAllButtonOriginal?.Restore();
        Runtime.StackAllButtonOriginal?.Restore();
    }

    private static void ReleaseContainerActionButtonLayout()
    {
        RestoreContainerActionButtonLayout();
        Runtime.TakeAllButtonOriginal = null;
        Runtime.StackAllButtonOriginal = null;
        Runtime.ContainerButtonLayoutGui = null;
    }

    internal static void ReleaseContainerActionButtonLayout(InventoryGui gui)
    {
        if (Runtime.ContainerButtonLayoutGui == gui) ReleaseContainerActionButtonLayout();
    }

    private static void SetButtonActive(Button? button, bool active)
    {
        if (button != null && !IsUnityNull(button) && button.gameObject.activeSelf != active)
        {
            button.gameObject.SetActive(active);
        }
    }

    private static void SetButtonInteractable(Button? button, bool interactable)
    {
        if (button != null && !IsUnityNull(button) && button.interactable != interactable)
        {
            button.interactable = interactable;
        }
    }

    private static float GetRectWidth(RectTransform rect)
    {
        if (rect.rect.width > 0f)
        {
            return rect.rect.width;
        }

        return rect.sizeDelta.x > 0f ? rect.sizeDelta.x : 120f;
    }

    private static float GetRectHeight(RectTransform rect)
    {
        if (rect.rect.height > 0f)
        {
            return rect.rect.height;
        }

        return rect.sizeDelta.y > 0f ? rect.sizeDelta.y : 30f;
    }

    private static float GetContainerSortButtonSize(InventoryGui gui)
    {
        RectTransform? takeAllRect = gui != null && gui.m_takeAllButton != null ? gui.m_takeAllButton.transform as RectTransform : null;
        RectTransform? stackAllRect = gui != null && gui.m_stackAllButton != null ? gui.m_stackAllButton.transform as RectTransform : null;
        if (takeAllRect == null && stackAllRect == null)
        {
            return 32f;
        }

        float takeAllHeight = takeAllRect != null ? GetRectHeight(takeAllRect) : 0f;
        float stackAllHeight = stackAllRect != null ? GetRectHeight(stackAllRect) : 0f;
        return Mathf.Clamp(Mathf.Max(takeAllHeight, stackAllHeight), 24f, 36f);
    }

    private static bool HasHeldTrashCandidate(InventoryGui gui) =>
        gui != null && gui.m_dragGo != null && gui.m_dragItem != null && gui.m_dragInventory != null;

    private static void ConfigureInventoryTrashButton(Button button, float buttonSize)
    {
        ConfigureInventoryActionIcon(button, buttonSize, GetInventoryTrashIconSprite());
        ConfigureInventoryTrashTooltip(button);
    }

    private static Sprite GetInventoryTrashIconSprite()
    {
        if (Runtime.TrashIconSprite != null && !IsUnityNull(Runtime.TrashIconSprite))
        {
            return Runtime.TrashIconSprite;
        }

        const int size = 64;
        Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
        {
            name = "InventoryActions_TrashIconTexture",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color(0f, 0f, 0f, 0f);
        }

        Color line = Color.white;
        DrawTrashLine(pixels, size, 19, 18, 45, 18, 3, line);
        DrawTrashLine(pixels, size, 25, 13, 39, 13, 3, line);
        DrawTrashLine(pixels, size, 23, 22, 27, 50, 3, line);
        DrawTrashLine(pixels, size, 41, 22, 37, 50, 3, line);
        DrawTrashLine(pixels, size, 27, 50, 37, 50, 3, line);
        DrawTrashLine(pixels, size, 30, 26, 30, 45, 2, line);
        DrawTrashLine(pixels, size, 34, 26, 34, 45, 2, line);

        texture.SetPixels(pixels);
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        Runtime.TrashIconSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        Runtime.TrashIconSprite.name = "InventoryActions_TrashIcon";
        return Runtime.TrashIconSprite;
    }

    private static void DrawTrashLine(Color[] pixels, int textureSize, int x0, int y0, int x1, int y1, int thickness, Color color)
    {
        int dx = Math.Abs(x1 - x0);
        int sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0);
        int sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        while (true)
        {
            DrawTrashPoint(pixels, textureSize, x0, y0, thickness, color);
            if (x0 == x1 && y0 == y1)
            {
                break;
            }

            int e2 = 2 * err;
            if (e2 >= dy)
            {
                err += dy;
                x0 += sx;
            }

            if (e2 <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }

    private static void DrawTrashPoint(Color[] pixels, int textureSize, int x, int y, int thickness, Color color)
    {
        int radius = Math.Max(1, thickness);
        for (int yy = y - radius; yy <= y + radius; yy++)
        {
            for (int xx = x - radius; xx <= x + radius; xx++)
            {
                if (xx < 0 || xx >= textureSize || yy < 0 || yy >= textureSize)
                {
                    continue;
                }

                int pixelY = textureSize - 1 - yy;
                pixels[pixelY * textureSize + xx] = color;
            }
        }
    }

    private static void TryClickInventoryTrashPanel()
    {
        InventoryGui gui = InventoryGui.instance;
        Player player = Player.m_localPlayer;
        if (GetControllerTrashDialog() != null || !CanStartInventoryTrash(gui, player, showMessage: true))
        {
            return;
        }

        int amount = Mathf.Min(gui.m_dragAmount, gui.m_dragItem.m_stack);
        if (ShouldConfirmTrashDeletion)
            ShowInventoryTrashConfirmDialog(gui, gui.m_dragInventory, gui.m_dragItem, amount);
        else
            DeleteHeldInventoryItem(gui, player, gui.m_dragInventory, gui.m_dragItem, amount);
    }

    private static bool CanStartInventoryTrash(InventoryGui? gui, Player? player, bool showMessage)
    {
        if (!IsInventoryTrashButtonEnabled())
        {
            return false;
        }

        if (gui == null || player == null || !InventoryGui.IsVisible() || IsInventoryPanelClosing(gui))
        {
            return false;
        }

        if (player.m_isLoading || player.IsTeleporting())
        {
            return false;
        }

        if (!HasHeldTrashCandidate(gui) || gui.m_dragAmount <= 0 || gui.m_dragItem.m_stack <= 0) return false;

        Inventory? playerInventory = GetPlayerInventory(player);
        if (playerInventory == null || gui.m_dragInventory != playerInventory)
        {
            if (showMessage)
            {
                ShowInventoryTrashMessage(player, "$inventoryactions_trash_player_inventory_only", "Only player inventory items can be trashed.");
            }

            return false;
        }

        return CanTrashInventoryItem(player, playerInventory, gui.m_dragItem, showMessage);
    }

    private static bool CanTrashInventoryItem(Player player, Inventory inventory, ItemData item, bool showMessage)
    {
        if (inventory == null || item == null || !inventory.ContainsItem(item))
        {
            if (showMessage)
            {
                ShowInventoryTrashMessage(player, "$inventoryactions_trash_item_missing", "That item is no longer available.");
            }

            return false;
        }

        if (!CanTrashCell(inventory, item.m_gridPos))
        {
            if (showMessage)
            {
                ShowInventoryTrashMessage(player, "$inventoryactions_trash_hotbar_item", "Only regular inventory items can be trashed.");
            }

            return false;
        }

        if (IsFavoriteProtected(player, inventory, item))
        {
            if (showMessage)
            {
                ShowInventoryTrashMessage(player, "$inventoryactions_trash_favorite_item", "Favorite items cannot be trashed.");
            }

            return false;
        }

        return true;
    }

    private static readonly AccessTools.FieldRef<SplitDialog, Button> TrashSplitOkButton =
        AccessTools.FieldRefAccess<SplitDialog, Button>("m_splitOkButton");
    private static readonly AccessTools.FieldRef<SplitDialog, Button> TrashSplitCancelButton =
        AccessTools.FieldRefAccess<SplitDialog, Button>("m_splitCancelButton");

    private static void ShowInventoryTrashConfirmDialog(InventoryGui gui, Inventory inventory, ItemData item, int amount)
    {
        CloseInventoryTrashConfirmDialog();
        if (gui == null || gui.m_splitDialog == null || inventory == null || item == null || amount <= 0)
        {
            return;
        }

        Runtime.TrashPendingInventory = inventory;
        Runtime.TrashPendingItem = item;
        Runtime.TrashPendingAmount = amount;

        // The cloned component owns its button listeners and exposes completion events.
        SplitDialog dialog = Object.Instantiate(gui.m_splitDialog, gui.transform);
        Runtime.TrashConfirmDialog = dialog.gameObject;
        dialog.name = TrashConfirmDialogName;
        dialog.SplitAccepted += ConfirmInventoryTrashDelete;
        dialog.SplitCanceled += CloseInventoryTrashConfirmDialog;
        dialog.UpdateLimits(Mathf.Max(1, item.m_shared.m_maxStackSize), false);
        dialog.SliderValue = amount;
        dialog.m_splitSlider.gameObject.SetActive(false);
        string itemName = LocalizeUi(item.m_shared.m_name, item.m_shared.m_name);
        string format = LocalizeUi("$inventoryactions_trash_confirm_format", "Delete {item}?");
        dialog.UpdateIcon(item.GetIcon(), format.Replace("{item}", itemName));
        TMP_Text? title = dialog.transform.Find("win_bkg/Text")?.GetComponent<TMP_Text>();
        if (title != null)
        {
            title.text = LocalizeUi("$inventoryactions_trash_confirm_title", "Delete item");
        }

        SetInventoryTrashConfirmButtonText(TrashSplitOkButton(dialog), LocalizeUi("$inventoryactions_trash_delete", "Delete"), new Color(1f, 0.25f, 0.12f, 1f));
        SetInventoryTrashConfirmButtonText(TrashSplitCancelButton(dialog), LocalizeUi("$menu_cancel", "Cancel"), Color.white);
        dialog.SetActive(true);
    }
    private static void SetInventoryTrashConfirmButtonText(Button button, string label, Color color)
    {
        foreach (TMP_Text text in GetInventoryButtonCaptionTexts<TMP_Text>(button))
        {
            Localization.instance?.RemoveTextFromCache(text);
            text.text = label;
            text.color = color;
        }

        foreach (UnityEngine.UI.Text text in GetInventoryButtonCaptionTexts<UnityEngine.UI.Text>(button))
        {
            Localization.instance?.RemoveTextFromCache(text);
            text.text = label;
            text.color = color;
        }
    }

    internal static void UpdateInventoryTrashConfirmDialogInput()
    {
        if (Runtime.TrashConfirmDialog == null || IsUnityNull(Runtime.TrashConfirmDialog) || !Runtime.TrashConfirmDialog.activeSelf)
        {
            return;
        }

        if (ZInput.GetButtonDown("JoyButtonB") || ZInput.GetKeyDown(KeyCode.Escape, true))
        {
            CloseInventoryTrashConfirmDialog();
            return;
        }

        if (ZInput.GetKeyDown(KeyCode.Return, true) || ZInput.GetKeyDown(KeyCode.KeypadEnter, true))
        {
            ConfirmInventoryTrashDelete();
        }
    }

    private static void ConfirmInventoryTrashDelete()
    {
        InventoryGui gui = InventoryGui.instance;
        Player player = Player.m_localPlayer;
        Inventory? inventory = Runtime.TrashPendingInventory;
        ItemData? item = Runtime.TrashPendingItem;
        int amount = Runtime.TrashPendingAmount;
        CloseInventoryTrashConfirmDialog();

        if (gui == null || player == null || inventory == null || item == null)
        {
            return;
        }

        if (gui.m_dragInventory != inventory || gui.m_dragItem != item || !CanStartInventoryTrash(gui, player, showMessage: true))
        {
            gui.SetupDragItem(null, null, 0);
            return;
        }

        DeleteHeldInventoryItem(gui, player, inventory, item, amount);
    }

    private static void DeleteHeldInventoryItem(InventoryGui gui, Player player, Inventory inventory, ItemData item, int amount)
    {
        amount = Mathf.Min(amount, Mathf.Min(gui.m_dragAmount, item.m_stack));
        if (amount <= 0) return;
        bool fullStack = amount >= item.m_stack;
        if (fullStack)
        {
            if (((Humanoid)player).IsItemEquiped(item))
            {
                player.RemoveEquipAction(item);
                ((Humanoid)player).UnequipItem(item, false);
            }

            inventory.RemoveItem(item);
        }
        else
        {
            inventory.RemoveItem(item, amount);
        }

        gui.SetupDragItem(null, null, 0);
        gui.UpdateCraftingPanel(false);
        NotifyInventoryChanged(inventory);
        gui.m_moveItemEffects.Create(gui.transform.position, Quaternion.identity);
    }

    private static void ShowInventoryTrashMessage(Player player, string token, string fallback)
    {
        ((Character)player).Message(MessageHud.MessageType.Center, LocalizeUi(token, fallback), 0, null);
    }

    private static void CloseInventoryTrashConfirmDialog()
    {
        Runtime.TrashPendingInventory = null;
        Runtime.TrashPendingItem = null;
        Runtime.TrashPendingAmount = 0;
        if (Runtime.TrashConfirmDialog != null && !IsUnityNull(Runtime.TrashConfirmDialog))
        {
            SplitDialog? dialog = Runtime.TrashConfirmDialog.GetComponent<SplitDialog>();
            if (dialog != null)
            {
                dialog.SplitAccepted -= ConfirmInventoryTrashDelete;
                dialog.SplitCanceled -= CloseInventoryTrashConfirmDialog;
            }
            Object.Destroy(Runtime.TrashConfirmDialog);
        }

        Runtime.TrashConfirmDialog = null;
    }
}
