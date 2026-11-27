using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static string AppearanceText(string key) => Localization.instance.Localize("$inventoryslots_transmog_" + key);

    private sealed partial class AppearanceGallery
    {
        private sealed class Cell
        {
            internal Button Button = null!;
            internal Image Icon = null!;
            internal Image? HiddenPreview;
            internal TMP_Text Label = null!, Marker = null!;
            internal UITooltip Tooltip = null!;
            internal RectTransform Style = null!;
            internal TMP_Text StyleLabel = null!;
            internal (string Key, ItemData? Look, ItemData? Target, int Language, bool Known, bool Applied, bool Ambiguous, bool PreviewHidden,
                bool CanDiscoverInChest, Sprite? Icon, bool HasStyle, Color Background, string? LookName, string? TargetName) Display;
        }

        private readonly PovCharacterView _view;
        private readonly RectTransform _root, _grid, _nameLayer, _scrollbarRect;
        private RectTransform? _zoomHint;
        private string? _hintModifier;
        private int _hintLanguage = -1;
        private readonly Scrollbar _scrollbar;
        private readonly TMP_Text _applyLabel, _cancelLabel, _actionViewLabel, _emptyMessage;
        private readonly Button _apply, _cancel, _actionView, _original, _hidden, _restoreAll, _remoteOriginals;
        private readonly AppearanceComparison _comparison;
        private readonly AppearanceBrowseControls _filters;
        private readonly AppearanceBrowseCatalog _browse = new();
        private AppearanceBrowseFilter _filter;
        private bool _showingActions, _showingOriginals, _showingBatch, _choosingTarget;
        private ItemData? _pendingLook;
        private List<ItemData>? _pendingTargets;
        private AllOriginalPreview? _allOriginal;
        private readonly List<AppearancePreview> _suspendedPreviews = new();
        private readonly List<Cell> _cells = new();
        private readonly SortBoundaryLines _sortBoundaries = new();
        private readonly SortBoundaryLines _favoriteOutlines = new(favoriteOutlines: true);
        private readonly AppearanceRequirement[] _requirements = new AppearanceRequirement[CraftingVisibleRequirementSlots];
        private NativeTransmogCost _quotedCost = NativeTransmogCost.Free;
        private int _topRow, _columns, _rows;
        private (Vector2 Panel, Vector2 Origin, int Columns)? _layout;
        private bool _updatingScrollbar;
        private float _stride;
        private float CellSize => Mathf.Max(1f, _stride - 8f);
        private string? _replacementTarget;
        private string _costDetails = "";
        private int _replacementLanguage = -1;
        private int _titleLanguage = -1;
        private int ChoiceCount => _browse.Count;
        private int Capacity => _columns * _rows;
        private int FirstIndex => CraftingViewCore.PageStart(_topRow, _columns);
        private int LastRow => CraftingViewCore.PageCount(ChoiceCount, Capacity, _columns) - 1;

        internal AppearanceGallery(PovCharacterView view)
        {
            _view = view;
            _root = view.Pages[AppearanceTab];
            _actionView = NewPovCharacterButton(view.Gui, _root, "Action view", () => ToggleAppearanceActionView(view));
            _actionViewLabel = _actionView.GetComponentInChildren<TMP_Text>(true);
            _original = NewPovCharacterButton(view.Gui, _root, "Original look", () => PickSpecial(false));
            _hidden = NewPovCharacterButton(view.Gui, _root, "Hidden", () => PickSpecial(true));
            _restoreAll = NewPovCharacterButton(view.Gui, _root, "All original", BeginAllOriginal);
            _remoteOriginals = NewPovCharacterButton(view.Gui, _root, "Other players' originals", () =>
            {
                if (!CanInteract()) return;
                ShowOtherPlayersOriginalEquipment = !ShowOtherPlayersOriginalEquipment;
                Refresh();
            });
            _filters = new AppearanceBrowseControls(view.Gui, _root, SetFilter, RefreshQuery);
            _grid = NewPovCharacterRect("Appearance grid", _root);
            _nameLayer = CreateCellNameLayer(_grid);
            _emptyMessage = NewPovCharacterText(_grid, "Empty gallery", 16f);
            _emptyMessage.alignment = TextAlignmentOptions.Center;
            _scrollbarRect = CreateCraftingRecipeScrollbar(view.Gui, _root, "Appearance scrollbar");
            _scrollbar = _scrollbarRect.GetComponent<Scrollbar>();
            _scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
            _apply = NewPovCharacterButton(view.Gui, _root, "Transmog", Apply, CharacterButtonStyle.Action);
            _cancel = NewPovCharacterButton(view.Gui, _root, "Cancel", Cancel);
            _applyLabel = _apply.GetComponentInChildren<TMP_Text>(true);
            _cancelLabel = _cancel.GetComponentInChildren<TMP_Text>(true);
            _comparison = new AppearanceComparison(_root, PickTarget);
            for (int i = 0; i < _requirements.Length; i++)
                _requirements[i] = new AppearanceRequirement(view.Gui, _root, i);
        }

        private void ClearSelection() => ClearNativeAppearancePreview(_view.Target);

        private void BeginAllOriginal()
        {
            if (!CanInteract() || _allOriginal != null) return;
            CancelMaterialPayment();
            _pendingLook = null;
            _allOriginal = AllOriginalPreview.Start(_view);
            Refresh();
        }

        private void CancelAllOriginal()
        {
            _allOriginal?.Cancel(_view);
            _allOriginal = null;
        }

        private bool CanCancelPreview()
        {
            if (_pendingLook != null || _allOriginal != null) return true;
            foreach (var preview in _nativeAppearancePreviews)
                if (_browse.ChangesDisplayedLook(preview.Target, preview.Key) ||
                    SupportsNativeAppearanceStyles(preview.Target) &&
                    GetNativeTransmogLook(_view.Player, preview.Target) == preview.Key &&
                    !IsNativeTransmogSelectionApplied(_view.Player, preview.Target, preview.Key, preview.Variant)) return true;
            return false;
        }

        private void Cancel()
        {
            if (!CanInteract()) return;
            ClearPreviews();
            Refresh();
        }

        private void ClearPreviews()
        {
            CloseStyleDialog();
            CancelMaterialPayment();
            _styles.Clear();
            // Discard the saved drafts from before All Original along with the live previews.
            _allOriginal = null;
            _pendingLook = null;
            _pendingTargets = null;
            _suspendedPreviews.Clear();
            ClearPathOfValheimanLookPreview();
        }

        internal void Suspend()
        {
            CloseStyleDialog();
            CancelMaterialPayment();
            _filters.Blur();
            if (_nativeAppearancePreviews.Count == 0) return;
            _suspendedPreviews.AddRange(_nativeAppearancePreviews);
            ClearPathOfValheimanLookPreview();
        }

        internal void Resume()
        {
            if (_suspendedPreviews.Count == 0) return;
            RestoreNativeAppearancePreviews(_suspendedPreviews);
            _suspendedPreviews.Clear();
            if (_allOriginal != null && !_allOriginal.IsCurrent(_view)) CancelAllOriginal();
            else if (_nativeAppearancePreviews.Count > 0) RefreshAppearanceAfterPreview(_nativeAppearancePreviews[0].Visuals);
        }

        internal void ReleaseTarget()
        {
            ClearPreviews();
            _view.Target = null;
            _quotedCost = NativeTransmogCost.Free;
            _filter = AppearanceBrowseFilter.All;
            _filters.ResetSearch();
            _topRow = 0;
            _titleLanguage = -1;
        }

        private void SetFilter(AppearanceBrowseFilter filter)
        {
            if (!CanInteract()) return;
            _filter = _filter == filter ? AppearanceBrowseFilter.All : filter;
            RefreshQuery();
        }

        private void RefreshQuery()
        {
            _pendingLook = null;
            _topRow = 0;
            Refresh();
        }

        internal void Layout()
        {
            int first = FirstIndex;
            int columns = GetClientInventoryState().AppearanceGridColumns;
            Vector2 panel = _view.Root.rect.size;
            Vector2 gridPosition = CraftingRecipeGridFixedOffset - _root.anchoredPosition;
            var layout = (panel, gridPosition, columns);
            if (_layout is { } previous && previous.Equals(layout)) return;
            _columns = _rows = columns;
            float cellGap = CraftingRecipeGridCellSpace - CraftingRecipeGridCellSize;
            float availableWidth = panel.x - CraftingRecipeGridFixedOffset.x + cellGap;
            float availableHeight = panel.y + CraftingRecipeGridFixedOffset.y - CraftingRecipeGridCellSize + CraftingBottomControlsFixedOffset.y;
            float side = Mathf.Max(1f, Mathf.Min(GetCraftingRecipeIconAreaSize(), Mathf.Min(availableWidth, availableHeight)));
            _stride = side / _columns;
            _topRow = Mathf.Clamp(first / _columns, 0, LastRow);
            // Header and footer columns stay aligned to the eight-column grid at every zoom level.
            float unit = side / CraftingRecipeGridMaxDimension;
            const float headerHeight = 30f;
            float lowerY = gridPosition.y + headerHeight + 4f;
            float upperY = lowerY + headerHeight + 4f;
            void PlaceControl(Button button, float column, float span, float y)
            {
                SetTopLeftRectLayout((RectTransform)button.transform, new Vector2(gridPosition.x + unit * column, y),
                    new Vector2(Mathf.Max(1f, unit * span - cellGap), headerHeight));
            }
            PlaceControl(_actionView, 0f, 1.5f, lowerY);
            PlaceControl(_cancel, 1.5f, 1.5f, lowerY);
            PlaceControl(_remoteOriginals, 0f, 3f, upperY);
            PlaceControl(_hidden, 5f, 1f, upperY);
            PlaceControl(_original, 6f, 1f, upperY);
            PlaceControl(_restoreAll, 7f, 1f, upperY);
            SetTopLeftRectLayout(_grid, gridPosition, Vector2.one * side);
            SetTopLeftRectLayout(_emptyMessage.rectTransform, Vector2.zero, new Vector2(side, 52f));
            _filters.Layout(gridPosition, unit, cellGap, lowerY, headerHeight);
            Vector2 trackPosition = new Vector2(panel.x - _root.anchoredPosition.x, gridPosition.y) + CraftingRecipeScrollbarFixedOffset;
            SetTopLeftRectLayout(_scrollbarRect, trackPosition, new Vector2(16f, Mathf.Max(1f, side - 6f)));
            UpdateZoomHint();

            Vector2 footer = gridPosition + new Vector2(0f, -side) + CraftingBottomControlsFixedOffset;
            float actionWidth = Mathf.Max(1f, 2f * unit - cellGap);
            Vector2 actionPosition = footer + CraftingCraftButtonFixedOffset + new Vector2(0f, -(CraftingRecipeGridCellSize - 42f) * .5f);
            SetTopLeftRectLayout((RectTransform)_apply.transform, actionPosition, new Vector2(actionWidth, 42f));
            _comparison.Layout(footer.x + 2f * unit, footer.x + 4f * unit - cellGap, actionPosition.y);
            float costSize = Mathf.Clamp(unit - cellGap, 1f, CraftingRecipeGridCellSize);
            for (int i = 0; i < _requirements.Length; i++)
                SetTopLeftRectLayout(_requirements[i].Root, footer + new Vector2((4 + i) * unit, 0f), Vector2.one * costSize);
            for (int i = 0; i < _cells.Count; i++) PositionCell(i);
            RefreshGridOutlines();
            _layout = layout;
        }

        private void UpdateZoomHint()
        {
            string modifier = GetGridZoomHintModifier(ChoiceCount > 0);
            if (_hintModifier != modifier || _hintLanguage != _uiLocalizationVersion)
            {
                _hintModifier = modifier;
                _hintLanguage = _uiLocalizationVersion;
                UpdateGridZoomHint(ref _zoomHint, _root, modifier);
            }
            if (_zoomHint != null && _zoomHint.gameObject.activeSelf)
                PositionGridZoomHint(_zoomHint, _view.Root, _scrollbarRect.anchoredPosition.x, _root.anchoredPosition.y);
        }

        private void PositionCell(int index)
        {
            PositionNamedGridCell((RectTransform)_cells[index].Button.transform, _cells[index].Label.rectTransform,
                index, _columns, _stride, CellSize);
            LayoutStyleButton(_cells[index]);
        }

        private void RefreshGridOutlines()
        {
            int first = FirstIndex;
            int displayed = Math.Min(Capacity, ChoiceCount - first);
            var dividers = _showAppearanceSortDividers.Value;
            ulong starts = 0, favorites = 0;
            for (int i = 0; i < displayed; i++)
            {
                var row = _browse[first + i];
                if (row.Known && row.Favorite) favorites |= 1UL << i;
                if (dividers != SortDividerMode.Off && i > 0 && _browse.StartsSortSection(first + i, dividers)) starts |= 1UL << i;
            }
            _sortBoundaries.Draw(_grid, _columns, displayed, CellSize, CellSize, _stride, starts, excludeFavorites: favorites);
            _favoriteOutlines.Draw(_grid, _columns, displayed, CellSize, CellSize, _stride, favorites);
        }

        private Cell CreateCell(int index)
        {
            GameObject go = CreateCleanCraftingRecipeCell(_grid);
            go.name = "Look " + index;
            RectTransform rect = (RectTransform)go.transform;
            Image background = go.GetComponent<Image>();
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(() =>
            {
                try { Pick(index); }
                catch (Exception error) { FailPathOfValheimanCharacterTab(_view, AppearanceTab, error); }
            });
            Image icon = rect.Find("icon").GetComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            SetStretchRectLayout(icon.rectTransform, new Vector2(3f, 15f), new Vector2(-3f, -3f));
            TMP_Text label = AttachCellNameToLayer(rect, _nameLayer);
            TMP_Text marker = rect.Find("quality").GetComponent<TMP_Text>();
            ApplyDefaultFontAsset(marker);
            marker.fontSize = 10f;
            marker.raycastTarget = false;
            marker.alignment = TextAlignmentOptions.TopLeft;
            marker.color = new Color(.7f, .9f, 1f);
            marker.rectTransform.anchorMin = Vector2.up; marker.rectTransform.anchorMax = Vector2.one;
            marker.rectTransform.offsetMin = new Vector2(2f, -15f); marker.rectTransform.offsetMax = new Vector2(-2f, -1f);
            UITooltip tooltip = rect.GetComponent<UITooltip>();
            EnsureTooltipPrefab(tooltip);
            var cell = new Cell { Button = button, Icon = icon, Label = label, Marker = marker, Tooltip = tooltip };
            CreateStyleButton(cell, index);
            return cell;
        }

        private static void ShowHiddenPreview(Cell cell, bool visible)
        {
            if (visible && cell.HiddenPreview == null)
            {
                // The item's icon already reserves the name strip. Anchor within it so zoom keeps the text clear.
                var rect = NewPovCharacterRect("Hidden preview", cell.Icon.rectTransform);
                rect.anchorMin = new Vector2(.66f, 0f);
                rect.anchorMax = new Vector2(1f, .4f);
                rect.offsetMin = new Vector2(0f, 2f);
                rect.offsetMax = Vector2.zero;
                var badge = rect.gameObject.AddComponent<Image>();
                badge.sprite = GetHiddenAppearanceIcon();
                badge.preserveAspect = true;
                badge.raycastTarget = false;
                var shadow = rect.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(1f, -1f);
                cell.HiddenPreview = badge;
            }
            if (cell.HiddenPreview != null) cell.HiddenPreview.enabled = visible;
        }

        private bool CanInteract() => _view.Active && !_view.Closing && _view.Tab == AppearanceTab &&
            InventoryGui.IsVisible() && !IsInventoryPanelClosing(_view.Gui) && PovCharacterDragItem(_view.Gui) == null &&
            PovCharacterDragGo(_view.Gui) == null && !UnifiedPopup.IsVisible() && !IsItemRuleInputBlocked() &&
            !IsActiveUiObject(_view.Gui.m_variantDialog) &&
            NativeTransmogEnabled && CanShowPathOfValheimanCharacter(_view.Player);

        internal void HandleWheel()
        {
            UpdateStyleDialog();
            if (CanInteract() && _filters.HandleFavoriteClear(_view.Player)) Refresh();
            if (!_grid.gameObject.activeInHierarchy || ChoiceCount == 0) return;
            Vector2 pointer = GetUiMousePosition();
            bool overGrid = RectContainsScreenPoint(_grid, pointer) ||
                (_scrollbarRect.gameObject.activeInHierarchy && RectContainsScreenPoint(_scrollbarRect, pointer));
            if (!overGrid)
            {
                // A gamepad can scroll the focused gallery without moving the mouse.
                // A physical wheel outside the grid still belongs to its pointer target.
                if (Mathf.Abs(Input.mouseScrollDelta.y) >= .01f || !IsGamepadActiveSafe()) return;
                var focus = EventSystem.current?.currentSelectedGameObject;
                if (focus == null || !focus.transform.IsChildOf(_root)) return;
            }
            float delta = GetUiScrollDelta(UiScrollInputMode.Discrete);
            if (Mathf.Abs(delta) < .01f || !CanInteract()) return;
            ConsumeMouseUiScrollForCurrentFrame();
            int direction = delta > 0f ? -1 : 1;
            if (IsCraftingRecipeGridZoomModifierHeld())
            {
                int columns = Mathf.Clamp(_columns + direction, CraftingRecipeGridMinDimension, CraftingRecipeGridMaxDimension);
                if (columns != _columns)
                {
                    GetClientInventoryState().AppearanceGridColumns = columns;
                    SaveClientState();
                    Refresh();
                }
                return;
            }
            SetTopRow(CraftingViewCore.Scroll(_topRow, direction, _appearanceGridScrollMode.Value, ChoiceCount, Capacity, _columns));
        }

        private void OnScrollbarChanged(float value)
        {
            if (_updatingScrollbar || _columns == 0 || !CanInteract()) return;
            SetTopRow(Mathf.RoundToInt((1f - value) * LastRow));
        }

        private void SetTopRow(int row)
        {
            if (_topRow == row) return;
            _topRow = row;
            Refresh();
        }

        private void UpdateApplyTooltip(string? replacedTarget, string costDetails)
        {
            if (_replacementTarget == replacedTarget && _costDetails == costDetails && _replacementLanguage == _uiLocalizationVersion) return;
            _replacementTarget = replacedTarget;
            _costDetails = costDetails;
            _replacementLanguage = _uiLocalizationVersion;
            string text = "";
            if (replacedTarget != null)
            {
                var oldItem = ObjectDB.instance?.GetItemPrefab(replacedTarget)?.GetComponent<ItemDrop>()?.m_itemData;
                text = string.Format(AppearanceText("replaces_target"), oldItem != null ? GetLocalizedItemName(oldItem) : AppearanceText("unavailable_look"));
            }
            if (costDetails.Length > 0) text = text.Length > 0 ? text + "\n" + costDetails : costDetails;
            ConfigureSimpleTooltip(_apply.gameObject, "$inventoryslots_pov_apply_look", text, text.Length > 0);
        }

        internal void Refresh()
        {
            UpdateStyleDialog();
            bool canInteract = CanInteract();
            _remoteOriginals.interactable = canInteract;
            _actionView.interactable = CanEnterAppearanceActionView(_view);
            if (_columns != GetClientInventoryState().AppearanceGridColumns) Layout();
            if (_allOriginal != null && !_allOriginal.IsCurrent(_view)) CancelAllOriginal();
            bool batch = _allOriginal != null;
            if (_view.Target != null && !ValidatePathOfValheimanLookTarget(_view))
            {
                ClearSelection();
                _view.Target = null;
            }
            ItemData? target = _view.Target;
            string registeredTarget = "", registeredLook = "";
            bool registered = target != null && TryGetNativeTransmogRegistration(_view.Player,
                target, out registeredTarget, out registeredLook);
            bool matchesRegistration = registered && NativeTransmogKey(target!) == registeredTarget;
            string current = matchesRegistration ? registeredLook : NativeLookOriginal;
            var selection = batch ? null : FindNativeAppearancePreview(target);
            if (_payingPreview != null && !ReferenceEquals(selection, _payingPreview)) CancelMaterialPayment();
            if (selection != null && GetNativeTransmogRegistrationToken(_view.Player, selection.Target) != selection.Registration)
            {
                CancelChangedRegistration();
                selection = null;
            }
            _browse.Update(_view.Player, _filter, _filters.Query, GetCraftingRecipeSortMode());
            if (_pendingLook is { } pending && !TargetChoicesStillAvailable(pending)) _pendingLook = null;
            bool choosingTarget = _pendingLook != null;
            bool actionView = IsAppearanceActionView(_view);
            bool remoteOriginals = ShowOtherPlayersOriginalEquipment;
            if (_titleLanguage != _uiLocalizationVersion || _showingActions != actionView ||
                _showingOriginals != remoteOriginals || _showingBatch != batch || _choosingTarget != choosingTarget)
            {
                _showingActions = actionView;
                _showingOriginals = remoteOriginals;
                _showingBatch = batch;
                _choosingTarget = choosingTarget;
                _titleLanguage = _uiLocalizationVersion;
                _cancelLabel.text = AppearanceText("cancel_preview");
                _original.GetComponentInChildren<TMP_Text>(true).text = AppearanceText("original_button");
                _hidden.GetComponentInChildren<TMP_Text>(true).text = PovCharacterText("hidden");
                _restoreAll.GetComponentInChildren<TMP_Text>(true).text = AppearanceText("all_original");
                ConfigureSimpleTooltip(_hidden.gameObject, AppearanceText("hidden_hint"), enabled: true);
                ConfigureSimpleTooltip(_original.gameObject, AppearanceText("original_hint"), enabled: true);
                ConfigureSimpleTooltip(_cancel.gameObject, AppearanceText("cancel_preview_hint"), enabled: true);
                ConfigureSimpleTooltip(_restoreAll.gameObject, AppearanceText("all_original_hint"), enabled: true);
                _remoteOriginals.GetComponentInChildren<TMP_Text>(true).text = AppearanceText(remoteOriginals ? "remote_originals_on" : "remote_originals_off");
                _actionViewLabel.text = AppearanceText(actionView ? "action_mode" : "editing_mode");
                ConfigureSimpleTooltip(_actionView.gameObject, _actionViewLabel.text,
                    AppearanceText(actionView ? "action_mode_hint" : "editing_mode_hint"), enabled: true);
                _applyLabel.text = choosingTarget ? AppearanceText("choose_target") :
                    batch ? AppearanceText("apply_all_original") : PovCharacterText("apply_look");
            }
            _original.interactable = canInteract && !batch && _browse.CanPreviewOriginal(_view.Player, target, selection);
            _hidden.interactable = canInteract && !batch && CanPreviewHidden(target, selection?.Key ?? current);
            _restoreAll.interactable = canInteract && !batch && AllOriginalPreview.CanStart(_view);
            if (_filter != _browse.Filter) _topRow = 0;
            _filter = _browse.Filter;
            _filters.Refresh(_filter, _browse.EquippedGroups);
            int total = ChoiceCount;
            _emptyMessage.gameObject.SetActive(total == 0);
            if (total == 0)
            {
                string reason = _browse.EquippedGroups == AppearanceBrowseFilter.All ? "browse_no_equipment" :
                    _filters.Query.Length != 0 ? "browse_no_results" :
                    _filter == AppearanceBrowseFilter.Favorites ? "browse_empty_favorites" : "browse_no_results";
                _emptyMessage.text = AppearanceText(reason);
            }
            UpdateZoomHint();
            _cancel.interactable = canInteract && CanCancelPreview();
            _comparison.Refresh(selection);
            _comparison.ShowTargets(choosingTarget ? _pendingTargets : null);
            int last = CraftingViewCore.PageCount(total, Capacity, _columns) - 1;
            _topRow = Mathf.Clamp(_topRow, 0, last);
            _scrollbarRect.gameObject.SetActive(last > 0);
            if (last > 0)
            {
                _updatingScrollbar = true;
                try
                {
                    _scrollbar.numberOfSteps = last + 1;
                    _scrollbar.size = _rows / (float)(last + _rows);
                    _scrollbar.SetValueWithoutNotify(1f - _topRow / (float)last);
                }
                finally { _updatingScrollbar = false; }
            }
            RefreshCells(total);
            RefreshGridOutlines();
            RefreshCost(current, selection, registered && !matchesRegistration ? registeredTarget : null,
                canInteract && _payingPreview == null && !choosingTarget && (batch || selection != null));
        }

        private void RefreshCells(int total)
        {
            int first = FirstIndex, displayed = Math.Min(Capacity, total - first);
            while (_cells.Count < displayed)
            {
                _cells.Add(CreateCell(_cells.Count));
                PositionCell(_cells.Count - 1);
            }
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell cell = _cells[i];
                SetNamedGridCellVisible(cell.Button.gameObject, cell.Label.gameObject, i < displayed);
                if (i >= displayed) continue;
                var (key, item, known, _, target, applied) = _browse[first + i];
                bool hidden = key == NativeLookHidden;
                var targets = _browse.TargetsAt(first + i);
                bool ambiguous = !hidden && targets.Count > 1;
                bool previewed = !hidden && ReferenceEquals(item, _pendingLook);
                bool previewHidden = false;
                if (hidden) previewed = FindNativeAppearancePreview(target)?.Key == NativeLookHidden;
                else foreach (var candidate in targets)
                {
                    var draft = FindNativeAppearancePreview(candidate);
                    if (draft == null) continue;
                    if (draft.Key == NativeLookHidden)
                        previewHidden |= applied && _browse.DisplaysEquippedLook(candidate, key);
                    else if (draft.Key == key || draft.Key == NativeLookOriginal && key == NativeTransmogKey(candidate))
                        previewed = true;
                }
                int variant = hidden || !known ? 0 : GetGalleryStyle(item, target);
                if (applied && !hidden && GetNativeAppearanceStyleCount(item) > 1)
                {
                    applied = false;
                    foreach (var candidate in targets)
                        applied |= IsNativeTransmogSelectionApplied(_view.Player, candidate, key, variant);
                }
                var icon = hidden ? GetHiddenAppearanceIcon() : GetAppearanceVariantIcon(item, variant);
                bool hasStyle = known && !hidden && GetNativeAppearanceStyleCount(item) > 1;
                Color background = known && previewed ? CraftingRecipeSelectedBackgroundColor :
                    known && applied ? GetCraftingRecipeCraftableBackgroundColor() : CraftingRecipeUnavailableBackgroundColor;
                var display = (key, item, target, _uiLocalizationVersion, known, applied, ambiguous, previewHidden,
                    !known && DiscoverAppearancesFromOpenContainers, icon, hasStyle, background, item.m_shared?.m_name, target.m_shared?.m_name);
                if (cell.Display == display) continue;
                CodexLookupTarget.Bind(cell.Button, known && !hidden ? item.m_dropPrefab : null);
                cell.Icon.sprite = icon;
                ShowHiddenPreview(cell, previewHidden);
                cell.Style.gameObject.SetActive(hasStyle);
                if (hasStyle) cell.StyleLabel.text = LocalizeUi("$inventoryslots_style", "Style");
                cell.Icon.enabled = icon != null;
                cell.Icon.color = known ? Color.white : Color.black;
                cell.Label.text = !known ? "???" : hidden
                    ? PovCharacterText("hidden") + " · " + Localization.instance.Localize(AppearanceBrowseSlotKey(target))
                    : GetLocalizedItemName(item);
                cell.Button.interactable = known;
                cell.Tooltip.m_topic = known ? cell.Label.text : "???";
                cell.Tooltip.m_text = !known ? Localization.instance.Localize(NativeAppearanceDiscoveryHint) :
                    ambiguous ? AppearanceText("choose_target") : GetLocalizedItemName(target);
                cell.Marker.text = known && applied ? PovCharacterText("current_marker") : "";
                cell.Button.image.color = background;
                cell.Display = display;
            }
        }

        private void RefreshCost(string current, AppearancePreview? selection, string? replacedTarget, bool canApply)
        {
            string key = selection?.Key ?? NativeLookOriginal;
            bool special = key == NativeLookOriginal || key == NativeLookHidden;
            if (!special && key != NativeTransmogKey(selection!.Target) && !IsNativeTransmogLookAvailable(_view.Player, key))
            {
                ClearSelection();
                Refresh();
                return;
            }
            bool change = selection != null && !IsNativeTransmogSelectionApplied(_view.Player, selection.Target, key, selection.Variant);
            _quotedCost = change && !special ? GetNativeTransmogCost(selection!.Look!) : NativeTransmogCost.Free;
            var items = _quotedCost.Items;
            var stock = GetAppearanceMaterialStock(_view.Player, selection?.Target, _quotedCost);
            int start = GetRequirementPageStart(items.Count);
            bool affordable = !_quotedCost.Unavailable;
            List<string>? details = items.Count > _requirements.Length ? new List<string>(items.Count) : null;
            for (int i = 0; i < items.Count; i++)
            {
                var (prefab, needed) = items[i];
                var (owned, atLeast) = stock[i];
                if (owned < needed) affordable = false;
                ItemData? resource = ObjectDB.instance.GetItemPrefab(prefab)?.GetComponent<ItemDrop>()?.m_itemData;
                if (i >= start && i - start < _requirements.Length)
                    _requirements[i - start].Show(resource, prefab, owned, needed, atLeast);
                if (details != null)
                    details.Add((resource == null ? prefab : GetLocalizedItemName(resource)) + "  " + FormatAppearanceRequirementAmount(owned, needed, atLeast));
            }
            for (int i = items.Count - start; i < _requirements.Length; i++)
                _requirements[i].Root.gameObject.SetActive(false);
            _apply.interactable = canApply && (selection == null || change && affordable);
            string summary = _quotedCost.UnavailableMessage is { } message ? Localization.instance.Localize(message) :
                details == null ? "" : string.Join("\n", details);
            UpdateApplyTooltip(change ? replacedTarget : null, summary);
        }

        private void Pick(int cell)
        {
            if (!CanInteract()) return;
            int index = FirstIndex + cell;
            if (index < 0 || index >= ChoiceCount) return;
            var entry = _browse[index];
            PickGalleryLook(entry.Target, entry.Item, entry.Key, entry.Known, allowFavorite: true);
        }

        private void PickGalleryLook(ItemData target, ItemData look, string key, bool known, bool allowFavorite)
        {
            if (!CanInteract() || !known) return;
            bool hidden = key == NativeLookHidden;
            bool available = !hidden && IsNativeTransmogLookAvailable(_view.Player, key);
            if (!hidden && !available && (key != NativeTransmogKey(target) || !IsEquippedAppearanceTarget(_view.Player, target)))
            {
                Refresh();
                return;
            }
            if (hidden && (!IsEquippedAppearanceTarget(_view.Player, target) || GetNativeTransmogLook(_view.Player, target) != NativeLookHidden))
            {
                Refresh();
                return;
            }
            if (allowFavorite && IsFavoriteModifierHeld())
            {
                if (available) ToggleAppearanceLookFavorite(_view.Player, key);
                Refresh();
                return;
            }
            CancelAllOriginal();
            _pendingLook = null;
            if (!hidden)
            {
                var targets = new List<ItemData>();
                CollectEquippedAppearanceItems(_view.Player, targets);
                targets.RemoveAll(candidate => key != NativeTransmogKey(candidate) && (!available || !IsNativeTransmogCompatible(candidate, look)));
                if (targets.Count == 0) { Refresh(); return; }
                if (targets.Count > 1)
                {
                    _pendingLook = look;
                    _pendingTargets = targets;
                    _view.Target = null;
                    Refresh();
                    return;
                }
                // If equipment changed since this tile was drawn, show the new choices before selecting one.
                if (!ReferenceEquals(targets[0], target)) { Refresh(); return; }
            }
            SelectLook(target, look, key);
        }

        private void PickTarget(ItemData target)
        {
            if (!CanInteract() || _pendingLook is not { } look || _pendingTargets?.Contains(target) != true) return;
            string key = NativeTransmogKey(look);
            if (!IsEquippedAppearanceTarget(_view.Player, target) ||
                key != NativeTransmogKey(target) && !IsNativeTransmogCompatible(target, look))
            {
                Refresh();
                return;
            }
            _pendingLook = null;
            SelectLook(target, look, key);
        }

        private bool TargetChoicesStillAvailable(ItemData look)
        {
            // Keep each button tied to the item that was offered, even if gear changes under the cursor.
            if (_pendingTargets == null) return false;
            string key = NativeTransmogKey(look);
            bool available = IsNativeTransmogLookAvailable(_view.Player, key);
            int i = 0;
            foreach (var target in _browse.TargetsFor(look))
            {
                if (!available && NativeTransmogKey(target) != key) continue;
                if (i >= _pendingTargets.Count || !ReferenceEquals(_pendingTargets[i++], target)) return false;
            }
            return i == _pendingTargets.Count;
        }

        private void SelectLook(ItemData target, ItemData look, string key)
        {
            bool hidden = key == NativeLookHidden;
            bool original = key == NativeTransmogKey(target);
            if (!hidden && !original && !IsNativeTransmogLookAvailable(_view.Player, key)) { Refresh(); return; }
            _view.Target = target;
            _view.TargetCell = target.m_gridPos;
            if (!hidden && GetNativeAppearanceStyleCount(look) > 1)
            {
                int variant = _styles.TryGetValue(key, out int chosen) && IsNativeAppearanceStyleValid(look, chosen)
                    ? chosen : GetGalleryStyle(look, target);
                string styleKey = NormalizeNativeTransmogStyleKey(target, key, variant);
                StartNativeAppearancePreview(_view, styleKey == NativeLookOriginal ? target : look, false,
                    styleKey == NativeLookOriginal ? null : styleKey, variant);
                Refresh();
            }
            else Preview(original ? NativeLookOriginal : key, hidden ? null : original ? target : look);
        }

        private static bool CanPreviewHidden(ItemData? target, string displayedLook) =>
            displayedLook != NativeLookHidden && CanHideNativeTransmog(target);

        private void PickSpecial(bool hidden)
        {
            if (!CanInteract() || _allOriginal != null || !ValidatePathOfValheimanLookTarget(_view)) return;
            var target = _view.Target!;
            var selection = FindNativeAppearancePreview(target);
            if (hidden ? !CanPreviewHidden(target, selection?.Key ?? GetNativeTransmogLook(_view.Player, target)) :
                !_browse.CanPreviewOriginal(_view.Player, target, selection)) return;
            Preview(hidden ? NativeLookHidden : NativeLookOriginal, hidden ? null : target);
        }

        private void Preview(string key, ItemData? look)
        {
            bool special = key == NativeLookOriginal || key == NativeLookHidden;
            StartNativeAppearancePreview(_view, look, key == NativeLookHidden, special ? null : key);
            Refresh();
        }

        private void Apply()
        {
            if (!CanInteract() || _pendingLook != null || _payingPreview != null) return;
            if (_allOriginal != null)
            {
                if (_allOriginal.Apply(_view, out string reasonKey)) _allOriginal = null;
                else
                {
                    CancelAllOriginal();
                    _view.Player.Message(MessageHud.MessageType.Center, Localization.instance.Localize(reasonKey));
                }
                Refresh();
                return;
            }
            if (!ValidatePathOfValheimanLookTarget(_view) || FindNativeAppearancePreview(_view.Target) is not { } selection) return;
            Player player = _view.Player;
            ItemData target = selection.Target;
            if (selection.Registration != GetNativeTransmogRegistrationToken(player, target))
            {
                CancelChangedRegistration();
                Refresh();
                return;
            }
            if (IsNativeTransmogSelectionApplied(player, target, selection.Key, selection.Variant)) return;
            if (CraftFromForCost(_quotedCost) is { } craftFrom)
            {
                StartCraftFromPayment(craftFrom, selection, _quotedCost);
                return;
            }
            if (!TryApplyNativeTransmog(player, target, selection.Key, out string reason, _quotedCost, selection.Registration, selection.Variant))
            {
                player.Message(MessageHud.MessageType.Center, Localization.instance.Localize(reason));
            }
            else ClearSelection();
            Refresh();
        }

        private void CancelChangedRegistration()
        {
            ClearSelection();
            _view.Player.Message(MessageHud.MessageType.Center, AppearanceText("registration_changed"));
        }
    }
}
