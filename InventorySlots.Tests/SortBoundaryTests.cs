using InventorySlots;

internal static class SortBoundaryTests
{
    public static void SectionKeys()
    {
        SortKey helmet = new(2, 0, 5, "bronze", 0, "Helmet");
        SortKey chest = new(2, 1, 5, "bronze", 1, "Chest");
        SortKey higherTier = new(3, 0, 5, "silver", 0, "Helmet");
        SortKey differentCategory = new(2, 0, 1, "", 0, "Mace");
        SortKey anotherSet = new(2, 0, 5, "iron", 0, "Cap");
        foreach (var lines in new[] { SortDividerMode.On, SortDividerMode.Groups })
        {
            Assert.True(SortBoundaryGeometry.Different(helmet, chest, CraftingRecipeSortMode.GroupThenTier, lines), "Helmet to chest is a group break within equipment");
            Assert.False(SortBoundaryGeometry.Different(helmet, chest, CraftingRecipeSortMode.TierThenGroup, lines), "An armor set can span slots in one tier");
            Assert.True(SortBoundaryGeometry.Different(helmet, higherTier, CraftingRecipeSortMode.TierThenGroup, lines), "Tier changes in one family need a tier divider");
            Assert.False(SortBoundaryGeometry.Different(helmet, higherTier, CraftingRecipeSortMode.GroupThenTier, lines), "Tier changes within a family are continuous in Group mode");
            Assert.True(SortBoundaryGeometry.Different(helmet, differentCategory, CraftingRecipeSortMode.GroupThenTier, lines), "Ranks may repeat in different categories");
            foreach (var mode in Enum.GetValues<CraftingRecipeSortMode>())
                Assert.False(SortBoundaryGeometry.Different(helmet, anotherSet, mode, lines), "Set and name only break ties");
        }

        var orders = new Dictionary<string, List<string>> { ["melee"] = new() { "custom", "sword", "axe", "pickaxe" },
            ["food"] = new() { "feast", "healthfood", "staminafood", "eitrfood", "foodprep" } };
        bool Line(string section, int from, int to, SortDividerMode lines)
        {
            SortKey Key(int rank) => new(1, rank, 0, "", 0, "", ItemGroupRegistry.GetDividerGroupRank(section, rank, orders));
            return SortBoundaryGeometry.Different(Key(from), Key(to), CraftingRecipeSortMode.GroupThenTier, lines);
        }
        Assert.True(Line("melee", 0, 1, SortDividerMode.Groups), "Custom entry to first sword");
        Assert.False(Line("melee", 1, 2, SortDividerMode.Groups) || Line("melee", 2, 3, SortDividerMode.Groups), "One-handed, great and dual swords share an outline section");
        Assert.True(Line("melee", 2, 3, SortDividerMode.On), "Full detail separates sword variants");
        Assert.True(Line("melee", 3, 4, SortDividerMode.Groups), "Last sword to first axe");
        Assert.False(Line("melee", 3, 4, SortDividerMode.Off), "Off hides the sword/axe boundary");
        Assert.False(Line("food", 1, 2, SortDividerMode.Groups) || Line("food", 2, 3, SortDividerMode.Groups), "Ordinary food types stay together");
        Assert.True(Line("food", 0, 1, SortDividerMode.Groups) && Line("food", 3, 4, SortDividerMode.Groups), "Feasts and food prep remain distinct");
        orders["melee"] = new() { "axe", "custom", "sword" };
        Assert.True(Line("melee", 2, 3, SortDividerMode.Groups) && !Line("melee", 4, 5, SortDividerMode.Groups), "Reordered YAML uses new boundaries");
    }

    private static bool IsPainted(List<SortBoundarySegment> lines, float x, float y) =>
        lines.Any(line => line.Left <= x && x <= line.Right && line.Top <= y && y <= line.Bottom);

    public static void RowBreaks()
    {
        List<SortBoundarySegment> lines = new();
        SortBoundaryGeometry.Build(lines, 1, 3, 196, 38, 40, 120, 1UL << 2);
        var line = lines.Single();
        Assert.Equal(0f, line.Left);
        Assert.Equal(196f, line.Right);
        Assert.Equal(78f, line.Top);
        Assert.Equal(80f, line.Bottom);

        SortBoundaryGeometry.Build(lines, 1, 4, 576, 136, 144, 576, 1UL << 3, thickness: 1f);
        var footer = lines.Single();
        Assert.Equal(427.5f, footer.Top);
        Assert.Equal(428.5f, footer.Bottom);
        Assert.Equal(576f, footer.Right);

        SortBoundaryGeometry.Build(lines, 4, 8, 64, 64, 72, 288, 1UL << 4);
        Assert.True(IsPainted(lines, 1, 68) && IsPainted(lines, 279, 68), "The divider crosses both ends of two full rows");
        Assert.True(lines.All(segment => segment.Top == 67 && segment.Bottom == 69), "A row break lies in the gutter and is two units thick");

        SortBoundaryGeometry.Build(lines, 4, 6, 64, 64, 72, 288, 1UL << 4);
        Assert.True(IsPainted(lines, 1, 68) && IsPainted(lines, 135, 68), "A partial row has a divider over its occupied columns");
        Assert.False(IsPainted(lines, 176, 68), "The divider ends before the empty columns");
    }

    public static void MidRowBreaks()
    {
        List<SortBoundarySegment> lines = new();
        foreach (int columns in new[] { 4, 6, 8 })
        {
            float stride = 576f / columns;
            float cellSize = stride - 8;
            int newGroup = columns + 2;
            SortBoundaryGeometry.Build(lines, columns, columns * columns, cellSize, cellSize, stride, 576, 1UL << newGroup);
            float x = 2 * stride - 4;
            float upper = stride - 4;
            float lower = 2 * stride - 4;
            Assert.True(IsPainted(lines, 1.5f * stride, lower), "The lower wing follows the last item of the previous group");
            Assert.True(IsPainted(lines, 2.5f * stride, upper), "The upper wing follows the first item of the new group");
            Assert.True(IsPainted(lines, x, upper) && IsPainted(lines, x, lower) && IsPainted(lines, x, (upper + lower) / 2),
                "The spine joins the two wings");
            Assert.False(IsPainted(lines, 0.5f * stride, lower) || IsPainted(lines, 3.5f * stride, upper), "A mid-row change marks only the two adjoining items");
            Assert.True(lines.All(segment => segment.Right - segment.Left == 2 || segment.Bottom - segment.Top == 2), "The line keeps its width across zoom levels");
        }
    }

    public static void ViewportChanges()
    {
        List<SortBoundarySegment> lines = new();
        SortBoundaryGeometry.Build(lines, 8, 64, 64, 64, 72, 570, 1UL << 63);
        Assert.True(IsPainted(lines, 500, 530), "The last item of the eighth row can start a new group");
        Assert.True(lines.All(segment => segment.Left >= 0 && segment.Right <= 568 && segment.Top >= 0 && segment.Bottom <= 570), "The line stays inside the viewport");

        SortBoundaryGeometry.Build(lines, 4, 3, 64, 64, 72, 35, 1UL << 1);
        Assert.True(IsPainted(lines, 68, 20), "A clipped row still shows the spine between visible items");
        Assert.True(lines.All(segment => segment.Top >= 0 && segment.Bottom <= 35), "Geometry outside a clipped row is not submitted");
        SortBoundaryGeometry.Build(lines, 4, 3, 64, 64, 72, 288, 1UL | 1UL << 3);
        Assert.Equal(0, lines.Count, "The first visible item and the first empty slot cannot start a divider");
        SortBoundaryGeometry.Build(lines, 1, 3, 196, 38, 40, 120, 1UL << 1);
        SortBoundaryGeometry.Build(lines, 1, 0, 196, 38, 40, 120, 0);
        Assert.Equal(0, lines.Count, "A filter with no matches clears the reused overlay");
    }

    public static void FavoriteTransitions()
    {
        List<SortBoundarySegment> lines = new();
        // The five rows are favorite, favorite, ordinary, ordinary, favorite.
        SortBoundaryGeometry.Build(lines, 1, 5, 196, 38, 40, 200, 0b11110, 0b10011);
        Assert.Equal(1, lines.Count);
        Assert.True(IsPainted(lines, 98, 119), "Only the ordinary-to-ordinary list transition gets a green line");

        SortBoundaryGeometry.Build(lines, 8, 64, 64, 64, 72, 576, 1UL << 63, 1UL << 62);
        Assert.Equal(0, lines.Count, "The final cell cannot draw a green boundary against its favorite predecessor");
        SortBoundaryGeometry.Build(lines, 8, 64, 64, 64, 72, 576, 1UL << 1, 1UL << 63);
        Assert.True(IsPainted(lines, 68, 32), "A favorite in the last cell cannot wrap around to the first row");
    }

    public static void ClipNearFavorites()
    {
        List<SortBoundarySegment> lines = new();
        // Start a new row between ordinary slots 3 and 4. Favorites in columns 1 and 2 share the same gutter.
        SortBoundaryGeometry.Build(lines, 4, 8, 64, 64, 72, 216, 1UL << 4, (1UL << 1) | (1UL << 6));
        Assert.True(IsPainted(lines, 32, 68) && IsPainted(lines, 248, 68), "Both ordinary portions of the row divider survive");
        Assert.False(IsPainted(lines, 104, 68) || IsPainted(lines, 176, 68), "The row divider skips favorites on either side of the gutter");

        // Slots 5 and 6 are ordinary. A favorite above 6 blocks only the upper wing of their step.
        SortBoundaryGeometry.Build(lines, 4, 12, 64, 64, 72, 216, 1UL << 6, 1UL << 2);
        Assert.False(IsPainted(lines, 176, 68), "A favorite in the upper row suppresses the upper wing");
        Assert.True(IsPainted(lines, 104, 140) && IsPainted(lines, 140, 104), "The lower wing and central spine still mark the ordinary pair");
        SortBoundaryGeometry.Build(lines, 4, 12, 64, 64, 72, 216, 1UL << 6, 1UL << 9);
        Assert.False(IsPainted(lines, 104, 140), "A favorite in the next row suppresses the lower wing");
        Assert.True(IsPainted(lines, 176, 68) && IsPainted(lines, 140, 104), "The upper wing and central spine are independent of the lower wing");

        SortBoundaryGeometry.Build(lines, 4, 7, 64, 64, 72, 216, 1UL << 4);
        var ordinary = lines.ToArray();
        SortBoundaryGeometry.Build(lines, 4, 7, 64, 64, 72, 216, 1UL << 4, (1UL << 7) | (1UL << 63));
        Assert.True(lines.SequenceEqual(ordinary), "Empty and off-page slots cannot trim the last partial row");
    }

    public static void OutlinesAndDividersDoNotIntersect()
    {
        List<SortBoundarySegment> green = new(), outlines = new();
        for (ulong favorites = 0; favorites < 64; favorites++)
        {
            SortBoundaryGeometry.Build(green, 3, 6, 64, 64, 72, 144, 0b111110, favorites);
            FavoriteOutlineGeometry.Build(outlines, 3, 6, 64, 64, 72, 144, favorites);
            bool overlaps = green.Any(g => outlines.Any(edge =>
                g.Left < edge.Right && edge.Left < g.Right && g.Top < edge.Bottom && edge.Top < g.Bottom));
            Assert.False(overlaps, $"The sort divider overlaps a favorite outline (favorites={favorites})");
        }
    }
}
