using InventorySlots;

internal static class FavoriteOutlineTests
{
    private static ulong Favorites(params int[] slots)
    {
        ulong result = 0;
        foreach (int slot in slots) result |= 1UL << slot;
        return result;
    }

    // Inspect the painted outline along a line through the middle of multiple cells.
    // The edges of a run must be present; an internal stroke creates an extra crossing.
    private static void CheckCrossings(List<SortBoundarySegment> lines, bool horizontal, float at, params float[] expected)
    {
        var intervals = lines.Where(line => horizontal ? at > line.Top && at < line.Bottom :
                                                          at > line.Left && at < line.Right)
            .Select(line => horizontal ? (Start: line.Left, End: line.Right) : (Start: line.Top, End: line.Bottom))
            .OrderBy(interval => interval.Start);
        var crossings = new List<(float Start, float End)>();
        foreach (var interval in intervals)
        {
            if (crossings.Count > 0 && interval.Start <= crossings[^1].End)
                crossings[^1] = (crossings[^1].Start, Math.Max(crossings[^1].End, interval.End));
            else crossings.Add(interval);
        }
        Assert.Equal(expected.Length, crossings.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            float center = (crossings[i].Start + crossings[i].End) / 2f;
            Assert.True(Math.Abs(center - expected[i]) <= 1.01f, $"Expected an outline near {expected[i]}, found {center}");
        }
    }

    public static void List()
    {
        List<SortBoundarySegment> lines = new();
        FavoriteOutlineGeometry.Build(lines, 1, 5, 196, 38, 40, 200, Favorites(0, 1, 2, 4));
        CheckCrossings(lines, false, 98, 0, 118, 160, 198);
        CheckCrossings(lines, true, 39, 0, 196);
        CheckCrossings(lines, true, 79, 0, 196);
        CheckCrossings(lines, true, 139);
        CheckCrossings(lines, true, 179, 0, 196);

        FavoriteOutlineGeometry.Build(lines, 1, 5, 196, 38, 40, 200, Favorites(0, 1, 2, 4), mergeFavorites: false);
        CheckCrossings(lines, false, 98, 0, 38, 40, 78, 80, 118, 160, 198);
        CheckCrossings(lines, true, 39); // each row has its own closed box
    }

    public static void SteppedGrid()
    {
        // Two favorites at top right, a full middle row, one favorite at bottom left.
        List<SortBoundarySegment> lines = new();
        FavoriteOutlineGeometry.Build(lines, 4, 12, 64, 64, 72, 216, Favorites(2, 3, 4, 5, 6, 7, 8));
        CheckCrossings(lines, true, 32, 144, 280);
        CheckCrossings(lines, true, 104, 0, 280);
        CheckCrossings(lines, true, 176, 0, 64);
        CheckCrossings(lines, false, 32, 72, 208);
        CheckCrossings(lines, false, 104, 72, 136);
        CheckCrossings(lines, false, 176, 0, 136);
        CheckCrossings(lines, false, 248, 0, 136);
        CheckCrossings(lines, false, 212, 0, 136); // shared horizontal gutter between the two right columns
        bool Painted(float x, float y) => lines.Any(l => x >= l.Left && x < l.Right && y >= l.Top && y < l.Bottom);
        Assert.True(Painted(63, 137) && Painted(67, 135), "The outer edges continue into both arms of the concave step");
        Assert.False(Painted(68, 140), "The empty quadrant of an L has no diagonal bridge");
        Assert.False(Painted(212, 68), "A four-way junction inside the favorite block has no visible seams");
    }

    public static void DiagonalsAndHoles()
    {
        List<SortBoundarySegment> lines = new();
        FavoriteOutlineGeometry.Build(lines, 3, 9, 64, 64, 72, 216, Favorites(0, 4));
        CheckCrossings(lines, true, 32, 0, 64);
        CheckCrossings(lines, true, 104, 72, 136);
        CheckCrossings(lines, false, 32, 0, 64);
        CheckCrossings(lines, false, 104, 72, 136);

        FavoriteOutlineGeometry.Build(lines, 3, 9, 64, 64, 72, 216, Favorites(0, 1, 2, 3, 5, 6, 7, 8));
        CheckCrossings(lines, true, 104, 0, 64, 144, 208);
        CheckCrossings(lines, false, 104, 0, 64, 144, 208);
        CheckCrossings(lines, true, 32, 0, 208);

        FavoriteOutlineGeometry.Build(lines, 4, 8, 64, 64, 72, 144, Favorites(3, 4));
        CheckCrossings(lines, true, 32, 216, 280);
        CheckCrossings(lines, true, 104, 0, 64);
        CheckCrossings(lines, false, 176);
    }

    public static void PageAndClip()
    {
        List<SortBoundarySegment> lines = new();
        FavoriteOutlineGeometry.Build(lines, 8, 64, 64, 64, 72, 550, Favorites(63));
        CheckCrossings(lines, true, 536, 504, 568);
        Assert.True(lines.All(line => line.Top >= 0 && line.Bottom <= 550), "No edge passes outside the viewport");

        FavoriteOutlineGeometry.Build(lines, 4, 5, 64, 64, 72, 288, Favorites(4, 5, 63));
        CheckCrossings(lines, true, 104, 0, 64);
        CheckCrossings(lines, true, 32);
        FavoriteOutlineGeometry.Build(lines, 4, 5, 64, 64, 72, 288, 0);
        Assert.Equal(0, lines.Count);
    }
}
