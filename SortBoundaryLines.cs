using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

internal sealed class SortBoundaryLines
{
    private SortBoundaryGraphic? _graphic;
    private readonly bool _favoriteOutlines;
    private readonly Color _dividerColor = new Color32(111, 160, 81, 255);
    private readonly float _thickness = SortBoundaryGeometry.Thickness;
    private (int Columns, int Count, float Width, float Height, float Stride, float ViewportHeight, ulong Mask, ulong Excluded) _layout;

    internal SortBoundaryLines(bool favoriteOutlines = false) => _favoriteOutlines = favoriteOutlines;

    internal SortBoundaryLines(Color dividerColor, float thickness)
    {
        _dividerColor = dividerColor;
        _thickness = thickness;
    }

    internal bool Owns(Transform child) => _graphic != null && _graphic.transform == child;

    internal void Draw(RectTransform grid, int columns, int visibleCount, float cellWidth, float cellHeight,
        float stride, ulong mask, ulong excludeFavorites = 0)
    {
        if (_graphic != null && _graphic.transform.parent != grid)
        {
            _graphic.gameObject.SetActive(false);
            Object.Destroy(_graphic.gameObject);
            _graphic = null;
        }
        if (!_favoriteOutlines) mask = SortBoundaryGeometry.NonFavoriteStarts(mask, excludeFavorites);
        if (mask == 0)
        {
            if (_graphic != null && _graphic.gameObject.activeSelf) _graphic.gameObject.SetActive(false);
            return;
        }

        float viewportHeight = grid.rect.height;
        var layout = (columns, visibleCount, cellWidth, cellHeight, stride, viewportHeight, mask, excludeFavorites);
        if (_graphic == null)
        {
            string name = _favoriteOutlines ? "InventorySlots Favorite Outlines" : "InventorySlots Sort Dividers";
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.layer = grid.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(grid, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.up;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            if (!_favoriteOutlines) rect.SetAsFirstSibling();
            _graphic = go.AddComponent<SortBoundaryGraphic>();
            _graphic.raycastTarget = false;
            _graphic.color = _favoriteOutlines ? InventorySlotsPlugin.FavoriteBorderColor : _dividerColor;
        }
        else
        {
            // The gallery adds pooled cells as the page grows. Keep the outline over their backgrounds.
            if (_favoriteOutlines && _graphic.transform.GetSiblingIndex() != grid.childCount - 1)
                _graphic.transform.SetAsLastSibling();
            if (!_graphic.gameObject.activeSelf) _graphic.gameObject.SetActive(true);
            if (_layout == layout) return;
        }

        if (_favoriteOutlines)
            FavoriteOutlineGeometry.Build(_graphic.Segments, columns, visibleCount, cellWidth, cellHeight, stride, viewportHeight, mask);
        else
            SortBoundaryGeometry.Build(_graphic.Segments, columns, visibleCount, cellWidth, cellHeight, stride, viewportHeight, mask, excludeFavorites, _thickness);
        _layout = layout;
        _graphic.SetVerticesDirty();
    }
}

internal sealed class SortBoundaryGraphic : MaskableGraphic
{
    internal readonly List<SortBoundarySegment> Segments = new();

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Color32 tint = color;
        foreach (var line in Segments)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector3(line.Left, -line.Bottom), tint, Vector2.zero);
            mesh.AddVert(new Vector3(line.Left, -line.Top), tint, Vector2.zero);
            mesh.AddVert(new Vector3(line.Right, -line.Top), tint, Vector2.zero);
            mesh.AddVert(new Vector3(line.Right, -line.Bottom), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
