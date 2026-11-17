using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class AppearanceGallery
    {
        private readonly Dictionary<string, int> _styles = new(StringComparer.Ordinal);
        private VariantDialog? _styleDialog, _previousVariantDialog;
        private ItemData? _styleTarget;
        private Vector2i _styleTargetCell;

        private int GetGalleryStyle(ItemData look, ItemData target)
        {
            string key = NativeTransmogKey(look);
            if (FindNativeAppearancePreview(target) is { } preview &&
                (preview.Key == key || preview.Key == NativeLookOriginal && key == NativeTransmogKey(target)))
                return preview.Variant;
            if (key == NativeTransmogKey(target) && GetNativeTransmogLook(_view.Player, target) == NativeLookOriginal)
                return target.m_variant;
            if (_styles.TryGetValue(key, out int chosen) && IsNativeAppearanceStyleValid(look, chosen)) return chosen;
            return GetNativeTransmogVariant(_view.Player, target, look);
        }

        private void CreateStyleButton(Cell cell, int index)
        {
            var rect = NewPovCharacterRect("Style", (RectTransform)cell.Button.transform);
            var image = rect.gameObject.AddComponent<Image>();
            ApplyVanillaButtonImage(_view.Gui.m_variantButton, image);
            image.raycastTarget = true;
            rect.gameObject.AddComponent<UIInputHandler>().m_onLeftClick += _ =>
            {
                try { OpenStyleDialog(index); }
                catch (Exception error)
                {
                    CloseStyleDialog();
                    FailPathOfValheimanCharacterTab(_view, AppearanceTab, error);
                }
            };
            CreateTextRect("Label", rect, out TMP_Text label);
            ApplyDefaultFontAsset(label);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 7f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Truncate;
            label.color = GetVanillaButtonTextColor(_view.Gui.m_variantButton);
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            cell.Style = rect;
            cell.StyleLabel = label;
            rect.gameObject.SetActive(false);
        }

        private void LayoutStyleButton(Cell cell)
        {
            float height = Mathf.Clamp(CellSize * .224f, 14f, 21f);
            float width = Mathf.Clamp(CellSize * .476f, 31f, 50f);
            cell.Style.anchorMin = cell.Style.anchorMax = cell.Style.pivot = Vector2.up;
            cell.Style.anchoredPosition = new Vector2(CellSize - width - 2f, -2f);
            cell.Style.sizeDelta = new Vector2(width, height);
            cell.StyleLabel.fontSizeMax = Mathf.Clamp(height * .66f, 9f, 12f);
        }

        private void OpenStyleDialog(int cellIndex)
        {
            if (!CanInteract()) return;
            int index = FirstIndex + cellIndex;
            if (index < 0 || index >= ChoiceCount) return;
            var entry = _browse[index];
            if (!entry.Known || entry.Key == NativeLookHidden || GetNativeAppearanceStyleCount(entry.Item) <= 1 ||
                !IsEquippedAppearanceTarget(_view.Player, entry.Target)) return;
            var template = _view.Gui.m_variantDialog;
            if (template == null || template.gameObject.activeInHierarchy) return;

            CancelMaterialPayment();
            _previousVariantDialog = template;
            _styleTarget = entry.Target;
            _styleTargetCell = entry.Target.m_gridPos;
            _styleDialog = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
            _styleDialog.name = "Appearance style";
            // A native dialog can already contain the last recipe's generated tiles.
            foreach (Transform child in _styleDialog.m_listRoot)
            {
                if (child.gameObject == _styleDialog.m_elementPrefab) continue;
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            var dialog = _styleDialog;
            dialog.m_selected = variant =>
            {
                if (!ReferenceEquals(_styleDialog, dialog)) return;
                bool targetCurrent = IsEquippedAppearanceTarget(_view.Player, entry.Target) &&
                    entry.Target.m_gridPos == _styleTargetCell;
                CloseStyleDialog();
                if (!targetCurrent || !CanInteract() || !IsNativeAppearanceStyleValid(entry.Item, variant)) return;
                _styles[entry.Key] = variant;
                PickGalleryLook(entry.Target, entry.Item, entry.Key, known: true, allowFavorite: false);
            };
            // Native Escape/gamepad handling and all modal input guards use this field.
            _view.Gui.m_variantDialog = _styleDialog;
            _styleDialog.transform.SetAsLastSibling();
            _styleDialog.Setup(entry.Item);
        }

        private void UpdateStyleDialog()
        {
            if (_styleDialog == null)
            {
                if (_previousVariantDialog != null) CloseStyleDialog();
                return;
            }
            if (!_styleDialog.gameObject.activeInHierarchy || !_view.Active || _view.Closing ||
                _view.Tab != AppearanceTab || !InventoryGui.IsVisible() || _styleTarget == null ||
                !IsEquippedAppearanceTarget(_view.Player, _styleTarget) || _styleTarget.m_gridPos != _styleTargetCell)
                CloseStyleDialog();
        }

        private void CloseStyleDialog()
        {
            var dialog = _styleDialog;
            if (ReferenceEquals(_view.Gui.m_variantDialog, dialog) && _previousVariantDialog != null)
                _view.Gui.m_variantDialog = _previousVariantDialog;
            _styleDialog = _previousVariantDialog = null;
            _styleTarget = null;
            if (dialog == null) return;
            dialog.m_selected = _ => { };
            dialog.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(dialog.gameObject);
        }
    }
}
