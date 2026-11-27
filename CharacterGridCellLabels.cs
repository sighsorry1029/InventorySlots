using TMPro;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static RectTransform CreateCellNameLayer(RectTransform grid)
    {
        var layer = NewPovCharacterRect("Item names", grid);
        SetStretchRectLayout(layer, Vector2.zero, Vector2.zero);
        // Fallback glyphs can add their own TMP submeshes later. Keep every name click-through.
        layer.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        return layer;
    }

    private static TMP_Text AttachCellNameToLayer(RectTransform cell, RectTransform layer)
    {
        // Pool growth must keep every cell below the labels and the favorite outline above them.
        cell.SetSiblingIndex(layer.GetSiblingIndex());
        var name = cell.Find("amount").GetComponent<TMP_Text>();
        name.rectTransform.SetParent(layer, false);
        name.raycastTarget = false;
        name.color = Color.white;
        name.alignment = TextAlignmentOptions.Bottom;
        name.enableAutoSizing = true;
        name.fontSizeMin = 8f;
        name.fontSizeMax = 12f;
        name.overflowMode = TextOverflowModes.Truncate;
        return name;
    }

    private static void PositionNamedGridCell(RectTransform cell, RectTransform name, int index, int columns, float stride, float size)
    {
        var position = new Vector2(index % columns * stride, -(index / columns) * stride);
        SetTopLeftRectLayout(cell, position, Vector2.one * size);
        const float inset = 2f;
        const float height = 16f;
        SetTopLeftRectLayout(name, position + new Vector2(inset, height - size), new Vector2(size - 2f * inset, height));
    }

    private static void SetNamedGridCellVisible(GameObject cell, GameObject name, bool visible)
    {
        if (cell.activeSelf != visible) cell.SetActive(visible);
        if (name.activeSelf != visible) name.SetActive(visible);
    }
}
