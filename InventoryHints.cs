using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const float MouseWheelHintScale = 2f;
    private const float FeatureGuideMaxContentWidth = 500f;
    private const float FeatureGuideMinimumSideContentWidth = 320f;
    private const float FeatureGuideFallbackContentHeight = 176f;
    private const float FeatureGuideGap = 12f;
    private const float FeatureGuideHorizontalPadding = 10f;
    private const float FeatureGuideVerticalPadding = 8f;
    private const float FeatureGuideToggleSize = 24f;
    private const float FeatureGuideToggleInset = 4f;
    private const float FeatureGuideToggleGap = 4f;
    private const float HotbarSwitchHintIconSize = 14f;
    private const float HotbarSwitchHintIconGap = 4f;
    private const float HotbarSwitchHintHorizontalPadding = 4f;
    private const float HotbarSwitchHintMinimumTextWidth = 72f;
    private const float HotbarSwitchHintMinimumWidth =
        HotbarSwitchHintIconSize +
        HotbarSwitchHintIconGap +
        HotbarSwitchHintMinimumTextWidth +
        HotbarSwitchHintHorizontalPadding * 2f;
    private const float HotbarSwitchHintMaximumWidth = 280f;
    private const float HotbarSwitchHintHeight = 38f;
    private const float HotbarSwitchHintGap = 8f;
    private const string HotbarSwitchHintRootName = "InventorySlots_HotbarSwitchHudHint";
    private const string HotbarSwitchHintIconName = "DirectionIcon";
    private const string HotbarSwitchHintTextName = "Label";

    private static readonly Color FeatureGuideBackgroundColor = new(0.055f, 0.035f, 0.025f, 0.64f);
    private static readonly Color FeatureGuideToggleColor = new(1f, 0.663f, 0.302f, 0.92f);
    private static readonly Vector3[] HotbarElementWorldCorners = new Vector3[4];
    private static readonly Vector3[] InventoryWheelHintWorldCorners = new Vector3[4];

    // Other HUDs can move or replace our nodes. A binding only needs to be
    // rediscovered when the hierarchy changes; names alone have no Unity event.
    private sealed class HudHintHierarchy : MonoBehaviour
    {
        internal static int Revision;
        private void OnTransformChildrenChanged() => Revision++;
        internal static void Watch(RectTransform parent)
        {
            if (!parent.TryGetComponent<HudHintHierarchy>(out _))
                parent.gameObject.AddComponent<HudHintHierarchy>();
        }
    }

    private static bool ShouldInspectHudHintHierarchy(RectTransform parent)
    {
        bool newHud = TooltipUi.HudHintParent != parent;
        if (newHud)
        {
            TooltipUi.HudHintParent = parent;
            HudHintHierarchy.Watch(parent);
        }
        if (!newHud && HudHintHierarchy.Revision == TooltipUi.HudHintHierarchyRevision &&
            TooltipUi.HudHintLanguage == _uiLocalizationVersion &&
            Time.unscaledTime < TooltipUi.NextHudHintAudit) return false;

        TooltipUi.HudHintHierarchyRevision = HudHintHierarchy.Revision;
        TooltipUi.HudHintLanguage = _uiLocalizationVersion;
        TooltipUi.NextHudHintAudit = Time.unscaledTime + 1f;
        return true;
    }

    private static void UpdateInventorySideHints(InventoryGrid playerGrid, Vector3 origin, float elementSpace, int totalRegularRows)
    {
        if (playerGrid?.m_gridRoot == null || !InventoryGui.IsVisible())
        {
            HideInventorySideHints();
            return;
        }

        UpdateInventoryWheelHint(playerGrid, origin, elementSpace, totalRegularRows);
    }

    private static void UpdateHotbarSwitchHud()
    {
        GameObject? hudRoot = Hud.instance != null ? Hud.instance.m_rootObject : null;
        if (hudRoot == null)
        {
            SetHintActive(TooltipUi.HotbarSwitchHudHint, false);
            SetHintActive(TooltipUi.FeatureGuideHudHint, false);
            UpdateFeatureGuideToggleInputLayer();
            return;
        }

        RectTransform? parent = hudRoot.transform as RectTransform;
        if (parent == null)
        {
            SetHintActive(TooltipUi.HotbarSwitchHudHint, false);
            SetHintActive(TooltipUi.FeatureGuideHudHint, false);
            UpdateFeatureGuideToggleInputLayer();
            return;
        }

        bool inspect = ShouldInspectHudHintHierarchy(parent);
        string caption = _showHotbarSwitchHint?.Value == Toggle.On ? GetHotbarSwitchHintCaption() : "";
        if (caption.Length != 0)
        {
            RectTransform? root = TooltipUi.HotbarSwitchHudHint;
            TMP_Text? text = TooltipUi.HotbarSwitchHudHintText;
            if (inspect || root == null || !root.gameObject.activeSelf || text == null || !text.gameObject.activeSelf || text.font == null)
            {
                root = EnsureHotbarSwitchHud(parent);
                text = TooltipUi.HotbarSwitchHudHintText;
                HudHintHierarchy.Watch(root);
                SetHintActive(root, true);
            }
            Transform? hotKeyBarTransform = parent.Find("HotKeyBar");
            LayoutHotbarSwitchHint(root, text!, caption, inspect);
            SetLocalPositionIfChanged(root, ResolveHotbarSwitchHintPosition(parent, hotKeyBarTransform));
        }
        else
        {
            SetHintActive(TooltipUi.HotbarSwitchHudHint, false);
        }

        UpdateFeatureGuideHud(parent, inspect);
    }

    private static RectTransform EnsureHotbarSwitchHud(RectTransform parent)
    {
        RectTransform? root = TooltipUi.HotbarSwitchHudHint;
        if (root == null ||
            IsUnityNull(root) ||
            root.parent != parent ||
            !string.Equals(root.name, HotbarSwitchHintRootName, StringComparison.Ordinal))
        {
            if (root != null && !IsUnityNull(root))
            {
                SetHintActive(root, false);
            }

            root = null;
        }

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (!string.Equals(child.name, HotbarSwitchHintRootName, StringComparison.Ordinal))
            {
                continue;
            }

            RectTransform? candidate = child.GetComponent<RectTransform>();
            if (root == null && candidate != null)
            {
                root = candidate;
                continue;
            }

            if (candidate == root)
            {
                continue;
            }

            child.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(child.gameObject);
        }

        bool refreshSiblingOrder = root == null || !root.gameObject.activeSelf;
        if (root == null)
        {
            GameObject rootObject = new(HotbarSwitchHintRootName, typeof(RectTransform));
            rootObject.SetActive(false);
            root = rootObject.GetComponent<RectTransform>();
            root.SetParent(parent, false);
        }

        TMP_Text? legacyRootText = root.GetComponent<TMP_Text>();
        if (legacyRootText != null)
        {
            legacyRootText.enabled = false;
            legacyRootText.raycastTarget = false;
            UnityEngine.Object.Destroy(legacyRootText);
        }

        TMP_Text? text = null;
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Transform child = root.GetChild(i);
            if (!string.Equals(child.name, HotbarSwitchHintTextName, StringComparison.Ordinal))
            {
                continue;
            }

            TMP_Text? candidate = child.GetComponent<TMP_Text>();
            if (text == null && candidate != null)
            {
                text = candidate;
                continue;
            }

            child.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(child.gameObject);
        }

        if (text == null)
        {
            CreateTextRect(HotbarSwitchHintTextName, root, out text);
        }

        if (!text.gameObject.activeSelf)
        {
            text.gameObject.SetActive(true);
        }

        if (text.font == null || IsUnityNull(text.font))
        {
            ApplyDefaultFontAsset(text);
        }

        text.raycastTarget = false;
        if (refreshSiblingOrder)
        {
            root.SetAsLastSibling();
        }

        TooltipUi.HotbarSwitchHudHint = root;
        TooltipUi.HotbarSwitchHudHintText = text;
        return root;
    }

    private static Vector3 ResolveHotbarSwitchHintPosition(
        RectTransform parent,
        Transform? hotKeyBarTransform)
    {
        Vector3 hotbarOrigin = hotKeyBarTransform != null ? hotKeyBarTransform.localPosition : Vector3.zero;
        HotkeyBar? hotbar = hotKeyBarTransform != null
            ? hotKeyBarTransform.GetComponent<HotkeyBar>()
            : null;
        float hotbarRight = hotbarOrigin.x + InventoryWidth * (hotbar != null ? hotbar.m_elementSpace : 70f);
        if (hotbar?.m_elements != null && hotbar.m_elements.Count >= InventoryWidth)
        {
            HotkeyBar.ElementData? lastElement = hotbar.m_elements[InventoryWidth - 1];
            GameObject? lastElementObject = lastElement?.m_go;
            RectTransform? lastElementRect = lastElementObject != null
                ? lastElementObject.transform as RectTransform
                : null;
            if (lastElementRect != null)
            {
                lastElementRect.GetWorldCorners(HotbarElementWorldCorners);
                float measuredRight = float.NegativeInfinity;
                for (int i = 0; i < HotbarElementWorldCorners.Length; i++)
                {
                    float localX = parent
                        .InverseTransformPoint(HotbarElementWorldCorners[i])
                        .x;
                    measuredRight = Mathf.Max(measuredRight, localX);
                }

                if (IsFiniteUiCoordinate(measuredRight))
                {
                    hotbarRight = measuredRight;
                }
            }
        }

        return new Vector3(
            Mathf.Round(hotbarRight + HotbarSwitchHintGap + HotbarSwitchHintOffset.x),
            Mathf.Round(hotbarOrigin.y + HotbarSwitchHintOffset.y),
            hotbarOrigin.z);
    }

    private static bool IsFiniteUiCoordinate(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);

    private static void SetLocalPositionIfChanged(RectTransform rect, Vector3 position)
    {
        if ((rect.localPosition - position).sqrMagnitude > 0.001f)
        {
            rect.localPosition = position;
        }
    }

    private static void LayoutHotbarSwitchHint(
        RectTransform root,
        TMP_Text text,
        string value,
        bool inspect)
    {
        Vector2 baseSize = GetHotbarSwitchHintBaseSize();
        Image icon = EnsureHotbarSwitchHintIcon(root, inspect, out bool iconChanged);
        int fontId = text.font != null && !IsUnityNull(text.font)
            ? text.font.GetInstanceID()
            : 0;
        int rootId = root.GetInstanceID();
        int textId = text.GetInstanceID();
        bool layoutChanged =
            iconChanged ||
            !string.Equals(TooltipUi.HotbarSwitchHudLayoutText, value, StringComparison.Ordinal) ||
            !string.Equals(text.text, value, StringComparison.Ordinal) ||
            !text.enabled ||
            TooltipUi.HotbarSwitchHudLayoutFontId != fontId ||
            TooltipUi.HotbarSwitchHudLayoutRootId != rootId ||
            TooltipUi.HotbarSwitchHudLayoutTextId != textId ||
            !IsUsableUiMeasurement(root.sizeDelta.x) ||
            !IsUsableUiMeasurement(root.sizeDelta.y);
        if (!layoutChanged)
        {
            return;
        }

        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0f, 0.5f);
        root.localScale = Vector3.one;
        root.localRotation = Quaternion.identity;

        if (!string.Equals(text.text, value, StringComparison.Ordinal))
        {
            text.text = value;
        }

        text.fontSize = HotbarSwitchHintFontSize;
        text.lineSpacing = 0f;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = HotbarSwitchHintColor;
        text.margin = Vector4.zero;
        text.enableAutoSizing = false;
        text.enabled = true;

        Vector2 preferred = text.GetPreferredValues(value ?? "");
        float naturalTextWidth = IsUsableUiMeasurement(preferred.x)
            ? Mathf.Ceil(preferred.x) + 1f
            : baseSize.x - HotbarSwitchHintIconSize - HotbarSwitchHintIconGap;
        float desiredWidth =
            naturalTextWidth +
            HotbarSwitchHintIconSize +
            HotbarSwitchHintIconGap +
            HotbarSwitchHintHorizontalPadding * 2f;
        float resolvedWidth = Mathf.Ceil(Mathf.Clamp(
            desiredWidth,
            baseSize.x,
            HotbarSwitchHintMaximumWidth));
        float renderedTextWidth = Mathf.Min(
            naturalTextWidth,
            Mathf.Max(1f, resolvedWidth -
            HotbarSwitchHintHorizontalPadding * 2f -
            HotbarSwitchHintIconSize -
            HotbarSwitchHintIconGap));
        float groupWidth =
            HotbarSwitchHintIconSize +
            HotbarSwitchHintIconGap +
            renderedTextWidth;
        float groupLeft = Mathf.Round((resolvedWidth - groupWidth) * 0.5f);

        root.sizeDelta = new Vector2(resolvedWidth, baseSize.y);
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.offsetMin = new Vector2(
            groupLeft + HotbarSwitchHintIconSize + HotbarSwitchHintIconGap,
            0f);
        textRect.offsetMax = new Vector2(-groupLeft, 0f);
        textRect.localScale = Vector3.one;
        textRect.localRotation = Quaternion.identity;

        RectTransform iconRect = icon.rectTransform;
        iconRect.anchorMin = new Vector2(0f, 0.5f);
        iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = new Vector2(
            groupLeft + HotbarSwitchHintIconSize * 0.5f,
            0f);
        iconRect.sizeDelta = new Vector2(
            HotbarSwitchHintIconSize,
            HotbarSwitchHintIconSize);
        iconRect.localScale = Vector3.one;
        iconRect.localRotation = Quaternion.Euler(0f, 0f, 90f);
        icon.color = HotbarSwitchHintColor;
        text.ForceMeshUpdate(ignoreActiveState: false, forceTextReparsing: true);

        TooltipUi.HotbarSwitchHudLayoutText = value ?? "";
        TooltipUi.HotbarSwitchHudLayoutFontId = fontId;
        TooltipUi.HotbarSwitchHudLayoutRootId = rootId;
        TooltipUi.HotbarSwitchHudLayoutTextId = textId;
    }

    private static Vector2 GetHotbarSwitchHintBaseSize() =>
        new(HotbarSwitchHintMinimumWidth, HotbarSwitchHintHeight);

    private static Image EnsureHotbarSwitchHintIcon(RectTransform root, bool inspect, out bool changed)
    {
        changed = false;
        Image? cached = TooltipUi.HotbarSwitchHudIcon;
        Image? icon = !inspect && cached != null && cached.transform.parent == root ? cached : null;
        for (int i = icon == null ? root.childCount - 1 : -1; i >= 0; i--)
        {
            Transform child = root.GetChild(i);
            if (!string.Equals(child.name, HotbarSwitchHintIconName, StringComparison.Ordinal))
            {
                continue;
            }

            Image? candidate = child.GetComponent<Image>();
            if (icon == null && candidate != null)
            {
                icon = candidate;
                continue;
            }

            child.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(child.gameObject);
            changed = true;
        }

        if (icon == null)
        {
            GameObject iconObject = new(HotbarSwitchHintIconName, typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(root, false);
            icon = iconObject.GetComponent<Image>();
            changed = true;
        }
        changed |= icon != cached;
        TooltipUi.HotbarSwitchHudIcon = icon;

        if (!icon.gameObject.activeSelf)
        {
            icon.gameObject.SetActive(true);
            changed = true;
        }

        Sprite triangle = GetTriangleUiSprite();
        if (icon.sprite != triangle)
        {
            icon.sprite = triangle;
            changed = true;
        }

        if (!icon.preserveAspect)
        {
            icon.preserveAspect = true;
            changed = true;
        }

        if (icon.raycastTarget)
        {
            icon.raycastTarget = false;
            changed = true;
        }

        return icon;
    }

    private static void UpdateFeatureGuideHud(RectTransform parent, bool inspect)
    {
        bool visible = IsFeatureGuideVisible();
        if (!visible)
        {
            SetHintActive(TooltipUi.FeatureGuideHudHint, false);
            UpdateFeatureGuideToggleInputLayer();
            return;
        }

        if (inspect || TooltipUi.FeatureGuideHudHint == null || !TooltipUi.FeatureGuideHudHint.gameObject.activeSelf ||
            TooltipUi.FeatureGuideHudTitleText == null || TooltipUi.FeatureGuideHudHintText == null ||
            TooltipUi.FeatureGuideToggle == null || TooltipUi.FeatureGuideToggleChord == null ||
            TooltipUi.FeatureGuideToggleIcon == null || TooltipUi.FeatureGuideToggleCanvas == null ||
            TooltipUi.FeatureGuideToggleRaycaster == null)
        {
            EnsureFeatureGuideHud(parent);
            HudHintHierarchy.Watch(TooltipUi.FeatureGuideHudHint!);
            HudHintHierarchy.Watch(TooltipUi.FeatureGuideToggle!);
        }
        if (TooltipUi.FeatureGuideHudHint == null ||
            TooltipUi.FeatureGuideHudTitleText == null ||
            TooltipUi.FeatureGuideHudHintText == null)
        {
            return;
        }

        TMP_Text titleText = TooltipUi.FeatureGuideHudTitleText;
        TMP_Text bodyText = TooltipUi.FeatureGuideHudHintText;
        ConfigureFeatureGuideText(titleText, TextWrappingModes.NoWrap);
        ConfigureFeatureGuideText(bodyText, TextWrappingModes.Normal);
        RefreshFeatureGuideText(titleText, bodyText);
        RefreshFeatureGuideMeasurementCache(titleText, bodyText);

        bool collapsed = IsFeatureGuideCollapsed();
        float toggleWidth = ShowControllerFeatureGuideToggle() && TooltipUi.FeatureGuideToggleChord != null
            ? ConfigureControllerFeatureGuideLabel(TooltipUi.FeatureGuideToggleChord) : FeatureGuideToggleSize;
        float desiredTextWidth = Mathf.Clamp(
            TooltipUi.FeatureGuideNaturalWidth,
            FeatureGuideMinimumSideContentWidth,
            FeatureGuideMaxContentWidth);
        float minimumHeaderOuterWidth =
            FeatureGuideHorizontalPadding +
            TooltipUi.FeatureGuideTitleWidth +
            FeatureGuideToggleGap +
            toggleWidth +
            FeatureGuideToggleInset;
        float desiredExpandedOuterWidth = Mathf.Max(
            desiredTextWidth + FeatureGuideHorizontalPadding * 2f,
            minimumHeaderOuterWidth);
        if (!TryGetFeatureGuideArea(parent, out Rect guideArea) ||
            guideArea.width < Mathf.Max(160f, toggleWidth + 36f) || guideArea.height < 48f)
        {
            SetHintActive(TooltipUi.FeatureGuideHudHint, false);
            UpdateFeatureGuideToggleInputLayer();
            return;
        }
        float expandedOuterWidth = Mathf.Min(desiredExpandedOuterWidth, guideArea.width);

        float expandedBodyWidth = Mathf.Max(
            1f,
            expandedOuterWidth - FeatureGuideHorizontalPadding * 2f);
        float measuredExpandedBodyHeight = GetFeatureGuideExpandedBodyHeight(
            bodyText,
            expandedBodyWidth);
        float headerHeight = Mathf.Max(
            TooltipUi.FeatureGuideTitleHeight,
            FeatureGuideToggleSize);
        float maximumBodyHeight = Mathf.Max(
            1f, guideArea.height - headerHeight - FeatureGuideVerticalPadding * 2f);
        float expandedBodyHeight = Mathf.Min(measuredExpandedBodyHeight, maximumBodyHeight);

        bodyText.overflowMode = expandedBodyHeight + 0.1f < measuredExpandedBodyHeight
            ? TextOverflowModes.Truncate
            : TextOverflowModes.Overflow;
        float expandedOuterHeight =
            headerHeight +
            expandedBodyHeight +
            FeatureGuideVerticalPadding * 2f;

        float collapsedOuterWidth = Mathf.Min(
            expandedOuterWidth,
            Mathf.Max(1f, minimumHeaderOuterWidth));
        float collapsedOuterHeight = headerHeight + FeatureGuideVerticalPadding * 2f;
        float actualOuterWidth = collapsed ? collapsedOuterWidth : expandedOuterWidth;
        float actualOuterHeight = collapsed ? collapsedOuterHeight : expandedOuterHeight;
        float availableTitleWidth = Mathf.Max(
            1f,
            actualOuterWidth -
            FeatureGuideHorizontalPadding -
            FeatureGuideToggleGap -
            toggleWidth -
            FeatureGuideToggleInset);
        float renderedTitleWidth = Mathf.Min(
            TooltipUi.FeatureGuideTitleWidth,
            availableTitleWidth);

        TooltipUi.FeatureGuideHudHint.anchorMin = new Vector2(0.5f, 0.5f);
        TooltipUi.FeatureGuideHudHint.anchorMax = new Vector2(0.5f, 0.5f);
        TooltipUi.FeatureGuideHudHint.pivot = new Vector2(1f, 1f);
        TooltipUi.FeatureGuideHudHint.localPosition = new Vector3(
            guideArea.xMax,
            guideArea.yMax,
            0f);
        TooltipUi.FeatureGuideHudHint.sizeDelta = new Vector2(
            actualOuterWidth,
            actualOuterHeight);

        RectTransform titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(0f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(
            FeatureGuideHorizontalPadding,
            -FeatureGuideVerticalPadding -
            (headerHeight - TooltipUi.FeatureGuideTitleHeight) * 0.5f);
        titleRect.sizeDelta = new Vector2(
            renderedTitleWidth,
            TooltipUi.FeatureGuideTitleHeight);
        titleText.overflowMode = renderedTitleWidth + 0.1f < TooltipUi.FeatureGuideTitleWidth
            ? TextOverflowModes.Truncate
            : TextOverflowModes.Overflow;

        RectTransform bodyRect = bodyText.rectTransform;
        bodyRect.anchorMin = new Vector2(0f, 1f);
        bodyRect.anchorMax = new Vector2(0f, 1f);
        bodyRect.pivot = new Vector2(0f, 1f);
        bodyRect.anchoredPosition = new Vector2(
            FeatureGuideHorizontalPadding,
            -FeatureGuideVerticalPadding - headerHeight);
        bodyRect.sizeDelta = new Vector2(expandedBodyWidth, expandedBodyHeight);
        bodyText.gameObject.SetActive(!collapsed);

        LayoutFeatureGuideToggle(collapsed, headerHeight, actualOuterWidth, toggleWidth);
        SetHintActive(TooltipUi.FeatureGuideHudHint, true);
        UpdateFeatureGuideToggleInputLayer();
    }

    private static void ConfigureFeatureGuideText(TMP_Text text, TextWrappingModes wrappingMode)
    {
        text.alignment = TextAlignmentOptions.TopLeft;
        text.textWrappingMode = wrappingMode;
        text.enableAutoSizing = false;
        text.fontSize = 12f;
        text.lineSpacing = -3f;
        text.color = new Color(0.78f, 0.88f, 0.94f, 0.92f);
    }

    private static void RefreshFeatureGuideText(TMP_Text title, TMP_Text body)
    {
        if (string.IsNullOrEmpty(TooltipUi.FeatureGuideExpandedText) ||
            Time.unscaledTime >= TooltipUi.NextFeatureGuideTextRefreshTime)
        {
            TooltipUi.NextFeatureGuideTextRefreshTime = Time.unscaledTime + 0.25f;
            bool controllerHints = UseInventoryControllerHints();
            string guide = controllerHints ? GetControllerFeatureGuideText() : LocalizeUi(
                "$inventoryslots_feature_guide",
                "<b>InventorySlots quick guide</b>\n<color=#FFA94D>[{tooltipKey}]</color> over an inventory or chest item, or a crafting recipe: Pin tooltip\n<color=#FFA94D>[{favoriteKey}]</color> over an inventory slot or crafting recipe: Toggle favorite\nWhile looking at a chest, <color=#FFA94D>[Hold {useKey}]</color>: Store matching items nearby. Regular favorites keep their default or item target (Off keeps all)\nWhile looking at a chest, <color=#FFA94D>[Hold {restockKey}]</color>: Refill existing favorite stacks from nearby chests up to each stack's target\nCustom slots and rules: <color=#FFA94D>config/InventorySlots/InventorySlots.yml</color>");
            if (!controllerHints)
            {
                if (ShowEncyclopedia && _codexLookupKey.Value.MainKey != KeyCode.None)
                {
                    guide += "\n" + LocalizeUi("$inventoryslots_feature_guide_codex_lookup",
                        "Hover over an inventory or chest item and press <color=#FFA94D>[{key}]</color> to open its Codex entry.")
                        .Replace("{key}", _codexLookupKey.Value.GetDisplayText());
                }
                guide = AddInventoryButtonGuideHint(guide);
            }
            if (!controllerHints && ItemLinksEnabled)
            {
                string shareHint = "\n" + LocalizeUi("$inventoryslots_feature_guide_chat_share",
                    "Share in chat: Pin an inventory/chest item tooltip → Click the chat button at the tooltip's top right → Press Enter to send");
                // Keep sharing beside pinning, including in older external translations.
                // Key placeholders are replaced below, after locating the pinning line.
                int tooltipKey = guide.IndexOf("{tooltipKey}", StringComparison.Ordinal);
                int tooltipLineEnd = tooltipKey >= 0 ? guide.IndexOf('\n', tooltipKey) : -1;
                guide = tooltipLineEnd >= 0 ? guide.Insert(tooltipLineEnd, shareHint) : guide + shareHint;
            }
            if (HasExternalMultiUserChestActive)
            {
                string notice = UsesVanillaContainerProtocol
                    ? LocalizeUi("$inventoryslots_feature_guide_muc_server_required",
                        "External MultiUserChest limits area Quick Stack/Restock support. The recommended built-in alternative requires InventorySlots on the server and all clients.")
                    : LocalizeUi("$inventoryslots_feature_guide_muc",
                        "External MultiUserChest limits area Quick Stack/Restock support. Recommended: disable external MUC and use InventorySlots' Enable Multi User Chest.");
                guide += "\n<color=#FFA94D>" + notice + "</color>";
            }
            TooltipUi.FeatureGuideExpandedText = AddFeatureGuideToggleHint(AddTidyPackGuideHint(guide))
                .Replace("{tooltipKey}", GetPinnedTooltipKeyDisplayText())
                .Replace("{favoriteKey}", GetFavoriteKeyHintDisplayText())
                .Replace("{useKey}", GetContainerQuickStackKeyDisplayText())
                .Replace("{restockKey}", controllerHints ? DisplayFeatureGuideBinding(GetFavoriteRestockControllerDisplay()) : GetContainerRestockKeyDisplayText())
                .Replace("{favoriteAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonA")))
                .Replace("{menuAction}", GetInventoryControllerActionDisplay("JoyRStick"))
                .Replace("{sortAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonX")))
                .Replace("{rulesAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonY")))
                .Replace("{excludeAction}", DisplayFeatureGuideBinding(GetInventoryControllerChordDisplay("JoyButtonB")))
                .Replace("{modeAction}", GetInventoryControllerActionDisplay("JoyButtonA"))
                .Replace("{removeAction}", GetInventoryControllerActionDisplay("JoyButtonX"))
                .Replace("{closeAction}", GetInventoryControllerActionDisplay("JoyButtonB"));
        }

        string titleValue = GetFeatureGuideTitle(TooltipUi.FeatureGuideExpandedText);
        string bodyValue = GetFeatureGuideBody(TooltipUi.FeatureGuideExpandedText);
        if (!string.Equals(title.text, titleValue, StringComparison.Ordinal))
        {
            title.text = titleValue;
        }
        if (!string.Equals(body.text, bodyValue, StringComparison.Ordinal))
        {
            body.text = bodyValue;
        }
    }

    private static string DisplayFeatureGuideBinding(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string GetControllerFeatureGuideText()
    {
        bool korean = string.Equals(Localization.instance?.GetSelectedLanguage(), "Korean", StringComparison.OrdinalIgnoreCase);
        return LocalizeUi("$inventoryslots_feature_guide_controller", korean
            ? "<b>InventorySlots 빠른 가이드</b>\n선택한 칸에서 {menuAction} 짧게: 작업 메뉴 · ↑↓ 선택 · {modeAction} 실행 · {closeAction} 뒤로\nS 옆 칸(내 인벤토리 마지막 행 / 상자 첫 행)에서 S 방향키: S 선택 · {modeAction}: 정렬\n선택적 단축키: 선택한 플레이어 칸에서 <color=#FFA94D>[{favoriteAction}]</color>: 즐겨찾기 · <color=#FFA94D>[{sortAction}]</color>: 선택 중인 인벤토리/상자 정렬\n<color=#FFA94D>[{rulesAction}] / [{excludeAction}]</color>: 보충 대상 / 자동 줍기 제외 열기 (집어 든 내 아이템이 있으면 등록)\n보조키를 놓고 마지막 표시 플레이어 행에서 방향키 아래: 보충/제외/휴지통 버튼 · 왼쪽/오른쪽: 켜진 버튼 선택\nAuto: 게임패드에서도 평소 접힘 · 선택한 버튼만 펼침 · 좌우 이동/이탈 시 이전 버튼 접힘 · On: 항상 펼침 · Off: 숨김\n버튼에서 {modeAction}: 보충/제외 목록 열기 또는 집은 내 아이템 등록 · 휴지통: 집어 든 수량 삭제\n버튼에서 위: 플레이어 칸 · 아래: 열린 상자\n상자를 보며 <color=#FFA94D>[{useKey} 길게]</color>: 일치하는 아이템을 주변 상자에 보관. 일반 즐겨찾기 칸은 기본 또는 개별 목표량을 남김 (끄기는 전량 유지)\n상자를 보며 <color=#FFA94D>[{restockKey} 길게]</color>: 스택별 목표 수량·빈 칸 보충 모드에 따라 즐겨찾기 보충\n규칙: ↑↓ 행 · ←→ 조작 선택 · {modeAction} 실행/편집 · {removeAction} 제거 · {closeAction} 닫기\n수량 편집: ↑ 증가 / ↓ 감소 · {modeAction}/{closeAction} 편집 종료 (자동 저장)\n커스텀 슬롯·규칙: <color=#FFA94D>config/InventorySlots/InventorySlots.yml</color>"
            : "<b>InventorySlots quick guide</b>\nTap {menuAction} on a selected slot: actions menu; ↑↓ select, {modeAction} apply, {closeAction} back\nFrom the slot beside S (player bottom row / chest top row), press toward S to select it; {modeAction}: sort\nOptional shortcuts on the selected player slot, <color=#FFA94D>[{favoriteAction}]</color>: Favorite · <color=#FFA94D>[{sortAction}]</color>: Sort focused inventory/chest\n<color=#FFA94D>[{rulesAction}] / [{excludeAction}]</color>: Restock targets / pickup exclusions (register a picked-up player item)\nRelease modifier; D-pad down from the last visible player row: Restock / Exclude / Trash; left/right: enabled buttons\nAuto stays collapsed on gamepad: only the selected button expands; moving away retracts it. On: always expanded; Off: hidden\n{modeAction}: Open Restock/Exclude or register a held player item; Trash: delete the held quantity\nOn buttons, up: player inventory; down: open chest\nLook at a chest, <color=#FFA94D>[Hold {useKey}]</color>: Store matching items nearby. Regular favorites keep their default or item target (Off keeps all)\nLook at a chest, <color=#FFA94D>[Hold {restockKey}]</color>: Refill favorites using per-stack targets and empty-slot modes\nRules: ↑↓ rows; ←→ controls; {modeAction} use/edit; {removeAction} remove; {closeAction} close\nQuantity edit: ↑ increase / ↓ decrease; {modeAction}/{closeAction} finish (auto-saved)\nCustom slots and rules: <color=#FFA94D>config/InventorySlots/InventorySlots.yml</color>");
    }

    private static string GetFeatureGuideTitle(string expandedText)
    {
        int lineBreak = expandedText.IndexOf('\n');
        return lineBreak >= 0 ? expandedText.Substring(0, lineBreak) : expandedText;
    }

    private static string GetFeatureGuideBody(string expandedText)
    {
        int lineBreak = expandedText.IndexOf('\n');
        return lineBreak >= 0 && lineBreak + 1 < expandedText.Length
            ? expandedText.Substring(lineBreak + 1)
            : "";
    }

    private static void InvalidateFeatureGuideTextAndMeasurements()
    {
        TooltipUi.FeatureGuideExpandedText = "";
        TooltipUi.FeatureGuideMeasuredText = "";
        TooltipUi.FeatureGuideMeasuredFontId = 0;
        TooltipUi.FeatureGuideWrappedWidth = -1f;
        TooltipUi.NextFeatureGuideTextRefreshTime = 0f;
    }

    private static void RefreshFeatureGuideMeasurementCache(TMP_Text title, TMP_Text body)
    {
        string expandedText = TooltipUi.FeatureGuideExpandedText;
        int fontId = body.font != null && !IsUnityNull(body.font)
            ? body.font.GetInstanceID()
            : 0;
        if (string.Equals(TooltipUi.FeatureGuideMeasuredText, expandedText, StringComparison.Ordinal) &&
            TooltipUi.FeatureGuideMeasuredFontId == fontId)
        {
            return;
        }

        Vector2 expandedNatural = MeasureFeatureGuideNaturalText(
            body,
            GetFeatureGuideBody(expandedText),
            new Vector2(FeatureGuideMaxContentWidth, FeatureGuideFallbackContentHeight));
        Vector2 titleNatural = MeasureFeatureGuideNaturalText(
            title,
            GetFeatureGuideTitle(expandedText),
            new Vector2(180f, 18f));

        TooltipUi.FeatureGuideMeasuredText = expandedText;
        TooltipUi.FeatureGuideMeasuredFontId = fontId;
        TooltipUi.FeatureGuideNaturalWidth = Mathf.Min(
            FeatureGuideMaxContentWidth,
            expandedNatural.x);
        TooltipUi.FeatureGuideTitleWidth = titleNatural.x;
        TooltipUi.FeatureGuideTitleHeight = titleNatural.y;
        TooltipUi.FeatureGuideWrappedWidth = -1f;
    }

    private static float GetFeatureGuideExpandedBodyHeight(TMP_Text text, float contentWidth)
    {
        if (Mathf.Abs(TooltipUi.FeatureGuideWrappedWidth - contentWidth) > 0.1f)
        {
            Vector2 preferred = MeasureFeatureGuideText(
                text,
                GetFeatureGuideBody(TooltipUi.FeatureGuideExpandedText),
                contentWidth,
                new Vector2(contentWidth, FeatureGuideFallbackContentHeight));
            TooltipUi.FeatureGuideWrappedWidth = contentWidth;
            TooltipUi.FeatureGuideWrappedHeight = preferred.y;
        }

        return TooltipUi.FeatureGuideWrappedHeight;
    }

    private static Vector2 MeasureFeatureGuideText(
        TMP_Text text,
        string value,
        float width,
        Vector2 fallback)
    {
        Vector2 preferred = text.GetPreferredValues(value ?? "", width, 0f);
        if (!IsUsableUiMeasurement(preferred.x) ||
            !IsUsableUiMeasurement(preferred.y))
        {
            return fallback;
        }

        return new Vector2(
            Mathf.Ceil(preferred.x) + 1f,
            Mathf.Ceil(preferred.y) + 1f);
    }

    private static Vector2 MeasureFeatureGuideNaturalText(
        TMP_Text text,
        string value,
        Vector2 fallback)
    {
        Vector2 preferred = text.GetPreferredValues(value ?? "");
        if (!IsUsableUiMeasurement(preferred.x) ||
            !IsUsableUiMeasurement(preferred.y))
        {
            return fallback;
        }

        return new Vector2(
            Mathf.Ceil(preferred.x) + 1f,
            Mathf.Ceil(preferred.y) + 1f);
    }

    private static bool IsUsableUiMeasurement(float value) =>
        value >= 1f && !float.IsNaN(value) && !float.IsInfinity(value);

    private static void LayoutFeatureGuideToggle(
        bool collapsed,
        float headerHeight,
        float outerWidth,
        float toggleWidth)
    {
        if (TooltipUi.FeatureGuideToggle == null || TooltipUi.FeatureGuideToggleIcon == null)
        {
            return;
        }

        RectTransform toggle = TooltipUi.FeatureGuideToggle;
        toggle.anchorMin = new Vector2(0f, 1f);
        toggle.anchorMax = new Vector2(0f, 1f);
        toggle.pivot = new Vector2(0f, 1f);
        toggle.anchoredPosition = new Vector2(
            Mathf.Max(0f, outerWidth - FeatureGuideToggleInset - toggleWidth),
            -FeatureGuideVerticalPadding - (headerHeight - FeatureGuideToggleSize) * 0.5f);
        toggle.sizeDelta = new Vector2(toggleWidth, FeatureGuideToggleSize);
        toggle.localScale = Vector3.one;
        toggle.localRotation = Quaternion.identity;
        if (toggle.GetSiblingIndex() != toggle.parent.childCount - 1) toggle.SetAsLastSibling();

        Image icon = TooltipUi.FeatureGuideToggleIcon;
        bool controller = ShowControllerFeatureGuideToggle();
        icon.gameObject.SetActive(!controller);
        if (TooltipUi.FeatureGuideToggleChord != null)
        {
            TMP_Text chord = TooltipUi.FeatureGuideToggleChord;
            chord.gameObject.SetActive(controller);
            chord.color = FeatureGuideToggleColor;
            RectTransform chordRect = chord.rectTransform;
            chordRect.anchorMin = Vector2.zero;
            chordRect.anchorMax = Vector2.one;
            chordRect.offsetMin = chordRect.offsetMax = Vector2.zero;
        }
        RectTransform iconRect = icon.rectTransform;
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = Vector2.zero;
        iconRect.sizeDelta = new Vector2(14f, 14f);
        iconRect.localScale = Vector3.one;
        iconRect.localRotation = collapsed
            ? Quaternion.Euler(0f, 0f, 180f)
            : Quaternion.identity;
        icon.color = FeatureGuideToggleColor;
    }

    private static void UpdateFeatureGuideToggleInputLayer()
    {
        Canvas? toggleCanvas = TooltipUi.FeatureGuideToggleCanvas;
        GraphicRaycaster? raycaster = TooltipUi.FeatureGuideToggleRaycaster;
        RectTransform? toggle = TooltipUi.FeatureGuideToggle;
        if (toggleCanvas == null ||
            IsUnityNull(toggleCanvas) ||
            raycaster == null ||
            IsUnityNull(raycaster) ||
            toggle == null ||
            IsUnityNull(toggle))
        {
            return;
        }

        bool inventoryVisible = InventoryGui.IsVisible();
        bool canInteract = CanInteractWithFeatureGuideToggle();
        Canvas? inventoryCanvas = null;
        if (inventoryVisible && InventoryGui.instance != null)
        {
            inventoryCanvas = InventoryGui.instance.GetComponentInParent<Canvas>();
        }

        Canvas? sortingSource = inventoryCanvas != null && inventoryCanvas.overrideSorting
            ? inventoryCanvas
            : inventoryCanvas?.rootCanvas;
        bool elevateAboveInventory =
            inventoryVisible &&
            canInteract &&
            sortingSource != null &&
            !IsUnityNull(sortingSource);

        if (toggleCanvas.overrideSorting != elevateAboveInventory)
        {
            toggleCanvas.overrideSorting = elevateAboveInventory;
        }

        if (elevateAboveInventory)
        {
            int sortingOrder = Math.Min(short.MaxValue, sortingSource!.sortingOrder + 1);
            if (toggleCanvas.sortingLayerID != sortingSource.sortingLayerID)
            {
                toggleCanvas.sortingLayerID = sortingSource.sortingLayerID;
            }

            if (toggleCanvas.sortingOrder != sortingOrder)
            {
                toggleCanvas.sortingOrder = sortingOrder;
            }
        }

        bool enableRaycaster = inventoryVisible
            ? elevateAboveInventory
            : canInteract;
        if (raycaster.enabled != enableRaycaster)
        {
            raycaster.enabled = enableRaycaster;
        }

        Image? hitTarget = toggle.GetComponent<Image>();
        if (hitTarget != null && hitTarget.raycastTarget != enableRaycaster)
        {
            hitTarget.raycastTarget = enableRaycaster;
        }
    }

    private static bool CanInteractWithFeatureGuideToggle()
    {
        if (IsPathOfValheimanTreeOpen()) return false;
        RectTransform? root = TooltipUi.FeatureGuideHudHint;
        RectTransform? toggle = TooltipUi.FeatureGuideToggle;
        if (root == null ||
            IsUnityNull(root) ||
            !root.gameObject.activeInHierarchy ||
            toggle == null ||
            IsUnityNull(toggle) ||
            !toggle.gameObject.activeInHierarchy)
        {
            return false;
        }

        if (!InventoryGui.IsVisible())
        {
            return true;
        }

        InventoryGui? gui = InventoryGui.instance;
        if (gui == null || gui.m_dragGo != null || gui.m_dragItem != null)
        {
            return false;
        }

        return (gui.m_splitDialog == null || !gui.m_splitDialog.IsActive) &&
               !IsActiveUiObject(gui.m_variantDialog) &&
               !IsActiveUiObject(gui.m_skillsDialog) &&
               !IsActiveUiObject(gui.m_textsDialog) &&
               !IsActiveUiObject(gui.m_trophiesPanel) &&
               !IsActiveUiObject(_inventoryTrashConfirmDialog);
    }

    private static bool IsActiveUiObject(Component? component) =>
        component != null &&
        !IsUnityNull(component) &&
        component.gameObject.activeInHierarchy;

    private static bool IsActiveUiObject(GameObject? gameObject) =>
        gameObject != null &&
        !IsUnityNull(gameObject) &&
        gameObject.activeInHierarchy;

    private static string GetContainerQuickStackKeyDisplayText()
    {
        string action = ZInput.IsGamepadActive() ? "JoyUse" : "Use";
        string display = GetBoundInputActionDisplayText(action);
        return string.IsNullOrWhiteSpace(display) ? "E" : display;
    }

    private static string GetBoundInputActionDisplayText(string action)
    {
        try
        {
            if (Localization.instance != null)
            {
                return Localization.instance.GetBoundKeyString(action, true);
            }
        }
        catch
        {
            // Fall through to the raw binding lookup.
        }

        try
        {
            return ZInput.instance != null ? ZInput.instance.GetBoundKeyString(action, true) : "";
        }
        catch
        {
            return "";
        }
    }

    private static void UpdateInventoryWheelHint(InventoryGrid playerGrid, Vector3 origin, float elementSpace, int totalRegularRows)
    {
        bool visible = _showInventoryWheelButton != null && _showInventoryWheelButton.Value.IsOn() &&
                       UseExpandableInventoryRows() && totalRegularRows > BaseRows && InventoryGui.IsVisible();
        if (!visible)
        {
            SetHintActive(TooltipUi.InventoryWheelHint, false);
            return;
        }

        TooltipUi.InventoryWheelHint = EnsureInventoryHintLabel(playerGrid.m_gridRoot, "InventorySlots_InventoryWheelHint", ref TooltipUi.InventoryWheelHintText);
        if (TooltipUi.InventoryWheelHint == null || TooltipUi.InventoryWheelHintText == null)
        {
            return;
        }

        float size = Mathf.Clamp(elementSpace * 0.34f, 18f, 28f);
        float iconWidth = Mathf.Max(18f, size * 0.92f) * MouseWheelHintScale;
        // The native sprite is square. A taller rect adds empty space above it
        // with preserveAspect, pushing the visible icon away from the panel.
        float iconHeight = iconWidth;
        RectTransform gridRoot = playerGrid.m_gridRoot;
        // Overlap the transparent sprite margin so the visible arrow sits close
        // to the panel; the icon's rendered size and shape stay unchanged.
        const float gap = -3f;
        Vector3 hintPosition = origin + new Vector3(InventoryWidth * elementSpace * 0.5f,
            -gridRoot.rect.height - gap - iconHeight * 0.5f, 0f);
        // Slot rectangles are narrower than their cell spacing. Use the actual
        // facing edges of columns 4/5 rather than the nominal four-cell offset.
        if (playerGrid.m_elements.Count > 4 && playerGrid.m_elements[3]?.gameObject != null && playerGrid.m_elements[4]?.gameObject != null)
        {
            RectTransform fourth = (RectTransform)playerGrid.m_elements[3].gameObject.transform;
            RectTransform fifth = (RectTransform)playerGrid.m_elements[4].gameObject.transform;
            Vector3 fourthEdge = fourth.TransformPoint(new Vector3(fourth.rect.xMax, 0f, 0f));
            Vector3 fifthEdge = fifth.TransformPoint(new Vector3(fifth.rect.xMin, 0f, 0f));
            hintPosition.x = gridRoot.InverseTransformPoint((fourthEdge + fifthEdge) * 0.5f).x;
        }
        // The background is resized before this method, including expanded and
        // recovery rows. Follow its visible bottom instead of a fixed row count.
        InventoryGui gui = InventoryGui.instance;
        if (gui != null && gui.m_player != null)
        {
            if (TooltipUi.InventoryWheelHintBackground == null || TooltipUi.InventoryWheelHintBackground.parent != gui.m_player)
                TooltipUi.InventoryWheelHintBackground = gui.m_player.Find("Bkg") as RectTransform;
            RectTransform background = TooltipUi.InventoryWheelHintBackground != null ? TooltipUi.InventoryWheelHintBackground : gui.m_player;
            Vector3 bottom = background.TransformPoint(new Vector3(background.rect.center.x, background.rect.yMin, 0f));
            hintPosition.y = gridRoot.InverseTransformPoint(bottom).y - gap - iconHeight * 0.5f;
        }
        // An open chest can occupy the area directly below the player panel.
        // Do not draw a partial icon across its title or action buttons.
        if (gui != null && gui.m_container != null && gui.m_container.gameObject.activeInHierarchy)
        {
            gui.m_container.GetWorldCorners(InventoryWheelHintWorldCorners);
            Vector2 min = gridRoot.InverseTransformPoint(InventoryWheelHintWorldCorners[0]), max = min;
            for (int i = 1; i < InventoryWheelHintWorldCorners.Length; i++)
            {
                Vector2 corner = gridRoot.InverseTransformPoint(InventoryWheelHintWorldCorners[i]);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
            Rect hintBounds = new(hintPosition.x - iconWidth * 0.5f, hintPosition.y - iconHeight * 0.5f, iconWidth, iconHeight);
            if (hintBounds.Overlaps(Rect.MinMaxRect(min.x, min.y, max.x, max.y)))
            {
                SetHintActive(TooltipUi.InventoryWheelHint, false);
                return;
            }
        }
        TooltipUi.InventoryWheelHint.localPosition = hintPosition;
        TooltipUi.InventoryWheelHint.sizeDelta = new Vector2(iconWidth, iconHeight);
        TooltipUi.InventoryWheelHintText.text = "";
        TooltipUi.InventoryWheelHintText.fontSize = Mathf.Clamp(size * 0.55f, 12f, 18f);
        TooltipUi.InventoryWheelHintText.overflowMode = TextOverflowModes.Overflow;
        TooltipUi.InventoryWheelHintText.color = InventoryWheelHintColor;
        UpdateInventoryWheelHintIcon(TooltipUi.InventoryWheelHint, iconWidth, iconHeight, InventoryWheelHintColor);
        SetHintActive(TooltipUi.InventoryWheelHint, true);
    }

    private static void UpdateInventoryWheelHintIcon(RectTransform root, float width, float height, Color color)
    {
        RectTransform icon = EnsureHintImage(root, "MouseWheelIcon");
        icon.sizeDelta = new Vector2(width, height);
        icon.localPosition = Vector3.zero;
        icon.SetAsLastSibling();

        Image iconImage = icon.GetComponent<Image>();
        iconImage.sprite = GetMouseWheelHintSprite();
        iconImage.enabled = iconImage.sprite != null;
        iconImage.type = Image.Type.Simple;
        iconImage.preserveAspect = true;
        iconImage.color = color;

        HideHintChild(root, "KeyBkg");
        HideHintChild(root, "Up");
        HideHintChild(root, "Down");
        HideHintChild(root, "Line");
    }

    private static void HideHintChild(RectTransform root, string name)
    {
        Transform? child = root.Find(name);
        if (child != null)
        {
            child.gameObject.SetActive(false);
        }
    }

    private static Sprite? GetMouseWheelHintSprite()
    {
        if (TooltipUi.MouseWheelHintSprite != null)
        {
            return TooltipUi.MouseWheelHintSprite;
        }

        KeyHints? keyHints = KeyHints.instance;
        GameObject? buildHints = keyHints != null ? keyHints.m_buildHints : null;
        if (buildHints == null || buildHints == TooltipUi.MouseWheelHintMissingSource)
        {
            return null;
        }

        const string spriteName = "mousew_icon";
        foreach (Image image in buildHints.GetComponentsInChildren<Image>(includeInactive: true))
        {
            Sprite? sprite = image.sprite;
            if (sprite != null && string.Equals(sprite.name, spriteName, StringComparison.Ordinal))
            {
                // Borrow the vanilla asset; do not create or destroy its sprite/texture.
                TooltipUi.MouseWheelHintSprite = sprite;
                TooltipUi.MouseWheelHintMissingSource = null;
                return sprite;
            }
        }

        // Retry after the vanilla UI is recreated, without rescanning a missing source every frame.
        TooltipUi.MouseWheelHintMissingSource = buildHints;
        Log.LogWarning($"Valheim's '{spriteName}' sprite was not found; the mouse-wheel hints will be hidden.");
        return null;
    }

    private static TMP_Text EnsureHintText(RectTransform parent, string name, string value)
    {
        Transform? existing = parent.Find(name);
        RectTransform rect = existing != null ? existing.GetComponent<RectTransform>() : null!;
        if (rect == null)
        {
            rect = CreateTextRect(name, parent);
        }

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        TMP_Text text = rect.GetComponent<TMP_Text>();
        ApplyDefaultFontAsset(text);
        text.text = value;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        text.gameObject.SetActive(true);
        return text;
    }

    private static RectTransform EnsureHintImage(RectTransform parent, string name)
    {
        Transform? existing = parent.Find(name);
        RectTransform rect = existing != null ? existing.GetComponent<RectTransform>() : null!;
        if (rect == null)
        {
            rect = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
        }

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        Image image = rect.GetComponent<Image>();
        image.raycastTarget = false;
        rect.gameObject.SetActive(true);
        return rect;
    }

    private static void EnsureFeatureGuideHud(RectTransform parent)
    {
        const string rootName = "InventorySlots_FeatureGuideHudHint";
        RectTransform? root = TooltipUi.FeatureGuideHudHint;
        if (root == null ||
            IsUnityNull(root) ||
            root.parent != parent ||
            !string.Equals(root.name, rootName, StringComparison.Ordinal))
        {
            if (root != null && !IsUnityNull(root))
            {
                SetHintActive(root, false);
            }

            root = null;
        }

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (!string.Equals(child.name, rootName, StringComparison.Ordinal))
            {
                continue;
            }

            RectTransform? candidate = child.GetComponent<RectTransform>();
            if (root == null && candidate != null)
            {
                root = candidate;
                continue;
            }

            if (candidate == root)
            {
                continue;
            }

            child.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(child.gameObject);
        }

        bool refreshSiblingOrder = root == null || !root.gameObject.activeSelf;
        if (root == null)
        {
            GameObject rootObject = new(rootName, typeof(RectTransform), typeof(Image));
            rootObject.SetActive(false);
            root = rootObject.GetComponent<RectTransform>();
            root.SetParent(parent, false);
        }

        root.localScale = Vector3.one;
        root.localRotation = Quaternion.identity;
        if (refreshSiblingOrder)
        {
            root.SetAsLastSibling();
        }

        Image background = root.GetComponent<Image>() ?? root.gameObject.AddComponent<Image>();
        background.sprite = GetSolidUiSprite();
        background.type = Image.Type.Simple;
        background.color = FeatureGuideBackgroundColor;
        background.raycastTarget = false;

        Transform? existingTitle = root.Find("Title");
        TMP_Text? title = existingTitle != null ? existingTitle.GetComponent<TMP_Text>() : null;
        if (title == null)
        {
            CreateTextRect("Title", root, out title);
        }

        Transform? existingBody = root.Find("Body");
        TMP_Text? body = existingBody != null ? existingBody.GetComponent<TMP_Text>() : null;
        if (body == null)
        {
            CreateTextRect("Body", root, out body);
        }

        ApplyDefaultFontAsset(title);
        ApplyDefaultFontAsset(body);
        title.raycastTarget = false;
        body.raycastTarget = false;

        Transform? existingToggle = root.Find("Toggle");
        RectTransform? toggle = existingToggle != null
            ? existingToggle.GetComponent<RectTransform>()
            : null;
        if (toggle == null)
        {
            GameObject toggleObject = new(
                "Toggle",
                typeof(RectTransform),
                typeof(Image));
            toggle = toggleObject.GetComponent<RectTransform>();
            toggle.SetParent(root, false);
        }

        Image hitTarget = toggle.GetComponent<Image>() ??
                          toggle.gameObject.AddComponent<Image>();
        hitTarget.sprite = GetSolidUiSprite();
        hitTarget.color = Color.clear;

        UIInputHandler input = toggle.GetComponent<UIInputHandler>() ??
                               toggle.gameObject.AddComponent<UIInputHandler>();
        int inputHandlerId = input.GetInstanceID();
        if (TooltipUi.FeatureGuideToggleInputHandlerId != inputHandlerId)
        {
            input.m_onLeftClick += _ => ToggleFeatureGuideCollapsed();
            TooltipUi.FeatureGuideToggleInputHandlerId = inputHandlerId;
        }

        Canvas toggleCanvas = toggle.GetComponent<Canvas>() ??
                              toggle.gameObject.AddComponent<Canvas>();
        GraphicRaycaster toggleRaycaster = toggle.GetComponent<GraphicRaycaster>() ??
                                           toggle.gameObject.AddComponent<GraphicRaycaster>();

        Transform? existingIcon = toggle.Find("Icon");
        Image? toggleIcon = existingIcon != null ? existingIcon.GetComponent<Image>() : null;
        if (toggleIcon == null)
        {
            GameObject iconObject = new("Icon", typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(toggle, false);
            toggleIcon = iconObject.GetComponent<Image>();
        }

        toggleIcon.sprite = GetTriangleUiSprite();
        toggleIcon.preserveAspect = true;
        toggleIcon.raycastTarget = false;
        Transform? existingChord = toggle.Find("ControllerChord");
        TMP_Text? toggleChord = existingChord != null ? existingChord.GetComponent<TMP_Text>() : null;
        if (toggleChord == null) CreateTextRect("ControllerChord", toggle, out toggleChord);
        ApplyDefaultFontAsset(toggleChord);
        TooltipUi.FeatureGuideHudHint = root;
        TooltipUi.FeatureGuideHudTitleText = title;
        TooltipUi.FeatureGuideHudHintText = body;
        TooltipUi.FeatureGuideToggle = toggle;
        TooltipUi.FeatureGuideToggleIcon = toggleIcon;
        TooltipUi.FeatureGuideToggleChord = toggleChord;
        TooltipUi.FeatureGuideToggleCanvas = toggleCanvas;
        TooltipUi.FeatureGuideToggleRaycaster = toggleRaycaster;
        root.gameObject.SetActive(true);
    }

    private static Sprite GetTriangleUiSprite()
    {
        if (TooltipUi.TriangleUiSprite != null &&
            !IsUnityNull(TooltipUi.TriangleUiSprite))
        {
            return TooltipUi.TriangleUiSprite;
        }

        const int textureSize = 32;
        const int minimumY = 9;
        const int maximumY = 23;
        const int centerX = 16;
        const int maximumHalfWidth = 9;
        int height = maximumY - minimumY;
        Color32[] pixels = new Color32[textureSize * textureSize];
        for (int y = minimumY; y <= maximumY; y++)
        {
            float progress = (y - minimumY) / (float)height;
            int halfWidth = Mathf.Max(
                1,
                Mathf.RoundToInt(maximumHalfWidth * (1f - progress)));
            for (int x = centerX - halfWidth; x <= centerX + halfWidth; x++)
            {
                pixels[y * textureSize + x] = new Color32(255, 255, 255, 255);
            }
        }

        Texture2D texture = new(textureSize, textureSize, TextureFormat.RGBA32, false)
        {
            name = "InventorySlots_TriangleUiTexture",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply();

        TooltipUi.TriangleUiSprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, textureSize, textureSize),
            new Vector2(0.5f, 0.5f),
            textureSize);
        TooltipUi.TriangleUiSprite.name = "InventorySlots_TriangleUiSprite";
        return TooltipUi.TriangleUiSprite;
    }

    private static RectTransform? EnsureInventoryHintLabel(RectTransform parent, string name, ref TMP_Text? text, bool configureCenteredLayout = true)
    {
        Transform? existing = parent.Find(name);
        RectTransform rect = existing != null ? existing.GetComponent<RectTransform>() : null!;
        bool refreshSiblingOrder = rect == null || !rect.gameObject.activeSelf;
        if (rect == null)
        {
            rect = CreateTextRect(name, parent);
        }

        if (configureCenteredLayout)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        if (refreshSiblingOrder)
        {
            rect.SetAsLastSibling();
        }

        text = rect.GetComponent<TMP_Text>();
        ApplyDefaultFontAsset(text);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.enableAutoSizing = false;
        text.color = new Color(0.68f, 0.88f, 1f, 1f);
        text.raycastTarget = false;
        return rect;
    }

    private static void HideInventorySideHints()
    {
        SetHintActive(TooltipUi.InventoryWheelHint, false);
    }

    private static void SetHintActive(RectTransform? hint, bool active)
    {
        if (hint != null && hint.gameObject.activeSelf != active)
        {
            hint.gameObject.SetActive(active);
        }
    }

    private static string GetHotbarSwitchHintCaption()
    {
        int settings = _inventoryHintSettingsVersion;
        bool changed = TooltipUi.HotbarSwitchSettings != settings;
        if (changed)
        {
            TooltipUi.HotbarSwitchSettings = settings;
            TooltipUi.HotbarSwitchKeyboard = _hotbarSwitchKey?.Value.GetCompactDisplayText() ?? "";
        }
        // The game can rebind the controller independently of the mod config.
        string controller = GetControllerHotkeyDisplayText(_controllerHotbarSwitchButton);
        if (changed || controller != TooltipUi.HotbarSwitchController || TooltipUi.HotbarSwitchLanguage != _uiLocalizationVersion)
        {
            TooltipUi.HotbarSwitchLanguage = _uiLocalizationVersion;
            TooltipUi.HotbarSwitchController = controller;
            string keys = JoinShortcutDisplayTexts(TooltipUi.HotbarSwitchKeyboard, controller);
            TooltipUi.HotbarSwitchCaption = string.IsNullOrWhiteSpace(keys) ? "" :
                LocalizeUi("$inventoryslots_hotbar_switch_hint", "Switch [{key}]").Replace("{key}", keys);
        }
        return TooltipUi.HotbarSwitchCaption;
    }

    private static Transform? FindKeyboardHintParent(Transform groupRoot)
    {
        Transform? keyboard = groupRoot.Find("Keyboard");
        if (keyboard != null)
        {
            return keyboard;
        }

        for (int i = 0; i < groupRoot.childCount; i++)
        {
            Transform child = groupRoot.GetChild(i);
            if (string.Equals(child.name, "Keyboard", StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        return groupRoot;
    }

    private static void ApplyDefaultFontAsset(TMP_Text? text)
    {
        if (text == null)
        {
            return;
        }

        TMP_FontAsset? fontAsset = GetDefaultFontAsset(text);
        if (fontAsset != null)
        {
            text.font = fontAsset;
            if (TooltipUi.DefaultFontMaterial != null && !IsUnityNull(TooltipUi.DefaultFontMaterial))
            {
                text.fontSharedMaterial = TooltipUi.DefaultFontMaterial;
            }
        }
    }

    private static RectTransform CreateTextRect(string name, Transform parent, out TMP_Text text, bool active = true)
    {
        GameObject go = new(name, typeof(RectTransform));
        go.SetActive(false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        text = go.AddComponent<TextMeshProUGUI>();
        ApplyDefaultFontAsset(text);
        go.SetActive(active);
        return rect;
    }

    private static RectTransform CreateTextRect(string name, Transform parent, bool active = true)
    {
        return CreateTextRect(name, parent, out _, active);
    }

    private static RectTransform CreateTopLeftImageChild(string name, Transform parent, Color color, bool active, bool raycastTarget = false)
    {
        GameObject go = new(name, typeof(RectTransform), typeof(Image));
        go.SetActive(false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        Image image = go.GetComponent<Image>();
        image.sprite = GetSolidUiSprite();
        image.color = color;
        image.raycastTarget = raycastTarget;

        go.SetActive(active);
        return rect;
    }

    private static TMP_FontAsset? GetDefaultFontAsset(TMP_Text? exclude = null)
    {
        if (TooltipUi.DefaultFontAsset != null && !IsUnityNull(TooltipUi.DefaultFontAsset))
        {
            return TooltipUi.DefaultFontAsset;
        }

        TMP_FontAsset? fontAsset = TryFindKnownUiFontAsset(exclude) ?? TryFindLoadedFontAsset();
        if (fontAsset != null)
        {
            TooltipUi.DefaultFontAsset = fontAsset;
        }

        return TooltipUi.DefaultFontAsset;
    }

    private static TMP_FontAsset? TryFindKnownUiFontAsset(TMP_Text? exclude)
    {
        InventoryGui? gui = InventoryGui.instance;
        if (gui == null)
        {
            return null;
        }

        return TryGetFontAsset(gui.m_tabCraft != null ? gui.m_tabCraft.GetComponentInChildren<TMP_Text>(true) : null, exclude)
               ?? TryGetFontAsset(gui.m_tabUpgrade != null ? gui.m_tabUpgrade.GetComponentInChildren<TMP_Text>(true) : null, exclude)
               ?? TryGetFontAsset(gui.m_craftingStationName, exclude)
               ?? TryGetFontAsset(gui.m_recipeName, exclude)
               ?? TryGetFontAsset(gui.m_recipeDecription, exclude)
               ?? TryGetFontAsset(gui.m_containerName, exclude)
               ?? TryGetFontAsset(gui.m_armor, exclude)
               ?? TryGetFontAsset(gui.m_weight, exclude)
               ?? TryGetFontAsset(gui.m_containerWeight, exclude)
               ?? TryGetFontAsset(gui.m_minStationLevelText, exclude)
               ?? TryGetFontAsset(gui.m_craftButton != null ? gui.m_craftButton.GetComponentInChildren<TMP_Text>(true) : null, exclude)
               ?? TryGetFontAsset(gui.m_repairButton != null ? gui.m_repairButton.GetComponentInChildren<TMP_Text>(true) : null, exclude);
    }

    private static TMP_FontAsset? TryGetFontAsset(TMP_Text? candidate, TMP_Text? exclude)
    {
        if (candidate == null || candidate == exclude)
        {
            return null;
        }

        TMP_FontAsset? fontAsset = candidate.font;
        if (fontAsset == null || IsUnityNull(fontAsset))
        {
            return null;
        }

        CaptureDefaultFontMaterials(candidate);

        return fontAsset;
    }

    private static void CaptureDefaultFontMaterials(TMP_Text source)
    {
        if (TooltipUi.DefaultFontMaterial == null || IsUnityNull(TooltipUi.DefaultFontMaterial))
        {
            Material? material = source.fontSharedMaterial;
            if (material != null && !IsUnityNull(material))
            {
                TooltipUi.DefaultFontMaterial = material;
            }
        }
    }

    private static void ApplyDefaultFontAssetToChildren(GameObject? root)
    {
        if (root == null)
        {
            return;
        }

        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(includeInactive: true))
        {
            ApplyDefaultFontAsset(text);
        }
    }

    private static TMP_FontAsset? TryFindLoadedFontAsset()
    {
        foreach (TMP_FontAsset fontAsset in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (fontAsset == null || IsUnityNull(fontAsset))
            {
                continue;
            }

            string name = fontAsset.name ?? "";
            if (name.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            if (name.IndexOf("Valheim", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Averia", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return fontAsset;
            }
        }

        return Resources.FindObjectsOfTypeAll<TMP_FontAsset>()
            .FirstOrDefault(fontAsset => fontAsset != null &&
                                         !IsUnityNull(fontAsset) &&
                                         (fontAsset.name ?? "").IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) < 0);
    }

}
