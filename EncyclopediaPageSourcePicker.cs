using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class EncyclopediaPage
    {
        private readonly SourcePicker _sourcePicker;

        private sealed class SourcePicker
        {
            private const float RowHeight = 28f, ClearSize = 18f;
            private static readonly Color SelectedColor = new Color32(0xff, 0x94, 0x29, 0xff);
            private readonly EncyclopediaPage _page;
            private readonly RectTransform _input, _toggle, _chip, _clear, _backdrop, _popup, _scrollArea;
            private readonly TMP_Text _arrow, _chipLabel;
            private readonly Scrollbar _bar;
            private readonly List<(Button Button, TMP_Text Label, InventorySlotsSimpleTooltipHover Hover, string? Owner,
                TMP_FontAsset? Font, float FontSize, int Language, float TextWidth)> _rows = new();
            private int _first, _visible, _language = -1, _choicesVersion = -1, _chipVersion = -1;
            private string? _shownSource;
            private bool _detail, _editing;
            private float _width, _maxHeight;
            internal bool IsOpen { get; private set; }
            internal bool HasOpened { get; private set; }
            internal GameObject ToggleTarget => _toggle.gameObject;

            internal SourcePicker(EncyclopediaPage page)
            {
                _page = page;
                _input = (RectTransform)page._search.transform;
                _chip = NewPovCharacterRect("Selected mod", _input);
                _chipLabel = NewPovCharacterText(_chip, "Mod name", 14f);
                _chipLabel.richText = false;
                _chipLabel.alignment = TextAlignmentOptions.MidlineLeft;
                _chipLabel.textWrappingMode = TextWrappingModes.NoWrap;
                _chipLabel.overflowMode = TextOverflowModes.Ellipsis;
                _chipLabel.color = SelectedColor;
                _chipLabel.raycastTarget = true;
                SetStretchRectLayout(_chipLabel.rectTransform, Vector2.zero, new Vector2(-ClearSize - 1f, 0f));
                _clear = NewPovCharacterRect("Clear mod filter", _chip);
                AddButton(_clear, () => Choose(null), out var clearLabel);
                clearLabel.text = "×";
                _chip.gameObject.SetActive(false);

                _toggle = NewPovCharacterRect("Mod filter", page._root);
                AddButton(_toggle, Toggle, out _arrow);
                _arrow.text = ">";
                _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                _backdrop = NewPovCharacterRect("Dismiss mod filter", page._root);
                SetStretchRectLayout(_backdrop, Vector2.zero, Vector2.zero);
                _backdrop.gameObject.AddComponent<Image>().color = Color.clear;
                var dismiss = _backdrop.gameObject.AddComponent<Button>();
                dismiss.transition = Selectable.Transition.None;
                dismiss.navigation = new Navigation { mode = Navigation.Mode.None };
                dismiss.onClick.AddListener(Close);
                _backdrop.gameObject.SetActive(false);

                _popup = NewPovCharacterRect("Mod list", page._root);
                _popup.gameObject.AddComponent<Image>().color = new Color(.095f, .067f, .048f, 1f);
                _popup.gameObject.SetActive(false);
                _scrollArea = NewPovCharacterRect("Source list scrollbar", _popup);
                _scrollArea.gameObject.AddComponent<Image>().color = Color.clear;
                _bar = _scrollArea.gameObject.AddComponent<Scrollbar>();
                _bar.navigation = new Navigation { mode = Navigation.Mode.None };
                _bar.transition = Selectable.Transition.None;
                _bar.direction = Scrollbar.Direction.TopToBottom;
                // The scrollbar receives input across the full gutter; only its rightmost two units are drawn.
                AddBarLine(_scrollArea, "Track", new Color(.28f, .20f, .14f));
                var handle = NewPovCharacterRect("Handle", _scrollArea);
                SetStretchRectLayout(handle, Vector2.zero, Vector2.zero);
                AddBarLine(handle, "Thumb", SelectedColor);
                _bar.handleRect = handle;
                _bar.onValueChanged.AddListener(value => ScrollTo(Mathf.RoundToInt(value * LastRow)));
            }

            private Button AddButton(RectTransform rect, Action click, out TMP_Text label)
            {
                rect.gameObject.AddComponent<Image>();
                var button = rect.gameObject.AddComponent<Button>();
                ApplyCraftingHeaderButtonStyle(_page._view.Gui, button);
                button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                button.onClick.AddListener(() => click());
                CreateTextRect("Label", rect, out label);
                ApplyCraftingHeaderButtonLabelStyle(label);
                label.richText = false;
                return button;
            }

            private static void AddBarLine(RectTransform parent, string name, Color color)
            {
                var line = NewPovCharacterRect(name, parent);
                line.anchorMin = Vector2.right;
                line.anchorMax = Vector2.one;
                line.offsetMin = new Vector2(-4f, 0f);
                line.offsetMax = new Vector2(-2f, 0f);
                var image = line.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }

            internal void Layout()
            {
                var search = _input.anchoredPosition;
                var size = _input.rect.size;
                var scroll = _page._scrollRect;
                // Use the space over the grid scrollbar for the arrow so the editable field keeps its width.
                float arrowWidth = Mathf.Min(24f, size.y);
                float right = Mathf.Clamp(scroll.anchoredPosition.x + scroll.rect.width,
                    search.x + size.x, search.x + size.x + arrowWidth);
                _width = right - search.x;
                SetTopLeftRectLayout(_toggle, new Vector2(right - arrowWidth, search.y), new Vector2(arrowWidth, size.y));
                float top = Mathf.Min(search.y - size.y, _page._grid.anchoredPosition.y);
                _maxHeight = Mathf.Max(1f, top - (scroll.anchoredPosition.y - scroll.rect.height));
                _popup.anchoredPosition = new Vector2(search.x, top);
                LayoutChip();
                if (IsOpen) Draw();
            }

            internal void Refresh()
            {
                bool language = _language != _uiLocalizationVersion;
                bool editing = _page.SearchFocused || _page._query.Length > 0;
                bool changed = language || _detail != _page.IsDetail ||
                    (_page._selectedSource != null && _chipVersion != _page._sourceChoicesVersion) ||
                    _shownSource != _page._selectedSource || _editing != editing;
                if (changed)
                {
                    _detail = _page.IsDetail;
                    _shownSource = _page._selectedSource;
                    _editing = editing;
                    _language = _uiLocalizationVersion;
                    _chipVersion = _page._sourceChoicesVersion;
                    if (_detail) Close();
                    _toggle.gameObject.SetActive(!_detail);
                    LayoutChip();
                }
                if (language)
                {
                    ConfigureSimpleTooltip(_toggle.gameObject, EncyclopediaText("source_filter"), true);
                    ConfigureSimpleTooltip(_clear.gameObject, EncyclopediaText("clear_source_filter"), true);
                }
                if (IsOpen && _popup.GetSiblingIndex() != _page._root.childCount - 1) _popup.SetAsLastSibling();
                if (IsOpen && (changed || _choicesVersion != _page._sourceChoicesVersion) && !PointerChoosingRow()) Draw();
            }

            private void LayoutChip()
            {
                var size = _input.rect.size;
                bool selected = !_page.IsDetail && _page._selectedSource != null;
                _chip.gameObject.SetActive(selected);
                float textStart = 12f;
                float editableEnd = _page.IsDetail ? size.x : Mathf.Min(size.x, _toggle.anchoredPosition.x - _input.anchoredPosition.x);
                if (selected)
                {
                    string name = _page.GetSourceLabel(_page._selectedSource);
                    _chipLabel.text = name;
                    float available = Mathf.Max(1f, editableEnd - 12f);
                    float width = Mathf.Min(_chipLabel.GetPreferredValues(name).x + ClearSize + 4f, available * (_editing ? .55f : .75f));
                    SetTopLeftRectLayout(_chip, new Vector2(5f, 0f), new Vector2(width, size.y));
                    float clearSide = Mathf.Min(ClearSize, width, size.y);
                    SetTopLeftRectLayout(_clear, new Vector2(width - clearSide, (clearSide - size.y) * .5f), Vector2.one * clearSide);
                    ConfigureSimpleTooltip(_chipLabel.gameObject, name, true);
                    textStart = width + 9f;
                }
                var viewport = _page._search.textViewport;
                viewport.offsetMin = new Vector2(textStart, viewport.offsetMin.y);
                viewport.offsetMax = new Vector2(Mathf.Min(-12f, editableEnd - size.x - 2f), viewport.offsetMax.y);
            }

            private void Toggle()
            {
                if (IsOpen) { Close(); return; }
                if (!_page.CanInteract || _page.IsDetail) return;
                if (_page.SearchFocused) _page._search.DeactivateInputField();
                _backdrop.SetAsLastSibling();
                _backdrop.gameObject.SetActive(true);
                _toggle.SetAsLastSibling();
                _popup.SetAsLastSibling();
                HasOpened = IsOpen = true;
                _popup.gameObject.SetActive(true);
                _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                int selected = _page._selectedSource is { } key ? _page._sourceChoices.IndexOf(key) + 1 : 0;
                Draw(selected);
                if (IsGamepadActiveSafe() && EventSystem.current is { alreadySelecting: false } events)
                    events.SetSelectedGameObject(_rows[Mathf.Clamp(selected - _first, 0, _visible - 1)].Button.gameObject);
            }

            internal void Close()
            {
                if (!IsOpen) return;
                var events = EventSystem.current;
                bool restore = events != null && !events.alreadySelecting && events.currentSelectedGameObject != null &&
                    events.currentSelectedGameObject.transform.IsChildOf(_popup) && IsGamepadActiveSafe();
                IsOpen = false;
                _popup.gameObject.SetActive(false);
                _backdrop.gameObject.SetActive(false);
                _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                if (restore && !_page.IsDetail) events!.SetSelectedGameObject(_toggle.gameObject);
            }

            private void Choose(string? key)
            {
                if (!_page.CanInteract || _page.IsDetail) return;
                Close();
                _page.SelectSource(key);
                Refresh();
            }

            private int LastRow => Mathf.Max(0, _page._sourceChoices.Count + 1 - _visible);

            // New owners can appear while the player is pressing an option. Keep the displayed
            // rows and their click targets together until the click has been dispatched.
            private bool PointerChoosingRow() => (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) &&
                RectContainsScreenPoint(_popup, GetUiMousePosition());

            private void ScrollTo(int row)
            {
                int next = Mathf.Clamp(row, 0, LastRow);
                if (_first == next || !IsOpen) return;
                _first = next;
                Draw();
            }

            internal bool HandleInput()
            {
                if (!IsOpen) return false;
                if (_choicesVersion != _page._sourceChoicesVersion && !PointerChoosingRow()) Draw();
                Vector2 pointer = GetUiMousePosition();
                bool inside = RectContainsScreenPoint(_popup, pointer);
                if (!inside && !RectContainsScreenPoint(_toggle, pointer) &&
                    (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(0) && !RectContainsScreenPoint(_backdrop, pointer)))
                {
                    Close();
                    return true;
                }
                bool pad = IsGamepadActiveSafe() && EventSystem.current?.currentSelectedGameObject is { } focus &&
                    focus.transform.IsChildOf(_popup);
                if (inside || pad && Mathf.Abs(Input.mouseScrollDelta.y) < .01f)
                {
                    float delta = GetUiScrollDelta(UiScrollInputMode.Discrete, allowGamepad: pad);
                    if (Mathf.Abs(delta) >= .01f)
                    {
                        ConsumeMouseUiScrollForCurrentFrame();
                        ScrollTo(_first + (delta > 0f ? -1 : 1));
                    }
                }
                return true;
            }

            private void Draw(int? reveal = null)
            {
                int total = _page._sourceChoices.Count + 1;
                _choicesVersion = _page._sourceChoicesVersion;
                _visible = Mathf.Clamp(Mathf.FloorToInt(_maxHeight / RowHeight), 1, total);
                _first = Mathf.Clamp(reveal.HasValue ? reveal.Value - _visible + 1 : _first, 0, LastRow);
                float height = Mathf.Min(_maxHeight, RowHeight * total);
                float step = height / _visible;
                var size = new Vector2(_width, height);
                SetTopLeftRectLayout(_popup, _popup.anchoredPosition, size);
                _scrollArea.gameObject.SetActive(LastRow > 0);
                SetTopLeftRectLayout(_scrollArea, Vector2.right * (size.x - 12f), new Vector2(12f, height));
                _bar.size = _visible / (float)total;
                _bar.SetValueWithoutNotify(LastRow == 0 ? 0f : _first / (float)LastRow);
                while (_rows.Count < _visible) AddRow();
                for (int slot = 0; slot < _rows.Count; slot++)
                {
                    var row = _rows[slot];
                    var button = row.Button;
                    button.gameObject.SetActive(slot < _visible);
                    if (slot >= _visible) continue;
                    int index = _first + slot;
                    string? key = index == 0 ? null : _page._sourceChoices[index - 1];
                    row.Owner = key;
                    var label = row.Label;
                    string name = _page.GetSourceLabel(key);
                    SetTopLeftRectLayout((RectTransform)button.transform, new Vector2(1f, -slot * step),
                        new Vector2(Mathf.Max(1f, size.x - (LastRow > 0 ? 13f : 2f)), step - 1f));
                    if (label.text != name || row.Font != label.font || row.FontSize != label.fontSize ||
                        row.Language != _uiLocalizationVersion)
                    {
                        label.text = name;
                        row.Font = label.font;
                        row.FontSize = label.fontSize;
                        row.Language = _uiLocalizationVersion;
                        row.TextWidth = label.GetPreferredValues(name).x;
                    }
                    _rows[slot] = row;
                    label.color = key == _page._selectedSource ? SelectedColor : _arrow.color;
                    row.Hover.Configure(row.TextWidth > label.rectTransform.rect.width ? name : "", "");
                    button.navigation = new Navigation
                    {
                        mode = Navigation.Mode.Explicit,
                        selectOnUp = _rows[Mathf.Max(0, slot - 1)].Button,
                        selectOnDown = _rows[Mathf.Min(_visible - 1, slot + 1)].Button
                    };
                }
            }

            private void AddRow()
            {
                int slot = _rows.Count;
                var rect = NewPovCharacterRect("Mod option", _popup);
                var button = AddButton(rect, () => { if (IsOpen) Choose(_rows[slot].Owner); }, out var label);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.enableAutoSizing = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                SetStretchRectLayout(label.rectTransform, new Vector2(7f, 0f), new Vector2(-7f, 0f));
                var hover = rect.gameObject.AddComponent<InventorySlotsSimpleTooltipHover>();
                _rows.Add((button, label, hover, null, null, 0f, -1, 0f));
            }
        }
    }
}
