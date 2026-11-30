using System;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

internal sealed class GridZoomHintState : MonoBehaviour
{
    internal string? Modifier;
    internal int Language;
    internal TMP_Text? Label;
    internal Image? Wheel;
    internal TMP_FontAsset? Font;
}

public sealed partial class InventorySlotsPlugin
{
    private const float CraftingGridNameHeight = 16f;

    // SetRecipe is private in the original game DLL, including the controller path.
    private static readonly Action<InventoryGui, int, bool> CraftingSetRecipe =
        AccessTools.MethodDelegate<Action<InventoryGui, int, bool>>(
            AccessTools.Method(typeof(InventoryGui), "SetRecipe", new[] { typeof(int), typeof(bool) }));

    private static readonly Color CraftingRecipeUnavailableBackgroundColor = new(0.055f, 0.035f, 0.025f, 0.42f);
    private static readonly Color CraftingRecipeDefaultCraftableBackgroundColor = new(1f, 0.58f, 0.16f, 0.44f);
    private static readonly Color CraftingRecipeSelectedBackgroundColor = new(0.42f, 0.68f, 0.92f, 0.62f);

    private static bool HandleCraftingRecipeWheelInput(InventoryGui gui, RectTransform grid)
    {
        PrepareCraftingTooltipScrollInput(gui);
        if (HandleCraftingPinnedTooltipWheel() || HandleCraftingHoverTooltipWheel()) return true;
        // The detail ScrollRect owns mouse wheel/drag input; pinned panels above
        // it still take precedence. Never page the list underneath the detail.
        if (IsMouseOverCraftingListDetails())
        {
            HandleCraftingListDetailGamepadScroll();
            return false; // Scrolling details does not require rebuilding the recipe list.
        }
        return HandleCraftingRecipeGridZoomWheel(gui, grid) ||
               HandleCraftingRecipeGridWheel(gui, grid);
    }

    private static bool HandleCraftingRecipeGridWheel(InventoryGui gui, RectTransform grid)
    {
        Vector2 mouse = GetUiMousePosition();
        bool scrollbarTargetActive = IsCraftingRecipeScrollbarScrollTargetActive(mouse);
        bool modifierHeld = IsCraftingRecipeGridZoomModifierHeld();
        if (!_craftingListViewActive && modifierHeld && !scrollbarTargetActive)
        {
            return false;
        }

        int pageCount = GetCraftingRecipePageCount(gui);
        bool targetActive = IsCraftingRecipePageScrollTargetActive(grid, mouse, scrollbarTargetActive);
        float wheel = GetUiScrollDelta(UiScrollInputMode.Discrete);
        if (pageCount <= 1 || !targetActive)
        {
            return false;
        }

        if (Mathf.Abs(wheel) < 0.01f)
        {
            return false;
        }

        int direction = wheel < 0f ? 1 : -1;
        int oldPage = _craftingRecipePage;
        CraftingScrollMode mode = _craftingListViewActive
            ? _craftingListScrollMode?.Value ?? CraftingScrollMode.Page
            : _craftingGridScrollMode?.Value ?? CraftingScrollMode.Row;
        _craftingRecipePage = CraftingViewCore.Scroll(_craftingRecipePage, direction, mode,
            CraftingRecipes.View.Count, GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
        if (_craftingRecipePage == oldPage)
        {
            return false;
        }

        CraftingController.ClearHoveredRecipeAndRequestMouseSync();
        CraftingController.MarkRecipeGridLayoutDirty();
        if (_craftingListViewActive)
        {
            _craftingListRevealedSelection = GetSelectedCraftingRecipeIndexSafe(gui, acceptOneLevelHigher: false);
        }
        // Fast-path input can fall through into a full layout in this frame.
        ConsumeMouseUiScrollForCurrentFrame();
        int pageStart = GetCraftingRecipePageStart();
        if (!_craftingListViewActive && pageStart >= 0 && pageStart < CraftingRecipes.View.Count)
        {
            SetCraftingRecipeWithStoredVariant(gui, CraftingRecipes.View[pageStart].OriginalIndex, center: false);
        }

        return true;
    }

    private static bool HandleCraftingRecipeGridZoomWheel(InventoryGui gui, RectTransform grid)
    {
        if (_craftingListViewActive) return false;
        bool targetActive = IsCraftingRecipeGridZoomScrollTargetActive(grid, GetUiMousePosition());
        bool modifierHeld = IsCraftingRecipeGridZoomModifierHeld();
        float wheel = GetUiScrollDelta(UiScrollInputMode.Discrete);
        if (!targetActive)
        {
            return false;
        }

        if (!modifierHeld || Mathf.Abs(wheel) < 0.01f)
        {
            return false;
        }

        int current = GetCraftingRecipeGridDimension();
        int next = Mathf.Clamp(current + (wheel > 0f ? -1 : 1), CraftingRecipeGridMinDimension, CraftingRecipeGridMaxDimension);
        if (next == current)
        {
            return true;
        }

        if (_craftingRecipeGridSize != null)
        {
            _craftingRecipeGridSize.Value = next;
        }

        int selectedIndex = gui.GetSelectedRecipeIndex();
        int viewIndex = FindCraftingRecipeViewIndex(selectedIndex);
        if (viewIndex >= 0)
        {
            _craftingRecipePage = CraftingViewCore.RevealSelection(_craftingRecipePage, viewIndex,
                CraftingRecipes.View.Count, GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
        }
        else
        {
            ClampCraftingRecipePage(gui);
        }

        EnsureCraftingRecipeCells(gui, grid);
        CraftingController.MarkRecipeGridLayoutDirty();
        CraftingController.ClearHoveredRecipeAndRequestMouseSync();
        return true;
    }

    private static bool IsCraftingRecipePageScrollTargetActive(RectTransform grid, Vector2 mouse, bool scrollbarTargetActive) =>
        RectContainsCraftingRecipeIconArea(grid, mouse) ||
        scrollbarTargetActive ||
        IsGamepadUiScrollActive();

    private static bool IsCraftingRecipeGridZoomScrollTargetActive(RectTransform grid, Vector2 mouse) =>
        RectContainsCraftingRecipeIconArea(grid, mouse) ||
        IsGamepadUiScrollActive();

    private static bool IsCraftingRecipeScrollbarScrollTargetActive(Vector2 mouse)
    {
        return _craftingRecipeScrollbar != null &&
               !IsUnityNull(_craftingRecipeScrollbar) &&
               _craftingRecipeScrollbar.gameObject.activeInHierarchy &&
               RectContainsScreenPoint(_craftingRecipeScrollbar, mouse);
    }

    private static bool IsCraftingRecipeGridZoomModifierHeld() =>
        _craftingRecipeGridZoomModifier != null && IsShortcutHeldAllowingAltPair(_craftingRecipeGridZoomModifier.Value) ||
        IsGamepadCraftingRecipeGridZoomModifierHeld();

    private static bool IsGamepadCraftingRecipeGridZoomModifierHeld()
    {
        if (!IsGamepadActiveSafe())
        {
            return false;
        }

        try
        {
            return IsControllerHotkeyHeld(_controllerCraftingGridZoomModifierButton);
        }
        catch
        {
            return false;
        }
    }

    private static void UpdateCraftingRecipeGridZoomHint(InventoryGui gui, RectTransform grid)
    {
        string modifier = GetGridZoomHintModifier(!_craftingListViewActive && grid != null);
        UpdateGridZoomHint(ref CraftingUi.RecipeGridZoomHint, gui?.m_crafting, modifier);
        RectTransform? hint = CraftingUi.RecipeGridZoomHint;
        if (hint != null && hint.gameObject.activeSelf && gui?.m_crafting != null && grid != null)
        {
            PositionGridZoomHint(hint, gui.m_crafting, GetCraftingRecipeScrollbarPosition(gui, grid).x);
        }
    }

    private static void PositionGridZoomHint(RectTransform hint, RectTransform panel, float scrollbarLeft, float pageTop = 0f)
    {
        Vector2 size = hint.sizeDelta;
        float centerY = -panel.rect.height * .5f + CraftingRecipeGridZoomHintCenterOffsetY - pageTop;
        SetTopLeftRectLayout(hint, new Vector2(scrollbarLeft - CraftingRecipeGridZoomHintScrollbarGap - size.x,
            centerY + size.y * .5f), size);
    }

    private static string GetGridZoomHintModifier(bool available)
    {
        if (!available ||
            _showCraftingRecipeGridZoomHint == null ||
            _showCraftingRecipeGridZoomHint.Value.IsOff() ||
            _craftingRecipeGridZoomModifier == null ||
            _craftingRecipeGridZoomModifier.Value.MainKey == KeyCode.None)
            return "";
        return _craftingRecipeGridZoomModifier.Value.GetDisplayText();
    }

    private static void UpdateGridZoomHint(ref RectTransform? hint, RectTransform? parent, string modifierText)
    {
        if (parent == null || string.IsNullOrWhiteSpace(modifierText))
        {
            SetHintActive(hint, false);
            return;
        }

        if (hint != null && hint.parent == parent && hint.TryGetComponent(out GridZoomHintState state) &&
            state.Modifier == modifierText && state.Language == _uiLocalizationVersion &&
            state.Font == TooltipUi.DefaultFontAsset && state.Label != null && state.Label.transform.parent == hint &&
            state.Wheel != null && state.Wheel.transform.parent == hint)
        {
            if (state.Wheel.sprite == null)
            {
                Sprite? sprite = GetMouseWheelHintSprite();
                if (sprite != null) state.Wheel.sprite = sprite;
                if (state.Wheel.enabled != (sprite != null)) state.Wheel.enabled = sprite != null;
            }
            if (hint.GetSiblingIndex() != parent.childCount - 1) hint.SetAsLastSibling();
            SetHintActive(hint, true);
            return;
        }

        TMP_Text? rootText = null;
        hint = EnsureInventoryHintLabel(parent, CraftingRecipeGridZoomHintName, ref rootText);
        if (hint == null || rootText == null)
        {
            return;
        }

        float textSize = CraftingRecipeGridZoomHintFixedSize;
        float iconHeight = Mathf.Clamp(textSize * 1.35f, 14f, 42f);
        float iconWidth = Mathf.Max(10f, iconHeight * 0.72f);
        iconHeight *= MouseWheelHintScale;
        iconWidth *= MouseWheelHintScale;
        float gap = CraftingRecipeGridZoomHintFixedTextIconGap;
        string label = $"{modifierText}+";
        float height = Mathf.Max(iconHeight, textSize * 1.45f);

        rootText.text = "";
        rootText.enabled = false;
        rootText.raycastTarget = false;

        TMP_Text labelText = EnsureHintText(hint, "Label", label);
        labelText.enabled = true;
        labelText.fontSize = textSize;
        labelText.alignment = TextAlignmentOptions.Left;
        labelText.textWrappingMode = TextWrappingModes.NoWrap;
        labelText.overflowMode = TextOverflowModes.Overflow;
        labelText.color = InventoryWheelHintColor;
        labelText.raycastTarget = false;

        float textWidth = Mathf.Ceil(Mathf.Max(textSize * 1.4f, labelText.GetPreferredValues(label, 1000f, iconHeight).x + 1f));
        float width = textWidth + gap + iconWidth;
        hint.sizeDelta = new Vector2(width, height);
        hint.SetAsLastSibling();

        RectTransform textRect = (RectTransform)labelText.transform;
        textRect.anchorMin = new Vector2(0f, 0.5f);
        textRect.anchorMax = new Vector2(0f, 0.5f);
        textRect.pivot = new Vector2(0f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.sizeDelta = new Vector2(textWidth, height);
        textRect.localScale = Vector3.one;
        textRect.localRotation = Quaternion.identity;

        RectTransform icon = EnsureHintImage(hint, "MouseWheelIcon");
        icon.anchorMin = new Vector2(0f, 0.5f);
        icon.anchorMax = new Vector2(0f, 0.5f);
        icon.pivot = new Vector2(0f, 0.5f);
        icon.anchoredPosition = new Vector2(textWidth + gap, 0f);
        icon.sizeDelta = new Vector2(iconWidth, iconHeight);
        icon.localScale = Vector3.one;
        icon.localRotation = Quaternion.identity;
        icon.SetAsLastSibling();

        Image image = icon.GetComponent<Image>();
        image.sprite = GetMouseWheelHintSprite();
        image.enabled = image.sprite != null;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.color = InventoryWheelHintColor;

        state = hint.GetComponent<GridZoomHintState>() ?? hint.gameObject.AddComponent<GridZoomHintState>();
        state.Modifier = modifierText;
        state.Language = _uiLocalizationVersion;
        state.Label = labelText;
        state.Wheel = image;
        state.Font = TooltipUi.DefaultFontAsset;
        SetHintActive(hint, true);
    }

    private static void SyncCraftingRecipePageToSelected(InventoryGui gui)
    {
        int selectedIndex = gui.GetSelectedRecipeIndex();
        if (_craftingListViewActive && _craftingListRevealedSelection == selectedIndex) return;
        _craftingListRevealedSelection = selectedIndex;
        if (selectedIndex < 0)
        {
            int previousPage = _craftingRecipePage;
            _craftingRecipePage = 0;
            if (_craftingRecipePage != previousPage)
            {
                CraftingController.MarkRecipeGridLayoutDirty();
            }
            return;
        }

        int viewIndex = FindCraftingRecipeViewIndex(selectedIndex);
        int oldPage = _craftingRecipePage;
        _craftingRecipePage = CraftingViewCore.RevealSelection(oldPage, viewIndex,
            CraftingRecipes.View.Count, GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
        if (_craftingRecipePage != oldPage)
        {
            CraftingController.MarkRecipeGridLayoutDirty();
        }
    }

    private static void ClampCraftingRecipePage(InventoryGui gui)
    {
        int oldPage = _craftingRecipePage;
        _craftingRecipePage = Mathf.Clamp(_craftingRecipePage, 0, Mathf.Max(0, GetCraftingRecipePageCount(gui) - 1));
        if (_craftingRecipePage != oldPage)
        {
            CraftingController.MarkRecipeGridLayoutDirty();
        }
    }

    private static int GetCraftingRecipePageCount(InventoryGui gui)
    {
        int count = CraftingRecipes.View.Count;
        return CraftingViewCore.PageCount(count, GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
    }

    private static void LayoutCraftingRecipeGrid(InventoryGui gui, RectTransform grid, CraftingTabAdapterState adapter)
    {
        int dimension = GetCraftingRecipeGridDimension();
        int pageStart = GetCraftingRecipePageStart();
        int selectedIndex = gui.GetSelectedRecipeIndex();
        int availabilityHash = GetCraftingRecipeGridAvailabilityHash(gui, pageStart, adapter);
        CraftingRecipeGridStamp stamp = new(
            dimension,
            pageStart,
            selectedIndex,
            availabilityHash,
            GetCraftingPinnedTooltipGridSignature(),
            CraftingRecipes.View.Count,
            _craftingRecipeVariantVersion);
        if (CraftingController.CanReuseRecipeGrid(stamp))
        {
            return;
        }

        EnsureCraftingRecipeCells(gui, grid);
        var textScale = grid.GetComponent<CraftingCellTextScale>() ?? grid.gameObject.AddComponent<CraftingCellTextScale>();
        textScale.CellsChanged = true;

        bool showNames = !_craftingListViewActive;
        CraftingRecipeSortMode sortMode = _craftingRecipeSortMode?.Value ?? CraftingRecipeSortMode.TierThenGroup;
        var dividers = _showCraftingSortDividers.Value;
        bool sortByPriority = !adapter.IsRecycleNReclaim && !adapter.IsPathOfValheimanSalvage;
        bool groupVeiled = dividers != SortDividerMode.Off && sortByPriority && ShouldGroupVeiledRecipePreviewsBelowKnownRecipes();
        ulong boundaryStarts = 0;
        ulong favorites = 0;
        var foodSource = GetInventoryFoodIconSource(gui);
        var styleSource = gui.m_variantButton;
        var styleImage = styleSource != null ? styleSource.image : null;
        var style = new CraftingRecipeGridCell.StyleAppearance(styleSource, styleImage?.sprite, styleImage?.material,
            styleImage?.type ?? default, styleImage?.pixelsPerUnitMultiplier ?? 0f, styleImage?.color ?? default,
            GetVanillaButtonTextColor(styleSource));
        for (int slotIndex = 0; slotIndex < CraftingRecipes.GridCells.Count; slotIndex++)
        {
            CraftingRecipeGridCell cell = CraftingRecipes.GridCells[slotIndex];
            int viewIndex = pageStart + slotIndex;
            if (viewIndex < 0 || viewIndex >= CraftingRecipes.View.Count)
            {
                SetCraftingRecipeCellVisible(cell, false);
                continue;
            }

            CraftingRecipeViewEntry entry = CraftingRecipes.View[viewIndex];
            if (entry.IsFavorite) favorites |= 1UL << slotIndex;
            if (dividers != SortDividerMode.Off && slotIndex > 0 && IsCraftingSortBoundary(CraftingRecipes.View[viewIndex - 1], entry,
                    sortMode, sortByPriority, groupVeiled, dividers))
                boundaryStarts |= 1UL << slotIndex;
            ConfigureCraftingRecipeCell(gui, cell, entry.Pair, entry.OriginalIndex, slotIndex,
                IsCraftingRecipeTooltipPinned(entry.OriginalIndex), entry.OriginalIndex == selectedIndex, adapter, showNames, foodSource, style);
        }

        int visibleCount = Mathf.Clamp(CraftingRecipes.View.Count - pageStart, 0, CraftingRecipes.GridCells.Count);
        float pitch = GetCraftingRecipeDynamicCellSpace();
        float height = GetCraftingRecipeDynamicCellSize(pitch);
        float width = _craftingListViewActive ? CraftingListWidth : height;
        CraftingGrid.SortBoundaries.Draw(grid, dimension, visibleCount, width, height, pitch, boundaryStarts, excludeFavorites: favorites);
        CraftingGrid.FavoriteOutlines.Draw(grid, dimension, visibleCount, width, height, pitch, favorites);
        CraftingController.StoreRecipeGridStamp(stamp);
    }

    private static bool IsCraftingSortBoundary(CraftingRecipeViewEntry previous, CraftingRecipeViewEntry current,
        CraftingRecipeSortMode mode, bool sortByPriority, bool groupVeiled, SortDividerMode dividers)
    {
        if (sortByPriority && (previous.IsFavorite != current.IsFavorite || previous.Pair.CanCraft != current.Pair.CanCraft ||
            (groupVeiled && previous.IsVeiledRecipePreview != current.IsVeiledRecipePreview))) return false;
        return SortBoundaryGeometry.Different(previous.SortKey, current.SortKey, mode, dividers);
    }

    private static void SetCraftingRecipeCellVisible(CraftingRecipeGridCell cell, bool visible)
    {
        if (!visible)
        {
            ClearCurrentCraftingRecipeTooltip(cell.Tooltip);
        }

        if (cell.Go != null && !IsUnityNull(cell.Go))
        {
            if (cell.Go.activeSelf != visible) cell.Go.SetActive(visible);
        }
    }

    private static void ConfigureCraftingRecipeCell(InventoryGui gui, CraftingRecipeGridCell cell, InventoryGui.RecipeDataPair pair,
        int index, int slotIndex, bool tooltipPinned, bool craftingSelected, CraftingTabAdapterState adapter, bool showName,
        Image? foodSource, CraftingRecipeGridCell.StyleAppearance style)
    {
        if (cell.Go == null || IsUnityNull(cell.Go))
        {
            return;
        }

        if (!cell.Go.activeSelf) cell.Go.SetActive(true);
        RectTransform rect = cell.Rect;
        int dimension = GetCraftingRecipeGridDimension();
        bool masked = IsVeiledRecipeMasked(pair);
        bool actionAvailable = IsCraftingRecipeActionAvailable(pair, index, adapter);
        Color background = craftingSelected ? CraftingRecipeSelectedBackgroundColor :
            actionAvailable ? GetCraftingRecipeCraftableBackgroundColor() : CraftingRecipeUnavailableBackgroundColor;
        string amount = masked ? "" : GetCraftingRecipeCellAmountText(gui, pair);
        string quality = !masked && pair.ItemData != null ? pair.ItemData.m_quality.ToString() : "";
        string? caption = showName ? GetCraftingRecipeDisplayName(pair, includeAmount: false, adapter: adapter) : null;
        string topic = masked ? GetVeiledRecipeUnknownNameText() : GetCraftingRecipeVneiItemToken(pair);
        string tooltipText = masked ? GetVeiledRecipeUnknownDescriptionText() : GetCraftingRecipeVneiDisplayText(pair, topic);
        var food = GetCraftingRecipeFoodAppearance(gui, foodSource, pair, masked);
        bool hasStyle = !masked && pair.ItemData == null && GetCraftingRecipeVariantCount(pair) > 1;
        CraftingRecipeGridCell.DisplayState? display = null;
        if (!_craftingListViewActive && adapter.Kind == CraftingTabAdapterKind.Vanilla)
        {
            bool hasIcon = pair.Recipe?.m_item != null;
            display = new CraftingRecipeGridCell.DisplayState(pair.Recipe, pair.ItemData, index, slotIndex, dimension,
                tooltipPinned, masked, background, hasIcon, hasIcon ? GetCraftingRecipeIcon(pair) : null,
                amount, quality, caption, topic, tooltipText, food, hasStyle, hasStyle ? style : default,
                _uiLocalizationVersion, TooltipUi.DefaultFontAsset, TooltipUi.DefaultFontMaterial);
            if (cell.Display == display) return;
        }
        // List and external adapters can rewrite the same pooled cells.
        cell.Display = null;
        float cellSpace = GetCraftingRecipeDynamicCellSpace();
        float cellSize = GetCraftingRecipeDynamicCellSize(cellSpace);
        int column = slotIndex % dimension;
        int row = slotIndex / dimension;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(_craftingListViewActive ? CraftingListWidth : cellSize, cellSize);
        rect.anchoredPosition = new Vector2(column * cellSpace, -row * cellSpace);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        ConfigureCraftingRecipeCellOverlays(cell);

        if (cell.Background != null)
        {
            cell.Background.raycastTarget = true;
            cell.Background.color = background;
        }

        float nameHeight = showName ? CraftingGridNameHeight : 0f;
        ConfigureCraftingRecipeCellIcon(cell.Icon, pair, cellSize, nameHeight);
        if (!_craftingListViewActive) RestoreCraftingRecipeCellIconLayer(cell);
        ConfigureCraftingRecipeFoodIcon(cell.Food, food, cellSize);
        ConfigureCraftingRecipeCellAmountText(cell.Amount, amount, cellSize, showName);
        ConfigureCraftingRecipeCellQualityText(cell.Quality, quality, cellSize);
        ConfigureCraftingRecipeStyleButton(gui, cell, hasStyle, index, cellSize);
        SetCraftingRecipeCellChild(cell.Selected, false);
        SetCraftingRecipeCellChild(cell.Equipped, false);
        SetCraftingRecipeCellChild(cell.Queued, false);
        SetCraftingRecipeCellChild(cell.NoTeleport, false);
        SetCraftingRecipeCellChild(cell.Durability, false);
        SetCraftingRecipePinnedTooltipMarker(cell, tooltipPinned, cellSize, nameHeight);
        ConfigureCraftingRecipeVneiTooltip(cell.Tooltip, topic, tooltipText);
        if (_craftingListViewActive) ConfigureCraftingListRow(cell, pair, cellSize, actionAvailable);
        else if (caption != null) ConfigureCraftingRecipeGridName(cell, caption);
        else if (cell.Name != null) cell.Name.gameObject.SetActive(false);

        CraftingRecipeGridMarker marker = cell.Marker;
        marker.Index = index;
        marker.LookupPrefab = masked ? null : CraftingLookupPrefab(pair);
        marker.Tooltip = cell.Tooltip;
        if (!marker.Initialized)
        {
            UIInputHandler input = cell.Input;
            input.m_onPointerEnter += handler =>
            {
                CraftingRecipeGridMarker? marker = handler.GetComponent<CraftingRecipeGridMarker>();
                SetCraftingRecipeHover(marker?.Index ?? -1, marker?.Tooltip);
            };
            input.m_onPointerExit += handler =>
            {
                CraftingRecipeGridMarker? marker = handler.GetComponent<CraftingRecipeGridMarker>();
                ClearCraftingRecipeHover(marker?.Index ?? -1, marker?.Tooltip);
            };
            input.m_onLeftClick += handler =>
            {
                CraftingRecipeGridMarker? marker = handler.GetComponent<CraftingRecipeGridMarker>();
                int recipeIndex = marker?.Index ?? -1;
                ClearCraftingRecipeHover(recipeIndex, marker?.Tooltip);
                if (TryToggleCraftingRecipeFavorite(recipeIndex))
                {
                    return;
                }

                SelectCraftingRecipeFromGrid(recipeIndex);
            };
            input.m_onRightClick += handler =>
            {
                CraftingRecipeGridMarker? marker = handler.GetComponent<CraftingRecipeGridMarker>();
                int recipeIndex = marker?.Index ?? -1;
                ClearCraftingRecipeHover(recipeIndex, marker?.Tooltip);
                if (TryToggleCraftingRecipeFavorite(recipeIndex))
                {
                    return;
                }

                SelectCraftingRecipeFromGrid(recipeIndex);
            };
            marker.Initialized = true;
        }

        cell.Tooltip.enabled = false;
        cell.Display = display;
    }

    private static string GetCraftingRecipeCellAmountText(InventoryGui gui, InventoryGui.RecipeDataPair pair)
    {
        string recycleNReclaimAmount = GetRecycleNReclaimRecipeCellAmountText(gui, pair);
        if (IsPathOfValheimanSalvageTab(gui) && pair.ItemData != null)
        {
            return pair.ItemData.m_stack > 1 ? pair.ItemData.m_stack.ToString() : "";
        }
        if (!string.IsNullOrEmpty(recycleNReclaimAmount))
        {
            return recycleNReclaimAmount;
        }

        return pair.Recipe != null && pair.Recipe.m_amount > 1 ? pair.Recipe.m_amount.ToString() : "";
    }

    private static Color GetCraftingRecipeCraftableBackgroundColor() =>
        _craftingRecipeCraftableBackgroundColor?.Value ?? CraftingRecipeDefaultCraftableBackgroundColor;

    private static void SelectCraftingRecipeFromGrid(int index)
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || !TryGetCraftingRecipePair(gui, index, out _))
        {
            return;
        }

        SetCraftingRecipeWithStoredVariant(gui, index, center: false);
    }

    private static void SetCraftingRecipeHover(int index, UITooltip? tooltip)
    {
        if (_craftingListViewActive)
        {
            // Pinning still targets the hovered row; List only suppresses the
            // automatic popup and does not claim the global vanilla tooltip.
            CraftingController.SetHoveredRecipe(index);
            return;
        }
        if (CraftingController.IsHoveredRecipe(index))
        {
            SetCurrentCraftingRecipeTooltip(tooltip);
            return;
        }

        CraftingController.SetHoveredRecipe(index);
        SetCurrentCraftingRecipeTooltip(tooltip);
    }

    private static void SyncCraftingRecipeHoverWithMouseIfRequested()
    {
        if (!CraftingController.ConsumeRecipeHoverMouseSync() ||
            !TryGetCraftingRecipeCellUnderMouse(out int index, out UITooltip? tooltip))
        {
            return;
        }

        SetCraftingRecipeHover(index, tooltip);
    }

    private static bool TryGetCraftingRecipeCellUnderMouse(out int index, out UITooltip? tooltip)
    {
        index = -1;
        tooltip = null;

        RectTransform? grid = _craftingRecipeGrid;
        if (grid == null || IsUnityNull(grid) || !grid.gameObject.activeInHierarchy)
        {
            return false;
        }

        Vector2 mouse = GetUiMousePosition();
        int pageStart = GetCraftingRecipePageStart();
        for (int slotIndex = 0; slotIndex < CraftingRecipes.GridCells.Count; slotIndex++)
        {
            CraftingRecipeGridCell cell = CraftingRecipes.GridCells[slotIndex];
            if (cell.Go == null ||
                IsUnityNull(cell.Go) ||
                !cell.Go.activeInHierarchy ||
                !RectContainsScreenPoint(cell.Rect, mouse))
            {
                continue;
            }

            int viewIndex = pageStart + slotIndex;
            index = viewIndex >= 0 && viewIndex < CraftingRecipes.View.Count
                ? CraftingRecipes.View[viewIndex].OriginalIndex
                : cell.Marker.Index;
            tooltip = cell.Tooltip;
            return index >= 0;
        }

        return false;
    }

    private static void ClearCraftingRecipeHover(int index, UITooltip? tooltip)
    {
        if (!CraftingController.IsHoveredRecipe(index))
        {
            ClearCurrentCraftingRecipeTooltip(tooltip);
            return;
        }

        CraftingController.ClearHoveredRecipe();
        ClearCurrentCraftingRecipeTooltip(tooltip);
        HideCraftingTooltipRecipeOverlay();
    }

    private static void SetCurrentCraftingRecipeTooltip(UITooltip? tooltip)
    {
        if (tooltip == null || IsUnityNull(tooltip) || string.IsNullOrWhiteSpace(tooltip.m_topic))
        {
            return;
        }

        UITooltip.m_current = tooltip;
    }

    private static void ClearCurrentCraftingRecipeTooltip(UITooltip? tooltip)
    {
        if (tooltip != null && !IsUnityNull(tooltip) && UITooltip.m_current == tooltip)
        {
            UITooltip.m_current = null;
        }
    }

    private static void ConfigureCraftingRecipeVneiTooltip(UITooltip tooltip, string topic, string text)
    {
        tooltip.m_topic = topic;
        tooltip.m_text = text;
        InventorySlotsTooltipDisplayData displayData = tooltip.GetComponent<InventorySlotsTooltipDisplayData>() ?? tooltip.gameObject.AddComponent<InventorySlotsTooltipDisplayData>();
        displayData.Configure(topic, text, "");
    }

    private static string GetCraftingRecipeVneiItemToken(InventoryGui.RecipeDataPair pair)
    {
        if (pair.ItemData != null)
        {
            string prefab = GetItemPrefabName(pair.ItemData);
            return !string.IsNullOrWhiteSpace(prefab) ? prefab : pair.ItemData.m_shared?.m_name ?? "";
        }

        ItemDrop? recipeItem = pair.Recipe?.m_item;
        if (recipeItem == null)
        {
            return "";
        }

        string prefabName = recipeItem.m_itemData.m_dropPrefab != null ? recipeItem.m_itemData.m_dropPrefab.name : recipeItem.name;
        return !string.IsNullOrWhiteSpace(prefabName)
            ? CleanPrefabName(prefabName)
            : recipeItem.m_itemData.m_shared?.m_name ?? "";
    }

    private static string GetCraftingRecipeVneiDisplayText(InventoryGui.RecipeDataPair pair, string fallback)
    {
        string sharedName = pair.ItemData?.m_shared?.m_name ?? pair.Recipe?.m_item?.m_itemData.m_shared?.m_name ?? "";
        if (string.IsNullOrWhiteSpace(sharedName))
        {
            return fallback;
        }

        return Localization.instance != null ? Localization.instance.Localize(sharedName) : sharedName;
    }

    private static void ConfigureCraftingRecipeCellOverlays(CraftingRecipeGridCell cell)
    {
        foreach (Transform child in cell.Rect)
        {
            string name = child.name.ToLowerInvariant();
            if (!name.Contains("bkg") &&
                !name.Contains("background") &&
                !name.Contains("border") &&
                !name.Contains("frame") &&
                name is not ("selected" or "equiped" or "queued" or "noteleport" or "durability"))
            {
                continue;
            }

            if (child is not RectTransform rect)
            {
                continue;
            }

            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = cell.Rect.sizeDelta;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }
    }

    private static void ConfigureCraftingRecipeCellIcon(Image? icon, InventoryGui.RecipeDataPair pair, float cellSize, float nameHeight = 0f)
    {
        if (icon == null || !UpdateCraftingRecipeIconImage(icon, pair))
        {
            return;
        }

        RectTransform rect = icon.rectTransform;
        float padding = Mathf.Clamp(cellSize * 0.08f, 5f, 12f);
        float iconSize = Mathf.Max(16f, cellSize - padding - Mathf.Max(padding, nameHeight));
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2((cellSize - iconSize) * 0.5f, -padding);
        rect.sizeDelta = new Vector2(iconSize, iconSize);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private static bool UpdateCraftingRecipeIconImage(Image icon, InventoryGui.RecipeDataPair pair)
    {
        bool visible = pair.Recipe != null && pair.Recipe.m_item != null;
        icon.gameObject.SetActive(visible);
        if (!visible) return false;
        icon.sprite = GetCraftingRecipeIcon(pair);
        icon.color = IsVeiledRecipeMasked(pair) ? Color.black : Color.white;
        icon.raycastTarget = false;
        return true;
    }

    private static void RestoreCraftingRecipeCellIconLayer(CraftingRecipeGridCell cell)
    {
        RectTransform? icon = cell.Icon?.rectTransform;
        if (icon == null || icon.parent != cell.Rect) return;

        // Reused list cells may have raised the icon above these labels.
        // Lower only the icon; preserve the order of badges and controls.
        int current = icon.GetSiblingIndex();
        int target = current;
        if (cell.Amount != null && cell.Amount.rectTransform.parent == cell.Rect)
            target = Mathf.Min(target, cell.Amount.rectTransform.GetSiblingIndex());
        if (cell.Quality != null && cell.Quality.rectTransform.parent == cell.Rect)
            target = Mathf.Min(target, cell.Quality.rectTransform.GetSiblingIndex());
        if (target < current) icon.SetSiblingIndex(target);
    }

    private static CraftingRecipeGridCell.FoodAppearance GetCraftingRecipeFoodAppearance(InventoryGui gui, Image? source,
        InventoryGui.RecipeDataPair pair, bool masked)
    {
        ItemData? item = pair.ItemData ?? pair.Recipe?.m_item?.m_itemData;
        if (masked || item == null || source == null || source.sprite == null ||
            !TryGetSlotForkDominantFoodStat(item, out var stat)) return default;
        Color color = stat switch
        {
            FoodStat.Health => gui.m_playerGrid.m_foodHealthColor,
            FoodStat.Stamina => gui.m_playerGrid.m_foodStaminaColor,
            FoodStat.Eitr => gui.m_playerGrid.m_foodEitrColor,
            _ => Color.white
        };
        return new(source.sprite, source.material, source.type, color);
    }

    private static void ConfigureCraftingRecipeFoodIcon(Image? foodIcon, CraftingRecipeGridCell.FoodAppearance food, float cellSize)
    {
        if (foodIcon == null) return;
        foodIcon.gameObject.SetActive(food.Sprite != null);
        if (food.Sprite == null) return;
        foodIcon.sprite = food.Sprite;
        foodIcon.material = food.Material;
        foodIcon.type = food.Type;
        foodIcon.preserveAspect = true;
        foodIcon.raycastTarget = false;
        foodIcon.color = food.Tint;

        RectTransform rect = foodIcon.rectTransform;
        float size = Mathf.Clamp(cellSize * 0.3f, 16f, 30f);
        float inset = Mathf.Clamp(cellSize * 0.035f, 2f, 5f);
        rect.anchorMin = Vector2.one;
        rect.anchorMax = Vector2.one;
        rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(inset, -inset);
        rect.sizeDelta = new Vector2(size, size);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        rect.SetAsLastSibling();
    }

    private static Image? GetInventoryFoodIconSource(InventoryGui gui)
    {
        InventoryGrid? grid = gui.m_playerGrid;
        if (grid == null)
        {
            return null;
        }

        if (grid.m_elements != null)
        {
            foreach (InventoryElement element in grid.m_elements)
            {
                if (element?.m_food != null && element.m_food.sprite != null)
                {
                    return element.m_food;
                }
            }
        }

        Transform? foodTransform = grid.m_elementPrefab != null
            ? grid.m_elementPrefab.transform.Find("foodicon")
            : null;
        return foodTransform != null ? foodTransform.GetComponent<Image>() : null;
    }

    private static void ConfigureCraftingRecipeStyleButton(InventoryGui gui, CraftingRecipeGridCell cell, bool visible, int originalIndex, float cellSize)
    {
        RectTransform? button = EnsureCraftingRecipeStyleButton(gui, cell);
        if (button == null)
        {
            return;
        }

        button.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }

        float height = Mathf.Clamp(cellSize * 0.224f, 14f, 21f);
        float width = Mathf.Clamp(cellSize * 0.476f, 31f, 50f);
        button.anchorMin = new Vector2(0f, 1f);
        button.anchorMax = new Vector2(0f, 1f);
        button.pivot = new Vector2(0f, 1f);
        button.anchoredPosition = new Vector2(cellSize - width - 2f, -2f);
        button.sizeDelta = new Vector2(width, height);
        button.localScale = Vector3.one;
        button.localRotation = Quaternion.identity;
        button.SetAsLastSibling();

        if (button.GetComponent<Image>() is { } image)
        {
            ApplyVanillaButtonImage(gui.m_variantButton, image);
            image.raycastTarget = true;
        }

        TMP_Text? label = button.Find("Label")?.GetComponent<TMP_Text>();
        if (label != null)
        {
            ApplyDefaultFontAsset(label);
            label.text = LocalizeUi("$inventoryslots_style", "Style");
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 7f;
            label.fontSizeMax = Mathf.Clamp(height * 0.66f, 9f, 12f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Truncate;
            label.color = GetVanillaButtonTextColor(gui.m_variantButton);
            label.raycastTarget = false;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            labelRect.localScale = Vector3.one;
            labelRect.localRotation = Quaternion.identity;
        }

        CraftingRecipeStyleButtonMarker marker = button.GetComponent<CraftingRecipeStyleButtonMarker>() ?? button.gameObject.AddComponent<CraftingRecipeStyleButtonMarker>();
        marker.Index = originalIndex;
        marker.Gui = gui;
    }

    private static RectTransform? EnsureCraftingRecipeStyleButton(InventoryGui gui, CraftingRecipeGridCell cell)
    {
        if (cell.Rect == null || IsUnityNull(cell.Rect))
        {
            return null;
        }

        Transform? existing = cell.Rect.Find(CraftingRecipeStyleButtonName);
        RectTransform? button = existing != null ? existing.GetComponent<RectTransform>() : null;
        if (button == null)
        {
            button = new GameObject(CraftingRecipeStyleButtonName, typeof(RectTransform), typeof(Image), typeof(UIInputHandler), typeof(CraftingRecipeStyleButtonMarker)).GetComponent<RectTransform>();
            button.SetParent(cell.Rect, false);
            CreateTextRect("Label", button);

            UIInputHandler input = button.GetComponent<UIInputHandler>();
            input.m_onLeftClick += handler => ShowCraftingRecipeStyleDialog(handler.GetComponent<CraftingRecipeStyleButtonMarker>());
        }

        return button;
    }

    internal static void ApplyVanillaButtonImage(Button? source, Image target)
    {
        Image? sourceImage = source != null && !IsUnityNull(source) ? source.image : null;
        if (sourceImage != null)
        {
            target.sprite = sourceImage.sprite;
            target.type = sourceImage.type;
            target.material = sourceImage.material;
            target.pixelsPerUnitMultiplier = sourceImage.pixelsPerUnitMultiplier;
            target.color = sourceImage.color;
            return;
        }

        target.sprite = GetSolidUiSprite();
        target.type = Image.Type.Sliced;
        target.color = new Color(0.02f, 0.015f, 0.01f, 0.76f);
    }

    private static void ApplyCraftingHeaderButtonStyle(InventoryGui gui, Button button)
    {
        Button? source = gui.m_tabCraft != null ? gui.m_tabCraft : gui.m_tabUpgrade;
        Image image = button.GetComponent<Image>();
        ApplyVanillaButtonImage(source, image);
        image.raycastTarget = true;
        button.targetGraphic = image;
        // The active native tab is disabled; these controls must remain repeatable toggles.
        button.interactable = true;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        if (source != null && source.transition == Selectable.Transition.SpriteSwap)
        {
            SpriteState sprites = source.spriteState;
            sprites.selectedSprite = null;
            button.spriteState = sprites;
            button.transition = Selectable.Transition.SpriteSwap;
        }
        else
        {
            // A foreign tab may use an Animator or no transition. Do not copy its
            // behavior/components; retain pointer feedback using a color transition.
            ColorBlock colors = source != null && source.transition == Selectable.Transition.ColorTint
                ? source.colors : ColorBlock.defaultColorBlock;
            if (source == null || source.transition != Selectable.Transition.ColorTint)
            {
                colors.normalColor = new Color(0.9f, 0.9f, 0.9f, 1f);
                colors.highlightedColor = Color.white;
                colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
                colors.fadeDuration = 0.08f;
            }
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
            button.transition = Selectable.Transition.ColorTint;
        }
    }

    private static void ApplyCraftingHeaderButtonLabelStyle(TMP_Text label)
    {
        ApplyDefaultFontAsset(label);
        label.fontSize = 15f;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10f;
        label.fontSizeMax = 15f;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Truncate;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Normal;
        label.color = new Color(1f, 0.86f, 0.52f, 0.95f);
        label.raycastTarget = false;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private static Color GetVanillaButtonTextColor(Button? button)
    {
        if (button != null && !IsUnityNull(button) && button.GetComponentInChildren<TMP_Text>(true) is { } text)
        {
            return text.color;
        }

        return new Color(1f, 0.84f, 0.32f, 1f);
    }

    private static void ShowCraftingRecipeStyleDialog(CraftingRecipeStyleButtonMarker? marker)
    {
        InventoryGui? gui = marker != null && marker.Gui != null && !IsUnityNull(marker.Gui) ? marker.Gui : InventoryGui.instance;
        if (gui == null || !TryGetCraftingRecipePair(gui, marker?.Index ?? -1, out InventoryGui.RecipeDataPair pair) || pair.Recipe == null)
        {
            return;
        }

        int variantCount = GetCraftingRecipeVariantCount(pair);
        if (variantCount <= 1)
        {
            return;
        }

        SetCraftingRecipeWithStoredVariant(gui, marker!.Index, center: false);
        gui.OnShowVariantSelection();
    }

    internal static void OnCraftingRecipeVariantSelected(InventoryGui gui, int variant)
    {
        if (gui == null || !ShouldShowCraftingPanelRedesign(gui))
        {
            return;
        }

        InventoryGui.RecipeDataPair pair = gui.m_selectedRecipe;
        Recipe? recipe = pair.Recipe;
        if (recipe == null || pair.ItemData != null || GetCraftingRecipeVariantCount(pair) <= 1)
        {
            return;
        }

        SetCraftingRecipeVariant(recipe, variant);
        CraftingController.MarkRecipeGridLayoutDirty();
        UpdateCraftingPanelRedesign(gui, CraftingPanelUpdateReason.StateChanged);
    }

    private static void SetCraftingRecipeWithStoredVariant(InventoryGui gui, int index, bool center)
    {
        CraftingSetRecipe(gui, index, center);
        ApplyCraftingRecipeVariantToGui(gui, index);
    }

    private static void ApplyCraftingRecipeVariantToGui(InventoryGui gui, int index)
    {
        if (gui == null || !TryGetCraftingRecipePair(gui, index, out InventoryGui.RecipeDataPair pair) || pair.Recipe == null || pair.ItemData != null)
        {
            return;
        }

        int variantCount = GetCraftingRecipeVariantCount(pair);
        if (variantCount <= 1)
        {
            gui.m_selectedVariant = 0;
            return;
        }

        gui.m_selectedVariant = GetCraftingRecipeVariant(pair);
    }

    private static int GetCraftingRecipeVariant(InventoryGui.RecipeDataPair pair)
    {
        if (pair.ItemData != null)
        {
            return Mathf.Clamp(pair.ItemData.m_variant, 0, Mathf.Max(0, GetCraftingRecipeVariantCount(pair) - 1));
        }

        if (pair.Recipe == null || GetCraftingRecipeVariantCount(pair) <= 1)
        {
            return 0;
        }

        int variant = CraftingRecipes.Variants.TryGetValue(pair.Recipe, out int stored) ? stored : 0;
        return Mathf.Clamp(variant, 0, GetCraftingRecipeVariantCount(pair) - 1);
    }

    private static void SetCraftingRecipeVariant(Recipe recipe, int variant)
    {
        if (recipe == null)
        {
            return;
        }

        int variantCount = GetRecipeVariantCount(recipe);
        int clamped = Mathf.Clamp(variant, 0, Mathf.Max(0, variantCount - 1));
        if (CraftingRecipes.Variants.TryGetValue(recipe, out int current) && current == clamped)
        {
            return;
        }

        CraftingRecipes.Variants[recipe] = clamped;
        _craftingRecipeVariantVersion++;
    }

    private static int GetCraftingRecipeVariantCount(InventoryGui.RecipeDataPair pair) =>
        pair.Recipe != null ? GetRecipeVariantCount(pair.Recipe) : 1;

    private static int GetRecipeVariantCount(Recipe recipe)
    {
        ItemData? item = recipe?.m_item != null ? recipe.m_item.m_itemData : null;
        if (item?.m_shared == null || item.m_shared.m_icons == null)
        {
            return 1;
        }

        int icons = Mathf.Max(1, item.m_shared.m_icons.Length);
        int variants = Mathf.Max(1, item.m_shared.m_variants);
        return Mathf.Min(icons, variants);
    }

    private static Sprite? GetCraftingRecipeIcon(InventoryGui.RecipeDataPair pair)
    {
        if (pair.ItemData != null)
        {
            return pair.ItemData.GetIcon();
        }

        if (pair.Recipe?.m_item == null)
        {
            return null;
        }

        ItemData item = pair.Recipe.m_item.m_itemData;
        int variant = GetCraftingRecipeVariant(pair);
        if (item.m_shared?.m_icons != null && variant >= 0 && variant < item.m_shared.m_icons.Length)
        {
            return item.m_shared.m_icons[variant];
        }

        return item.GetIcon();
    }

    private static TMP_Text EnsureCraftingRecipeCellName(CraftingRecipeGridCell cell)
    {
        if (cell.Name == null)
        {
            CreateTextRect("Name", cell.Rect, out TMP_Text label);
            cell.Name = label;
        }
        TMP_Text name = cell.Name;
        ApplyDefaultFontAsset(name);
        name.gameObject.SetActive(true);
        name.raycastTarget = false;
        name.overflowMode = TextOverflowModes.Truncate;
        return name;
    }

    private static void ConfigureCraftingRecipeGridName(CraftingRecipeGridCell cell, string caption)
    {
        TMP_Text name = EnsureCraftingRecipeCellName(cell);
        name.text = caption;
        name.color = Color.white;
        name.alignment = TextAlignmentOptions.Bottom;
        name.textWrappingMode = TextWrappingModes.NoWrap;
        name.maxVisibleLines = 1;
        name.enableAutoSizing = true;
        name.fontSizeMin = 10f;
        name.fontSizeMax = 12f;
        SetRectLayout(name.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            Vector2.zero, new Vector2(-4f, CraftingGridNameHeight));
    }

    private static void ConfigureCraftingRecipeCellAmountText(TMP_Text? text, string value, float cellSize, bool showName)
    {
        if (text == null) return;
        text.enableAutoSizing = showName;
        if (showName)
        {
            Vector2 topLeft = new(0f, 1f);
            ConfigureCraftingRecipeCellText(text, string.IsNullOrEmpty(value) ? "" : "×" + value, cellSize,
                TextAlignmentOptions.TopLeft, topLeft, topLeft, new Vector2(1f, -1f));
            text.fontSizeMin = 10f;
            text.fontSizeMax = Mathf.Clamp(cellSize * 0.22f, 12f, 24f);
            RectTransform rect = text.rectTransform;
            rect.sizeDelta = new Vector2(cellSize * 0.5f - rect.anchoredPosition.x, rect.sizeDelta.y);
        }
        else
        {
            Vector2 bottomCenter = new(0.5f, 0f);
            ConfigureCraftingRecipeCellText(text, value, cellSize, TextAlignmentOptions.Bottom, bottomCenter, bottomCenter, new Vector2(0f, 1f));
        }
    }

    private static void ConfigureCraftingRecipeCellQualityText(TMP_Text? text, string value, float cellSize)
    {
        ConfigureCraftingRecipeCellText(text, value, cellSize, TextAlignmentOptions.TopRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f));
    }

    private static void ConfigureCraftingRecipeCellText(TMP_Text? text, string value, float cellSize, TextAlignmentOptions alignment, Vector2 anchor, Vector2 pivot, Vector2 direction)
    {
        if (text == null)
        {
            return;
        }

        ApplyDefaultFontAsset(text);
        text.text = value;
        text.gameObject.SetActive(!string.IsNullOrEmpty(value));
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.fontSize = Mathf.Clamp(cellSize * 0.28f, 16f, 34f);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        float margin = Mathf.Clamp(cellSize * 0.06f, 4f, 10f);
        float height = Mathf.Clamp(cellSize * 0.32f, 20f, 42f);
        rect.anchoredPosition = new Vector2(direction.x * margin, direction.y * margin);
        rect.sizeDelta = new Vector2(cellSize - margin * 2f, height);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private static void SetCraftingRecipeCellChild(GameObject? child, bool active)
    {
        if (child == null)
        {
            return;
        }

        if (string.Equals(child.name, "selected", StringComparison.OrdinalIgnoreCase) &&
            child.TryGetComponent(out Image image))
        {
            if (!child.activeSelf)
            {
                child.SetActive(true);
            }

            image.enabled = true;
            Color color = image.color;
            color.a = active ? Mathf.Max(color.a, 0.38f) : 0f;
            image.color = color;
            return;
        }

        if (child.activeSelf != active)
        {
            child.SetActive(active);
        }
    }

    private static void SetCraftingRecipePinnedTooltipMarker(CraftingRecipeGridCell cell, bool active, float cellSize, float nameHeight)
    {
        RectTransform? marker = EnsureCraftingRecipePinnedTooltipMarker(cell);
        if (marker == null)
        {
            return;
        }

        ConfigureCraftingRecipePinnedTooltipMarker(marker, cellSize, nameHeight);
        marker.gameObject.SetActive(active);
        if (active)
        {
            marker.SetAsLastSibling();
        }
    }

    private static RectTransform? EnsureCraftingRecipePinnedTooltipMarker(CraftingRecipeGridCell cell)
    {
        if (cell.Rect == null || IsUnityNull(cell.Rect))
        {
            return null;
        }

        Transform existing = cell.Rect.Find(CraftingPinnedTooltipMarkerName);
        RectTransform? marker = existing != null ? existing.GetComponent<RectTransform>() : null;
        if (marker == null)
        {
            marker = CreateTextRect(CraftingPinnedTooltipMarkerName, cell.Rect, out TMP_Text text, active: false);
            text.text = "T";
        }

        return marker;
    }

    private static void ConfigureCraftingRecipePinnedTooltipMarker(RectTransform marker, float cellSize, float nameHeight)
    {
        if (marker == null || IsUnityNull(marker))
        {
            return;
        }

        float margin = Mathf.Clamp(cellSize * 0.06f, 4f, 8f);
        float markerSize = Mathf.Clamp(cellSize * 0.34f, 20f, 28f);
        float fontSize = Mathf.Clamp(cellSize * 0.28f, 16f, 24f);
        float bottom = margin + nameHeight;
        string signature = $"{margin:0.###}|{markerSize:0.###}|{fontSize:0.###}|{bottom:0.###}";
        CraftingPinnedTooltipMarkerState state = marker.GetComponent<CraftingPinnedTooltipMarkerState>() ?? marker.gameObject.AddComponent<CraftingPinnedTooltipMarkerState>();
        if (string.Equals(state.LayoutSignature, signature, StringComparison.Ordinal))
        {
            return;
        }

        SetRectLayout(marker, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-margin, bottom), new Vector2(markerSize, markerSize));

        TMP_Text? text = marker.GetComponent<TMP_Text>();
        if (text == null)
        {
            state.LayoutSignature = signature;
            return;
        }

        ApplyDefaultFontAsset(text);
        text.text = "T";
        text.alignment = TextAlignmentOptions.BottomRight;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.outlineColor = new Color32(0, 0, 0, 230);
        text.outlineWidth = 0.18f;
        text.raycastTarget = false;
        state.LayoutSignature = signature;
    }

    private static bool RectContainsCraftingRecipeIconArea(RectTransform grid, Vector2 screenPoint)
    {
        Vector2 localPoint = grid.InverseTransformPoint(screenPoint);
        Rect recipeIconArea = new(
            0f,
            -CraftingRecipeIconRows * CraftingRecipeGridCellSpace,
            _craftingListViewActive ? CraftingListWidth : CraftingRecipeGridColumns * CraftingRecipeGridCellSpace,
            CraftingRecipeIconRows * CraftingRecipeGridCellSpace);
        return recipeIconArea.Contains(localPoint);
    }
}

