using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    private const string FeatureGuideRootName = "InventoryActions_FeatureGuideHudHint";
    private static readonly Color FeatureGuideToggleColor = new(1f, 0.663f, 0.302f, 0.92f);
    private static readonly UnityAction FeatureGuideToggleAction = ToggleFeatureGuideCollapsed;

    private static RectTransform? _featureGuideRoot;
    private static TMP_Text? _featureGuideText;
    private static TMP_Text? _featureGuideTitleText;
    private static RectTransform? _featureGuideToggle;
    private static TMP_Text? _featureGuideToggleArrow;
    private static Button? _featureGuideToggleButton;
    private static Canvas? _featureGuideToggleCanvas;
    private static GraphicRaycaster? _featureGuideToggleRaycaster;
    private static TMP_FontAsset? _featureGuideFont;
    private static Material? _featureGuideFontMaterial;
    private static string _featureGuideExpandedText = "";
    private static float _nextFeatureGuideTextRefreshTime;
    private static float _nextFeatureGuideFontLookupTime;

    private static void UpdateFeatureGuideHud()
    {
        if (!IsFeatureGuideVisible())
        {
            HideFeatureGuideHud();
            return;
        }

        GameObject? hudRootObject = Hud.instance != null ? Hud.instance.m_rootObject : null;
        RectTransform? parent = hudRootObject != null ? hudRootObject.GetComponent<RectTransform>() : null;
        Transform? hotbarTransform = hudRootObject != null ? hudRootObject.transform.Find("HotKeyBar") : null;
        if (hudRootObject == null || parent == null || hotbarTransform == null ||
            !TryResolveFeatureGuideFont(hudRootObject, hotbarTransform))
        {
            HideFeatureGuideHud();
            return;
        }

        EnsureFeatureGuideHud(parent);
        if (_featureGuideRoot == null || _featureGuideTitleText == null || _featureGuideText == null)
        {
            HideFeatureGuideHud();
            return;
        }

        ApplyFeatureGuideFont(_featureGuideText);
        ApplyFeatureGuideFont(_featureGuideTitleText);
        if (_featureGuideToggleArrow != null)
        {
            ApplyFeatureGuideFont(_featureGuideToggleArrow);
        }

        RefreshFeatureGuideText();
        float toggleWidth = ShowControllerFeatureGuideToggle() && _featureGuideToggleArrow != null
            ? ConfigureControllerFeatureGuideLabel(_featureGuideToggleArrow) : FeatureGuideToggleSize;
        SetFeatureGuideActive(LayoutFeatureGuide(parent, _featureGuideRoot, _featureGuideTitleText,
            _featureGuideText, _featureGuideExpandedText, IsFeatureGuideCollapsed(), toggleWidth));
        UpdateFeatureGuideToggleInputLayer();
    }

    private static void EnsureFeatureGuideHud(RectTransform parent)
    {
        if (_featureGuideRoot != null && !IsUnityNull(_featureGuideRoot) && _featureGuideRoot.parent != parent)
        {
            ReleaseFeatureGuideObjects();
        }

        if (_featureGuideRoot != null && !IsUnityNull(_featureGuideRoot))
        {
            return;
        }

        Transform? stale = parent.Find(FeatureGuideRootName);
        if (stale != null)
        {
            stale.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(stale.gameObject);
        }

        GameObject rootObject = new(FeatureGuideRootName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        rootObject.SetActive(false);
        RectTransform root = rootObject.GetComponent<RectTransform>();
        root.SetParent(parent, false);
        root.localScale = Vector3.one;
        root.localRotation = Quaternion.identity;
        root.SetAsLastSibling();
        Image background = rootObject.GetComponent<Image>();
        background.color = FeatureGuideBackgroundColor;
        background.raycastTarget = false;

        TMP_Text guideText = CreateFeatureGuideText("Text", root, TextAlignmentOptions.TopLeft);
        TMP_Text titleText = CreateFeatureGuideText("Title", root, TextAlignmentOptions.Left);
        titleText.textWrappingMode = TextWrappingModes.NoWrap;
        titleText.overflowMode = TextOverflowModes.Truncate;

        GameObject toggleObject = new(
            "Toggle",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button),
            typeof(Canvas),
            typeof(GraphicRaycaster));
        toggleObject.SetActive(false);
        RectTransform toggle = toggleObject.GetComponent<RectTransform>();
        toggle.SetParent(root, false);
        Image hitTarget = toggleObject.GetComponent<Image>();
        hitTarget.color = Color.clear;
        hitTarget.raycastTarget = false;

        Button button = toggleObject.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = hitTarget;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(FeatureGuideToggleAction);
        Canvas toggleCanvas = toggleObject.GetComponent<Canvas>();
        toggleCanvas.overrideSorting = false;
        GraphicRaycaster raycaster = toggleObject.GetComponent<GraphicRaycaster>();
        raycaster.enabled = false;

        TMP_Text arrow = CreateFeatureGuideText("Arrow", toggle, TextAlignmentOptions.Center);
        // Use an ASCII chevron so the game's static font never needs a fallback glyph.
        arrow.text = ">";
        arrow.fontSize = 18f;
        arrow.lineSpacing = 0f;
        arrow.color = FeatureGuideToggleColor;
        toggleObject.SetActive(true);

        _featureGuideRoot = root;
        _featureGuideText = guideText;
        _featureGuideTitleText = titleText;
        _featureGuideToggle = toggle;
        _featureGuideToggleArrow = arrow;
        _featureGuideToggleButton = button;
        _featureGuideToggleCanvas = toggleCanvas;
        _featureGuideToggleRaycaster = raycaster;
        rootObject.SetActive(true);
    }

    private static TMP_Text CreateFeatureGuideText(string name, Transform parent, TextAlignmentOptions alignment)
    {
        // Assign Valheim's font before activation so TMP never looks for the absent LiberationSans fallback.
        GameObject textObject = new(name, typeof(RectTransform));
        textObject.SetActive(false);
        textObject.transform.SetParent(parent, false);
        TMP_Text text = textObject.AddComponent<TextMeshProUGUI>();
        ApplyFeatureGuideFont(text);
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.enableAutoSizing = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.color = FeatureGuideTextColor;
        text.raycastTarget = false;
        textObject.SetActive(true);
        return text;
    }

    private static bool TryResolveFeatureGuideFont(GameObject hudRoot, Transform hotbarTransform)
    {
        if (_featureGuideFont != null && !IsUnityNull(_featureGuideFont))
        {
            return true;
        }

        if (Time.unscaledTime < _nextFeatureGuideFontLookupTime)
        {
            return false;
        }

        _nextFeatureGuideFontLookupTime = Time.unscaledTime + 0.5f;
        TMP_Text? source = FindFeatureGuideFont(hotbarTransform.gameObject) ??
                           FindFeatureGuideFont(InventoryGui.instance != null ? InventoryGui.instance.gameObject : null) ??
                           FindFeatureGuideFont(hudRoot);
        if (source == null || source.font == null || IsUnityNull(source.font))
        {
            return false;
        }

        _featureGuideFont = source.font;
        _featureGuideFontMaterial = source.fontSharedMaterial;
        InvalidateFeatureGuideMeasurement();
        return true;
    }

    private static TMP_Text? FindFeatureGuideFont(GameObject? root)
    {
        if (root == null || IsUnityNull(root))
        {
            return null;
        }

        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(includeInactive: true))
        {
            if (text == null || IsUnityNull(text) || text.font == null || IsUnityNull(text.font) ||
                (_featureGuideRoot != null && !IsUnityNull(_featureGuideRoot) && text.transform.IsChildOf(_featureGuideRoot)) ||
                (text.font.name ?? "").IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            return text;
        }

        return null;
    }

    private static void ApplyFeatureGuideFont(TMP_Text text)
    {
        if (_featureGuideFont == null || IsUnityNull(_featureGuideFont))
        {
            return;
        }

        text.font = _featureGuideFont;
        if (_featureGuideFontMaterial != null && !IsUnityNull(_featureGuideFontMaterial))
        {
            text.fontSharedMaterial = _featureGuideFontMaterial;
        }
    }

    private static void RefreshFeatureGuideText()
    {
        if (_featureGuideText == null ||
            (!string.IsNullOrEmpty(_featureGuideExpandedText) && Time.unscaledTime < _nextFeatureGuideTextRefreshTime))
        {
            return;
        }

        _nextFeatureGuideTextRefreshTime = Time.unscaledTime + 0.25f;
        bool controllerHints = UseInventoryControllerHints();
        string guide = controllerHints ? GetControllerFeatureGuideText() : LocalizeUi(
            "$inventoryactions_feature_guide",
            "<b>InventoryActions quick guide</b>\n<color=#FFA94D>[{favoriteKey} + Left Click]</color> on a player inventory slot:{wrap}Toggle favorite\nWhile looking at a chest, <color=#FFA94D>[Hold {useKey}]</color>: Store matching items nearby.{wrap}Regular favorites keep their default or item target (Off keeps all)\nWhile looking at a chest, <color=#FFA94D>[Hold {restockKey}]</color>:{wrap}Refill favorite stacks from it and nearby chests up to each stack's target\nDrop a held item on <color=#FFA94D>Restock targets</color>:{wrap}Set its favorite-stack target\nDrop a held item on <color=#FFA94D>Auto pickup exclusions / Trash</color>:{wrap}Exclude auto pickup / delete the held quantity");
        if (!controllerHints) guide = AddInventoryButtonGuideHint(guide);
        string favoriteKey = _favoriteModifierKey != null ? GetShortcutDisplayText(_favoriteModifierKey.Value) : "";
        string restockKey = controllerHints ? GetFavoriteRestockControllerDisplay() : GetContainerRestockKeyDisplayText();
        _featureGuideExpandedText = AddFeatureGuideToggleHint(AddTidyPackGuideHint(guide))
            .Replace("{favoriteKey}", string.IsNullOrWhiteSpace(favoriteKey) ? "—" : favoriteKey)
            .Replace("{useKey}", GetFeatureGuideUseKeyDisplayText())
            .Replace("{restockKey}", string.IsNullOrWhiteSpace(restockKey) ? "—" : restockKey)
            .Replace("{favoriteAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonA")))
            .Replace("{menuAction}", GetInventoryControllerActionDisplay("JoyRStick"))
            .Replace("{sortAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonX")))
            .Replace("{rulesAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonY")))
            .Replace("{excludeAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonB")))
            .Replace("{modeAction}", GetInventoryControllerActionDisplay("JoyButtonA"))
            .Replace("{removeAction}", GetInventoryControllerActionDisplay("JoyButtonX"))
            .Replace("{closeAction}", GetInventoryControllerActionDisplay("JoyButtonB"));
    }

    private static string DisplayFeatureGuideBinding(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string GetControllerFeatureGuideText()
    {
        bool korean = string.Equals(Localization.instance?.GetSelectedLanguage(), "Korean", StringComparison.OrdinalIgnoreCase);
        return LocalizeUi("$inventoryactions_feature_guide_controller", korean
            ? "<b>InventoryActions 빠른 가이드</b>\n선택한 칸에서 {menuAction} 짧게: 작업 메뉴{wrap}· ↑↓ 선택 · {modeAction} 실행 · {closeAction} 뒤로\nS 옆 칸(내 인벤토리 마지막 행 / 상자 첫 행)에서{wrap}S 방향키: S 선택 · {modeAction}: 정렬\n선택적 단축키: 선택한 플레이어 칸에서 <color=#FFA94D>[{favoriteAction}]</color>: 즐겨찾기{wrap}· <color=#FFA94D>[{sortAction}]</color>: 선택 중인 인벤토리/상자 정렬\n<color=#FFA94D>[{rulesAction}] / [{excludeAction}]</color>: 보충 대상 / 자동 줍기 제외 열기{wrap}(집어 든 내 아이템이 있으면 등록)\n보조키를 놓고 마지막 표시 플레이어 행에서 방향키 아래:{wrap}보충/제외/휴지통 버튼 · 왼쪽/오른쪽: 켜진 버튼 선택\nAuto: 게임패드에서도 평소 접힘 · 선택한 버튼만 펼침{wrap}· 좌우 이동/이탈 시 이전 버튼 접힘 · On: 항상 펼침 · Off: 숨김\n버튼에서 {modeAction}: 보충/제외 목록 열기 또는 집은 내 아이템 등록{wrap}· 휴지통: 집어 든 수량 삭제\n버튼에서 위: 플레이어 칸{wrap}· 아래: 열린 상자\n상자를 보며 <color=#FFA94D>[{useKey} 길게]</color>: 일치하는 아이템을 주변 상자에 보관.{wrap}일반 즐겨찾기 칸은 기본 또는 개별 목표량을 남김 (끄기는 전량 유지)\n상자를 보며 <color=#FFA94D>[{restockKey} 길게]</color>:{wrap}스택별 목표 수량·빈 칸 보충 모드에 따라 즐겨찾기 보충\n규칙: ↑↓ 행 · ←→ 조작 선택{wrap}· {modeAction} 실행/편집 · {removeAction} 제거 · {closeAction} 닫기\n수량 편집: ↑ 증가 / ↓ 감소{wrap}· {modeAction}/{closeAction} 편집 종료 (자동 저장)"
            : "<b>InventoryActions quick guide</b>\nTap {menuAction} on a selected slot: actions menu;{wrap}↑↓ select, {modeAction} apply, {closeAction} back\nFrom the slot beside S (player bottom row / chest top row),{wrap}press toward S to select it; {modeAction}: sort\nOptional shortcuts on the selected player slot, <color=#FFA94D>[{favoriteAction}]</color>: Favorite{wrap}· <color=#FFA94D>[{sortAction}]</color>: Sort focused inventory/chest\n<color=#FFA94D>[{rulesAction}] / [{excludeAction}]</color>: Restock targets / pickup exclusions{wrap}(register a picked-up player item)\nRelease modifier; D-pad down from the last visible player row:{wrap}Restock / Exclude / Trash; left/right: enabled buttons\nAuto stays collapsed on gamepad: only the selected button expands;{wrap}moving away retracts it. On: always expanded; Off: hidden\n{modeAction}: Open Restock/Exclude or register a held player item;{wrap}Trash: delete the held quantity\nOn buttons, up: player inventory;{wrap}down: open chest\nLook at a chest, <color=#FFA94D>[Hold {useKey}]</color>: Store matching items nearby.{wrap}Regular favorites keep their default or item target (Off keeps all)\nLook at a chest, <color=#FFA94D>[Hold {restockKey}]</color>:{wrap}Refill favorites using per-stack targets and empty-slot modes\nRules: ↑↓ rows; ←→ controls;{wrap}{modeAction} use/edit; {removeAction} remove; {closeAction} close\nQuantity edit: ↑ increase / ↓ decrease;{wrap}{modeAction}/{closeAction} finish (auto-saved)");
    }

    private static string GetFeatureGuideUseKeyDisplayText()
    {
        string action = ZInput.IsGamepadActive() ? "JoyUse" : "Use";
        try
        {
            if (Localization.instance != null)
            {
                string localized = Localization.instance.GetBoundKeyString(action, true);
                if (!string.IsNullOrWhiteSpace(localized))
                {
                    return localized;
                }
            }
        }
        catch
        {
            // Fall through to the raw binding lookup.
        }

        try
        {
            string display = ZInput.instance != null ? ZInput.instance.GetBoundKeyString(action, true) : "";
            return string.IsNullOrWhiteSpace(display) ? "E" : display;
        }
        catch
        {
            return "E";
        }
    }

    private static void LayoutFeatureGuideToggle(bool collapsed, float headerHeight, float width, float toggleWidth)
    {
        if (_featureGuideToggle == null || _featureGuideToggleArrow == null)
        {
            return;
        }

        RectTransform toggle = _featureGuideToggle;
        toggle.anchorMin = toggle.anchorMax = new Vector2(0f, 1f);
        toggle.pivot = new Vector2(0f, 1f);
        toggle.anchoredPosition = new Vector2(Mathf.Max(0f, width - toggleWidth - FeatureGuideToggleInset),
            -FeatureGuideVerticalPadding - (headerHeight - FeatureGuideToggleSize) * 0.5f);
        toggle.sizeDelta = new Vector2(toggleWidth, FeatureGuideToggleSize);
        toggle.localScale = Vector3.one;
        toggle.localRotation = Quaternion.identity;
        toggle.SetAsLastSibling();

        RectTransform arrow = _featureGuideToggleArrow.rectTransform;
        arrow.anchorMin = Vector2.zero;
        arrow.anchorMax = Vector2.one;
        arrow.pivot = new Vector2(0.5f, 0.5f);
        arrow.offsetMin = arrow.offsetMax = Vector2.zero;
        arrow.localScale = Vector3.one;
        bool controller = ShowControllerFeatureGuideToggle();
        if (!controller)
        {
            _featureGuideToggleArrow.text = ">";
            _featureGuideToggleArrow.fontSize = 18f;
        }
        arrow.localRotation = controller ? Quaternion.identity : collapsed
            ? Quaternion.Euler(0f, 0f, -90f)
            : Quaternion.Euler(0f, 0f, 90f);
    }

    private static void InvalidateFeatureGuideTextAndMeasurements()
    {
        _nextFeatureGuideTextRefreshTime = 0f;
        _featureGuideExpandedText = "";
        InvalidateFeatureGuideMeasurement();
    }

    private static void UpdateFeatureGuideToggleInputLayer()
    {
        if (_featureGuideToggle == null || IsUnityNull(_featureGuideToggle) ||
            _featureGuideToggleButton == null || IsUnityNull(_featureGuideToggleButton) ||
            _featureGuideToggleCanvas == null || IsUnityNull(_featureGuideToggleCanvas) ||
            _featureGuideToggleRaycaster == null || IsUnityNull(_featureGuideToggleRaycaster))
        {
            return;
        }

        bool inventoryVisible = InventoryGui.IsVisible();
        bool canInteract = CanInteractWithFeatureGuideToggle();
        Canvas? inventoryCanvas = inventoryVisible && InventoryGui.instance != null
            ? InventoryGui.instance.GetComponentInParent<Canvas>()
            : null;
        Canvas? sortingSource = inventoryCanvas != null && inventoryCanvas.overrideSorting
            ? inventoryCanvas
            : inventoryCanvas?.rootCanvas;
        bool elevate = inventoryVisible && canInteract && sortingSource != null && !IsUnityNull(sortingSource);
        _featureGuideToggleCanvas.overrideSorting = elevate;
        if (elevate)
        {
            _featureGuideToggleCanvas.sortingLayerID = sortingSource!.sortingLayerID;
            _featureGuideToggleCanvas.sortingOrder = Math.Min(short.MaxValue, sortingSource.sortingOrder + 1);
        }

        bool enabled = inventoryVisible ? elevate : canInteract;
        _featureGuideToggleRaycaster.enabled = enabled;
        _featureGuideToggleButton.interactable = enabled;
        Image? hitTarget = _featureGuideToggle.GetComponent<Image>();
        if (hitTarget != null)
        {
            hitTarget.raycastTarget = enabled;
        }
    }

    private static bool CanInteractWithFeatureGuideToggle()
    {
        if (_featureGuideRoot == null || IsUnityNull(_featureGuideRoot) ||
            !_featureGuideRoot.gameObject.activeInHierarchy ||
            _featureGuideToggle == null || IsUnityNull(_featureGuideToggle) ||
            !_featureGuideToggle.gameObject.activeInHierarchy)
        {
            return false;
        }

        if (!InventoryGui.IsVisible())
        {
            return true;
        }

        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || gui.m_dragGo != null || gui.m_dragItem != null || IsItemRuleInputBlocked())
        {
            return false;
        }

        return (gui.m_splitDialog == null || !gui.m_splitDialog.IsActive) &&
               !IsActiveFeatureGuideDialog(gui.m_variantDialog) &&
               !IsActiveFeatureGuideDialog(gui.m_skillsDialog) &&
               !IsActiveFeatureGuideDialog(gui.m_textsDialog) &&
               !IsActiveFeatureGuideDialog(gui.m_achievementsPanel) &&
               !IsActiveFeatureGuideObject(gui.m_trophiesPanel) &&
               !IsActiveFeatureGuideObject(Runtime.TrashConfirmDialog);
    }

    private static bool IsActiveFeatureGuideDialog(Component? dialog) =>
        dialog != null && !IsUnityNull(dialog) && dialog.gameObject.activeInHierarchy;

    private static bool IsActiveFeatureGuideObject(GameObject? gameObject) =>
        gameObject != null && !IsUnityNull(gameObject) && gameObject.activeInHierarchy;

    private static void HideFeatureGuideHud()
    {
        SetFeatureGuideActive(false);
        UpdateFeatureGuideToggleInputLayer();
    }

    private static void SetFeatureGuideActive(bool active)
    {
        if (_featureGuideRoot != null && !IsUnityNull(_featureGuideRoot) &&
            _featureGuideRoot.gameObject.activeSelf != active)
        {
            _featureGuideRoot.gameObject.SetActive(active);
        }
    }

    private static void DestroyFeatureGuideHud()
    {
        ReleaseFeatureGuideObjects();
        _featureGuideFont = null;
        _featureGuideFontMaterial = null;
        _featureGuideExpandedText = "";
        _nextFeatureGuideTextRefreshTime = 0f;
        _nextFeatureGuideFontLookupTime = 0f;
        InvalidateFeatureGuideMeasurement();
    }

    private static void ReleaseFeatureGuideObjects()
    {
        if (_featureGuideToggleButton != null && !IsUnityNull(_featureGuideToggleButton))
        {
            _featureGuideToggleButton.onClick.RemoveListener(FeatureGuideToggleAction);
        }

        if (_featureGuideRoot != null && !IsUnityNull(_featureGuideRoot))
        {
            _featureGuideRoot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_featureGuideRoot.gameObject);
        }

        _featureGuideRoot = null;
        _featureGuideText = null;
        _featureGuideTitleText = null;
        _featureGuideToggle = null;
        _featureGuideToggleArrow = null;
        _featureGuideToggleButton = null;
        _featureGuideToggleCanvas = null;
        _featureGuideToggleRaycaster = null;
    }
}
