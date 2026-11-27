using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const float EncyclopediaLeftHeaderFraction = 5f / 8f;
    private const float EncyclopediaSearchTop = 34f;
    private static readonly Color CodexSelectedItemBackgroundColor = new Color32(0xFF, 0x94, 0x29, 0x70);

    private sealed partial class EncyclopediaPage
    {
        private int Columns = CraftingRecipeGridMaxDimension;
        private int Capacity => Columns * Columns;
        private RectTransform? _zoomHint;
        private string? _zoomModifier;
        private int _zoomHintLanguage = -1;
        private readonly PovCharacterView _view;
        private readonly RectTransform _root, _grid, _nameLayer, _rail, _detailArea, _scrollRect;
        private readonly TMP_InputField _search;
        private readonly TMP_Text _empty, _sortLabel;
        private readonly Button _back, _forward, _sortButton;
        private readonly Scrollbar _scroll;
        private readonly EncyclopediaDetail _detail;
        private readonly EncyclopediaThumbnails _thumbnails;
        private readonly EncyclopediaCatalog _catalog;
        private IReadOnlyDictionary<string, EncyclopediaItem>? _rowsFromCatalog;
        private readonly CraftingRecipeGroupButton[] _buttons = new CraftingRecipeGroupButton[CraftingRecipeGroupFilters.Count];
        private static readonly Dictionary<string, int> GroupBits = CraftingRecipeGroupFilters
            .Select((group, index) => (group.Id, Bit: 1 << index)).ToDictionary(entry => entry.Id, entry => entry.Bit);
        private readonly List<(Button Button, Image Icon, TMP_Text Name)> _cells = new();
        private readonly SortBoundaryLines _dividers = new(), _outlines = new(favoriteOutlines: true);
        private int _topRow, _labelsLanguage = -1;
        private float _stride, _railCell;
        private (Vector2 Panel, Vector2 Origin, int Columns)? _layout;
        private bool _searchStyledFocused;
        private string _selectedGroup = "", _query = "";
        private string? _current, _selected;
        private CraftingRecipeSortMode _detailSort;
        private CodexListSort _listSort;
        private bool CanChooseListSort => !_kind.HasValue || _kind == EncyclopediaKind.Item;
        private bool ListByMod => !CanChooseListSort || _listSort == CodexListSort.Mod;
        private GameObject SortFocusTarget
        {
            get
            {
                if (_sortButton.IsInteractable()) return _sortButton.gameObject;
                foreach (var button in _buttons)
                    if (button.Go.activeInHierarchy) return button.Go;
                return _sourcePicker.ToggleTarget;
            }
        }
        private string _railState = "";
        private int LastRow => CraftingViewCore.PageCount(_results.Count, Capacity, Columns) - 1;
        private bool CanInteract => _view.Active && _view.Tab == EncyclopediaTab && !_view.Closing &&
            InventoryGui.IsVisible() && !IsInventoryPanelClosing(_view.Gui) && PovCharacterDragItem(_view.Gui) == null &&
            PovCharacterDragGo(_view.Gui) == null && !UnifiedPopup.IsVisible() && !IsItemRuleInputBlocked();
        internal bool SearchFocused => _search.isActiveAndEnabled && _search.isFocused;
        internal bool IsDetail => _current != null;

        internal EncyclopediaPage(PovCharacterView view)
        {
            CodexSourceCache.Start();
            _view = view;
            _catalog = view.LookupCatalog ??= new EncyclopediaCatalog();
            _root = view.Pages[EncyclopediaTab];
            _thumbnails = _root.gameObject.AddComponent<EncyclopediaThumbnails>();
            var state = GetClientPlayerState(GetPlayerId(view.Player), false);
            _detailSort = state?.EncyclopediaSort ?? GetCraftingRecipeSortMode();
            _listSort = state?.EncyclopediaListSort ?? (_detailSort == CraftingRecipeSortMode.TierThenGroup ? CodexListSort.Tier : CodexListSort.Group);
            _search = CreatePanelSearchInput(_root, "Encyclopedia search", SearchChanged);
            _sortButton = NewPovCharacterButton(view.Gui, _root, "Encyclopedia sort", ToggleSort);
            _sortLabel = _sortButton.GetComponentInChildren<TMP_Text>(true);
            _rail = NewPovCharacterRect("Encyclopedia categories", _root);
            for (int i = 0; i < _buttons.Length; i++)
            {
                string group = CraftingRecipeGroupFilters[i].Id;
                var button = _buttons[i] = CreateCraftingGroupButton(_rail, i);
                button.Go.name = "Encyclopedia filter " + group;
                button.Background!.canvasRenderer.cullTransparentMesh = false;
                var select = button.Go.AddComponent<Button>();
                select.targetGraphic = button.Background;
                select.onClick.AddListener(() => SelectGroup(group));
            }
            _grid = NewPovCharacterRect("Encyclopedia grid", _root);
            _nameLayer = CreateCellNameLayer(_grid);
            _empty = NewPovCharacterText(_grid, "Empty results", 16f);
            _empty.alignment = TextAlignmentOptions.Center;
            _scrollRect = CreateCraftingRecipeScrollbar(view.Gui, _root, "Encyclopedia scrollbar");
            _scroll = _scrollRect.GetComponent<Scrollbar>();
            _scroll.onValueChanged.AddListener(value =>
            {
                if (CanInteract && _current == null) SetTopRow(Mathf.RoundToInt((1f - value) * LastRow));
            });
            _detailArea = NewPovCharacterRect("Encyclopedia details", _root);
            _detail = new EncyclopediaDetail(view.Gui, _detailArea, OpenItem, () => CanInteract,
                (a, b) => CompareRows(_rows[a], _rows[b], _detailSort),
                (a, b, dividers) => SortBoundaryGeometry.Different(_rows[a].Order, _rows[b].Order, _detailSort, dividers),
                GetOutputGroups, () => RefreshControls());
            _back = NewPovCharacterButton(view.Gui, _root, "Back", () => MoveHistory(-1));
            _forward = NewPovCharacterButton(view.Gui, _root, "Forward", () => MoveHistory(1));
            _back.GetComponentInChildren<TMP_Text>(true).text = "←";
            _forward.GetComponentInChildren<TMP_Text>(true).text = "→";
            _chrome = new BrowserChrome(this);
            _sourcePicker = new SourcePicker(this);
        }

        internal void Blur()
        {
            _sourcePicker.Close();
            if (SearchFocused) _search.DeactivateInputField();
            _returningToRows = true;
            if (_knownOnly || HasPlugin(VeiledRecipesGuid)) _visibilityChecked = false;
            _detail.FoldUpgradesForReturn();
        }

        internal void Layout()
        {
            Vector2 panel = _view.Root.rect.size;
            Vector2 origin = CraftingRecipeGridFixedOffset - _root.anchoredPosition;
            int columns = GetClientInventoryState().CodexGridColumns;
            var layout = (panel, origin, columns);
            if (_layout is { } previous && previous.Equals(layout)) return;
            const float gap = CraftingRecipeGridCellSpace - CraftingRecipeGridCellSize;
            float side = Mathf.Max(1f, Mathf.Min(GetCraftingRecipeIconAreaSize(),
                Mathf.Min(panel.x - CraftingRecipeGridFixedOffset.x + gap,
                    panel.y + CraftingRecipeGridFixedOffset.y - CraftingRecipeGridCellSize + CraftingBottomControlsFixedOffset.y)));
            int first = _topRow * Columns;
            Columns = columns;
            _topRow = first / Columns;
            if (_results.Count > 0 || !WaitingForSources) _topRow = Mathf.Clamp(_topRow, 0, LastRow);
            _stride = side / Columns;
            float chromeUnit = side / CraftingRecipeGridMaxDimension;
            Vector2 header = origin + Vector2.up * EncyclopediaSearchTop;
            Place(_sortButton.transform, header, 5, 1, 30f);
            Place(_search.transform, header, 6, 2, 30f);
            SetTopLeftRectLayout(_grid, origin, Vector2.one * side);
            SetTopLeftRectLayout(_detailArea, origin, Vector2.one * side);
            SetTopLeftRectLayout(_empty.rectTransform, Vector2.zero, new Vector2(side, 52f));
            LayoutGroupRail(origin, panel.y + CraftingRecipeGridFixedOffset.y);
            SetTopLeftRectLayout(_scrollRect, new Vector2(panel.x - _root.anchoredPosition.x, origin.y) + CraftingRecipeScrollbarFixedOffset,
                new Vector2(16f, Mathf.Max(1f, side - 6f)));
            _detail.SetGridLayout(Columns, _scrollRect.anchoredPosition - origin, side);
            _chrome.Layout(origin, side, gap);
            UpdateZoomHint();
            _sourcePicker.Layout();
            for (int i = 0; i < _cells.Count; i++) PositionCell(i);
            _railState = "";
            if (_current == null) DrawGrid();
            _layout = layout;

            void Place(Transform target, Vector2 anchor, float column, float span, float height) =>
                SetTopLeftRectLayout((RectTransform)target, anchor + Vector2.right * (chromeUnit * column),
                    new Vector2(Mathf.Max(1f, chromeUnit * span - gap), height));
        }

        private void LayoutGroupRail(Vector2 origin, float availableHeight)
        {
            float halfBlock = CraftingGroupIconBlockFixedSize * .5f;
            float firstCenter = Mathf.Min(halfBlock - CraftingGroupRailFixedOffset.y, Mathf.Max(0f, availableHeight) * .5f);
            // Below the first center the rail needs eight full buttons and half of the first.
            _railCell = Mathf.Clamp((availableHeight - firstCenter) / (_buttons.Length - .5f), 1f, CraftingGroupIconBlockFixedSize);
            var topLeft = new Vector2(CraftingGroupRailFixedOffset.x + halfBlock - _railCell * .5f,
                -firstCenter + _railCell * .5f);
            SetTopLeftRectLayout(_rail, origin + topLeft, new Vector2(_railCell, _buttons.Length * _railCell));
        }

        private void UpdateZoomHint()
        {
            string modifier = GetGridZoomHintModifier(IsDetail ? _detail.HasCells : _results.Count > 0);
            if (_zoomModifier != modifier || _zoomHintLanguage != _uiLocalizationVersion)
            {
                _zoomModifier = modifier;
                _zoomHintLanguage = _uiLocalizationVersion;
                UpdateGridZoomHint(ref _zoomHint, _root, modifier);
            }
            if (_zoomHint != null && _zoomHint.gameObject.activeSelf)
                PositionGridZoomHint(_zoomHint, _view.Root, _scrollRect.anchoredPosition.x, _root.anchoredPosition.y);
        }

        private void AddCell(int index)
        {
            var go = CreateCleanCraftingRecipeCell(_grid);
            go.name = "Encyclopedia item " + index;
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            button.onClick.AddListener(() => PickCell(index));
            var icon = go.transform.Find("icon").GetComponent<Image>();
            icon.preserveAspect = true;
            SetStretchRectLayout(icon.rectTransform, new Vector2(3f, 15f), new Vector2(-3f, -3f));
            var name = AttachCellNameToLayer((RectTransform)go.transform, _nameLayer);
            go.transform.Find("quality").gameObject.SetActive(false);
            _cells.Add((button, icon, name));
            PositionCell(index);
        }

        private void PositionCell(int i) => PositionNamedGridCell((RectTransform)_cells[i].Button.transform,
            _cells[i].Name.rectTransform, i, Columns, _stride, Mathf.Max(1f, _stride - 8f));

        internal void HandleInput()
        {
            // Refresh the open page this update before using cells from the previous policy.
            if (_knownOnly != EncyclopediaKnownOnly)
            {
                _view.RefreshAt = 0f;
                return;
            }
            ContinueSourceSearch();
            bool searchFocused = SearchFocused;
            if (!CanInteract || IsGameUiInputBlocked(_view.Player, allowCodexSearch: searchFocused || _sourcePicker.IsOpen)) return;
            if (!searchFocused && IsCraftingSearchFocused()) return;
            if (_sourcePicker.IsOpen && ReservesPickerCancel())
            {
                _pickerCancelFrame = Time.frameCount;
                _sourcePicker.Close();
                return;
            }
            if (_sourcePicker.HandleInput()) return;
            if (!searchFocused && _codexGoBackKey.Value.IsKeyDown()) { MoveHistory(-1); return; }
            if (!searchFocused && _codexGoForwardKey.Value.IsKeyDown()) { MoveHistory(1); return; }
            Vector2 mouse = GetUiMousePosition();
            var focus = EventSystem.current?.currentSelectedGameObject;
            if (!searchFocused && _buttons[0].Go.activeInHierarchy && IsCraftingClearFavoritesHotkeyDown() &&
                (RectContainsScreenPoint(_buttons[0].Rect, mouse) || IsGamepadActiveSafe() && focus == _buttons[0].Go)) ClearFavorites();
            if (IsDetail && _detail.HandleHeaderScroll(mouse, focus, allowGamepad: !searchFocused)) return;
            if (IsDetail ? !_detail.HasCells : _results.Count == 0) return;
            bool hovered = IsDetail ? _detail.HitGrid(mouse) : RectContainsScreenPoint(_grid, mouse) ||
                _scrollRect.gameObject.activeInHierarchy && RectContainsScreenPoint(_scrollRect, mouse);
            if (!hovered)
            {
                if (searchFocused || Mathf.Abs(Input.mouseScrollDelta.y) >= .01f || !IsGamepadActiveSafe() || focus == null ||
                    !focus.transform.IsChildOf(_root)) return;
            }
            float delta = GetUiScrollDelta(UiScrollInputMode.Discrete, allowGamepad: !searchFocused);
            if (Mathf.Abs(delta) < .01f) return;
            ConsumeMouseUiScrollForCurrentFrame();
            int direction = delta > 0f ? -1 : 1;
            if (IsCraftingRecipeGridZoomModifierHeld())
            {
                int next = Mathf.Clamp(Columns + direction, CraftingRecipeGridMinDimension, CraftingRecipeGridMaxDimension);
                if (next != Columns)
                {
                    int activeCell = !IsDetail && focus != null && IsGamepadActiveSafe()
                        ? _cells.FindIndex(cell => cell.Button.gameObject == focus) : -1;
                    int selected = _topRow * Columns + activeCell;
                    GetClientInventoryState().CodexGridColumns = next;
                    SaveClientState();
                    Layout();
                    if (activeCell >= 0 && selected < _results.Count)
                    {
                        SetTopRow(CraftingViewCore.RevealSelection(_topRow, selected, _results.Count, Capacity, Columns));
                        EventSystem.current?.SetSelectedGameObject(_cells[selected - _topRow * Columns].Button.gameObject);
                    }
                }
            }
            else if (IsDetail) _detail.Scroll(direction);
            else SetTopRow(CraftingViewCore.Scroll(_topRow, direction, _itemBrowserGridScrollMode.Value, _results.Count, Capacity, Columns));
        }

        private void SetTopRow(int row)
        {
            row = Mathf.Clamp(row, 0, LastRow);
            if (row == _topRow) return;
            _topRow = row;
            DrawGrid();
        }

        private void PickCell(int cell)
        {
            int index = _topRow * Columns + cell;
            if (!CanInteract || _current != null || index >= _results.Count) return;
            var item = _results[index].Item;
            if (!Visible(item)) return;
            if (IsFavoriteModifierHeld()) ToggleFavorite(item.Id);
            else OpenItem(item.Id);
        }

        private void DrawGrid()
        {
            if (_stride <= 0 || _current != null) return;
            int start = Mathf.Clamp(_topRow, 0, LastRow) * Columns;
            int count = Math.Min(Capacity, _results.Count - start);
            bool knownOnly = EncyclopediaKnownOnly;
            if (knownOnly || HasPlugin(VeiledRecipesGuid))
            {
                // A scrolled-in/past history result may have been revoked while it
                // was off-screen. Requery before exposing its name or prefab ID.
                for (int i = start; i < start + count; i++)
                {
                    if (Visible(_results[i].Item, knownOnly)) continue;
                    foreach (var row in _rows.Values)
                        row.Known = Visible(row.Item, knownOnly);
                    BuildResults();
                    start = Mathf.Clamp(_topRow, 0, LastRow) * Columns;
                    count = Math.Min(Capacity, _results.Count - start);
                    break;
                }
            }
            while (_cells.Count < count) AddCell(_cells.Count);
            var dividers = _showCodexSortDividers.Value;
            ulong favorites = 0, boundaries = 0;
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                SetNamedGridCellVisible(cell.Button.gameObject, cell.Name.gameObject, i < count);
                if (i >= count)
                {
                    BindEncyclopediaIcon(cell.Icon, null);
                    BindEncyclopediaTooltip(cell.Button.gameObject, null);
                    continue;
                }
                var row = _results[start + i];
                BindEncyclopediaIcon(cell.Icon, row.Item);
                cell.Name.text = row.Order.LocalizedName;
                BindEncyclopediaTooltip(cell.Button.gameObject, row.Item, extra: ListByMod
                    ? (row.DisplayedOwner is { } owner ? GetSourceLabel(owner) : EncyclopediaText("searching_sources")) : "");
                cell.Button.image.color = row.Item.Id == _selected ? CodexSelectedItemBackgroundColor : CraftingRecipeUnavailableBackgroundColor;
                if (row.Favorite) favorites |= 1UL << i;
                if (i > 0 && dividers != SortDividerMode.Off && (ListByMod
                    ? (_results[start + i - 1].DisplayedOwner ?? CodexSourceCache.Unknown) != (row.DisplayedOwner ?? CodexSourceCache.Unknown)
                    : SortBoundaryGeometry.Different(_results[start + i - 1].Order, row.Order, ListGroupOrTier, dividers)))
                    boundaries |= 1UL << i;
            }
            float size = Mathf.Max(1f, _stride - 8f);
            _dividers.Draw(_grid, Columns, count, size, size, _stride, boundaries, excludeFavorites: ListByMod ? 0UL : favorites);
            _outlines.Draw(_grid, Columns, count, size, size, _stride, favorites);
            _empty.text = EncyclopediaText(WaitingForSources ? "searching_sources" : "empty");
            _empty.gameObject.SetActive(_results.Count == 0);
            _scrollRect.gameObject.SetActive(LastRow > 0);
            _scroll.size = Mathf.Clamp01(Columns / (float)Math.Max(Columns, (_results.Count + Columns - 1) / Columns));
            _scroll.SetValueWithoutNotify(LastRow == 0 ? 1f : 1f - _topRow / (float)LastRow);
            _gridDividerMode = dividers;
            _gridDirty = false;
        }

        private void RefreshControls(bool restoring = false)
        {
            bool languageChanged = _labelsLanguage != _uiLocalizationVersion;
            if (languageChanged)
            {
                ConfigureSimpleTooltip(_back.gameObject, EncyclopediaText("back"), enabled: true);
                ConfigureSimpleTooltip(_forward.gameObject, EncyclopediaText("forward"), enabled: true);
            }
            if (languageChanged || _searchStyledFocused != SearchFocused)
            {
                ConfigurePanelSearchInputStyle(_view.Gui, (RectTransform)_search.transform, _search);
                ((TMP_Text)_search.placeholder).text = GetCraftingSearchPlaceholderText();
                _searchStyledFocused = SearchFocused;
            }
            _labelsLanguage = _uiLocalizationVersion;
            _sourcePicker.Refresh();
            int activeGroup = IsDetail ? _detail.OutputFilter : GroupBits.TryGetValue(_selectedGroup, out int bit) ? bit : 0;
            int available = IsDetail ? _detail.AvailableGroups : _availableSourceGroups;
            bool canChangeSort = IsDetail || CanChooseListSort;
            bool modButton = !IsDetail && ListByMod;
            bool sortHadFocus = !canChangeSort && EventSystem.current?.currentSelectedGameObject == _sortButton.gameObject;
            _sortButton.interactable = canChangeSort;
            var buttonSort = IsDetail ? _detailSort : ListGroupOrTier;
            string railState = activeGroup + "|" + available + "|" + buttonSort + "|" + modButton + "|" + canChangeSort;
            bool refreshRail = languageChanged || _railState != railState;
            if (refreshRail || restoring)
            {
                var events = EventSystem.current;
                Button? focused = null;
                if (IsGamepadActiveSafe() && events != null && events.currentSelectedGameObject is { } selected &&
                    selected.transform.IsChildOf(_rail))
                    focused = selected.GetComponent<Button>();
                _railState = railState;
                if (refreshRail)
                {
                    _sortLabel.text = modButton ? EncyclopediaText("sort_mod") : GetCraftingSortModeButtonLabel(buttonSort);
                    ConfigureSimpleTooltip(_sortButton.gameObject, modButton ? _sortLabel.text : GetCraftingSortModeButtonTopic(buttonSort),
                        modButton ? EncyclopediaText(canChangeSort ? "sort_mod_tooltip" : "sort_mod_fixed_tooltip") : GetCraftingSortModeButtonText(buttonSort), true);
                }
                int position = 0;
                for (int i = 0; i < _buttons.Length; i++)
                {
                    var group = CraftingRecipeGroupFilters[i];
                    var button = _buttons[i];
                    int groupBit = 1 << i;
                    if ((available & groupBit) == 0)
                    {
                        button.Go.SetActive(false);
                        continue;
                    }
                    int slot = position++;
                    bool isFavorite = group.Id == "favorite";
                    var icon = isFavorite ? GetFavoriteCraftingGroupIcon(_view.Gui) : group.GetIcon();
                    if (!refreshRail && button.Icon?.sprite == icon) continue;
                    SetGroupButtonAppearance(button, group, slot, _railCell, _railCell, activeGroup == groupBit, true, icon);
                    string hint = IsDetail && !isFavorite ? EncyclopediaText("filter_outputs") : "";
                    ConfigureSimpleTooltip(button.Go, GetCraftingGroupTooltip(group), hint, enabled: true, favoriteHint: isFavorite);
                }
                // Restyling temporarily deactivates the buttons; preserve controller focus on a usable control.
                if (focused != null && events != null && !events.alreadySelecting)
                    events.SetSelectedGameObject(focused.isActiveAndEnabled && focused.IsInteractable() ? focused.gameObject : SortFocusTarget);
            }
            if (sortHadFocus && IsGamepadActiveSafe() && EventSystem.current is { alreadySelecting: false } eventsNow)
                eventsNow.SetSelectedGameObject(SortFocusTarget);
            _back.interactable = _historyIndex > 0;
            _forward.interactable = _historyIndex + 1 < _history.Count;
            _chrome.Refresh(languageChanged);
        }
    }
}
