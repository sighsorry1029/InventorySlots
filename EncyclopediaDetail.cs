using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class EncyclopediaDetail
    {
        private const float CellGap = CraftingRecipeGridCellSpace - CraftingRecipeGridCellSize;
        private const float HeaderGap = 3f;
        private readonly RectTransform _root, _header, _scrollbarRect;
        private readonly RectTransform _headerTrack, _headerThumb;
        private readonly TMP_Text _empty;
        private readonly List<(CharacterPanelButton Button, Image Icon, TMP_Text Label)> _headerButtons = new();
        private readonly List<(CharacterPanelButton Button, Image Icon, EncyclopediaItem? Item)> _recentButtons = new();
        private int _recentLanguage = -1;
        private readonly Scrollbar _scrollbar;
        private readonly InventoryGui _gui;
        private readonly Action<string> _navigate;
        private readonly Func<bool> _canInteract;
        private readonly Action _refreshControls;
        private readonly List<IconCell> _widgets = new();
        private readonly SortBoundaryLines _routeDividers = new();
        private readonly SortBoundaryLines _upgradeFooters = new(new Color32(148, 201, 235, 205), 1f);
        private SortDividerMode _routeDividerMode;
        private bool _settingScrollbar;
        private Vector2 _size;
        private int _language = -1;
        private int? _foldedEndpoint;
        internal int TopRow { get; private set; }

        internal EncyclopediaDetail(InventoryGui gui, RectTransform parent, Action<string> navigate, Func<bool> canInteract,
            Comparison<EncyclopediaItem> compareItems, Func<EncyclopediaItem, EncyclopediaItem, SortDividerMode, bool> differentSortSection,
            Func<EncyclopediaItem, int> outputGroups, Action refreshControls)
        {
            _gui = gui;
            _navigate = navigate;
            _canInteract = canInteract;
            _compareItems = compareItems;
            _differentSortSection = differentSortSection;
            _outputGroups = outputGroups;
            _refreshControls = refreshControls;
            _root = NewPovCharacterRect("Prefab relations", parent);
            SetStretchRectLayout(_root, Vector2.zero, Vector2.zero);
            _header = NewPovCharacterRect("Routes and recent prefabs", parent);
            _headerTrack = NewPovCharacterRect("Route scroll track", _header);
            var track = _headerTrack.gameObject.AddComponent<Image>();
            track.color = new Color(.06f, .035f, .015f, .88f);
            track.raycastTarget = false;
            _headerThumb = NewPovCharacterRect("Thumb", _headerTrack);
            var thumb = _headerThumb.gameObject.AddComponent<Image>();
            thumb.color = new Color(1f, .67f, .24f, .94f);
            thumb.raycastTarget = false;
            _headerTrack.gameObject.SetActive(false);
            _empty = NewPovCharacterText(_root, "No results", 16f);
            _empty.alignment = TextAlignmentOptions.Center;
            _scrollbarRect = CreateCraftingRecipeScrollbar(gui, _root, "Prefab relations scrollbar");
            _scrollbar = _scrollbarRect.GetComponent<Scrollbar>();
            _scrollbar.onValueChanged.AddListener(value =>
            {
                if (!_settingScrollbar) SetTopRow(Mathf.RoundToInt((1f - value) * LastRow));
            });
            _root.gameObject.SetActive(false);
        }

        private static Image CreateIcon(Transform parent)
        {
            var icon = NewPovCharacterRect("Prefab icon", parent).gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private static bool BindRouteIcon(Image image, EncyclopediaItem? item, EncyclopediaRelation? process)
        {
            // Rebinding also releases any queued thumbnail for the previous occupant.
            BindEncyclopediaIcon(image, item);
            if (item != null) return true;
            if (process?.IsHandRecipe != true) return false;
            var hands = Player.m_localPlayer?.GetSkills()?.m_skills.Find(skill => skill.m_skill == Skills.SkillType.Unarmed)?.m_icon;
            image.sprite = hands;
            image.enabled = hands != null;
            return image.enabled;
        }

        internal void Hide()
        {
            if (_item == null && !_root.gameObject.activeSelf) return;
            _root.gameObject.SetActive(false);
            foreach (var slot in _headerButtons)
            {
                slot.Button.gameObject.SetActive(false);
                BindEncyclopediaIcon(slot.Icon, null);
                BindEncyclopediaTooltip(slot.Button.gameObject, null);
            }
            _headerTrack.gameObject.SetActive(false);
            foreach (var widget in _widgets) widget.Hide();
            _item = null;
            _foldedEndpoint = null;
            CollapseUpgrades();
            _relations.Clear();
            _visibility.Clear();
            _scratchVisibility.Clear();
            _scratchTools.Clear();
            _scratchGroups.Clear();
            _orderedGroups.Clear();
            _groupIndices.Clear();
            _collectedRoutes.Clear();
            AvailableGroups = OutputFilter = 0;
            _firstHeaderRow = 0;
            _cells.Clear();
            _routeRows.Clear();
            SelectedUse = null;
            TopRow = 0;
        }

        internal void Show(EncyclopediaItem item, bool knownOnly, bool orderChanged)
        {
            var player = Player.m_localPlayer;
            if (player == null || !EncyclopediaCatalog.CanShowItem(player, item, knownOnly))
            {
                Hide();
                return;
            }
            bool newItem = _item?.Id != item.Id;
            bool changed = orderChanged || _foldedEndpoint.HasValue || !ReferenceEquals(_item, item) || _knownOnly != knownOnly || _language != _uiLocalizationVersion;
            _item = item;
            _knownOnly = knownOnly;
            if (orderChanged) TopRow = 0;
            if (newItem)
            {
                CollapseUpgrades();
                SelectedUse = null;
                OutputFilter = 0;
                TopRow = _firstHeaderRow = 0;
            }
            if (changed || knownOnly || HasPlugin(VeiledRecipesGuid))
                changed = RefreshRelations(player, force: changed);
            if (changed)
            {
                if (!newItem && !orderChanged && _foldedEndpoint.HasValue)
                    TopRow = RowAtEndpoint(_foldedEndpoint.Value);
                _foldedEndpoint = null;
                _language = _uiLocalizationVersion;
                _root.gameObject.SetActive(true);
                Layout();
                if (newItem) RestoreControllerFocus();
            }
            else if (_size != _root.rect.size) Layout();
            else if (_routeDividerMode != _showCodexSortDividers.Value) DrawRouteDividers();
        }

        internal void RestoreView(string? useKey, int firstEndpoint, int outputFilter)
        {
            if (_item == null || Player.m_localPlayer == null) return;
            SelectRoute(Player.m_localPlayer, useKey, outputFilter);
            RevealSelectedGroup();
            DrawToolbar();
            TopRow = RowAtEndpoint(firstEndpoint);
            DrawCells();
            _refreshControls();
            RestoreControllerFocus();
        }

        internal void ToggleOutputFilter(int group)
        {
            var player = Player.m_localPlayer;
            if (_item == null || player == null || (AvailableGroups & group) == 0) return;
            SelectRoute(player, SelectedUse, OutputFilter == group ? 0 : group);
            TopRow = 0;
            DrawCells();
            _refreshControls();
            RestoreControllerFocus();
        }

        private void Layout()
        {
            _size = _root.rect.size;
            SetTopLeftRectLayout(_empty.rectTransform, new Vector2(2f, 0f), new Vector2(_size.x - 4f, 44f));
            DrawToolbar();
            DrawCells();
        }

        internal bool HandleHeaderScroll(Vector2 pointer, GameObject? focus, bool allowGamepad)
        {
            if (LastHeaderRow == 0) return false;
            bool headerFocus = allowGamepad && IsGamepadActiveSafe() && focus != null && focus.transform.IsChildOf(_header);
            if (!RectContainsScreenPoint(_header, pointer) &&
                (!headerFocus || Mathf.Abs(Input.mouseScrollDelta.y) >= .01f)) return false;
            float delta = GetUiScrollDelta(UiScrollInputMode.Discrete, allowGamepad);
            if (Mathf.Abs(delta) < .01f) return true;
            ConsumeMouseUiScrollForCurrentFrame();
            int next = CraftingViewCore.Scroll(_firstHeaderRow, delta > 0f ? 1 : -1,
                _itemBrowserGridScrollMode.Value, HeaderItemCount, HeaderSlots, HeaderColumns);
            if (next == _firstHeaderRow) return true;
            int focusSlot = headerFocus ? _headerButtons.FindIndex(slot => slot.Button.gameObject == focus) : -1;
            int shift = (next - _firstHeaderRow) * HeaderColumns;
            _firstHeaderRow = next;
            DrawToolbar();
            var events = EventSystem.current;
            if (focusSlot >= 0 && events != null && !events.alreadySelecting)
            {
                // Follow the same route in the overlapping row, or keep the focus inside the toolbar.
                int target = focusSlot - shift;
                if (target < 0 || target >= HeaderButtonCount) target = Math.Min(focusSlot, HeaderButtonCount - 1);
                for (int i = 0; i < HeaderButtonCount; i++)
                {
                    var button = _headerButtons[(target + i) % HeaderButtonCount].Button;
                    if (!button.IsInteractable()) continue;
                    events.SetSelectedGameObject(button.gameObject);
                    break;
                }
            }
            return true;
        }

        private void SelectHeader(int slot)
        {
            if (_canInteract() && _item != null && slot >= 0 && slot < HeaderButtonCount)
                RestoreView(HeaderKey(slot), 0, OutputFilter);
        }

        private void DrawToolbar()
        {
            int lastRow = LastHeaderRow;
            _headerTrack.gameObject.SetActive(lastRow > 0);
            if (lastRow > 0)
            {
                const float trackWidth = 2f;
                float trackHeight = Mathf.Max(1f, _header.rect.height - HeaderGap);
                float thumbHeight = Mathf.Min(trackHeight, Mathf.Max(6f, trackHeight * HeaderRows / (lastRow + HeaderRows)));
                float thumbTop = (trackHeight - thumbHeight) * (lastRow - _firstHeaderRow) / lastRow;
                SetTopLeftRectLayout(_headerTrack, Vector2.right * (_header.rect.width - trackWidth), new Vector2(trackWidth, trackHeight));
                SetTopLeftRectLayout(_headerThumb, Vector2.down * thumbTop, new Vector2(trackWidth, thumbHeight));
            }
            int count = HeaderButtonCount;
            while (_headerButtons.Count < count)
            {
                int slot = _headerButtons.Count;
                var button = NewPovCharacterButton(_gui, _header, "Route filter", () => SelectHeader(slot), CharacterButtonStyle.Tab);
                var icon = CreateIcon(button.transform);
                SetStretchRectLayout(icon.rectTransform, Vector2.one * 2f, -Vector2.one * 2f);
                PositionHeaderButton((RectTransform)button.transform, slot);
                _headerButtons.Add((button, icon, button.GetComponentInChildren<TMP_Text>(true)));
            }
            for (int i = 0; i < _headerButtons.Count; i++)
            {
                var (button, icon, label) = _headerButtons[i];
                bool visible = i < count;
                button.gameObject.SetActive(visible);
                if (!visible)
                {
                    BindEncyclopediaIcon(icon, null);
                    BindEncyclopediaTooltip(button.gameObject, null);
                    continue;
                }
                var group = HeaderGroup(i);
                string? key = HeaderKey(i);
                button.SetTabState(key == SelectedUse, true);
                if (group == null)
                {
                    string filter = key == AllCrafting ? "all_crafting" : "no_station";
                    BindEncyclopediaIcon(icon, null);
                    BindEncyclopediaTooltip(button.gameObject, null);
                    label.text = EncyclopediaText(filter + "_short");
                    ConfigureSimpleTooltip(button.gameObject, EncyclopediaText(filter), EncyclopediaText(filter + "_hint"), true);
                    continue;
                }
                var item = group.ProcessItem;
                string method = EncyclopediaText(group.Method.ToString().ToLowerInvariant());
                string hint = group.Method is EncyclopediaMethod.Build or EncyclopediaMethod.Trade ? method : EncyclopediaText("recipes");
                string fallback = group.Station.Length > 0 ? Localization.instance.Localize(group.Station) : method;
                label.text = BindRouteIcon(icon, item, group) ? "" : fallback;
                if (item != null && button.GetComponent<InventorySlotsSimpleTooltipHover>() is { enabled: true })
                    ConfigureSimpleTooltip(button.gameObject, "", false);
                BindEncyclopediaTooltip(button.gameObject, item, extra: hint);
                if (item == null) ConfigureSimpleTooltip(button.gameObject, fallback, hint, true);
            }
        }

        private static void PositionHeaderButton(RectTransform rect, int slot)
        {
            int column = slot % HeaderColumns, row = slot / HeaderColumns;
            rect.anchorMin = new Vector2((float)column / HeaderColumns, (float)row / HeaderRows);
            rect.anchorMax = new Vector2((column + 1f) / HeaderColumns, (row + 1f) / HeaderRows);
            rect.offsetMin = Vector2.up * HeaderGap;
            rect.offsetMax = Vector2.left * HeaderGap;
        }

        internal void DrawRecentShortcuts(List<EncyclopediaItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (i == _recentButtons.Count)
                {
                    int index = i;
                    var button = NewPovCharacterButton(_gui, _header, "Recently viewed prefab", () =>
                    {
                        if (_recentButtons[index].Item is { } item) _navigate(item.Id);
                    });
                    button.image.color *= new Color(.65f, .65f, .65f, .8f);
                    button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                    PositionHeaderButton((RectTransform)button.transform, index);
                    button.GetComponentInChildren<TMP_Text>(true).text = "";
                    var icon = CreateIcon(button.transform);
                    SetStretchRectLayout(icon.rectTransform, Vector2.one * 2f, -Vector2.one * 2f);
                    _recentButtons.Add((button, icon, null));
                }
                var link = _recentButtons[i];
                var target = items[i];
                if (link.Item != target || _recentLanguage != _uiLocalizationVersion)
                {
                    link.Button.gameObject.SetActive(true);
                    BindEncyclopediaIcon(link.Icon, target);
                    BindEncyclopediaTooltip(link.Button.gameObject, target, extra: EncyclopediaText("recent"));
                    _recentButtons[i] = (link.Button, link.Icon, target);
                }
            }
            for (int i = items.Count; i < _recentButtons.Count; i++)
            {
                var link = _recentButtons[i];
                if (link.Item == null) break;
                link.Button.gameObject.SetActive(false);
                BindEncyclopediaIcon(link.Icon, null);
                BindEncyclopediaTooltip(link.Button.gameObject, null);
                _recentButtons[i] = (link.Button, link.Icon, null);
            }
            _recentLanguage = _uiLocalizationVersion;
        }

        private void DrawCells()
        {
            TopRow = Mathf.Clamp(TopRow, 0, LastRow);
            _empty.gameObject.SetActive(_cells.Count == 0);
            if (_cells.Count == 0) _empty.text = EncyclopediaText("no_routes");
            _scrollbarRect.gameObject.SetActive(LastRow > 0);
            if (LastRow > 0)
            {
                _settingScrollbar = true;
                try
                {
                    _scrollbar.numberOfSteps = LastRow + 1;
                    _scrollbar.size = VisibleCells / (float)_cells.Count;
                    _scrollbar.SetValueWithoutNotify(1f - TopRow / (float)LastRow);
                }
                finally { _settingScrollbar = false; }
            }

            float dx = _size.x / Columns, dy = _size.y / Columns;
            var size = new Vector2(Mathf.Max(1f, dx - CellGap), Mathf.Max(1f, dy - CellGap));
            int widgetCount = 0;
            int first = TopRow * Columns, end = Math.Min(_cells.Count, first + VisibleCells);
            for (int i = first; i < end; i++)
            {
                if (_cells[i] is not { } cell) continue;
                if (widgetCount == _widgets.Count) _widgets.Add(new IconCell(_root, _navigate, ToggleUpgrades));
                var widget = _widgets[widgetCount++];
                widget.CellIndex = i;
                int row = i / Columns;
                SetTopLeftRectLayout(widget.Root, new Vector2((i % Columns) * dx, -(row - TopRow) * dy), size);
                widget.Bind(cell, _item, cell.UpgradeToggle && _expandedUpgrades.Contains(UpgradeKey(cell.Relation)));
            }
            for (int i = widgetCount; i < _widgets.Count; i++) _widgets[i].Hide();
            DrawRouteDividers();
        }

        private void DrawRouteDividers()
        {
            _routeDividerMode = _showCodexSortDividers.Value;
            float stride = _size.y / Columns;
            float height = Mathf.Max(1f, stride - CellGap);
            var (sort, upgrades) = VisibleRouteDividers(TopRow, _routeDividerMode);
            _routeDividers.Draw(_root, 1, Columns, _size.x, height, stride, sort);
            _upgradeFooters.Draw(_root, 1, Columns, _size.x, height, stride, upgrades);
        }

        internal bool HasCells => _cells.Count > 0;
        internal int HistoryEndpoint => EndpointAtRow(TopRow, collapsed: true);
        internal void FoldUpgradesForReturn()
        {
            if (CollapseUpgrades()) _foldedEndpoint = HistoryEndpoint;
        }

        internal bool HitGrid(Vector2 pointer) => RectContainsScreenPoint(_root, pointer) ||
            _scrollbarRect.gameObject.activeInHierarchy && RectContainsScreenPoint(_scrollbarRect, pointer);
        internal void Scroll(int direction) => SetTopRow(CraftingViewCore.Scroll(TopRow, direction,
            _itemBrowserGridScrollMode.Value, _cells.Count, VisibleCells, Columns));

        private void ToggleUpgrades(EncyclopediaRelation route)
        {
            var player = Player.m_localPlayer;
            if (player == null || _item == null || !_canInteract()) return;
            var key = UpgradeKey(route);
            if (!_expandedUpgrades.Add(key)) _expandedUpgrades.Remove(key);
            RefreshRelations(player, force: true);
            DrawToolbar();
            DrawCells();
            var events = EventSystem.current;
            if (!IsGamepadActiveSafe() || events == null || events.alreadySelecting) return;
            var toggle = _widgets.Find(widget => widget.ToggleRoute == route)?.ToggleObject;
            if (toggle != null) events.SetSelectedGameObject(toggle);
            else RestoreControllerFocus();
        }

        internal void SetGridLayout(int columns, Vector2 scrollbarPosition, float side)
        {
            float step = Mathf.Clamp((side * EncyclopediaLeftHeaderFraction - HeaderGap) / HeaderColumns, HeaderGap + 1f, 45f);
            float headerHeight = step * HeaderRows;
            SetTopLeftRectLayout(_header, Vector2.up * (headerHeight + HeaderGap), new Vector2(HeaderColumns * step, headerHeight));
            SetTopLeftRectLayout(_scrollbarRect, scrollbarPosition, new Vector2(14f, side));
            if (Columns == columns) return;
            int first = EndpointAtRow(TopRow);
            var events = EventSystem.current;
            var selected = events != null && IsGamepadActiveSafe() ? events.currentSelectedGameObject : null;
            var focus = selected != null ? _widgets.Find(w => w.Root.gameObject == selected || w.ToggleObject == selected ||
                w.StationObject == selected) : null;
            bool onToggle = selected != null && focus?.ToggleObject == selected;
            bool onStation = selected != null && focus?.StationObject == selected;
            var endpoint = focus != null ? _cells[focus.CellIndex] : null;
            Columns = columns;
            if (_item == null || Player.m_localPlayer == null) return;
            _knownOnly = EncyclopediaKnownOnly;
            if (!EncyclopediaCatalog.CanShowItem(Player.m_localPlayer, _item, _knownOnly)) { Hide(); return; }
            RefreshRelations(Player.m_localPlayer, force: true);
            TopRow = RowAtEndpoint(first);
            int selection = endpoint.HasValue ? _cells.FindIndex(cell => cell.HasValue && cell.Value.Equals(endpoint.Value)) : -1;
            if (selection >= 0)
                TopRow = CraftingViewCore.RevealSelection(TopRow, selection, _cells.Count, VisibleCells, Columns);
            DrawToolbar();
            DrawCells();
            var next = selection >= 0 ? _widgets.Find(w => w.Root.gameObject.activeInHierarchy && w.CellIndex == selection) : null;
            var target = onToggle ? next?.ToggleObject : onStation ? next?.StationObject : next?.DefaultFocus;
            if (target != null && events != null && !events.alreadySelecting) events.SetSelectedGameObject(target);
            else RestoreControllerFocus();
        }

        private void SetTopRow(int row)
        {
            row = Mathf.Clamp(row, 0, LastRow);
            if (TopRow == row) return;
            TopRow = row;
            DrawCells();
            RestoreControllerFocus();
        }

        private void RestoreControllerFocus()
        {
            var events = EventSystem.current;
            if (!IsGamepadActiveSafe() || events == null || events.alreadySelecting || !_root.gameObject.activeInHierarchy) return;
            var selected = events.currentSelectedGameObject;
            if (selected != null && selected.activeInHierarchy && selected.GetComponent<Selectable>() is { } control && control.IsInteractable()) return;
            foreach (var widget in _widgets)
                if (widget.DefaultFocus is { } target) { events.SetSelectedGameObject(target); return; }
            foreach (var slot in _headerButtons)
                if (slot.Button.isActiveAndEnabled && slot.Button.IsInteractable())
                {
                    events.SetSelectedGameObject(slot.Button.gameObject);
                    return;
                }
        }

        private sealed class IconCell
        {
            internal readonly RectTransform Root;
            internal int CellIndex;
            private readonly Image _background, _icon;
            private readonly TMP_Text _caption, _badge;
            private readonly Button _button;
            private readonly Action<string> _navigate;
            private readonly Action<EncyclopediaRelation> _toggleUpgrades;
            private Button? _stationButton;
            private Image? _stationIcon;
            private EncyclopediaItem? _station;
            private RectTransform? _toggle;
            private TMP_Text? _chevron;
            internal EncyclopediaRelation? ToggleRoute { get; private set; }
            internal GameObject? ToggleObject => ToggleRoute != null ? _toggle?.gameObject : null;
            internal GameObject? StationObject => _station != null && _stationButton!.interactable ? _stationButton.gameObject : null;
            internal GameObject? DefaultFocus => _destination != null ? Root.gameObject : StationObject ?? ToggleObject;
            private EncyclopediaItem? _destination;
            private bool _hasMethodTooltip;

            internal IconCell(RectTransform parent, Action<string> navigate, Action<EncyclopediaRelation> toggleUpgrades)
            {
                _navigate = navigate;
                _toggleUpgrades = toggleUpgrades;
                Root = NewPovCharacterRect("Relation cell", parent);
                _background = Root.gameObject.AddComponent<Image>();
                _background.sprite = GetSolidUiSprite();
                _button = Root.gameObject.AddComponent<Button>();
                _button.targetGraphic = _background;
                _button.onClick.AddListener(() => { if (_destination != null) navigate(_destination.Id); });
                _icon = CreateIcon(Root);
                SetStretchRectLayout(_icon.rectTransform, new Vector2(3f, 13f), new Vector2(-3f, -2f));
                _caption = NewPovCharacterText(Root, "Quantity or method", 14f);
                _caption.alignment = TextAlignmentOptions.Bottom;
                _caption.enableAutoSizing = true;
                _caption.fontSizeMin = 8f;
                _caption.fontSizeMax = 14f;
                _caption.textWrappingMode = TextWrappingModes.NoWrap;
                _caption.overflowMode = TextOverflowModes.Truncate;
                _caption.color = Color.white;
                SetStretchRectLayout(_caption.rectTransform, new Vector2(2f, 0f), new Vector2(-2f, -2f));
                _badge = NewPovCharacterText(Root, "Direction or quality", 14f);
                _badge.alignment = TextAlignmentOptions.TopLeft;
                _badge.color = new Color(1f, .78f, .38f);
                SetStretchRectLayout(_badge.rectTransform, new Vector2(2f, 0f), new Vector2(-2f, -1f));
            }

            internal void Hide()
            {
                if (!Root.gameObject.activeSelf) return;
                Root.gameObject.SetActive(false);
                _destination = null;
                ToggleRoute = null;
                BindStation(null, null);
                BindEncyclopediaIcon(_icon, null);
                BindEncyclopediaTooltip(Root.gameObject, null);
            }

            private void BindStation(EncyclopediaItem? station, EncyclopediaItem? current)
            {
                _station = station;
                if (_stationButton == null && station != null)
                {
                    var rect = NewPovCharacterRect("Required build station", Root);
                    rect.anchorMin = new Vector2(.5f, 0f);
                    rect.anchorMax = new Vector2(1f, .5f);
                    rect.offsetMin = new Vector2(0f, 1f);
                    rect.offsetMax = new Vector2(-1f, 0f);
                    var backing = rect.gameObject.AddComponent<Image>();
                    backing.color = new Color(.12f, .09f, .07f, .8f);
                    _stationButton = rect.gameObject.AddComponent<Button>();
                    _stationButton.targetGraphic = backing;
                    _stationButton.onClick.AddListener(() => { if (_station != null) _navigate(_station.Id); });
                    _stationIcon = CreateIcon(rect);
                    SetStretchRectLayout(_stationIcon.rectTransform, Vector2.one, -Vector2.one);
                }
                if (_stationButton == null) return;
                _stationButton.gameObject.SetActive(station != null);
                _stationButton.interactable = station != null && station.Id != current?.Id;
                BindEncyclopediaIcon(_stationIcon!, station);
                BindEncyclopediaTooltip(_stationButton.gameObject, station);
            }

            private void BindToggle(EncyclopediaRelation? route, bool expanded)
            {
                ToggleRoute = route;
                if (_toggle == null && route != null)
                {
                    _toggle = NewPovCharacterRect("Toggle upgrades", Root);
                    _toggle.anchorMin = _toggle.anchorMax = _toggle.pivot = new Vector2(1f, 0f);
                    _toggle.sizeDelta = new Vector2(18f, 18f);
                    _toggle.anchoredPosition = Vector2.zero;
                    var background = _toggle.gameObject.AddComponent<Image>();
                    background.sprite = GetSolidUiSprite();
                    var button = _toggle.gameObject.AddComponent<Button>();
                    button.targetGraphic = background;
                    var colors = button.colors;
                    colors.normalColor = new Color(.19f, .14f, .08f, .92f);
                    colors.selectedColor = colors.highlightedColor = new Color(.54f, .34f, .13f);
                    colors.pressedColor = new Color(.35f, .22f, .10f);
                    button.colors = colors;
                    button.onClick.AddListener(() => { if (ToggleRoute != null) _toggleUpgrades(ToggleRoute); });
                    _chevron = NewPovCharacterText(_toggle, "Chevron", 14f);
                    _chevron.text = ">";
                    _chevron.alignment = TextAlignmentOptions.Center;
                    SetStretchRectLayout(_chevron.rectTransform, Vector2.zero, Vector2.zero);
                }
                if (_toggle == null) return;
                _toggle.gameObject.SetActive(route != null);
                if (route != null)
                    _chevron!.rectTransform.localRotation = Quaternion.Euler(0f, 0f, expanded ? 90f : -90f);
            }

            internal void Bind(RouteCell cell, EncyclopediaItem? current, bool expanded)
            {
                Root.gameObject.SetActive(true);
                var item = cell.Item;
                var relation = cell.Relation;
                bool build = cell.Process && relation.Method == EncyclopediaMethod.Build;
                BindStation(build ? relation.StationItem : null, current);
                BindToggle(cell.UpgradeToggle ? relation : null, expanded);
                bool selected = item != null && item.Id == current?.Id;
                _destination = selected ? null : item;
                // Keep the highlight at full tint when the selected prefab's button is disabled.
                var colors = _button.colors;
                colors.disabledColor = selected ? Color.white : ColorBlock.defaultColorBlock.disabledColor;
                _button.colors = colors;
                _button.interactable = _destination != null;
                _background.color = selected ? CodexSelectedItemBackgroundColor :
                    cell.Process ? new Color(.19f, .16f, .12f, .42f) : new Color(.12f, .09f, .07f, .62f);
                bool hasIcon = BindRouteIcon(_icon, item, cell.Process ? relation : null);
                bool stationLevel = cell.Process && relation.Level > 0 && relation.Method is EncyclopediaMethod.Craft or EncyclopediaMethod.Upgrade;
                SetCraftingStationBadge(Root, _icon.rectTransform, stationLevel ? relation.Level.ToString() : "", StationLevelGold);
                if (_hasMethodTooltip)
                {
                    ConfigureSimpleTooltip(Root.gameObject, "", false);
                    _hasMethodTooltip = false;
                }
                if (cell.Process)
                {
                    var method = EncyclopediaText(relation.Method.ToString().ToLowerInvariant());
                    string info = method;
                    if (relation.PlayerBuilt is bool placed)
                        info += "\n" + EncyclopediaText(placed ? "drop_player_built" : "drop_world_piece");
                    if (relation.DropRule.TooltipKey is string ruleKey)
                    {
                        var label = EncyclopediaText(ruleKey);
                        info += "\n" + (string.IsNullOrEmpty(relation.DropRule.Condition) ? label : string.Format(label, relation.DropRule.Condition));
                    }
                    if (build && relation.Station.Length > 0) info += "\n" + Localization.instance.Localize(relation.Station);
                    if (relation.Method == EncyclopediaMethod.Incinerate) info += "\n" + EncyclopediaText("incinerate_order");
                    if (!build && relation.Level > 0) info += "\n" + string.Format(EncyclopediaText("level"), relation.Level);
                    if (relation.Method == EncyclopediaMethod.Upgrade)
                        info += "\n" + string.Format(EncyclopediaText("quality"), relation.Quality - 1, relation.Quality);
                    _badge.text = "→";
                    _badge.alignment = hasIcon ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center;
                    bool handCraft = item == null && hasIcon;
                    _caption.text = stationLevel || build || handCraft ? "" : method;
                    if (relation.SeedDrop is { } seedDrop)
                    {
                        _caption.text = EncyclopediaText("bonus_harvest");
                        info += "\n" + DescribeSeedDrop(seedDrop);
                    }
                    else if (cell.Yield is { } draw)
                    {
                        string rolls = Range(draw.RollMin, draw.RollMax);
                        _caption.text = "×" + rolls;
                        if (draw.Chance < 1f) _badge.text = Percent(draw.Chance) + "\n→";
                        info += "\n" + DescribeDraw(draw) + "\n" + EncyclopediaText("drop_draw_scope");
                    }
                    else if (relation.Method == EncyclopediaMethod.Drop)
                    {
                        _caption.text = EncyclopediaText("drop_each_roll");
                        info += "\n" + _caption.text;
                    }
                    BindEncyclopediaTooltip(Root.gameObject, item, extra: info);
                    if (item == null)
                    {
                        string fallback = relation.StationItem == null && relation.Station.Length > 0
                            ? Localization.instance.Localize(relation.Station) : "";
                        bool useMethodTitle = fallback.Length == 0;
                        ConfigureSimpleTooltip(Root.gameObject, useMethodTitle ? method : fallback,
                            useMethodTitle ? info.Substring(method.Length).TrimStart() : info, true);
                        _hasMethodTooltip = true;
                    }
                    return;
                }
                _badge.alignment = TextAlignmentOptions.TopLeft;
                _caption.alignment = TextAlignmentOptions.Bottom;
                if (item == null && relation.RemainingItemCost > 0)
                {
                    BindEncyclopediaTooltip(Root.gameObject, null);
                    _badge.text = EncyclopediaText("remaining_items");
                    _caption.text = "×" + cell.Min;
                    ConfigureSimpleTooltip(Root.gameObject, _badge.text, EncyclopediaText("incinerate_order"), true);
                    _hasMethodTooltip = true;
                    return;
                }
                bool summary = cell.UpgradeToggle && relation.Method == EncyclopediaMethod.Upgrade;
                string chance = cell.OutputChance is float probability ? Percent(probability) : "";
                _badge.text = summary ? EncyclopediaText("upgrade") :
                    relation.Method == EncyclopediaMethod.Upgrade && item == relation.Output ? cell.Quality.ToString() : chance;
                _caption.text = summary || item?.Kind != EncyclopediaKind.Item && cell.Min == 1 && cell.Max == 1 && cell.Yield == null
                    ? "" : cell.Yield?.PerPlayer == true ? EncyclopediaText("drop_each_player") : "×" + Range(cell.Min, cell.Max);
                string hint = cell.UpgradeToggle ? EncyclopediaText(expanded ? "collapse_upgrades" : "expand_upgrades") :
                    cell.Yield is { } yield && chance.Length > 0 ?
                        relation.Method is EncyclopediaMethod.Spawn or EncyclopediaMethod.Grow
                            ? string.Format(EncyclopediaText("selection_chance"), chance) : DescribeYield(yield, chance) : "";
                if (cell.Yield != null && relation.SeedDrop is { } seed)
                {
                    _badge.text = seed.WildChance == seed.PlantedChance ? Percent(seed.WildChance) :
                        Percent(seed.WildChance) + "\n" + Percent(seed.PlantedChance);
                    hint = DescribeSeedDrop(seed);
                }
                BindEncyclopediaTooltip(Root.gameObject, item, cell.Quality, hint);
            }

            private static string Range(int min, int max) => min == max ? min.ToString() : min + "–" + max;

            private static string DescribeSeedDrop(EncyclopediaSeedDrop seed)
            {
                string info = string.Format(EncyclopediaText("harvest_seed_chances"),
                    Percent(seed.WildChance), Percent(seed.PlantedChance), Percent(seed.WildChanceAt100), Percent(seed.PlantedChanceAt100));
                if (seed.RequiresCuttings) info += "\n" + EncyclopediaText("harvest_requires_cuttings");
                return info;
            }

            private static string Percent(float value)
            {
                if (value > 0f && value < .0001f) return "<" + .0001f.ToString("0.##%");
                if (value < 1f && value > .9999f) return ">" + .9999f.ToString("0.##%");
                return value.ToString("0.##%");
            }

            private static string DescribeDraw(EncyclopediaYield draw)
            {
                string info = string.Format(EncyclopediaText("drop_rolls"), Range(draw.RollMin, draw.RollMax));
                if (draw.Chance < 1f) info += "\n" + string.Format(EncyclopediaText("table_chance"), Percent(draw.Chance));
                if (draw.UniqueRolls) info += "\n" + EncyclopediaText("drop_unique");
                return info;
            }

            private static string DescribeYield(EncyclopediaYield yield, string chance)
            {
                string chanceKey = yield.TotalWeight <= 0f ? "drop_chance" :
                    yield.UniqueRolls && yield.RollMax > 1 ? "drop_first_chance" : "drop_draw_chance";
                var parts = new List<string>
                {
                    string.Format(EncyclopediaText(chanceKey), chance),
                    string.Format(EncyclopediaText("drop_base_amount"), Range(yield.Min, yield.Max))
                };
                if (yield.TotalWeight > 0f)
                {
                    parts.Add(string.Format(EncyclopediaText("drop_weight"), yield.Weight, yield.TotalWeight));
                    parts.Add(DescribeDraw(yield));
                }
                if (yield.LevelMultiplier) parts.Add(EncyclopediaText("drop_level_amount"));
                if (yield.LevelChance) parts.Add(EncyclopediaText("drop_level_chance"));
                if (yield.PerPlayer) parts.Add(EncyclopediaText("drop_per_player"));
                if (yield.AmountLimit is int limit) parts.Add(string.Format(EncyclopediaText("drop_limit"), limit));
                return string.Join("\n", parts);
            }
        }
    }
}
