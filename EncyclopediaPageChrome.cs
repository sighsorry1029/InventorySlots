using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class EncyclopediaPage
    {
        private readonly BrowserChrome _chrome;
        private EncyclopediaKind? _kind = EncyclopediaKind.Item;

        private static string DisplayName(EncyclopediaItem item)
        {
            if (item.Data != null) return GetLocalizedItemName(item.Data);
            string name = Localization.instance.Localize(item.NameToken);
            return string.IsNullOrWhiteSpace(name) || IsMissingLocalizationText(name) ? item.Id : name;
        }

        private sealed class BrowserChrome
        {
            private static readonly (EncyclopediaKind? Kind, string Key)[] Kinds =
            {
                (null, "all"), (EncyclopediaKind.Item, "kind_item"), (EncyclopediaKind.Piece, "kind_piece"),
                (EncyclopediaKind.Creature, "kind_creature"), (EncyclopediaKind.World, "kind_world")
            };

            private readonly EncyclopediaPage _page;
            private readonly RectTransform _header, _kinds;
            private readonly Image _portrait;
            private readonly TMP_Text _title, _id, _source;
            private readonly TMP_Text[] _info;
            private readonly Button[] _copy;
            private readonly CharacterPanelButton[] _tabs = new CharacterPanelButton[Kinds.Length];
            private readonly TMP_Text[] _labels = new TMP_Text[Kinds.Length];
            private EncyclopediaItem? _headerItem;

            internal BrowserChrome(EncyclopediaPage page)
            {
                _page = page;
                _header = NewPovCharacterRect("Selected prefab", page._root);
                _portrait = NewPovCharacterRect("Icon", _header).gameObject.AddComponent<Image>();
                _portrait.preserveAspect = true;
                _title = NewPovCharacterText(_header, "Name", 17f);
                // The Korean fallback fonts need up to 25 UI units at 17 pt. Keep the 20-unit row centered.
                _title.margin = new Vector4(0f, -3f, 0f, -3f);
                _id = NewPovCharacterText(_header, "Prefab ID", 13f);
                _source = NewPovCharacterText(_header, "Source", 13f);
                _id.color = _source.color = Color.white;
                _info = new[] { _title, _id, _source };
                _copy = new[]
                {
                    BindCopyButton(_title, "$inventoryslots_encyclopedia_copy_display_name", 14f),
                    BindCopyButton(_id, "$inventoryslots_encyclopedia_copy_item_id", 12f),
                    BindCopyButton(_source, "$inventoryslots_encyclopedia_copy_mod_name", 12f)
                };
                _header.gameObject.SetActive(false);

                _kinds = NewPovCharacterRect("Catalog kinds", page._root);
                for (int i = 0; i < Kinds.Length; i++)
                {
                    var kind = Kinds[i].Kind;
                    _tabs[i] = NewPovCharacterButton(page._view.Gui, _kinds, Kinds[i].Key, () => page.SelectKind(kind), CharacterButtonStyle.Tab);
                    _labels[i] = _tabs[i].GetComponentInChildren<TMP_Text>(true);
                }
            }

            private Button BindCopyButton(TMP_Text line, string topic, float minFontSize)
            {
                line.fontSizeMax = line.fontSize;
                line.fontSizeMin = minFontSize;
                line.enableAutoSizing = true;
                line.alignment = TextAlignmentOptions.Left;
                line.textWrappingMode = TextWrappingModes.NoWrap;
                line.overflowMode = TextOverflowModes.Truncate;

                var control = NewPovCharacterRect("Copy " + line.name, _header);
                var background = control.gameObject.AddComponent<Image>();
                background.color = new Color(.12f, .09f, .07f, .75f);
                var button = control.gameObject.AddComponent<Button>();
                button.targetGraphic = background;
                AddPaper(control, 7f, -2f);
                AddPaper(control, 4f, -5f);
                var hover = control.gameObject.AddComponent<InventorySlotsSimpleTooltipHover>();
                hover.Configure(topic, "");
                line.OnPreRenderText += _ => hover.Configure(topic, line.isTextTruncated ? line.text : "");
                button.onClick.AddListener(() =>
                {
                    if (_page.CanInteract && _headerItem != null && _page.Visible(_headerItem))
                        GUIUtility.systemCopyBuffer = line.text;
                });
                return button;
            }

            private static void AddPaper(RectTransform parent, float x, float y)
            {
                var paper = NewPovCharacterRect("Sheet", parent);
                SetTopLeftRectLayout(paper, new Vector2(x, y), new Vector2(7f, 8f));
                var image = paper.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                image.color = new Color(.18f, .14f, .1f);
                var border = paper.gameObject.AddComponent<Outline>();
                border.effectColor = Color.white;
                border.effectDistance = new Vector2(1f, -1f);
            }

            internal void Layout(Vector2 origin, float side, float gap)
            {
                float stride = side / CraftingRecipeGridMaxDimension;
                float left = side * EncyclopediaLeftHeaderFraction;
                float width = Mathf.Max(1f, side - left - gap);
                const float headerHeight = CraftingRecipeGridCellSize;
                SetTopLeftRectLayout(_header, origin + new Vector2(left, EncyclopediaSearchTop + 2f + headerHeight),
                    new Vector2(width, headerHeight));
                float portrait = Mathf.Max(1f, stride - gap);
                SetTopLeftRectLayout(_portrait.rectTransform, Vector2.down * ((headerHeight - portrait) * .5f), Vector2.one * portrait);
                float textWidth = Mathf.Max(1f, width - stride - 19f);
                const float rowHeight = 20f, copyHeight = 16f;
                float top = (headerHeight - _info.Length * rowHeight) * .5f;
                for (int i = 0; i < _copy.Length; i++)
                {
                    float y = -top - i * rowHeight;
                    SetTopLeftRectLayout(_info[i].rectTransform, new Vector2(stride, y), new Vector2(textWidth, rowHeight));
                    SetTopLeftRectLayout((RectTransform)_copy[i].transform,
                        new Vector2(width - 18f, y - (rowHeight - copyHeight) * .5f), new Vector2(18f, copyHeight));
                }
                const float buttonHeight = 36f, tabGap = 3f;
                float centerY = origin.y - side + CraftingBottomControlsFixedOffset.y +
                    CraftingCraftButtonFixedOffset.y - CraftingRecipeGridCellSize * .5f;
                Vector2 footer = new(origin.x, centerY + buttonHeight * .5f);
                float navStep = Mathf.Min(48f, stride * .65f);
                var navSize = new Vector2(Mathf.Max(1f, navStep - gap * .5f), buttonHeight);
                SetTopLeftRectLayout((RectTransform)_page._back.transform, footer, navSize);
                SetTopLeftRectLayout((RectTransform)_page._forward.transform, footer + Vector2.right * navStep, navSize);
                float kindWidth = Mathf.Max(1f, side - 2f * navStep);
                SetTopLeftRectLayout(_kinds, footer + Vector2.right * (2f * navStep), new Vector2(kindWidth, buttonHeight));
                float tabWidth = Mathf.Max(1f, (kindWidth - tabGap * (Kinds.Length - 1)) / Kinds.Length);
                for (int i = 0; i < _tabs.Length; i++)
                    SetTopLeftRectLayout((RectTransform)_tabs[i].transform, Vector2.right * ((tabWidth + tabGap) * i),
                        new Vector2(tabWidth, buttonHeight));
            }

            internal void Refresh(bool languageChanged)
            {
                string? id = _page._current ?? _page._selected;
                var item = id != null && _page._catalog.Items.TryGetValue(id, out var candidate) && _page.Visible(candidate) ? candidate : null;
                var kind = _page.IsDetail ? item?.Kind : _page._kind;
                for (int i = 0; i < _tabs.Length; i++)
                {
                    if (languageChanged) _labels[i].text = EncyclopediaText(Kinds[i].Key);
                    _tabs[i].SetTabState(kind == Kinds[i].Kind, true, allowReselect: _page.IsDetail);
                }
                bool changed = languageChanged || item != _headerItem;
                if (changed)
                {
                    _headerItem = item;
                    _header.gameObject.SetActive(item != null);
                    BindEncyclopediaIcon(_portrait, item);
                    BindEncyclopediaTooltip(_portrait.gameObject, item);
                    if (item != null)
                    {
                        _title.text = DisplayName(item);
                        _id.text = item.Id;
                    }
                }
                if (item == null) return;
                string source = GetEncyclopediaSource(item);
                if (!changed && _source.text == source) return;
                _source.text = source;
                for (int i = 0; i < _copy.Length; i++)
                {
                    bool hasValue = !string.IsNullOrWhiteSpace(_info[i].text);
                    _info[i].gameObject.SetActive(hasValue);
                    _copy[i].gameObject.SetActive(hasValue);
                }
            }
        }
    }
}
