using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.EventSystems;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static ConfigEntry<KeyboardShortcut> _codexGoBackKey = null!, _codexGoForwardKey = null!;

    private static void BindCodexInputConfig()
    {
        _codexGoBackKey = OrderedConfigEntry(CodexConfigSection, "Go Back Hotkey", new KeyboardShortcut(KeyCode.Mouse3),
            new ConfigDescription("Return to the previous Codex page.", new AcceptableShortcuts()), order: 870, synchronizedSetting: false);
        _codexGoForwardKey = OrderedConfigEntry(CodexConfigSection, "Go Forward Hotkey", new KeyboardShortcut(KeyCode.Mouse4),
            new ConfigDescription("Go to the next page in Codex history.", new AcceptableShortcuts()), order: 860, synchronizedSetting: false);
    }

    internal static bool IsCodexPickerCancelReserved() =>
        _povCharacterView is { Active: true, Closing: false, Tab: EncyclopediaTab } view &&
        view.Encyclopedia?.ReservesPickerCancel() == true;

    internal static bool HandleCodexCheatClick(EncyclopediaItem item, int quality, PointerEventData.InputButton button, bool submit)
    {
        if (!CodexCheatingEnabled || button != PointerEventData.InputButton.Right ||
            _povCharacterView is not { Encyclopedia: { } page } view || !page.CanCheatItem(item))
            return false;
        return !submit || TryRequestCodexCheat(view.Player, item, quality);
    }

    private sealed partial class EncyclopediaPage
    {
        private int _pickerCancelFrame = -1;

        // InventoryGui reads the same Escape/B press to close the whole inventory.
        // Keep it reserved whichever Update runs first.
        internal bool ReservesPickerCancel() => _pickerCancelFrame == Time.frameCount ||
            _sourcePicker.IsOpen && (ZInput.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyButtonB"));

        internal bool CanCheatItem(EncyclopediaItem item) => CanInteract && !IsFeatureGuideHotkeyBlocked(_view.Player) &&
            _catalog.Items.TryGetValue(item.Id, out var current) && ReferenceEquals(current, item) && Visible(item);
    }
}
