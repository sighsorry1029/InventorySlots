using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

internal sealed class CharacterPanelButton : Button
{
    private TMP_Text? _label;
    private Button? _normalFrame, _craftFrame;
    private Color _normalLabel, _disabledLabel, _selectedLabel;
    private bool? _tabSelected;
    private bool _showingCraftDisabledFrame;

    internal void BindStyle(TMP_Text label, Button? normalFrame, Button? craftFrame,
        Color normalLabel, Color disabledLabel, Color selectedLabel)
    {
        _label = label;
        _normalFrame = normalFrame;
        _craftFrame = craftFrame;
        _normalLabel = normalLabel;
        _disabledLabel = disabledLabel;
        _selectedLabel = selectedLabel;
        DoStateTransition(currentSelectionState, true);
    }

    internal void SetTabState(bool selected, bool canNavigate, bool allowReselect = false)
    {
        bool clickable = canNavigate && (!selected || allowReselect);
        if (_tabSelected == selected && interactable == clickable) return;
        _tabSelected = selected;
        if (interactable != clickable) interactable = clickable;
        else DoStateTransition(currentSelectionState, true);
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        // Valheim's active crafting tab uses its Disabled sprite. A temporarily blocked
        // destination or header control uses the separate disabled Craft action frame.
        bool selectedTab = _tabSelected == true;
        bool unavailable = !selectedTab && state == SelectionState.Disabled;
        if (unavailable && _craftFrame != null && _craftFrame != _normalFrame)
        {
            if (!_showingCraftDisabledFrame)
                InventorySlotsPlugin.ApplyVanillaButtonImage(_craftFrame, image);
            _showingCraftDisabledFrame = true;
            image.overrideSprite = _craftFrame.transition == Transition.SpriteSwap ? _craftFrame.spriteState.disabledSprite : null;
            ColorBlock colors = _craftFrame.colors;
            bool tint = _craftFrame.transition == Transition.ColorTint;
            image.CrossFadeColor(tint ? colors.disabledColor * colors.colorMultiplier : Color.white,
                tint && !instant ? colors.fadeDuration : 0f, true, true);
        }
        else
        {
            if (_showingCraftDisabledFrame)
            {
                _showingCraftDisabledFrame = false;
                InventorySlotsPlugin.ApplyVanillaButtonImage(_normalFrame, image);
                image.overrideSprite = null;
                image.CrossFadeColor(Color.white, 0f, true, true);
            }
            base.DoStateTransition(selectedTab ? SelectionState.Disabled : state, instant);
        }
        if (_label != null) _label.color = selectedTab ? _selectedLabel : unavailable ? _disabledLabel : _normalLabel;
    }
}
