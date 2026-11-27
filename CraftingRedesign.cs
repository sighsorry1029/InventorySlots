using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void UpdateCraftingPanelRedesign(InventoryGui gui, CraftingPanelUpdateReason reason = CraftingPanelUpdateReason.FrameTick)
    {
        if (TryYieldCraftingToPathOfValheimanAnvil(gui)) return;
        if (IsPathOfValheimanCharacterActive(gui)) return;
        // Vanilla can call UpdateRecipe later in the same frame as Hide because
        // Update cached visibility before closing. Do not rebuild the UI that
        // OnInventoryGuiHide is preserving; IsVisible still has an outro grace.
        if (reason == CraftingPanelUpdateReason.FrameTick &&
            (IsInventoryClosingLayoutPending(gui) || IsInventoryPanelClosing(gui)))
        {
            return;
        }

        PrepareCraftingTabAdapterPreflight(gui);
        CraftingTabAdapterState adapter = GetCraftingTabAdapterState(gui);

        // Optional tabs retain their full refresh and dynamic compatibility policies.
        if (reason == CraftingPanelUpdateReason.FrameTick && adapter.Kind != CraftingTabAdapterKind.Vanilla)
        {
            reason = CraftingPanelUpdateReason.RecipeChanged;
        }

        if (reason == CraftingPanelUpdateReason.RecipeListChanged)
        {
            ClearCraftingRecipeCaches(classificationRulesChanged: false);
            InvalidateCraftingRecipeView();
            InvalidateCraftingVanillaHiddenState();
        }

        bool shouldShowRedesign = ShouldShowCraftingPanelRedesign(gui, adapter);
        UpdateCraftingViewMode(adapter, shouldShowRedesign);
        if (!shouldShowRedesign)
        {
            HidePathOfValheimanReturns();
            RestorePathOfValheimanRadiusButton(gui);
            UpdateCraftingTabAdapterSuppression(gui, shouldSuppress: false, adapter);
            if (_craftingRedesignApplied)
            {
                HideCraftingPanelRedesign();
            }

            if (adapter.IsForeign)
            {
                HideForeignCraftingRedesignResidue(gui);
            }

            return;
        }

        UpdateCraftingTabAdapterSuppression(gui, shouldSuppress: true, adapter);
        if (reason == CraftingPanelUpdateReason.FrameTick && TryRunCraftingPanelFrameFastPath(gui, adapter))
        {
            return;
        }

        bool firstApply = !_craftingRedesignApplied;
        bool modelRefresh = CraftingController.NeedsModelRefresh(reason, firstApply);

        RectTransform? grid = EnsureCraftingRecipeGrid(gui, syncCells: modelRefresh);
        if (grid == null)
        {
            return;
        }

        if (modelRefresh)
        {
            RebuildStationInputTokens();
        }

        _craftingRedesignApplied = true;

        SyncPinnedTooltipContextWithCraftingTab(gui);
        EnsureCraftingVanillaRecipeElementsHidden(gui);
        ApplyCraftingTabAdapterVisibility(gui, adapter);

        CaptureCraftingStationLevelLayout(gui);
        UpdateCraftingPanelHeightExtension(gui);
        LayoutCraftingStationLevel(gui);
        ResetCraftingCountIfSelectionChanged(gui);
        HandleCraftingCountWheel();
        UpdateCraftingQueueLifecycle(gui);
        TryContinueCraftingQueue(gui);
        EnsureCraftingFavoritesLoaded(Player.m_localPlayer);
        HandleCraftingGroupFavoriteClearShortcut();
        UpdateCraftingSearchInput(gui, grid);
        UpdateCraftingSortModeButtons(gui, grid);
        if (adapter.UsesDefaultGroupRail)
        {
            UpdateCraftingGroupRail(gui, grid);
        }
        else
        {
            HideCraftingGroupRail();
        }

        bool viewChanged = UpdateCraftingRecipeView(gui);
        if (viewChanged) _craftingListRevealedSelection = int.MinValue;
        EnsureSelectedCraftingRecipeVisible(gui, adapter);
        bool recipeWheelHandled = HandleCraftingRecipeWheelInput(gui, grid);
        if (!recipeWheelHandled)
        {
            SyncCraftingRecipePageToSelected(gui);
        }

        ClampCraftingRecipePage(gui);
        UpdateCraftingGridLayering(gui, grid);
        LayoutCraftingRecipeGrid(gui, grid, adapter);
        UpdateCraftingRecipeScrollbar(gui, grid);
        UpdateCraftingTooltipRecipeOverlay(gui);
        LayoutCraftingTabAdapterBottomControls(gui, grid, adapter);
        UpdateCraftingRecipeGridZoomHint(gui, grid);
        UpdateCraftingViewControls(gui, grid, adapter);
        RepairCraftingPinnedTooltipTextVisibility();
        FinalizeCraftingTabAdapterFrame(gui, adapter, firstApply, reason, viewChanged);

        StoreCraftingFrameFastPathSignature(gui, adapter);
    }

    private static void UpdateCraftingPanelHeightExtension(InventoryGui gui)
    {
        if (gui.m_crafting == null)
        {
            return;
        }

        float extension = CraftingPanelBottomFixedExtension;
        if (extension <= 0.01f)
        {
            RestoreCraftingPanelExtension(gui);
            return;
        }

        ApplyCraftingPanelExtension(gui, extension);
    }

    private static void RestoreCraftingPanelHeightExtension(InventoryGui? gui = null)
    {
        RestoreCraftingPanelExtension(gui);
    }

    private static void ApplyCraftingPanelExtension(InventoryGui gui, float extension)
    {
        RectTransform panel = gui.m_crafting;
        Vector2 originalSize = _craftingPanelRootSnapshot != null && _craftingPanelRootSnapshot.Rect == panel
            ? _craftingPanelOriginalSizeDelta
            : panel.sizeDelta;
        Vector2 targetSize = new(originalSize.x, originalSize.y + extension);
        string signature = $"{panel.GetInstanceID()}|{extension:0.###}|{panel.childCount}";
        if (_craftingPanelRootSnapshot != null &&
            _craftingPanelRootSnapshot.Rect == panel &&
            string.Equals(_craftingPanelExtensionSignature, signature, StringComparison.Ordinal) &&
            (panel.sizeDelta - targetSize).sqrMagnitude <= 0.0001f)
        {
            return;
        }

        if (_craftingPanelRootSnapshot == null || _craftingPanelRootSnapshot.Rect != panel)
        {
            _craftingPanelRootSnapshot = new RectTransformSnapshot(panel);
            _craftingPanelOriginalSizeDelta = panel.sizeDelta;
            originalSize = _craftingPanelOriginalSizeDelta;
            RememberAppearancePanelBaseline(panel, originalSize.y);
            targetSize = new Vector2(originalSize.x, originalSize.y + extension);
            CraftingPanelResizeProtectedSnapshots.Clear();
            CaptureCraftingPanelResizeProtectedSnapshots(gui);
        }
        else
        {
            CaptureCraftingPanelResizeProtectedSnapshots(gui);
        }

        Dictionary<RectTransform, Vector3> protectedWorldPositions = CaptureCraftingPanelResizeProtectedWorldPositions(gui);
        if ((panel.sizeDelta - targetSize).sqrMagnitude > 0.0001f)
        {
            panel.sizeDelta = targetSize;
        }

        foreach (KeyValuePair<RectTransform, Vector3> pair in protectedWorldPositions)
        {
            RectTransform rect = pair.Key;
            if (rect == null || IsUnityNull(rect))
            {
                continue;
            }

            rect.position = pair.Value;
        }

        _craftingPanelExtensionSignature = signature;
    }

    private static void RestoreCraftingPanelExtension(InventoryGui? gui)
    {
        if (_craftingPanelRootSnapshot != null)
        {
            if (gui == null || gui.m_crafting == null || _craftingPanelRootSnapshot.Rect == gui.m_crafting)
            {
                _craftingPanelRootSnapshot.Restore();
            }
        }

        foreach (RectTransformSnapshot snapshot in CraftingPanelResizeProtectedSnapshots.Values)
        {
            snapshot.Restore();
        }

        CraftingPanelResizeProtectedSnapshots.Clear();
        _craftingPanelRootSnapshot = null;
        _craftingPanelOriginalSizeDelta = Vector2.zero;
        _craftingPanelExtensionSignature = "";
    }

    private static void CaptureCraftingPanelResizeProtectedSnapshots(InventoryGui gui)
    {
        foreach (RectTransform rect in FindCraftingPanelResizeProtectedChildren(gui))
        {
            if (rect == null || IsUnityNull(rect) || CraftingPanelResizeProtectedSnapshots.ContainsKey(rect))
            {
                continue;
            }

            CraftingPanelResizeProtectedSnapshots[rect] = new RectTransformSnapshot(rect);
        }
    }

    private static Dictionary<RectTransform, Vector3> CaptureCraftingPanelResizeProtectedWorldPositions(InventoryGui gui)
    {
        Dictionary<RectTransform, Vector3> positions = new();
        foreach (RectTransform rect in FindCraftingPanelResizeProtectedChildren(gui))
        {
            if (rect == null || IsUnityNull(rect))
            {
                continue;
            }

            positions[rect] = rect.position;
        }

        return positions;
    }

    private static IEnumerable<RectTransform> FindCraftingPanelResizeProtectedChildren(InventoryGui gui)
    {
        if (gui.m_crafting == null)
        {
            yield break;
        }

        for (int i = 0; i < gui.m_crafting.childCount; i++)
        {
            if (gui.m_crafting.GetChild(i) is not RectTransform rect)
            {
                continue;
            }

            if (ShouldProtectCraftingPanelResizeChild(gui, rect))
            {
                yield return rect;
            }
        }
    }

    private static bool ShouldProtectCraftingPanelResizeChild(InventoryGui gui, RectTransform rect)
    {
        if (rect == null ||
            IsUnityNull(rect) ||
            rect == gui.m_crafting ||
            IsOwnedCraftingUiTransform(rect) ||
            IsCraftingPanelStretchBackground(rect))
        {
            return false;
        }

        return rect.anchorMin.y < 0.999f || rect.anchorMax.y < 0.999f;
    }

    private static bool IsCraftingPanelStretchBackground(RectTransform rect)
    {
        string lowerName = rect.name.ToLowerInvariant();
        if (lowerName is "bkg" or "darken" or "selected_frame")
        {
            return true;
        }

        bool stretchesVertically = rect.anchorMin.y <= 0.001f && rect.anchorMax.y >= 0.999f;
        if (!stretchesVertically)
        {
            return false;
        }

        Image? image = rect.GetComponent<Image>();
        if (image == null)
        {
            return lowerName.Contains("background") || lowerName.Contains("panel") || lowerName.Contains("frame");
        }

        return lowerName.Contains("bkg") ||
               lowerName.Contains("background") ||
               lowerName.Contains("darken") ||
               lowerName.Contains("panel") ||
               lowerName.Contains("frame");
    }

    private static void InvalidateCraftingRecipeView()
    {
        CraftingController.MarkRecipeViewDirty();
        CraftingController.MarkGroupRailDirty();
        CraftingController.MarkRecipeGridLayoutDirty();
    }

    private static void ClearCraftingRecipeCaches(bool classificationRulesChanged = true)
    {
        if (classificationRulesChanged) unchecked { _itemGroupRulesVersion++; }
        CraftingRecipes.SearchTextCache.Clear();
        CraftingRecipes.HoverTooltipContentCache.Clear();
        CraftingRecipes.ResetSortKeys(keepPrevious: !classificationRulesChanged);
        CraftingRecipes.GroupMatchCache.Clear();
        ClearInventorySortCaches();
        ClearItemClassifierCaches();
        ClearCraftingRequirementAvailabilityCache();
        ClearCraftingGroupAvailabilityCache();
        ClearRecycleNReclaimSignatureCaches();
    }

    private static void CaptureCraftingStationLevelLayout(InventoryGui gui)
    {
        RectTransform? level = gui.m_craftingStationLevelRoot;
        var number = gui.m_craftingStationLevel;
        if (CraftingUi.StationLevelOwner == gui && CraftingUi.StationLevelSnapshot?.Rect == level &&
            CraftingUi.StationLevelLabel?.Text == number)
            return;

        RestoreCraftingStationLevelLayout();
        if (level == null || level.parent == null || gui.m_craftingStationIcon == null ||
            number == null || number.rectTransform.parent != level) return;
        CraftingUi.StationLevelOwner = gui;
        if (!gui.m_craftingStationIcon.raycastTarget)
        {
            gui.m_craftingStationIcon.raycastTarget = true;
            CraftingUi.StationIconMadeRaycastable = gui.m_craftingStationIcon;
        }
        CraftingUi.StationLevelParent = level.parent;
        CraftingUi.StationLevelSnapshot = new RectTransformSnapshot(level);
        CraftingUi.StationLevelLabel = (number, number.alignment, number.fontSize, number.fontSizeMin,
            number.fontSizeMax, new RectTransformSnapshot(number.rectTransform));

        // The star is also the native station-level tooltip's raycast target.
        var star = level.GetComponent<Image>();
        if (star != null)
        {
            var tint = star.color;
            CraftingUi.StationLevelStar = (star, tint.a);
            tint.a = 0f;
            star.color = tint;
        }
    }

    private static void LayoutCraftingStationLevel(InventoryGui gui)
    {
        RectTransform? level = CraftingUi.StationLevelSnapshot?.Rect;
        RectTransform? icon = gui.m_craftingStationIcon != null ? gui.m_craftingStationIcon.rectTransform : null;
        Transform? parent = CraftingUi.StationLevelParent;
        if (CraftingUi.StationLevelOwner != gui || level == null || icon == null || parent == null ||
            gui.m_craftingStationLevelRoot != level || level.parent != parent) return;

        var iconBounds = icon.rect;
        var levelBounds = level.rect;
        Vector3 target = parent.InverseTransformPoint(icon.TransformPoint(new Vector2(iconBounds.xMax, iconBounds.yMin)));
        Vector3 corner = parent.InverseTransformPoint(level.TransformPoint(new Vector2(levelBounds.xMax, levelBounds.yMin)));
        Vector3 offset = new(target.x - corner.x, target.y - corner.y, 0f);
        if (Mathf.Abs(offset.x) > 0.1f || Mathf.Abs(offset.y) > 0.1f) level.localPosition += offset;
        if (CraftingUi.StationLevelLabel is { } label && label.Text != null && label.Text.rectTransform.parent == level)
            LayoutCraftingStationNumber(label.Text, icon);
    }

    internal static void RestoreCraftingStationLevelLayout(InventoryGui? gui = null)
    {
        if (gui != null && gui != CraftingUi.StationLevelOwner) return;
        if (CraftingUi.StationIconMadeRaycastable != null) CraftingUi.StationIconMadeRaycastable.raycastTarget = false;
        CraftingUi.StationIconMadeRaycastable = null;
        if (CraftingUi.StationLevelStar is { } star && star.Image != null)
        {
            var tint = star.Image.color;
            tint.a = star.Alpha;
            star.Image.color = tint;
        }
        CraftingUi.StationLevelStar = null;
        if (CraftingUi.StationLevelLabel is { } label && label.Text != null)
        {
            label.Text.alignment = label.Alignment;
            if (label.Text.enableAutoSizing)
            {
                label.Text.fontSizeMin = label.FontMin;
                label.Text.fontSizeMax = label.FontMax;
            }
            else label.Text.fontSize = label.FontSize;
            if (label.Layout.Rect.parent == CraftingUi.StationLevelSnapshot?.Rect)
                label.Layout.Restore();
        }
        CraftingUi.StationLevelLabel = null;
        if (CraftingUi.StationLevelParent != null && CraftingUi.StationLevelSnapshot?.Rect != null &&
            CraftingUi.StationLevelSnapshot.Rect.parent == CraftingUi.StationLevelParent)
            CraftingUi.StationLevelSnapshot.Restore();
        CraftingUi.StationLevelOwner = null;
        CraftingUi.StationLevelParent = null;
        CraftingUi.StationLevelSnapshot = null;
    }

    private static void HideCraftingPanelRedesign()
    {
        InventoryGui? gui = InventoryGui.instance;
        CraftingTabAdapterState adapter = GetCraftingTabAdapterState(gui);
        bool foreignCraftingTab = adapter.IsForeign;

        HideOwnedCraftingRedesignUi();
        UpdateMyLittleUICraftingObjectSuppression(gui, shouldSuppress: false, adapter);

        if (gui != null)
        {
            bool preserveForeignCraftingControls = foreignCraftingTab && ShouldPreserveForeignCraftingControls(gui);
            RestoreCraftingPanelHeightExtension(gui);
            RestoreCraftingStationLevelLayout(gui);
            // A closed inventory will rebuild its native rows on Show. Re-enabling
            // thousands of hidden rows here only to hide/destroy them again is wasted
            // work. Other details/layout still restore normally; foreign tabs retain
            // their existing explicit restoration below and at recipe-list preflight.
            bool restoreRecipeElements = gui.m_inventoryRoot == null || gui.m_inventoryRoot.gameObject.activeInHierarchy;
            RestoreCraftingVanillaState(gui, restoreRecipeUi: !foreignCraftingTab || preserveForeignCraftingControls,
                restoreRecipeElements: restoreRecipeElements);
            if (preserveForeignCraftingControls)
            {
                ForceRestoreForeignCraftingVanillaState(gui);
                RestoreJewelcraftingCraftingSocketUiForVanilla(gui);
            }
            else if (foreignCraftingTab)
            {
                HideCraftingRedesignBottomControls(gui);
            }
        }

        CraftingController.ClearHoveredRecipe();
        CraftingController.ResetRecipeListChangeSignature();
        CraftingRecipes.View.Clear();
        CraftingRecipes.ViewIndexByOriginal.Clear();
        InvalidateCraftingRecipeView();
        ClearCraftingQueue();
        _craftingRedesignApplied = false;
    }

    private static void HideForeignCraftingRedesignResidue(InventoryGui gui)
    {
        HideOwnedCraftingRedesignUi();
        RestoreCraftingPanelHeightExtension(gui);
        RestoreCraftingStationLevelLayout(gui);
        if (ShouldPreserveForeignCraftingControls(gui))
        {
            RestoreCraftingVanillaState(gui, restoreRecipeUi: true);
            ForceRestoreForeignCraftingVanillaState(gui);
            RestoreJewelcraftingCraftingSocketUiForVanilla(gui);
        }
        else
        {
            HideCraftingRedesignBottomControls(gui);
        }
    }

    private static void ForceRestoreForeignCraftingVanillaState(InventoryGui gui)
    {
        if (gui.m_crafting != null && !gui.m_crafting.gameObject.activeSelf)
        {
            gui.m_crafting.gameObject.SetActive(true);
        }

        SetCraftingVanillaRecipeElementsVisible(gui, visible: true);
        SetCraftingVanillaDetailVisible(gui, visible: true);
        SetCraftingVanillaRecipeScrollbarsVisible(gui, visible: true);
        SetCraftingVanillaPanelBackgroundsVisible(gui, visible: true);
        _craftingVanillaRecipeElementsHidden = false;
        _craftingVanillaDetailHidden = false;
        _craftingVanillaRecipeScrollbarsHidden = false;
        _craftingVanillaPanelBackgroundsHidden = false;
    }

    private static void RestoreCraftingVanillaState(InventoryGui gui, bool restoreRecipeUi, bool restoreRecipeElements = true)
    {
        if (_craftingVanillaPanelBackgroundsHidden || CraftingVanillaPanelBackgroundStates.Count > 0)
        {
            SetCraftingVanillaPanelBackgroundsVisible(gui, visible: true);
        }

        if (!restoreRecipeUi)
        {
            return;
        }

        if (_craftingVanillaRecipeElementsHidden && restoreRecipeElements)
        {
            SetCraftingVanillaRecipeElementsVisible(gui, visible: true);
            _craftingVanillaRecipeElementsHidden = false;
        }

        if (_craftingVanillaDetailHidden)
        {
            SetCraftingVanillaDetailVisible(gui, visible: true);
            _craftingVanillaDetailHidden = false;
        }

        if (_craftingVanillaRecipeScrollbarsHidden)
        {
            SetCraftingVanillaRecipeScrollbarsVisible(gui, visible: true, restoreSuppressedOnly: !restoreRecipeElements);
            _craftingVanillaRecipeScrollbarsHidden = false;
        }
    }

    private static void HideOwnedCraftingRedesignUi()
    {
        HideCraftingListViewUi();
        if (_craftingRecipeGrid != null)
        {
            _craftingRecipeGrid.gameObject.SetActive(false);
        }

        HideCraftingTooltipRecipeOverlay();

        if (_craftingCountInputRect != null)
        {
            _craftingCountInputRect.gameObject.SetActive(false);
        }

        if (CraftingUi.SearchInputRect != null)
        {
            CraftingUi.SearchInputRect.gameObject.SetActive(false);
        }

        if (_craftingSortModeButtonGroup != null)
        {
            _craftingSortModeButtonGroup.gameObject.SetActive(false);
        }

        if (_craftingRecipeScrollbar != null)
        {
            _craftingRecipeScrollbar.gameObject.SetActive(false);
        }

        if (_craftingGroupRail != null)
        {
            _craftingGroupRail.gameObject.SetActive(false);
        }

        HideCraftingPinnedTooltips();

        HideRecycleNReclaimHud();
        HideOwnedCraftingRequirementSlots();
        HideCraftingRequiredStationLevelTooltip();

        if (_craftingControlsBackground != null)
        {
            _craftingControlsBackground.gameObject.SetActive(false);
        }

        if (CraftingUi.RecipeGridZoomHint != null)
        {
            CraftingUi.RecipeGridZoomHint.gameObject.SetActive(false);
        }

        HideCraftingSocketWarning();
    }

    private static readonly AccessTools.FieldRef<InventoryGui, Recipe> QueueCraftRecipe =
        AccessTools.FieldRefAccess<InventoryGui, Recipe>("m_craftRecipe");
    private static readonly AccessTools.FieldRef<InventoryGui, ItemDrop.ItemData> QueueCraftUpgradeItem =
        AccessTools.FieldRefAccess<InventoryGui, ItemDrop.ItemData>("m_craftUpgradeItem");
    private static readonly AccessTools.FieldRef<InventoryGui, int> QueueCraftVariant =
        AccessTools.FieldRefAccess<InventoryGui, int>("m_craftVariant");

    private static bool MatchesTrackedCraftSelection(InventoryGui gui) =>
        CraftingQueue.TracksRemainingCount &&
        gui.m_selectedRecipe.ItemData == null &&
        gui.m_selectedRecipe.Recipe == CraftingQueue.ProgressLabelRecipe &&
        CraftingFrameSelectedVariant(gui) == CraftingQueue.ProgressLabelVariant;

    internal static void ObserveSuccessfulCraft(InventoryGui gui)
    {
        if (!MatchesTrackedCraftSelection(gui) ||
            QueueCraftRecipe(gui) != CraftingQueue.ProgressLabelRecipe || QueueCraftUpgradeItem(gui) != null ||
            QueueCraftVariant(gui) != CraftingQueue.ProgressLabelVariant ||
            (gui.m_craftTimer < 0f && !IsCraftFromPaymentPending(gui)))
        {
            return;
        }

        // QueueRemaining counts unstarted singles. A native bulk craft completes in one operation.
        CraftingQueue.ProgressLabelCount = CraftingQueue.QueueRemaining;
        SetCraftingCount(Mathf.Max(1, CraftingQueue.ProgressLabelCount));
    }

    internal static void PrepareCraftingQueue(InventoryGui gui)
    {
        if (CraftingQueue.ContinuingQueue)
        {
            return;
        }

        ClearCraftingQueue();
        CraftingTabAdapterState adapter = GetCraftingTabAdapterState(gui);
        if (!ShouldShowCraftingPanelRedesign(gui, adapter) || gui.m_selectedRecipe.Recipe == null || gui.m_selectedRecipe.ItemData != null)
        {
            return;
        }

        bool vanillaMultiCraft = IsVanillaMultiCraftModifierHeld();
        int count = vanillaMultiCraft ? Mathf.Max(1, gui.m_multiCraftAmount) : GetCraftingCount();
        CraftingQueue.TracksRemainingCount = InventoryGuiCraftingQuantityCommitPatch.Ready &&
                                            adapter.Kind == CraftingTabAdapterKind.Vanilla && !adapter.IsUpgradeTab;
        CaptureCraftingProgressLabelCount(gui, count);
        if (vanillaMultiCraft)
        {
            return;
        }

        if (count <= 1)
        {
            return;
        }

        CraftingQueue.QueueRemaining = count - 1;
        CraftingQueue.QueueRecipe = gui.m_selectedRecipe.Recipe;
        CraftingQueue.QueueVariant = gui.m_selectedVariant;
    }

    internal static void ValidateCraftingQueueStarted(InventoryGui gui)
    {
        if (CraftingQueue.ContinuingQueue) return;

        if (gui.m_craftTimer < 0f)
        {
            ClearCraftingQueue();
        }
        else if (MatchesTrackedCraftSelection(gui) && gui.m_multiCrafting)
        {
            // Native also supports touch long-press, which is only resolved inside OnCraftPressed.
            CraftingQueue.QueueRecipe = null;
            CraftingQueue.QueueRemaining = 0;
            CaptureCraftingProgressLabelCount(gui, gui.m_multiCraftAmount);
            SetCraftingCount(CraftingQueue.ProgressLabelCount);
        }
    }

    private static void TryContinueCraftingQueue(InventoryGui gui)
    {
        if (CraftingQueue.ContinuingQueue || CraftingQueue.QueueRemaining <= 0 || gui.m_craftTimer >= 0f)
        {
            return;
        }

        int originalMultiCraftAmount = gui.m_multiCraftAmount;
        try
        {
            if (!CanContinueCraftingQueue(gui, out bool awaiting))
            {
                if (!awaiting) ClearCraftingQueue();
                return;
            }

            CraftingQueue.QueueRemaining--;
            CraftingQueue.ContinuingQueue = true;
            gui.m_multiCraftAmount = 1;
            gui.OnCraftPressed();
            if (gui.m_craftTimer < 0f)
            {
                ClearCraftingQueue();
            }
        }
        catch (Exception ex)
        {
            // Do not retry a failed step on every UI tick or roll back an item
            // operation that another patch may already have started.
            ClearCraftingQueue();
            Log.LogWarning($"Stopped the remaining crafting queue after an error: {ex}");
        }
        finally
        {
            gui.m_multiCraftAmount = originalMultiCraftAmount;
            if (CraftingQueue.ContinuingQueue)
            {
                gui.m_multiCrafting = false;
            }

            CraftingQueue.ContinuingQueue = false;
        }
    }

    internal static void ClearCraftingQueue()
    {
        CraftingQueue.QueueRemaining = 0;
        CraftingQueue.QueueRecipe = null;
        CraftingQueue.QueueVariant = 0;
        ClearCraftingProgressLabelCount();
    }

    private static void UpdateCraftingQueueLifecycle(InventoryGui gui)
    {
        // A final remote payment can outlive the timer, even with no more singles waiting to start.
        if (gui.m_craftTimer < 0f && CraftingQueue.QueueRemaining <= 0 && CraftingQueue.ProgressLabelCount > 0 &&
            MatchesTrackedCraftSelection(gui) && IsCraftFromPaymentPending(gui)) return;
        UpdateCraftingProgressLabelLifecycle(gui);
        if (CraftingQueue.QueueRecipe == null)
        {
            return;
        }

        Recipe? selectedRecipe = gui.m_selectedRecipe.Recipe;
        if (selectedRecipe != CraftingQueue.QueueRecipe || gui.m_selectedRecipe.ItemData != null || gui.m_selectedVariant != CraftingQueue.QueueVariant)
        {
            ClearCraftingQueue();
            return;
        }

        if (CraftingQueue.QueueRemaining <= 0 && gui.m_craftTimer < 0f)
        {
            ClearCraftingQueue();
        }
    }

    private static void CaptureCraftingProgressLabelCount(InventoryGui gui, int count)
    {
        if ((count <= 1 && !CraftingQueue.TracksRemainingCount) || gui.m_selectedRecipe.Recipe == null || gui.m_selectedRecipe.ItemData != null)
        {
            ClearCraftingProgressLabelCount();
            return;
        }

        CraftingQueue.ProgressLabelCount = Mathf.Clamp(count, 1, CraftingQueueMaxCount);
        CraftingQueue.ProgressLabelRecipe = gui.m_selectedRecipe.Recipe;
        CraftingQueue.ProgressLabelVariant = gui.m_selectedVariant;
    }

    private static void ClearCraftingProgressLabelCount()
    {
        CraftingQueue.TracksRemainingCount = false;
        CraftingQueue.ProgressLabelCount = 0;
        CraftingQueue.ProgressLabelRecipe = null;
        CraftingQueue.ProgressLabelVariant = 0;
    }

    private static void UpdateCraftingProgressLabelLifecycle(InventoryGui gui)
    {
        if (CraftingQueue.ProgressLabelRecipe == null)
        {
            return;
        }

        bool selectedMatches = gui.m_selectedRecipe.Recipe == CraftingQueue.ProgressLabelRecipe &&
                               gui.m_selectedRecipe.ItemData == null &&
                               gui.m_selectedVariant == CraftingQueue.ProgressLabelVariant;
        bool queueCanContinue = CraftingQueue.QueueRecipe == CraftingQueue.ProgressLabelRecipe && CraftingQueue.QueueRemaining > 0;
        if (!selectedMatches || (gui.m_craftTimer < 0f && !queueCanContinue))
        {
            ClearCraftingProgressLabelCount();
        }
    }

    private static void ResetCraftingCountIfSelectionChanged(InventoryGui gui)
    {
        Recipe? selectedRecipe = gui.m_selectedRecipe.Recipe;
        int selectedVariant = gui.m_selectedVariant;
        if (selectedRecipe == _lastCraftingSelectedRecipe && selectedVariant == _lastCraftingSelectedVariant)
        {
            return;
        }

        _lastCraftingSelectedRecipe = selectedRecipe;
        _lastCraftingSelectedVariant = selectedVariant;
        if (selectedRecipe == null)
        {
            return;
        }

        ClearCraftingQueue();
        SetCraftingCount(1);
    }

    private static bool ShouldShowCraftingPanelRedesign(InventoryGui? gui)
    {
        return ShouldShowCraftingPanelRedesign(gui, GetCraftingTabAdapterState(gui));
    }

    private static bool ShouldShowCraftingPanelRedesign(InventoryGui? gui, CraftingTabAdapterState adapter)
    {
        return !IsDedicatedServer &&
               gui != null &&
               gui.m_crafting != null &&
               gui.m_crafting.gameObject.activeInHierarchy &&
               adapter.IsRedesign;
    }

    private static bool ShouldPreserveForeignCraftingControls(InventoryGui gui) =>
        ShouldPreserveJewelcraftingForeignCraftingControls(gui);

    private static bool HasActiveForeignCraftingTab(InventoryGui gui, bool includeHiddenInventory = false)
    {
        if (gui.m_tabCraft == null || gui.m_tabUpgrade == null)
        {
            return false;
        }

        Transform? tabRoot = gui.m_tabCraft.transform.parent;
        if (tabRoot == null)
        {
            return false;
        }

        foreach (Button button in tabRoot.GetComponentsInChildren<Button>(includeInactive: true))
        {
            if (button == null ||
                IsUnityNull(button) ||
                button == gui.m_tabCraft ||
                button == gui.m_tabUpgrade ||
                !(includeHiddenInventory ? IsCraftingTabLocallyActive(button.transform, tabRoot) : button.gameObject.activeInHierarchy))
            {
                continue;
            }

            if (!button.interactable)
            {
                if (IsCraftingPrimaryTabSelected(gui) && IsJewelcraftingSocketTabButton(button))
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    private static bool IsCraftingTabLocallyActive(Transform button, Transform tabRoot)
    {
        for (Transform? cursor = button; cursor != null; cursor = cursor.parent)
        {
            if (!cursor.gameObject.activeSelf) return false;
            if (cursor == tabRoot) return true;
        }
        return false;
    }
}
