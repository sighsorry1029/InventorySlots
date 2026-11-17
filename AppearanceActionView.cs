using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private enum AppearanceActionPhase { None, AwaitingRelease, Playing }

    private static bool IsAppearanceActionView(PovCharacterView view) =>
        view == _povCharacterView && view.ActionPhase == AppearanceActionPhase.Playing;

    private static bool CanPlayAppearanceActions(PovCharacterView view) =>
        view == _povCharacterView && view.Active && !view.Closing && view.Tab == AppearanceTab &&
        view.Gui != null && view.Gui == InventoryGui.instance && CanShowPathOfValheimanCharacter(view.Player) &&
        NativeTransmogEnabled && AppearanceActionInputAvailable && view != _povAppearanceCameraFailedView && !view.Failed[AppearanceTab] &&
        Application.isFocused && !ZInput.IsGamepadActive() &&
        InventoryGui.IsVisible() && !IsInventoryPanelClosing(view.Gui) && !IsAppearanceInputBlocked(view) &&
        PovCharacterCraftTimer(view.Gui) < 0f &&
        !view.Player.IsTeleporting() && !view.Player.InIntro() && !view.Player.InCutscene() &&
        !view.Player.IsAttached() && !GameCamera.InFreeFly();

    private static bool CanEnterAppearanceActionView(PovCharacterView view) =>
        CanPlayAppearanceActions(view) && PovCharacterDragItem(view.Gui) == null && PovCharacterDragGo(view.Gui) == null;

    private static void ToggleAppearanceActionView(PovCharacterView view)
    {
        if (view != _povCharacterView) return;
        if (view.ActionPhase != AppearanceActionPhase.None)
            SetAppearanceActionPhase(view, AppearanceActionPhase.None);
        else if (CanEnterAppearanceActionView(view))
            SetAppearanceActionPhase(view, AppearanceActionPhase.AwaitingRelease);
    }

    private static void SetAppearanceActionPhase(PovCharacterView view, AppearanceActionPhase phase)
    {
        if (phase == AppearanceActionPhase.Playing)
            view.CombatInput.Reset(ReadAppearanceCombatButtons());
        view.ActionPhase = phase;
        view.RefreshAt = 0f;
    }

    private static void UpdateAppearanceActionView()
    {
        if (_povCharacterView is not { } view || view.ActionPhase == AppearanceActionPhase.None) return;
        if (!CanPlayAppearanceActions(view))
        {
            SetAppearanceActionPhase(view, AppearanceActionPhase.None);
            return;
        }
        if (view.ActionPhase == AppearanceActionPhase.AwaitingRelease)
        {
            if (PovCharacterDragItem(view.Gui) != null || PovCharacterDragGo(view.Gui) != null)
                SetAppearanceActionPhase(view, AppearanceActionPhase.None);
            else if (!ZInput.GetKey(KeyCode.Mouse0) && !ZInput.GetKey(KeyCode.Return) &&
                !ZInput.GetKey(KeyCode.KeypadEnter) && !ZInput.GetButton("JoyButtonA"))
                SetAppearanceActionPhase(view, AppearanceActionPhase.Playing);
        }
        if (view.ActionPhase == AppearanceActionPhase.Playing)
            SampleAppearanceCombatInput(view);
    }
}
