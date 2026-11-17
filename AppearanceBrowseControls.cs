using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static TMP_InputField? _appearanceSearchInput;
    private static Sprite? _hiddenAppearanceIcon;

    private static HashSet<string> GetAppearanceLookFavorites(Player player) =>
        GetClientPlayerState(GetPlayerId(player), create: true)!.AppearanceFavorites;

    private static void ToggleAppearanceLookFavorite(Player player, string prefab)
    {
        if (player == null || string.IsNullOrEmpty(prefab) || prefab == NativeLookHidden) return;
        var favorites = GetAppearanceLookFavorites(player);
        bool added = favorites.Add(prefab);
        if (!added) favorites.Remove(prefab);
        if (SaveClientState()) return;
        if (added) favorites.Remove(prefab);
        else favorites.Add(prefab);
    }

    private static bool ClearAppearanceLookFavorites(Player player)
    {
        var favorites = GetAppearanceLookFavorites(player);
        if (favorites.Count == 0) return false;
        var saved = favorites.ToArray();
        favorites.Clear();
        if (SaveClientState()) return true;
        favorites.UnionWith(saved);
        return false;
    }

    private static Sprite GetHiddenAppearanceIcon()
    {
        if (_hiddenAppearanceIcon != null) return _hiddenAppearanceIcon;
        const int size = 64;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x + .5f - size / 2f, dy = y + .5f - size / 2f;
            float lid = 14f * (1f - dx * dx / (25f * 25f));
            float eye = Mathf.Abs(dx) <= 25f ? Mathf.Clamp01(2.2f - Mathf.Abs(Mathf.Abs(dy) - lid)) : 0f;
            float pupil = Mathf.Clamp01(6f - Mathf.Sqrt(dx * dx + dy * dy));
            float diagonal = Mathf.Abs(dx + dy) * .7071f;
            float slash = Mathf.Abs(dx - dy) < 43f ? Mathf.Clamp01(2.2f - diagonal) : 0f;
            float ink = Mathf.Max(slash, Mathf.Max(eye, pupil) * Mathf.Clamp01(diagonal - 3f));
            pixels[y * size + x] = new Color(1f, .87f, .62f, ink);
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "InventorySlots_HiddenAppearance", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        _hiddenAppearanceIcon = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(.5f, .5f));
        return _hiddenAppearanceIcon;
    }

    private sealed class AppearanceBrowseControls
    {
        private static readonly (AppearanceBrowseFilter Filter, string Group)[] Groups =
        {
            (AppearanceBrowseFilter.Favorites, "favorite"),
            (AppearanceBrowseFilter.Melee, "melee"),
            (AppearanceBrowseFilter.Ranged, "ranged"),
            (AppearanceBrowseFilter.Magic, "magic"),
            (AppearanceBrowseFilter.Gear, "armor")
        };

        private readonly InventoryGui _gui;
        private readonly RectTransform _rail;
        private readonly TMP_InputField _search;
        private readonly RectTransform _searchRect, _sortRect;
        private readonly TMP_Text _sortLabel;
        private readonly Action _queryOrSortChanged;
        private readonly CraftingRecipeGroupButton[] _buttons = new CraftingRecipeGroupButton[Groups.Length];
        private readonly CraftingRecipeGroupFilter[] _groups = new CraftingRecipeGroupFilter[Groups.Length];
        private AppearanceBrowseFilter _selected;
        private int _language = -1;
        private string _clearShortcut = "";
        private AppearanceBrowseFilter _equippedGroups;
        private bool _focused;
        private CraftingRecipeSortMode _sort;
        internal string Query { get; private set; } = "";

        internal AppearanceBrowseControls(InventoryGui gui, RectTransform parent, Action<AppearanceBrowseFilter> choose, Action queryOrSortChanged)
        {
            _gui = gui;
            _queryOrSortChanged = queryOrSortChanged;
            _search = CreatePanelSearchInput(parent, "Appearance search", UpdateQuery);
            _appearanceSearchInput = _search;
            _searchRect = (RectTransform)_search.transform;
            var sort = NewPovCharacterButton(gui, parent, "Appearance sort", ToggleSort);
            _sortRect = (RectTransform)sort.transform;
            _sortLabel = sort.GetComponentInChildren<TMP_Text>(true);
            _rail = NewPovCharacterRect("Appearance filters", parent);
            for (int i = 0; i < Groups.Length; i++)
            {
                var (filter, group) = Groups[i];
                _groups[i] = CraftingRecipeGroupFilters.First(entry => entry.Id == group);
                _buttons[i] = CreateCraftingGroupButton(_rail, i);
                _buttons[i].Go.name = "Appearance filter " + group;
                // The unselected background is transparent, but its whole square owns pointer input.
                _buttons[i].Background!.canvasRenderer.cullTransparentMesh = false;
                _buttons[i].Input.m_onLeftClick += _ => choose(filter);
            }
        }

        internal void Layout(Vector2 gridPosition, float stride, float gap, float headerY, float height)
        {
            SetTopLeftRectLayout(_rail, gridPosition + CraftingGroupRailFixedOffset,
                new Vector2(CraftingGroupIconBlockFixedSize, Groups.Length * CraftingGroupIconBlockFixedSize));
            SetTopLeftRectLayout(_sortRect, new Vector2(gridPosition.x + stride * 5f, headerY), new Vector2(stride - gap, height));
            SetTopLeftRectLayout(_searchRect, new Vector2(gridPosition.x + stride * 6f, headerY), new Vector2(stride * 2f - gap, height));
        }

        private void UpdateQuery(string text)
        {
            string query = text.Trim();
            if (query == Query) return;
            Query = query;
            _queryOrSortChanged();
        }

        internal void ResetSearch()
        {
            _search.DeactivateInputField();
            _search.SetTextWithoutNotify("");
            Query = "";
        }

        private void ToggleSort()
        {
            ToggleCraftingRecipeSortMode();
            _queryOrSortChanged();
        }

        internal bool HandleFavoriteClear(Player player) =>
            IsCraftingClearFavoritesHotkeyDown() && !ShouldBlockGlobalHotkeys(player) && _buttons[0].Go.activeInHierarchy &&
            RectContainsScreenPoint(_buttons[0].Rect, GetUiMousePosition()) && ClearAppearanceLookFavorites(player);

        internal void Refresh(AppearanceBrowseFilter selected, AppearanceBrowseFilter equippedGroups)
        {
            var mode = GetCraftingRecipeSortMode();
            string clearShortcut = GetCraftingClearFavoritesKeyDisplayText();
            if (_language != _uiLocalizationVersion || _focused != _search.isFocused)
            {
                _focused = _search.isFocused;
                ConfigurePanelSearchInputStyle(_gui, _searchRect, _search);
                ((TMP_Text)_search.placeholder).text = GetCraftingSearchPlaceholderText();
            }
            if (_selected == selected && _language == _uiLocalizationVersion && _equippedGroups == equippedGroups &&
                _sort == mode && _clearShortcut == clearShortcut) return;
            _selected = selected;
            _sort = mode;
            _equippedGroups = equippedGroups;
            _language = _uiLocalizationVersion;
            _clearShortcut = clearShortcut;
            _sortLabel.text = GetCraftingSortModeButtonLabel(mode);
            ConfigureSimpleTooltip(_sortRect.gameObject, GetCraftingSortModeButtonTopic(mode), GetCraftingSortModeButtonText(mode), enabled: true);
            int position = 0;
            for (int i = 0; i < Groups.Length; i++)
            {
                var button = _buttons[i];
                var group = _groups[i];
                if (Groups[i].Filter != AppearanceBrowseFilter.Favorites && (equippedGroups & Groups[i].Filter) == 0)
                {
                    button.Go.SetActive(false);
                    continue;
                }
                SetGroupButtonAppearance(button, group, position++, CraftingGroupIconBlockFixedSize, CraftingGroupIconBlockFixedSize,
                    selected == Groups[i].Filter, true, GetCraftingGroupIcon(_gui, group));
                string hint = Groups[i].Filter == AppearanceBrowseFilter.Favorites ? GetCraftingClearFavoritesTooltipText() : "";
                ConfigureSimpleTooltip(button.Go, GetCraftingGroupTooltip(group), hint, enabled: true);
            }
        }
    }
}
