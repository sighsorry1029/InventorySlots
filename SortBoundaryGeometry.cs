using System;
using System.Collections.Generic;

namespace InventorySlots;

internal readonly struct SortBoundarySegment
{
    internal readonly float Left, Top, Right, Bottom;

    internal SortBoundarySegment(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }
}

internal static class SortBoundaryGeometry
{
    internal const float Thickness = 2f;

    internal static bool Different(SortKey a, SortKey b, CraftingRecipeSortMode mode, SortDividerMode dividers) =>
        dividers != SortDividerMode.Off && (mode == CraftingRecipeSortMode.TierThenGroup ? a.ResourceTier != b.ResourceTier :
            a.BigGroupRank != b.BigGroupRank || (dividers == SortDividerMode.Groups
                ? a.DividerGroupRank != b.DividerGroupRank : a.GroupRank != b.GroupRank));

    // Boundary bit i belongs to the pair of visible items at i-1 and i.
    internal static ulong NonFavoriteStarts(ulong starts, ulong favorites) => starts & ~(favorites | (favorites << 1));

    // Bit i marks a change between the visible items at i-1 and i. Both views show at most 8x8 cells.
    internal static void Build(List<SortBoundarySegment> lines, int columns, int visibleCount,
        float cellWidth, float cellHeight, float stride, float viewportHeight, ulong starts, ulong favorites = 0, float thickness = Thickness)
    {
        lines.Clear();
        starts = NonFavoriteStarts(starts, favorites);
        if (starts == 0 || columns < 1 || stride <= 0 || cellWidth <= 0 || cellHeight <= 0 || viewportHeight <= 0) return;
        int count = Math.Min(visibleCount, 64);
        float width = (columns - 1) * stride + cellWidth;
        float horizontalGap = Math.Max(0f, stride - cellWidth);
        float verticalGap = stride - cellHeight;
        float half = thickness / 2f;

        void Add(float left, float top, float right, float bottom)
        {
            left = Math.Max(left, 0f);
            top = Math.Max(top, 0f);
            right = Math.Min(right, width);
            bottom = Math.Min(bottom, viewportHeight);
            if (left < right && top < bottom)
                lines.Add(new SortBoundarySegment(left, top, right, bottom));
        }

        bool FavoriteAt(int row, int column)
        {
            int index = row * columns + column;
            return row >= 0 && index < count && (favorites & (1UL << index)) != 0;
        }

        // A horizontal stroke can also run alongside favorites in the neighboring row.
        // Split it at the middle of their gutters, allowing for the width of the corner joint.
        void AddHorizontal(int lowerRow, float y, float left, float right)
        {
            if (favorites != 0)
            {
                for (int col = 0; col < columns; col++)
                {
                    if (!FavoriteAt(lowerRow - 1, col) && !FavoriteAt(lowerRow, col)) continue;
                    float cellLeft = col * stride;
                    float cutLeft = cellLeft - horizontalGap / 2f - half;
                    float cutRight = cellLeft + cellWidth + horizontalGap / 2f + half;
                    if (cutRight <= left) continue;
                    if (cutLeft >= right) break;
                    Add(left, y - half, cutLeft, y + half);
                    left = cutRight;
                    if (left >= right) return;
                }
            }
            Add(left, y - half, right, y + half);
        }

        for (int i = 1; i < count; i++)
        {
            if ((starts & (1UL << i)) == 0) continue;
            int column = i % columns;
            int row = i / columns;
            float above = row * stride - verticalGap / 2f;
            if (column == 0)
            {
                int occupiedColumns = Math.Min(columns, count - i);
                AddHorizontal(row, above, 0f, (occupiedColumns - 1) * stride + cellWidth);
                continue;
            }

            float nextLeft = column * stride;
            float joint = nextLeft - (stride - cellWidth) / 2f;
            float below = above + stride;
            AddHorizontal(row + 1, below, nextLeft - stride, joint + half);
            bool favoriteAbove = FavoriteAt(row - 1, column - 1) || FavoriteAt(row - 1, column);
            bool favoriteBelow = FavoriteAt(row + 1, column - 1) || FavoriteAt(row + 1, column);
            Add(joint - half, favoriteAbove ? above + half : above, joint + half, favoriteBelow ? below - half : below);
            AddHorizontal(row, above, joint - half, nextLeft + cellWidth);
        }
    }
}
