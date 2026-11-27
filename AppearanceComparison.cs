using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static Sprite? GetAppearanceItemIcon(ItemData item) => GetAppearanceVariantIcon(item, item.m_variant);

    private static Sprite? GetAppearanceVariantIcon(ItemData item, int variant)
    {
        var icons = item.m_shared.m_icons;
        if (icons == null || icons.Length == 0) return null;
        if (variant >= 0 && variant < icons.Length && icons[variant] != null) return icons[variant];
        foreach (var icon in icons)
            if (icon != null) return icon;
        return null;
    }

    private sealed class AppearanceComparison
    {
        private readonly RectTransform _root;
        private readonly RectTransform _choicesRoot;
        private readonly List<(Image Background, Image Icon, ItemData? Item, Vector2i Cell, int Language)> _choices = new();
        private readonly Action<ItemData> _pickTarget;
        private readonly Image _before, _after;
        private readonly TMP_Text _arrow;
        private (ItemData? Target, ItemData? After, string Pick, int BeforeVariant, int AfterVariant, int Language) _display;

        internal AppearanceComparison(RectTransform parent, Action<ItemData> pickTarget)
        {
            _root = NewPovCharacterRect("Appearance change", parent);
            _choicesRoot = NewPovCharacterRect("Choose equipped item", parent);
            _choicesRoot.gameObject.SetActive(false);
            _pickTarget = pickTarget;
            _before = CreateIcon("Equipped item");
            _after = CreateIcon("Preview appearance");
            _arrow = NewPovCharacterText(_root, "Change", 18f);
            _arrow.text = "→";
            _arrow.alignment = TextAlignmentOptions.Center;
        }

        private Image CreateIcon(string name)
        {
            var icon = NewPovCharacterRect(name, _root).gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            return icon;
        }

        internal void Layout(float left, float right, float top)
        {
            float width = Mathf.Clamp(right - left, 1f, 110f);
            float side = Mathf.Min(40f, width * .4f);
            float y = -(42f - side) * .5f;
            SetTopLeftRectLayout(_root, new Vector2(left + Mathf.Max(0f, right - left - width) * .5f, top), new Vector2(width, 42f));
            SetTopLeftRectLayout(_before.rectTransform, new Vector2(0f, y), Vector2.one * side);
            SetTopLeftRectLayout(_arrow.rectTransform, new Vector2(side, 0f), new Vector2(width - 2f * side, 42f));
            SetTopLeftRectLayout(_after.rectTransform, new Vector2(width - side, y), Vector2.one * side);
            SetTopLeftRectLayout(_choicesRoot, new Vector2(left, top), new Vector2(3f * (right - left), 42f));
        }

        internal void ShowTargets(IReadOnlyList<ItemData>? items)
        {
            _choicesRoot.gameObject.SetActive(items is { Count: > 0 });
            if (items == null || items.Count == 0) return;
            float stride = Mathf.Min(45f, _choicesRoot.rect.width / items.Count);
            float side = Mathf.Min(40f, stride - 2f);
            for (int i = 0; i < items.Count; ++i)
            {
                ItemData item = items[i];
                if (i == _choices.Count)
                {
                    var tile = NewPovCharacterRect("Equipped choice", _choicesRoot);
                    var background = tile.gameObject.AddComponent<Image>();
                    background.color = CraftingRecipeUnavailableBackgroundColor;
                    var button = tile.gameObject.AddComponent<Button>();
                    button.targetGraphic = background;
                    int index = i;
                    button.onClick.AddListener(() =>
                    {
                        if (_choices[index].Item is { } target) _pickTarget(target);
                    });
                    var icon = NewPovCharacterRect("Icon", tile).gameObject.AddComponent<Image>();
                    icon.preserveAspect = true; icon.raycastTarget = false;
                    icon.rectTransform.anchorMin = Vector2.zero; icon.rectTransform.anchorMax = Vector2.one;
                    icon.rectTransform.offsetMin = Vector2.one * 2f; icon.rectTransform.offsetMax = -Vector2.one * 2f;
                    _choices.Add((background, icon, null, default, -1));
                }
                var choice = _choices[i];
                var rect = choice.Background.rectTransform;
                rect.gameObject.SetActive(true);
                SetTopLeftRectLayout(rect, new Vector2(i * stride, -(42f - side) * .5f), Vector2.one * side);
                choice.Icon.sprite = GetAppearanceItemIcon(item);
                if (ReferenceEquals(choice.Item, item) && choice.Cell == item.m_gridPos && choice.Language == _uiLocalizationVersion) continue;
                CodexLookupTarget.Bind(rect, item.m_dropPrefab);
                ConfigureSimpleTooltip(rect.gameObject, GetLocalizedItemName(item), string.Format(AppearanceText("target_position"),
                    item.m_gridPos.x + 1, item.m_gridPos.y + 1), enabled: true);
                _choices[i] = (choice.Background, choice.Icon, item, item.m_gridPos, _uiLocalizationVersion);
            }
            for (int i = items.Count; i < _choices.Count; i++) _choices[i].Background.gameObject.SetActive(false);
        }

        internal void Refresh(AppearancePreview? selection)
        {
            _root.gameObject.SetActive(selection != null);
            if (selection == null) return;
            var target = selection.Target;
            var display = (target, selection.Look, selection.Key, target.m_variant, selection.Variant, _uiLocalizationVersion);
            if (_display == display) return;
            _display = display;
            _before.sprite = GetAppearanceItemIcon(target);
            CodexLookupTarget.Bind(_before, _before.sprite != null ? target.m_dropPrefab : null);
            ConfigureSimpleTooltip(_before.gameObject, GetLocalizedItemName(target), enabled: true);
            SetIcon(_after, target, selection.Key, selection.Look, selection.Variant);
        }

        private static void SetIcon(Image icon, ItemData target, string key, ItemData? look, int variant)
        {
            if (key == NativeLookHidden)
            {
                icon.sprite = GetHiddenAppearanceIcon();
            }
            else if (look != null) icon.sprite = GetAppearanceVariantIcon(look, variant);
            else icon.sprite = null;
            CodexLookupTarget.Bind(icon, icon.sprite != null && key != NativeLookHidden ? look?.m_dropPrefab : null);
            string name = key == NativeLookHidden ? PovCharacterText("hidden") :
                key == NativeLookOriginal ? PovCharacterText("original_look") : GetLocalizedItemName(look!);
            ConfigureSimpleTooltip(icon.gameObject, name, GetLocalizedItemName(target), enabled: true);
        }
    }
}
