using System;
using System.Collections.Generic;

namespace InventorySlots;

internal static class FavoriteOutlineGeometry
{
    internal static void Build(List<SortBoundarySegment> lines, int columns, int visibleCount,
        float cellWidth, float cellHeight, float stride, float viewportHeight, ulong favorites, bool mergeFavorites = true)
    {
        lines.Clear();
        int count = Math.Min(visibleCount, 64);
        if (favorites == 0 || count <= 0 || columns <= 0 || stride <= 0 || cellWidth <= 0 || cellHeight <= 0 || viewportHeight <= 0)
            return;

        // Split each axis into alternating cells and gutters. A gutter belongs to the
        // outline only when the cells on both sides are favorites; a crossing needs all four.
        int rows = (count + columns - 1) / columns;
        int bandsX = 2 * Math.Min(columns, count) - 1;
        int bandsY = 2 * rows - 1;
        float width = (Math.Min(columns, count) - 1) * stride + cellWidth;
        bool Favorite(int index) => index < count && (favorites & (1UL << index)) != 0;
        bool Filled(int x, int y)
        {
            if (x < 0 || x >= bandsX || y < 0 || y >= bandsY) return false;
            int index = y / 2 * columns + x / 2;
            bool gapX = x % 2 != 0, gapY = y % 2 != 0;
            if (!Favorite(index)) return false;
            if (!gapX && !gapY) return true;
            return mergeFavorites && (!gapX || Favorite(index + 1)) && (!gapY || Favorite(index + columns)) &&
                   (!gapX || !gapY || Favorite(index + columns + 1));
        }

        void Add(float left, float top, float right, float bottom)
        {
            left = Math.Max(left, 0f);
            right = Math.Min(right, width);
            bottom = Math.Min(bottom, viewportHeight);
            if (left < right && top < bottom) lines.Add(new SortBoundarySegment(left, top, right, bottom));
        }

        const float thickness = SortBoundaryGeometry.Thickness;
        for (int y = 0; y < bandsY; y++)
        {
            float rowTop = y / 2 * stride;
            float top = y % 2 == 0 ? rowTop : rowTop + cellHeight;
            float bottom = y % 2 == 0 ? rowTop + cellHeight : rowTop + stride;
            if (top >= viewportHeight) break;
            if (top >= bottom) continue;

            for (int x = 0; x < bandsX; x++)
            {
                if (!Filled(x, y)) continue;
                float columnLeft = x / 2 * stride;
                float left = x % 2 == 0 ? columnLeft : columnLeft + cellWidth;
                float right = x % 2 == 0 ? columnLeft + cellWidth : columnLeft + stride;
                if (left >= right) continue;
                bool joinsLeft = Filled(x - 1, y), joinsRight = Filled(x + 1, y);
                if (!joinsLeft) Add(left, top, Math.Min(left + thickness, right), bottom);
                if (!joinsRight) Add(Math.Max(left, right - thickness), top, right, bottom);

                // Continue the horizontal stroke into its neighbors so concave turns join at full width.
                float start = joinsLeft ? left - thickness : left;
                float end = joinsRight ? right + thickness : right;
                if (!Filled(x, y - 1)) Add(start, top, end, Math.Min(top + thickness, bottom));
                if (!Filled(x, y + 1)) Add(start, Math.Max(top, bottom - thickness), end, bottom);
            }
        }
    }
}
