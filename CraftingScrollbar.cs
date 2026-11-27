using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

internal sealed class CraftingRecipeScrollbarMarker : MonoBehaviour
{
    public bool Initialized { get; set; }
}

public sealed partial class InventorySlotsPlugin
{
    private static void UpdateCraftingRecipeScrollbar(InventoryGui gui, RectTransform grid)
    {
        RectTransform? rect = EnsureCraftingRecipeScrollbar(gui);
        if (rect == null || CraftingScrollbar.RecipeScrollbarComponent == null)
        {
            return;
        }

        EnsureCraftingVanillaRecipeScrollbarsHidden(gui);

        int pageCount = GetCraftingRecipePageCount(gui);
        bool visible = pageCount > 1;
        Vector2 trackPosition = GetCraftingRecipeScrollbarPosition(gui, grid);
        CraftingRecipeScrollbarStamp stamp = new(pageCount, _craftingRecipePage, visible, trackPosition.x, trackPosition.y);
        if (CraftingController.CanReuseRecipeScrollbar(stamp))
        {
            return;
        }

        rect.gameObject.SetActive(visible);
        if (!visible)
        {
            CraftingController.StoreRecipeScrollbarStamp(stamp);
            return;
        }

        Scrollbar scrollbar = CraftingScrollbar.RecipeScrollbarComponent;
        CraftingRecipeScrollbarMarker marker = rect.GetComponent<CraftingRecipeScrollbarMarker>() ?? rect.gameObject.AddComponent<CraftingRecipeScrollbarMarker>();
        if (!marker.Initialized)
        {
            scrollbar.onValueChanged.AddListener(OnCraftingRecipeScrollbarChanged);
            marker.Initialized = true;
        }

        float height = _craftingListViewActive
            ? CraftingListHeight
            : CraftingRecipeIconRows * CraftingRecipeGridCellSpace - 6f;
        SetTopLeftRectLayout(gui.m_crafting, rect, trackPosition, new Vector2(_craftingListViewActive ? CraftingListScrollbarWidth : 16f, height));
        SetCraftingRecipeScrollbarGraphicsVisible(rect, visible: true);
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        int visibleRows = CraftingViewCore.VisibleRows(GetCraftingRecipeGridCapacity(), GetCraftingRecipeGridDimension());
        scrollbar.size = Mathf.Clamp01(visibleRows / (float)(pageCount - 1 + visibleRows));

        CraftingScrollbar.UpdatingRecipeScrollbar = true;
        scrollbar.value = pageCount <= 1 ? 1f : 1f - _craftingRecipePage / (float)(pageCount - 1);
        CraftingScrollbar.UpdatingRecipeScrollbar = false;
        CraftingController.StoreRecipeScrollbarStamp(stamp);
    }

    private static void EnsureCraftingVanillaRecipeScrollbarsHidden(InventoryGui gui)
    {
        if (gui.m_crafting == null || (_craftingVanillaRecipeScrollbarsHidden && HasSuppressedCraftingScrollbars(gui)))
        {
            return;
        }

        SetCraftingVanillaRecipeScrollbarsVisible(gui, visible: false);
        _craftingVanillaRecipeScrollbarsHidden = true;
    }

    private static Vector2 GetCraftingRecipeScrollbarPosition(InventoryGui gui, RectTransform grid)
    {
        if (_craftingListViewActive)
            return grid.anchoredPosition + new Vector2(CraftingListWidth + CraftingListScrollbarGap, 0f);
        Vector2 offset = CraftingRecipeScrollbarFixedOffset;
        float panelRight = GetRectWidth(gui.m_crafting);
        if (panelRight <= 1f)
        {
            panelRight = grid.anchoredPosition.x + CraftingRecipeGridColumns * CraftingRecipeGridCellSpace;
        }

        return new Vector2(panelRight + offset.x, grid.anchoredPosition.y + offset.y);
    }

    private static RectTransform? EnsureCraftingRecipeScrollbar(InventoryGui gui)
    {
        if (gui.m_crafting == null)
        {
            return null;
        }

        if (_craftingRecipeScrollbar != null && !IsUnityNull(_craftingRecipeScrollbar) && _craftingRecipeScrollbar!.parent == gui.m_crafting)
        {
            CraftingScrollbar.RecipeScrollbarComponent = _craftingRecipeScrollbar.GetComponent<Scrollbar>();
            return _craftingRecipeScrollbar;
        }

        Transform? existing = gui.m_crafting.Find(CraftingRecipeScrollbarName);
        _craftingRecipeScrollbar = existing != null ? existing.GetComponent<RectTransform>() : null;
        if (_craftingRecipeScrollbar == null)
        {
            _craftingRecipeScrollbar = CreateCraftingRecipeScrollbar(gui, gui.m_crafting, CraftingRecipeScrollbarName);
        }

        _craftingRecipeScrollbar.SetParent(gui.m_crafting, false);
        CraftingScrollbar.RecipeScrollbarComponent = _craftingRecipeScrollbar.GetComponent<Scrollbar>();
        return _craftingRecipeScrollbar;
    }

    private static RectTransform CreateCraftingRecipeScrollbar(InventoryGui gui, RectTransform parent, string name)
    {
        RectTransform rect;
        if (gui.m_recipeListScroll != null && !IsUnityNull(gui.m_recipeListScroll))
        {
            GameObject clone = UnityEngine.Object.Instantiate(gui.m_recipeListScroll.gameObject, parent, false);
            clone.name = name;
            rect = clone.GetComponent<RectTransform>() ?? clone.AddComponent<RectTransform>();
        }
        else
        {
            rect = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Scrollbar)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Image background = rect.GetComponent<Image>();
            background.sprite = GetSolidUiSprite();
            background.color = new Color(0.06f, 0.035f, 0.015f, 0.88f);
            background.raycastTarget = true;
        }

        Scrollbar scrollbar = rect.GetComponent<Scrollbar>() ?? rect.gameObject.AddComponent<Scrollbar>();
        // A cloned control must also drop any serialized listeners on the source.
        scrollbar.onValueChanged = new Scrollbar.ScrollEvent();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;

        if (scrollbar.handleRect == null)
        {
            Transform? handle = rect.Find("Sliding Area/Handle") ?? rect.GetComponentsInChildren<Image>(includeInactive: true)
                .Select(image => image.transform)
                .FirstOrDefault(transform => transform != rect);
            scrollbar.handleRect = handle != null ? handle.GetComponent<RectTransform>() : null;
        }

        if (scrollbar.targetGraphic == null && scrollbar.handleRect != null)
        {
            scrollbar.targetGraphic = scrollbar.handleRect.GetComponent<Graphic>();
        }

        if (scrollbar.handleRect == null)
        {
            RectTransform slidingArea = new GameObject("Sliding Area", typeof(RectTransform)).GetComponent<RectTransform>();
            slidingArea.SetParent(rect, false);
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.offsetMin = new Vector2(3f, 3f);
            slidingArea.offsetMax = new Vector2(-3f, -3f);

            RectTransform handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(slidingArea, false);
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;

            Image handleImage = handle.GetComponent<Image>();
            handleImage.sprite = GetSolidUiSprite();
            handleImage.color = new Color(1f, 0.67f, 0.24f, 0.94f);
            handleImage.raycastTarget = true;

            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
        }

        SetCraftingRecipeScrollbarGraphicsVisible(rect, visible: true);
        return rect;
    }

    private static void SetCraftingRecipeScrollbarGraphicsVisible(RectTransform rect, bool visible)
    {
        foreach (Graphic graphic in rect.GetComponentsInChildren<Graphic>(includeInactive: true))
        {
            if (graphic == null || IsUnityNull(graphic))
            {
                continue;
            }

            graphic.enabled = visible;
            graphic.raycastTarget = visible;
        }

        Scrollbar scrollbar = rect.GetComponent<Scrollbar>();
        if (scrollbar != null)
        {
            scrollbar.interactable = visible;
            if (scrollbar.targetGraphic != null)
            {
                scrollbar.targetGraphic.enabled = visible;
                scrollbar.targetGraphic.raycastTarget = visible;
            }
        }
    }

    private static bool HasSuppressedCraftingScrollbars(InventoryGui gui) =>
        CraftingScrollbar.SuppressionOwner == gui && CraftingScrollbar.SuppressionRoot == gui.m_crafting;

    internal static void ClearSuppressedCraftingScrollbars(InventoryGui? owner = null)
    {
        if (!ReferenceEquals(owner, null) && !ReferenceEquals(owner, CraftingScrollbar.SuppressionOwner)) return;
        CraftingScrollbar.SuppressionOwner = null;
        CraftingScrollbar.SuppressionRoot = null;
        CraftingScrollbar.SuppressedControls.Clear();
        CraftingScrollbar.SuppressedGraphics.Clear();
        _craftingVanillaRecipeScrollbarsHidden = false;
    }

    private static void SetCraftingVanillaRecipeScrollbarsVisible(InventoryGui gui, bool visible, bool restoreSuppressedOnly = false)
    {
        // Active handoffs must rediscover the native controls, including replacements
        // installed by another tab. A closed, unchanged panel can use the hide pass.
        if (!restoreSuppressedOnly || !HasSuppressedCraftingScrollbars(gui) || gui.m_crafting == null)
            ClearSuppressedCraftingScrollbars();
        if (gui.m_crafting == null)
        {
            return;
        }

        SetVanillaScrollbarControlsVisible(gui, visible);
        SetVanillaScrollbarGraphicsVisible(gui, visible);
        if (visible)
            ClearSuppressedCraftingScrollbars();
        else
        {
            CraftingScrollbar.SuppressionOwner = gui;
            CraftingScrollbar.SuppressionRoot = gui.m_crafting;
        }
    }

    private static void SetVanillaScrollbarControlsVisible(InventoryGui gui, bool visible)
    {
        bool tracked = visible && HasSuppressedCraftingScrollbars(gui);
        IReadOnlyList<Scrollbar> controls = tracked ? CraftingScrollbar.SuppressedControls :
            gui.m_crafting.GetComponentsInChildren<Scrollbar>(includeInactive: true);
        for (int i = 0; i < controls.Count; i++)
        {
            Scrollbar scrollbar = controls[i];
            if (scrollbar == null || IsUnityNull(scrollbar) || scrollbar == CraftingScrollbar.RecipeScrollbarComponent)
            {
                continue;
            }

            Transform transform = scrollbar.transform;
            if ((tracked && !transform.IsChildOf(gui.m_crafting)) || !CanControlCraftingScrollbar(gui, transform, tracked))
            {
                continue;
            }

            if (!visible && scrollbar.gameObject.activeSelf) CraftingScrollbar.SuppressedControls.Add(scrollbar);
            scrollbar.gameObject.SetActive(visible);
        }
    }

    private static void SetVanillaScrollbarGraphicsVisible(InventoryGui gui, bool visible)
    {
        bool tracked = visible && HasSuppressedCraftingScrollbars(gui);
        IReadOnlyList<Graphic> graphics = tracked ? CraftingScrollbar.SuppressedGraphics :
            gui.m_crafting.GetComponentsInChildren<Graphic>(includeInactive: true);
        var scrollParents = tracked ? null : new Dictionary<Transform, bool>();
        for (int i = 0; i < graphics.Count; i++)
        {
            Graphic graphic = graphics[i];
            if (graphic == null || IsUnityNull(graphic) || !ShouldControlVanillaCraftingScrollGraphic(gui, graphic.transform, tracked, scrollParents))
            {
                continue;
            }

            if (!visible && graphic.enabled) CraftingScrollbar.SuppressedGraphics.Add(graphic);
            graphic.enabled = visible;
            if (!visible)
            {
                graphic.raycastTarget = false;
            }
            // A mod's Graphic callbacks can rename or reparent the next candidate.
            scrollParents?.Clear();
        }
    }

    private static bool CanControlCraftingScrollbar(InventoryGui gui, Transform transform, bool tracked)
    {
        if (IsOwnedCraftingUiTransform(transform)) return false;
        if (gui.m_recipeListScroll != null && transform.IsChildOf(gui.m_recipeListScroll.transform)) return true;
        if (!tracked && !transform.IsChildOf(gui.m_crafting)) return true;
        // The expensive native-row exception matters only under a foreign owner.
        return !HasForeignCraftingUiAncestor(gui, transform) || IsKnownVanillaCraftingTransform(gui, transform);
    }

    private static bool ShouldControlVanillaCraftingScrollGraphic(InventoryGui gui, Transform transform, bool tracked = false,
        Dictionary<Transform, bool>? scrollParents = null)
    {
        if (transform == null || gui.m_crafting == null || !transform.IsChildOf(gui.m_crafting))
        {
            return false;
        }

        // Most graphics belong to recipe rows, not scrollbars. Reject those
        // before foreign-UI classification, which may scan every recipe row.
        if (gui.m_recipeListScroll != null &&
            (transform == gui.m_recipeListScroll.transform || transform.IsChildOf(gui.m_recipeListScroll.transform)))
        {
            return CanControlCraftingScrollbar(gui, transform, tracked);
        }

        if (transform == gui.m_crafting) return false;
        // Row graphics usually share several levels of unnamed parents.
        bool named = transform.name.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) >= 0 ||
            HasCraftingScrollParent(transform.parent, gui.m_crafting, scrollParents);
        return named && CanControlCraftingScrollbar(gui, transform, tracked);
    }

    private static bool HasCraftingScrollParent(Transform? parent, Transform panel, Dictionary<Transform, bool>? known)
    {
        bool named = false;
        Transform? cursor = parent;
        while (cursor != null && cursor != panel)
        {
            if (known != null && known.TryGetValue(cursor, out named)) break;
            named = cursor.name.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) >= 0;
            if (named) break;
            cursor = cursor.parent;
        }
        if (known != null)
        {
            for (Transform? node = parent; node != null && node != cursor; node = node.parent)
                known[node] = named;
            if (named && cursor != null) known[cursor] = true;
        }
        return named;
    }

    private static void OnCraftingRecipeScrollbarChanged(float value)
    {
        if (CraftingScrollbar.UpdatingRecipeScrollbar || InventoryGui.instance == null || !ShouldShowCraftingPanelRedesign(InventoryGui.instance))
        {
            return;
        }

        InventoryGui gui = InventoryGui.instance;
        UpdateCraftingRecipeView(gui);
        int pageCount = GetCraftingRecipePageCount(gui);
        if (pageCount <= 1)
        {
            _craftingRecipePage = 0;
            return;
        }

        int page = Mathf.Clamp(Mathf.RoundToInt((1f - value) * (pageCount - 1)), 0, pageCount - 1);
        if (page == _craftingRecipePage)
        {
            return;
        }

        _craftingRecipePage = page;
        if (_craftingListViewActive)
            _craftingListRevealedSelection = GetSelectedCraftingRecipeIndexSafe(gui, acceptOneLevelHigher: false);
        CraftingController.ClearHoveredRecipe();
        CraftingController.MarkRecipeGridLayoutDirty();
        int pageStart = GetCraftingRecipePageStart();
        if (!_craftingListViewActive && pageStart >= 0 && pageStart < CraftingRecipes.View.Count)
        {
            SetCraftingRecipeWithStoredVariant(gui, CraftingRecipes.View[pageStart].OriginalIndex, center: false);
        }
    }
}

