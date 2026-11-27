using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

internal enum CraftingPanelUpdateReason
{
    FrameTick,
    RecipeChanged,
    RecipeListChanged,
    StateChanged
}

public sealed partial class InventorySlotsPlugin
{
    private const float CraftingRequirementAvailabilityCacheSeconds = 0.25f;

    private readonly struct CraftingRequirementAvailabilityCacheEntry
    {
        public CraftingRequirementAvailabilityCacheEntry(int amount, float expiresAt)
        {
            Amount = amount;
            ExpiresAt = expiresAt;
        }

        public int Amount { get; }
        public float ExpiresAt { get; }
    }

    private sealed class CraftingRequirementRuntimeState
    {
        public readonly Dictionary<string, CraftingRequirementAvailabilityCacheEntry> AvailabilityCache = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<int> VisibleRequirementIndices = new();
        public readonly List<RectTransform?> OwnedSlots = new();
        public int AvailabilityVersion;
    }

    private sealed class CraftingRecipeRuntimeState
    {
        public readonly List<CraftingRecipeGridCell> GridCells = new();
        public readonly List<CraftingRecipeViewEntry> View = new();
        public readonly Dictionary<int, int> ViewIndexByOriginal = new();
        public readonly List<CraftingRecipeGroupPanel> GroupPanels = new();
        public readonly List<CraftingRecipeGroupButton> GroupButtons = new();
        public readonly Dictionary<Recipe, int> Variants = new();
        public readonly Dictionary<CraftingRecipePairCacheKey, string> SearchTextCache = new();
        public readonly Dictionary<string, CraftingHoverTooltipContent> HoverTooltipContentCache = new(StringComparer.Ordinal);
        public readonly List<JewelcraftingGemIconData> HoverGemIconCache = new();
        public readonly Dictionary<string, string> EnglishLocalizationCache = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> EnglishLocalizationIndex = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<CraftingRecipePairCacheKey, CachedRecipeSortKey> SortKeyCache = new();
        public Dictionary<CraftingRecipePairCacheKey, CachedRecipeSortKey> PreviousSortKeys = new();
        public (int Scene, int Prefabs, int Db, int Items)? SortSource;

        public void ResetSortKeys(bool keepPrevious = false)
        {
            // Keep one populated list for comparison across opens. A hidden page may
            // receive several notifications before it builds the next list.
            if (!keepPrevious) PreviousSortKeys.Clear();
            else if (SortKeyCache.Count != 0)
                (PreviousSortKeys, SortKeyCache) = (SortKeyCache, PreviousSortKeys);
            SortKeyCache.Clear();
        }
        public readonly Dictionary<CraftingRecipePairCacheKey, Dictionary<string, bool>> GroupMatchCache = new();
        public readonly List<CraftingRecipeGroupFilter> SelectableGroupFilterCache = new();
        public readonly Dictionary<string, bool> GroupHasRecipesCache = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class CraftingGridRuntimeState
    {
        public RectTransform? RecipeGrid;
        public readonly SortBoundaryLines SortBoundaries = new();
        public readonly SortBoundaryLines FavoriteOutlines = new(favoriteOutlines: true);
        public bool RecipeGridDirty = true;
        public int RecipePage;
        public CraftingRecipeGridStamp RecipeGridStamp;
        public string RecipeGridLayoutSignature = "";
        public int RecipeGridCellCapacity = -1;
    }

    private sealed class CraftingScrollbarRuntimeState
    {
        public InventoryGui? SuppressionOwner;
        public RectTransform? SuppressionRoot;
        public readonly List<Scrollbar> SuppressedControls = new();
        public readonly List<Graphic> SuppressedGraphics = new();
        public RectTransform? RecipeScrollbar;
        public Scrollbar? RecipeScrollbarComponent;
        public bool UpdatingRecipeScrollbar;
        public bool RecipeScrollbarDirty = true;
        public CraftingRecipeScrollbarStamp RecipeScrollbarStamp;
    }

    private sealed class CraftingQueueRuntimeState
    {
        public bool ContinuingQueue;
        public bool TracksRemainingCount;
        public int QueueRemaining;
        public int QueueVariant;
        public int ProgressLabelCount;
        public int ProgressLabelVariant;
        public Recipe? QueueRecipe;
        public Recipe? ProgressLabelRecipe;
        public int InventoryLimitNoticeDepth;
        public ItemDrop.ItemData? PendingInventoryLimitItem;
        public int PendingInventoryLimitMax = -1;
    }

    private sealed class CraftingUiRuntimeState
    {
        public GameObject? HoverTooltip;
        public RectTransform? HoverTooltipPanel;
        public Image? HoverTooltipIcon;
        public TMP_Text? HoverTooltipTopic;
        public TMP_Text? HoverTooltipText;
        public readonly ScrollableTooltipBodyState HoverTooltipTextScroll = new();
        public RectTransform? TooltipRecipeOverlay;
        public RectTransform? TooltipGemIconRow;
        public TMP_InputField? SearchInput;
        public RectTransform? SearchInputRect;
        public RectTransform? RecipeGridZoomHint;
        public RectTransform? GroupRail;
        public TMP_InputField? CountInput;
        public RectTransform? CountInputRect;
        public RectTransform? CountInputViewport;
        public Image? CountWheelImage;
        public RectTransform? UpgradeProgressionRect;
        public TMP_Text? UpgradeProgressionText;
        public RectTransform? SortModeButtonGroup;
        public RectTransform? ControlsBackground;
        public RectTransform? SocketWarningRect;
        public TMP_Text? SocketWarningText;
        public Transform? RequiredStationLevelOriginalRoot;
        public RectTransform? RequiredStationLevelHitbox;
        public RectTransformSnapshot? PanelRootSnapshot;
        public InventoryGui? StationLevelOwner;
        public Transform? StationLevelParent;
        public RectTransformSnapshot? StationLevelSnapshot;
        public (Image Image, float Alpha)? StationLevelStar;
        public Image? StationIconMadeRaycastable;
        public (TMP_Text Text, TextAlignmentOptions Alignment, float FontSize, float FontMin, float FontMax,
            RectTransformSnapshot Layout)? StationLevelLabel;
        public Vector2 PanelOriginalSizeDelta;
        public bool SearchInputDirty = true;
        public bool SearchInputResetPending;
        public int HoveredRecipeIndex = -1;
        public CraftingSearchInputStamp SearchInputStamp;
        public string HoverTooltipSignature = "";
        public string HoverTooltipLayoutSignature = "";
        public string HoverTooltipVisualSignature = "";
        public string HoverGemIconSignature = "";
        public float HoverTooltipScrollOffset;
        public float HoverTooltipMaxScroll;
        public bool RecipeHoverMouseSyncPending;
    }

    private sealed class CraftingRefreshRuntimeState
    {
        public bool RecipeViewDirty = true;
        public string RecipeViewSignature = "";
        public bool GroupRailDirty = true;
        public CraftingGroupRailStamp GroupRailStamp;
        public bool BottomControlsDirty = true;
        public CraftingBottomControlsStamp BottomControlsStamp;
        public CraftingStatusHudStamp SocketWarningStamp;
        public CraftingSortModeButtonsStamp SortModeButtonsStamp;
        public CraftingFrameFastPathStamp FrameFastPathStamp;
        public string RecipeListChangeSignature = "";
    }

    private static class CraftingController
    {
        public static int HoveredRecipeIndex => CraftingUi.HoveredRecipeIndex;
        public static bool IsSearchInputDirty => CraftingUi.SearchInputDirty;

        public static bool NeedsModelRefresh(CraftingPanelUpdateReason reason, bool firstApply) =>
            firstApply ||
            reason != CraftingPanelUpdateReason.FrameTick ||
            HasModelRefreshWork();

        public static bool HasModelRefreshWork() =>
            CraftingRefresh.RecipeViewDirty ||
            CraftingGrid.RecipeGridDirty ||
            CraftingScrollbar.RecipeScrollbarDirty ||
            CraftingRefresh.GroupRailDirty;

        public static bool HasFrameRebuildWork() =>
            HasModelRefreshWork() ||
            CraftingRefresh.BottomControlsDirty;

        public static void MarkRecipeViewDirty()
        {
            CraftingRefresh.RecipeViewDirty = true;
            CraftingRefresh.RecipeViewSignature = "";
        }

        public static void MarkRecipeGridDirty()
        {
            CraftingGrid.RecipeGridDirty = true;
            CraftingGrid.RecipeGridStamp = default;
        }

        public static void MarkRecipeScrollbarDirty()
        {
            CraftingScrollbar.RecipeScrollbarDirty = true;
            CraftingScrollbar.RecipeScrollbarStamp = default;
        }

        public static void MarkGroupRailDirty()
        {
            CraftingRefresh.GroupRailDirty = true;
            CraftingRefresh.GroupRailStamp = default;
        }

        public static void MarkBottomControlsDirty()
        {
            CraftingRefresh.BottomControlsDirty = true;
            CraftingRefresh.BottomControlsStamp = default;
        }

        public static void MarkSearchInputDirty()
        {
            CraftingUi.SearchInputDirty = true;
            CraftingUi.SearchInputStamp = default;
        }

        public static bool CanReuseRecipeView(string signature) =>
            !CraftingRefresh.RecipeViewDirty &&
            string.Equals(CraftingRefresh.RecipeViewSignature, signature, StringComparison.Ordinal);

        public static void StoreRecipeViewSignature(string signature)
        {
            CraftingRefresh.RecipeViewSignature = signature;
            CraftingRefresh.RecipeViewDirty = false;
        }

        public static bool CanReuseRecipeGrid(CraftingRecipeGridStamp stamp) =>
            !CraftingGrid.RecipeGridDirty &&
            CraftingGrid.RecipeGridStamp.Equals(stamp);

        public static void StoreRecipeGridStamp(CraftingRecipeGridStamp stamp)
        {
            CraftingGrid.RecipeGridStamp = stamp;
            CraftingGrid.RecipeGridDirty = false;
        }

        public static bool CanReuseRecipeScrollbar(CraftingRecipeScrollbarStamp stamp) =>
            !CraftingScrollbar.RecipeScrollbarDirty &&
            CraftingScrollbar.RecipeScrollbarStamp.Equals(stamp);

        public static void StoreRecipeScrollbarStamp(CraftingRecipeScrollbarStamp stamp)
        {
            CraftingScrollbar.RecipeScrollbarStamp = stamp;
            CraftingScrollbar.RecipeScrollbarDirty = false;
        }

        public static bool CanReuseGroupRail(CraftingGroupRailStamp stamp) =>
            !CraftingRefresh.GroupRailDirty &&
            CraftingRefresh.GroupRailStamp.Equals(stamp);

        public static void StoreGroupRailStamp(CraftingGroupRailStamp stamp)
        {
            CraftingRefresh.GroupRailStamp = stamp;
            CraftingRefresh.GroupRailDirty = false;
        }

        public static bool CanReuseSearchInput(CraftingSearchInputStamp stamp) =>
            !CraftingUi.SearchInputDirty &&
            CraftingUi.SearchInputStamp.Equals(stamp);

        public static void StoreSearchInputStamp(CraftingSearchInputStamp stamp)
        {
            CraftingUi.SearchInputStamp = stamp;
            CraftingUi.SearchInputDirty = false;
        }

        public static bool NeedsBottomControlsLayout(CraftingBottomControlsStamp stamp) =>
            CraftingRefresh.BottomControlsDirty ||
            !CraftingRefresh.BottomControlsStamp.Equals(stamp);

        public static void StoreBottomControlsStamp(CraftingBottomControlsStamp stamp)
        {
            CraftingRefresh.BottomControlsStamp = stamp;
            CraftingRefresh.BottomControlsDirty = false;
        }

        public static bool CanReuseFrameFastPath(CraftingFrameFastPathStamp stamp) =>
            CraftingRefresh.FrameFastPathStamp.Equals(stamp);

        public static void StoreFrameFastPathStamp(CraftingFrameFastPathStamp stamp)
        {
            CraftingRefresh.FrameFastPathStamp = stamp;
        }

        public static void ResetFrameFastPathStamp()
        {
            CraftingRefresh.FrameFastPathStamp = default;
        }

        public static bool CanReuseSortModeButtons(CraftingSortModeButtonsStamp stamp) =>
            CraftingRefresh.SortModeButtonsStamp.Equals(stamp);

        public static void StoreSortModeButtonsStamp(CraftingSortModeButtonsStamp stamp)
        {
            CraftingRefresh.SortModeButtonsStamp = stamp;
        }

        public static void ResetSortModeButtonsStamp()
        {
            CraftingRefresh.SortModeButtonsStamp = default;
        }

        public static bool CanReuseSocketWarning(CraftingStatusHudStamp stamp) =>
            CraftingRefresh.SocketWarningStamp.Equals(stamp);

        public static void StoreSocketWarningStamp(CraftingStatusHudStamp stamp)
        {
            CraftingRefresh.SocketWarningStamp = stamp;
        }

        public static void ResetSocketWarningStamp()
        {
            CraftingRefresh.SocketWarningStamp = default;
        }

        public static bool TryStoreRecipeListChangeSignature(string signature)
        {
            if (string.Equals(CraftingRefresh.RecipeListChangeSignature, signature, StringComparison.Ordinal))
            {
                return false;
            }

            CraftingRefresh.RecipeListChangeSignature = signature;
            return true;
        }

        public static void ResetRecipeListChangeSignature()
        {
            CraftingRefresh.RecipeListChangeSignature = "";
        }

        public static void MarkRecipeGridLayoutDirty()
        {
            MarkRecipeGridDirty();
            MarkRecipeScrollbarDirty();
            MarkBottomControlsDirty();
        }

        public static void SetHoveredRecipe(int index)
        {
            CraftingUi.HoveredRecipeIndex = index;
        }

        public static void ClearHoveredRecipe()
        {
            CraftingUi.HoveredRecipeIndex = -1;
        }

        public static bool IsHoveredRecipe(int index) =>
            CraftingUi.HoveredRecipeIndex == index;

        public static void ClearHoveredRecipeAndRequestMouseSync()
        {
            ClearHoveredRecipe();
            CraftingUi.RecipeHoverMouseSyncPending = true;
        }

        public static bool ConsumeRecipeHoverMouseSync()
        {
            if (!CraftingUi.RecipeHoverMouseSyncPending)
            {
                return false;
            }

            CraftingUi.RecipeHoverMouseSyncPending = false;
            return true;
        }

    }

    private static readonly CraftingRecipeRuntimeState CraftingRecipes = new();
    private static readonly CraftingRequirementRuntimeState CraftingRequirements = new();
    private static readonly CraftingGridRuntimeState CraftingGrid = new();
    private static readonly CraftingScrollbarRuntimeState CraftingScrollbar = new();
    private static readonly CraftingQueueRuntimeState CraftingQueue = new();
    private static readonly CraftingUiRuntimeState CraftingUi = new();
    private static readonly CraftingRefreshRuntimeState CraftingRefresh = new();
    private static readonly Dictionary<Image, bool> CraftingVanillaPanelBackgroundStates = new();
    private static readonly Dictionary<RectTransform, RectTransformSnapshot> CraftingPanelResizeProtectedSnapshots = new();
    private static readonly List<CraftingRecipeGroupFilter> CraftingRecipeGroupFilters = CreateCraftingRecipeGroupFilters();
    private static readonly HashSet<string> FavoriteCraftingRecipeKeys = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> FavoriteUpgradeItemKeys = new(StringComparer.OrdinalIgnoreCase);

    private static RectTransform? _craftingRecipeGrid { get => CraftingGrid.RecipeGrid; set => CraftingGrid.RecipeGrid = value; }
    private static RectTransform? _craftingRecipeScrollbar { get => CraftingScrollbar.RecipeScrollbar; set => CraftingScrollbar.RecipeScrollbar = value; }
    private static RectTransform? _craftingGroupRail { get => CraftingUi.GroupRail; set => CraftingUi.GroupRail = value; }
    private static TMP_InputField? _craftingCountInput { get => CraftingUi.CountInput; set => CraftingUi.CountInput = value; }
    private static RectTransform? _craftingCountInputRect { get => CraftingUi.CountInputRect; set => CraftingUi.CountInputRect = value; }
    private static RectTransform? _craftingUpgradeProgressionRect { get => CraftingUi.UpgradeProgressionRect; set => CraftingUi.UpgradeProgressionRect = value; }
    private static RectTransform? _craftingSortModeButtonGroup { get => CraftingUi.SortModeButtonGroup; set => CraftingUi.SortModeButtonGroup = value; }
    private static RectTransform? _craftingControlsBackground { get => CraftingUi.ControlsBackground; set => CraftingUi.ControlsBackground = value; }
    private static RectTransformSnapshot? _craftingPanelRootSnapshot { get => CraftingUi.PanelRootSnapshot; set => CraftingUi.PanelRootSnapshot = value; }
    private static Vector2 _craftingPanelOriginalSizeDelta { get => CraftingUi.PanelOriginalSizeDelta; set => CraftingUi.PanelOriginalSizeDelta = value; }

    private static bool _craftingRedesignApplied;
    private static bool _craftingVanillaRecipeElementsHidden;
    private static bool _craftingVanillaDetailHidden;
    private static bool _craftingVanillaRecipeScrollbarsHidden;
    private static bool _craftingVanillaPanelBackgroundsHidden;
    private static bool _craftingEnglishLocalizationIndexBuilt;

    // Top visible row in both Grid and List; independent of the wheel step mode.
    private static int _craftingRecipePage { get => CraftingGrid.RecipePage; set => CraftingGrid.RecipePage = value; }
    private static int _lastCraftingSelectedVariant = -1;
    private static int _craftingRecipeVariantVersion;
    private static int _craftingFavoritesVersion;
    private static int _craftingGroupAvailabilityVersion;
    private static int _itemGroupRulesVersion;
    private static int _recipeListNotificationVersion;
    private static int _craftingGroupAvailabilityBuiltVersion = -1;
    private static int _uiLocalizationVersion;

    private static string _loadedCraftingFavoritesPlayerId = "";
    private static string _selectedCraftingGroupId = "";
    private static string _craftingSearchQuery = "";
    private static string _craftingGroupAvailabilitySignature = "";
    private static string _craftingGroupAvailabilityContextSignature = "";
    private static string _craftingSelectableGroupFilterIdsSignature = "";
    private static string _craftingPanelExtensionSignature = "";
    private static string _pendingUpgradeFavoriteItemId = "";
    private static string _pendingUpgradeFavoritePrefab = "";
    private static int _pendingUpgradeFavoriteQuality = -1;
    private static int _pendingUpgradeFavoriteVariant = -1;
    private static ItemDrop.ItemData? _pendingUpgradeFavoriteOriginal;
    private static ItemDrop.ItemData? _pendingUpgradeFavoriteRefinementResult;
    private static bool _pendingUpgradeFavoriteIsRefinement;
    private static int _visibleRecycleNReclaimTabFrame = -1;
    private static int _visibleRecycleNReclaimTabGuiId = -1;
    private static Vector2i _pendingUpgradeFavoriteGridPos = new(-1, -1);
    private static bool _visibleRecycleNReclaimTabValue;

    private static Recipe? _lastCraftingSelectedRecipe;
    private static object? _craftingGroupAvailabilityRecipeListRef;
    private static int _craftingGroupAvailabilityRecipeCount = -1;
}
