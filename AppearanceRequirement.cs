using TMPro;
using UnityEngine;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static string FormatAppearanceRequirementAmount(int owned, int needed, bool atLeast) =>
        atLeast ? $"{owned}+/{needed}" : FormatCompactRequirementAmount(owned, needed);

    private sealed class AppearanceRequirement
    {
        internal readonly RectTransform Root;
        private readonly CraftingRequirementUiMarker _ui;
        private readonly RectTransform _hitbox;
        private (ItemData? Item, string Prefab, int Owned, int Needed, bool AtLeast, int Language) _display;

        internal AppearanceRequirement(InventoryGui gui, RectTransform parent, int index)
        {
            Root = CreateOwnedCraftingRequirementSlot(gui, "Transmog requirement " + index);
            Root.SetParent(parent, false);
            _ui = GetCraftingRequirementUiMarker(Root);
            HideCraftingRequirementSlotBackground(_ui);
            _ui.Name?.gameObject.SetActive(false);
            if (_ui.Icon is { } icon)
            {
                icon.gameObject.SetActive(true);
                icon.anchorMin = new Vector2(.15f, .19f);
                icon.anchorMax = new Vector2(.85f, .88f);
                icon.offsetMin = icon.offsetMax = Vector2.zero;
            }
            if (_ui.AmountText is { } amount)
            {
                amount.gameObject.SetActive(true);
                amount.rectTransform.anchorMin = Vector2.zero;
                amount.rectTransform.anchorMax = new Vector2(1f, .34f);
                amount.rectTransform.offsetMin = new Vector2(2f, 1f);
                amount.rectTransform.offsetMax = new Vector2(-2f, 0f);
                ApplyDefaultFontAsset(amount);
                amount.alignment = TextAlignmentOptions.Bottom;
                amount.enableAutoSizing = true;
                amount.fontSizeMin = 10f;
                amount.fontSizeMax = 16f;
            }
            _hitbox = EnsureCraftingRequirementHitbox(Root, _ui);
            DisableCompetingCraftingRequirementTooltips(Root, _hitbox, _ui);
        }

        internal void Show(ItemData? resource, string prefab, int owned, int needed, bool atLeast)
        {
            if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
            var display = (resource, prefab, owned, needed, atLeast, _uiLocalizationVersion);
            if (_display == display) return;
            _display = display;
            CodexLookupTarget.Bind(_hitbox, null, resource != null ? prefab : null);
            if (_ui.IconImage is { } image)
            {
                image.sprite = resource?.GetIcon();
                image.color = Color.white;
                image.enabled = image.sprite != null;
            }
            if (_ui.AmountText is { } amount)
            {
                amount.text = FormatAppearanceRequirementAmount(owned, needed, atLeast);
                amount.color = owned >= needed ? Color.white : Color.red;
            }
            ConfigureSimpleTooltip(_hitbox.gameObject, resource?.m_shared.m_name ?? prefab, enabled: true);
        }
    }
}
