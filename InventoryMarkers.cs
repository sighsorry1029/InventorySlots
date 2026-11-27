using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
    internal static readonly Color FavoriteBorderColor = new(0.1f, 0.55f, 1f, 0.95f);
    private static readonly ConditionalWeakTable<InventoryElement, InventoryGridElementUiCache> InventoryCellUi = new();

    private static InventoryGridElementUiCache? GetInventoryGridElementUiCache(InventoryElement element)
    {
        if (element == null) return null;
        if (InventoryCellUi.TryGetValue(element, out var cache))
        {
            if (cache != null) return cache;
            InventoryCellUi.Remove(element);
        }
        return InventoryCellUi.GetValue(element, static cell =>
            cell.gameObject.GetComponent<InventoryGridElementUiCache>() ?? cell.gameObject.AddComponent<InventoryGridElementUiCache>());
    }

    private static InventoryGridElementUiCache? GetInventoryCellMarkers(InventoryElement element)
    {
        var cache = GetInventoryGridElementUiCache(element);
        if (cache == null) return null;

        // Cloned cells may already have children. Cache misses as well as hits.
        // A destroyed Unity reference compares equal to null but is still a CLR object.
        if (!cache.MarkersResolved || (cache.FavoriteBorder is not null && cache.FavoriteBorder == null))
        {
            cache.FavoriteBorder = cache.transform.Find(FavoriteBorderName) as RectTransform;
            cache.FavoriteBorderImages = Array.Empty<Image>();
        }
        if (!cache.MarkersResolved || (cache.PinnedTooltipMarker is not null && cache.PinnedTooltipMarker == null))
            cache.PinnedTooltipMarker = cache.transform.Find(InventoryPinnedTooltipMarkerName) as RectTransform;
        cache.MarkersResolved = true;
        return cache;
    }

    private static void UpdateFavoriteBorder(InventoryElement element, Player player, Inventory inventory, Vector2i pos)
    {
        if (!FavoriteSlots.Contains(pos))
        {
            HideFavoriteBorder(element);
            return;
        }

        var cache = GetInventoryCellMarkers(element);
        if (cache == null) return;
        RectTransform border = EnsureFavoriteBorder(cache);
        foreach (Image image in cache.FavoriteBorderImages)
        {
            if (image.color != FavoriteBorderColor) image.color = FavoriteBorderColor;
        }

        UpdateRestockSlotMark(border, element, player, inventory, pos);
        if (!border.gameObject.activeSelf) border.gameObject.SetActive(true);
        int index = cache.transform.childCount - 1;
        RectTransform? pin = cache.PinnedTooltipMarker;
        if (pin != null && pin.gameObject.activeSelf && pin.GetSiblingIndex() == index) index--;
        if (border.GetSiblingIndex() != index) border.SetSiblingIndex(index);
    }

    private static RectTransform EnsureFavoriteBorder(InventoryGridElementUiCache cache)
    {
        RectTransform? border = cache.FavoriteBorder;
        if (border == null)
        {
            GameObject go = new(FavoriteBorderName, typeof(RectTransform));
            border = (RectTransform)go.transform;
            border.SetParent(cache.transform, false);
            cache.FavoriteBorder = border;
            CreateFavoriteBorderSide(border, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, FavoriteBorderThickness));
            CreateFavoriteBorderSide(border, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, FavoriteBorderThickness));
            CreateFavoriteBorderSide(border, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(FavoriteBorderThickness, 0f));
            CreateFavoriteBorderSide(border, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(FavoriteBorderThickness, 0f));
        }

        if (border.anchorMin != Vector2.zero) border.anchorMin = Vector2.zero;
        if (border.anchorMax != Vector2.one) border.anchorMax = Vector2.one;
        if (border.offsetMin != Vector2.zero) border.offsetMin = Vector2.zero;
        if (border.offsetMax != Vector2.zero) border.offsetMax = Vector2.zero;
        if (border.localScale != Vector3.one) border.localScale = Vector3.one;
        if (border.localRotation != Quaternion.identity) border.localRotation = Quaternion.identity;
        if (cache.FavoriteBorderImages.Length == 0)
            cache.FavoriteBorderImages = GetFavoriteBorderEdges(border);
        return border;
    }

    private static void UpdateInventoryPinnedTooltipGridBorders(InventoryGrid? grid)
    {
        if (grid?.m_elements == null || grid.m_inventory == null)
        {
            return;
        }

        int visiblePins = GetVisibleInventoryPinMask(grid);
        foreach (InventoryElement element in grid.m_elements)
        {
            if (IsUnityNull(element))
            {
                continue;
            }

            if (visiblePins == 0 || !element!.gameObject.activeSelf)
            {
                HideInventoryPinnedTooltipBorder(element);
                continue;
            }

            Vector2i pos = grid.GetButtonPos(element.gameObject);
            UpdateInventoryPinnedTooltipBorder(grid, element, pos, visiblePins);
        }
    }

    private static void RefreshInventoryPinnedTooltipBorders()
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null)
        {
            return;
        }

        UpdateInventoryPinnedTooltipGridBorders(gui.m_playerGrid);
        UpdateInventoryPinnedTooltipGridBorders(gui.m_containerGrid);
    }

    private static int GetVisibleInventoryPinMask(InventoryGrid grid)
    {
        int mask = 0;
        int count = GetActivePinnedTooltipSlotCount();
        for (int slot = 0; slot < count; slot++)
        {
            RectTransform? panel = PinnedTooltips.Inventory.Panels[slot];
            if (panel != null && PinnedTooltips.Inventory.Grids[slot] == grid && panel.gameObject.activeSelf)
                mask |= 1 << slot;
        }
        return mask;
    }

    private static void UpdateInventoryPinnedTooltipBorder(InventoryGrid grid, InventoryElement element, Vector2i pos, int visiblePins)
    {
        if (visiblePins == 0 || !IsInventoryItemTooltipPinned(grid, pos, visiblePins))
        {
            HideInventoryPinnedTooltipBorder(element);
            return;
        }

        RectTransform? marker = EnsureInventoryPinnedTooltipMarker(element);
        if (marker == null)
        {
            return;
        }

        if (!marker.gameObject.activeSelf) marker.gameObject.SetActive(true);
        if (marker.GetSiblingIndex() != marker.parent.childCount - 1) marker.SetAsLastSibling();
    }

    private static bool IsInventoryItemTooltipPinned(InventoryGrid grid, Vector2i pos, int visiblePins)
    {
        for (int slot = 0; slot < PinnedTooltipSlotCount; slot++)
        {
            if ((visiblePins & (1 << slot)) == 0 || PinnedTooltips.Inventory.Positions[slot] != pos)
                continue;
            Inventory inventory = grid.m_inventory;
            if (inventory == null || IsOutOfBounds(inventory, pos)) return false;
            ItemData? item = inventory.GetItemAt(pos.x, pos.y);
            if (item?.m_shared != null && IsSameInventoryPinnedTooltipTarget(slot, grid, pos, item))
                return true;
        }

        return false;
    }

    private static RectTransform? EnsureInventoryPinnedTooltipMarker(InventoryElement element)
    {
        var cache = GetInventoryCellMarkers(element);
        if (cache == null) return null;
        RectTransform? marker = cache.PinnedTooltipMarker;
        if (marker == null)
        {
            marker = CreateTextRect(InventoryPinnedTooltipMarkerName, cache.transform, out TMP_Text text, active: false);
            text.text = "T";
            cache.PinnedTooltipMarker = marker;
        }
        ConfigureInventoryPinnedTooltipMarker(marker);
        return marker;
    }

    private static void ConfigureInventoryPinnedTooltipMarker(RectTransform marker)
    {
        if (marker == null || IsUnityNull(marker))
        {
            return;
        }

        CraftingPinnedTooltipMarkerState state = marker.GetComponent<CraftingPinnedTooltipMarkerState>() ?? marker.gameObject.AddComponent<CraftingPinnedTooltipMarkerState>();
        const string signature = "inventory";
        if (string.Equals(state.LayoutSignature, signature, StringComparison.Ordinal))
        {
            return;
        }

        SetRectLayout(marker, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-4f, 4f), new Vector2(26f, 24f));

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
        text.fontSize = 18f;
        text.color = Color.white;
        text.outlineColor = new Color32(0, 0, 0, 230);
        text.outlineWidth = 0.18f;
        text.raycastTarget = false;
        state.LayoutSignature = signature;
    }

    private static void HideInventoryPinnedTooltipBorder(InventoryElement element)
    {
        RectTransform? existing = GetInventoryCellMarkers(element)?.PinnedTooltipMarker;
        if (existing != null && existing.gameObject.activeSelf)
        {
            existing.gameObject.SetActive(false);
        }
    }

    private static void CreateFavoriteBorderSide(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta)
    {
        GameObject side = new(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)side.transform;
        rect.SetParent(parent, false);
        SetRectLayout(rect, anchorMin, anchorMax, pivot, Vector2.zero, sizeDelta);
        Image image = side.GetComponent<Image>();
        image.raycastTarget = false;
    }

    private static void HideFavoriteBorder(InventoryElement element)
    {
        RectTransform? existing = GetInventoryCellMarkers(element)?.FavoriteBorder;
        if (existing != null && existing.gameObject.activeSelf)
        {
            existing.gameObject.SetActive(false);
        }
    }

}
