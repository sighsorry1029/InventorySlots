using System;
using System.Collections.Generic;

namespace InventorySlots;

internal static class FavoriteOutlineGeometry
{
    internal static void Build(List<SortBoundarySegment> lines, int columns, int visibleCount,
        float cellWidth, float cellHeight, float stride, float viewportHeight, ulong favorites)
    {
        lines.Clear();
        int count = Math.Min(visibleCount, 64);
        if (favorites == 0 || count <= 0 || columns <= 0 || stride <= 0 || cellWidth <= 0 || cellHeight <= 0 || viewportHeight <= 0)
            return;

        int rows = (count + columns - 1) / columns;
        int bandsX = 2 * Math.Min(columns, count) - 1;
        float width = (Math.Min(columns, count) - 1) * stride + cellWidth;
        float halfGap = Math.Max(0f, stride - cellHeight) / 2f;
        const float thickness = SortBoundaryGeometry.Thickness;
        bool Favorite(int index) => index < count && (favorites & (1UL << index)) != 0;
        bool Filled(int x, int row)
        {
            if (x < 0 || x >= bandsX || row < 0 || row >= rows) return false;
            int index = row * columns + x / 2;
            return Favorite(index) && (x % 2 == 0 || Favorite(index + 1));
        }

        void Add(float left, float top, float right, float bottom)
        {
            left = Math.Max(left, 0f);
            top = Math.Max(top, 0f);
            right = Math.Min(right, width);
            bottom = Math.Min(bottom, viewportHeight);
            if (left < right && top < bottom) lines.Add(new SortBoundarySegment(left, top, right, bottom));
        }

        for (int row = 0; row < rows; row++)
        {
            float cellTop = row * stride;
            float cellBottom = cellTop + cellHeight;
            float top = row == 0 ? cellTop : cellTop - halfGap;
            if (top - thickness / 2f >= viewportHeight) break;

            // A grid row keeps its trailing gutter even on a partially filled or final page.
            bool useBottomGutter = columns > 1 || row + 1 < rows;
            float bottom = useBottomGutter ? cellBottom + halfGap : cellBottom;
            float strokeBottom = useBottomGutter ? bottom + thickness / 2f : bottom;
            for (int x = 0; x < bandsX; x++)
            {
                if (!Filled(x, row)) continue;
                float columnLeft = x / 2 * stride;
                float left = x % 2 == 0 ? columnLeft : columnLeft + cellWidth;
                float right = x % 2 == 0 ? columnLeft + cellWidth : columnLeft + stride;
                if (left >= right) continue;
                bool joinsLeft = Filled(x - 1, row), joinsRight = Filled(x + 1, row);
                if (!joinsLeft) Add(left, top, Math.Min(left + thickness, right), bottom);
                if (!joinsRight) Add(Math.Max(left, right - thickness), top, right, bottom);

                // Continue the horizontal stroke into its neighbors so concave turns join at full width.
                float start = joinsLeft ? left - thickness : left;
                float end = joinsRight ? right + thickness : right;
                if (!Filled(x, row - 1))
                {
                    float strokeTop = row == 0 ? top : top - thickness / 2f;
                    Add(start, strokeTop, end, strokeTop + thickness);
                }
                if (!Filled(x, row + 1))
                    Add(start, strokeBottom - thickness, end, strokeBottom);
            }
        }
    }
}
