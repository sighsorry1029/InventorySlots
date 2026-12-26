using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

#if INVENTORY_SLOTS
namespace InventorySlots;
public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions;
public sealed partial class InventoryActionsPlugin
#endif
{
    private const float FeatureGuideHorizontalPadding = 14f;
    private const float FeatureGuideVerticalPadding = 12f;
    private const float FeatureGuideToggleSize = 28f;
    private const float FeatureGuideToggleInset = 4f;
    private static readonly Color FeatureGuideBackgroundColor = new(0.055f, 0.035f, 0.025f, 0.72f);
    private static readonly Color FeatureGuideTextColor = new(0.78f, 0.88f, 0.94f, 0.92f);
    private static (TMP_Text? Title, TMP_Text? Body, TMP_FontAsset? Font, string? Text,
        float Width, float Height, float ToggleWidth, bool Collapsed) _featureGuideMeasurement;

    private static readonly Vector3[] FeatureGuidePanelCorners = new Vector3[4];
    private static InventoryGui? _featureGuideLayoutGui;
    private static Animator? _featureGuideLayoutAnimator;
    private static float _featureGuidePlayerY;
    private static float _featureGuideInfoY;
    private static float _featureGuideCraftingX;

    internal static void CaptureFeatureGuideLayout(InventoryGui gui)
    {
        // Awake sees the prefab's shown pose, even before the first inventory
        // opening. The initial hidden clip only disables the inventory root.
        _featureGuideLayoutGui = gui;
        _featureGuideLayoutAnimator = gui.GetComponent<Animator>();
        CaptureFeatureGuidePanelPositions(gui);
    }

    internal static void ClearFeatureGuideLayout()
    {
        InvalidateFeatureGuideMeasurement();
        _featureGuideLayoutGui = null;
        _featureGuideLayoutAnimator = null;
    }

    private static void CaptureFeatureGuidePanelPositions(InventoryGui gui)
    {
        _featureGuidePlayerY = gui.m_player != null ? gui.m_player.anchoredPosition.y : 0f;
        _featureGuideInfoY = gui.m_info != null ? gui.m_info.anchoredPosition.y : 0f;
        _featureGuideCraftingX = gui.m_crafting != null ? gui.m_crafting.anchoredPosition.x : 0f;
    }

    private static void RefreshFeatureGuideLayout(InventoryGui gui)
    {
        if (!IsInventoryPanelAnimationSettled(gui)) return;
        CaptureFeatureGuidePanelPositions(gui);
    }

    private static bool IsInventoryPanelAnimationSettled(InventoryGui gui)
    {
        if (_featureGuideLayoutGui != gui) CaptureFeatureGuideLayout(gui);
        return IsInventoryPanelAnimationSettled(_featureGuideLayoutAnimator);
    }

    private static bool IsInventoryPanelAnimationSettled(Animator? animator)
    {
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            // IsVisible/IsInTransition alone also accept frames within the
            // show/hide clips. Keep the last settled pose across those frames.
            if (!animator.GetBool("visible") || animator.IsInTransition(0)) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("inventory_show") && state.normalizedTime >= 1f;
        }
        return true;
    }

    private static Vector3 GetFeatureGuideAnimationOffset(RectTransform panel)
    {
        InventoryGui? gui = _featureGuideLayoutGui;
        if (gui == null) return Vector3.zero;
        return GetFeatureGuidePanelOffset(panel, gui.m_player, _featureGuidePlayerY, false) +
               GetFeatureGuidePanelOffset(panel, gui.m_info, _featureGuideInfoY, false) +
               GetFeatureGuidePanelOffset(panel, gui.m_crafting, _featureGuideCraftingX, true);
    }

    private static Vector3 GetFeatureGuidePanelOffset(RectTransform panel, RectTransform? animatedPanel,
        float settledPosition, bool horizontal)
    {
        if (animatedPanel == null || animatedPanel.parent == null || !panel.IsChildOf(animatedPanel))
            return Vector3.zero;
        Vector2 current = animatedPanel.anchoredPosition;
        Vector3 offset = horizontal ? new Vector3(current.x - settledPosition, 0f, 0f) :
            new Vector3(0f, current.y - settledPosition, 0f);
        return animatedPanel.parent.TransformVector(offset);
    }

    private static Rect GetFeatureGuideArea(RectTransform parent)
    {
        // This native-pose cache still serves quick-slot HUD and chat tooltips.
        // It does not participate in the guide's geometry.
        InventoryGui? gui = InventoryGui.instance;
        if (gui != null) RefreshFeatureGuideLayout(gui);

        Rect screen = parent.rect;
        float left = screen.xMin + screen.width * 0.475f;
        float right = screen.xMin + screen.width * 0.875f;
        float top = screen.yMax - 40f;
        float bottom = screen.yMax - screen.height * 0.48f;
        Minimap? map = Minimap.instance;
        if (map != null && map.m_mapImageSmall != null &&
            TryGetFeatureGuidePanelBounds(map.m_mapImageSmall.rectTransform, parent, screen, out Rect bounds) &&
            bounds.xMin > screen.xMin + screen.width * 0.5f && bounds.yMax > bottom && bounds.yMin < top)
        {
            right = Mathf.Min(right, bounds.xMin - 12f);
        }
        return Rect.MinMaxRect(left, bottom, right, top);
    }

    private static void InvalidateFeatureGuideMeasurement() => _featureGuideMeasurement = default;

    private static bool LayoutFeatureGuide(RectTransform parent, RectTransform root, TMP_Text title, TMP_Text body,
        string text, bool collapsed, float toggleWidth)
    {
        Rect area = GetFeatureGuideArea(parent);
        float width = Mathf.Min(720f, Mathf.Floor(area.width - 2f * FeatureGuideHorizontalPadding));
        float height = Mathf.Floor(area.height - 2f * FeatureGuideVerticalPadding);
        if (width <= toggleWidth || height < FeatureGuideToggleSize || string.IsNullOrEmpty(text) ||
            title.font == null || body.font == null) return false;

        // Reposition without repeating TMP's wrapping passes when only the HUD origin moved.
        var key = (title, body, body.font, text, width, height, toggleWidth, collapsed);
        if (_featureGuideMeasurement != key)
        {
            InvalidateFeatureGuideMeasurement();
            int split = text.IndexOf('\n');
            title.text = split < 0 ? text : text.Substring(0, split);
            title.color = FeatureGuideTextColor;
            title.alignment = TextAlignmentOptions.Left;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.enableAutoSizing = false;
            title.overflowMode = TextOverflowModes.Truncate;
            title.fontSize = 24f;
            Vector2 heading = title.GetPreferredValues(title.text);
            if (!(heading.x > 0f && heading.x < float.PositiveInfinity)) return false;
            if (heading.x > width - toggleWidth)
            {
                title.fontSize = Mathf.Max(10f, Mathf.Floor(24f * (width - toggleWidth) / heading.x));
                heading = title.GetPreferredValues(title.text);
            }
            float headerHeight = Mathf.Max(FeatureGuideToggleSize, Mathf.Ceil(heading.y) + 1f);
            bool showBody = !collapsed && split >= 0 && split + 1 < text.Length;
            float contentHeight = headerHeight;
            if (showBody)
            {
                float available = height - headerHeight - 4f;
                if (available < 1f || !FitFeatureGuideBody(body, text.Substring(split + 1), width, available, out float bodyHeight)) return false;
                SetFeatureGuideTextRect(body, headerHeight + 4f, width, bodyHeight);
                contentHeight += 4f + bodyHeight;
            }
            else
            {
                width = Mathf.Min(width, Mathf.Ceil(heading.x) + 1f + toggleWidth);
            }
            body.gameObject.SetActive(showBody);
            SetFeatureGuideTextRect(title, 0f, width - toggleWidth, headerHeight);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(1f, 1f);
            root.sizeDelta = new Vector2(width + 2f * FeatureGuideHorizontalPadding,
                contentHeight + 2f * FeatureGuideVerticalPadding);
            LayoutFeatureGuideToggle(collapsed, headerHeight, root.sizeDelta.x, toggleWidth);
            _featureGuideMeasurement = key;
        }
        root.localPosition = new Vector3(area.xMax, area.yMax, 0f);
        return true;
    }

    // Only a space between clauses is a preferred break. Skip TMP tags and key
    // bindings so their contents never introduce a break of their own.
    private const string GuideTagOrBinding = @"<[^<>\r\n]+>|\[[^\[\]\r\n]+\]";
    private static readonly Regex GuideClauseBreak = new(
        GuideTagOrBinding + @"|(?<gap>(?<=[.;!?]) +| (?=[\u2192\u00b7] ))");
    // Keep Hangul syllables together and attach a step separator to the next word.
    private static readonly Regex GuideWord = new(
        GuideTagOrBinding + @"|[\u2192\u00b7] +|[\u1100-\u11ff\u3130-\u318f\uac00-\ud7af]+");

    private static string WrapGuideWords(string text) =>
        GuideWord.Replace(text, match => match.Value[0] == '<' ? match.Value : "<nobr>" + match.Value + "</nobr>");

    private static List<(string Wrapped, string? SingleLine, float Inset)> PrepareGuideWrapping(string text)
    {
        const string marker = "{wrap}";
        // <pos> resets just the first line. Soft wraps inherit the indent but
        // not the extra paragraph spacing reserved for the original newlines.
        var parts = new List<(string, string?, float)>();
        foreach (string row in text.Split('\n'))
        {
            parts.Add((parts.Count == 0 ? "<indent=16><pos=0>" : "\n<indent=16><pos=0>", null, 0f));
            if (row.Contains(marker))
            {
                // U+2028 continues the same TMP paragraph when the whole row doesn't fit.
                parts.Add((WrapGuideWords(row.Replace(marker, "\u2028")), row.Replace(marker, " "), 0f));
            }
            else
            {
                AddAutomaticBreaks(row);
            }
            parts.Add(("</indent>", null, 0f));
        }
        return parts;

        void AddAutomaticBreaks(string row)
        {
            int start = 0;
            foreach (Match match in GuideClauseBreak.Matches(row))
            {
                if (!match.Groups["gap"].Success) continue;
                AddClause(row.Substring(start, match.Index - start));
                parts.Add((match.Value, null, 0f));
                start = match.Index + match.Length;
            }
            AddClause(row.Substring(start));

            // The first clause already starts on a fresh line.
            void AddClause(string clause) => parts.Add((WrapGuideWords(clause), start == 0 ? null : clause, 16f));
        }
    }

    private static bool FitFeatureGuideBody(TMP_Text body, string text, float width, float available, out float height)
    {
        body.color = FeatureGuideTextColor;
        body.alignment = TextAlignmentOptions.TopLeft;
        body.textWrappingMode = TextWrappingModes.Normal;
        body.enableAutoSizing = false;
        body.lineSpacing = 4f;
        body.paragraphSpacing = 15f;
        body.overflowMode = TextOverflowModes.Overflow;
        var parts = PrepareGuideWrapping(text);
        var buffer = new StringBuilder(text.Length + 128);
        for (float size = 22f; ; size -= 1f)
        {
            body.fontSize = size;
            buffer.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                // A full row starts at zero, while a wrapped clause needs the hanging indent.
                if (part.SingleLine != null && body.GetPreferredValues(part.SingleLine).x <= width - part.Inset)
                    parts[i] = ("<nobr>" + part.SingleLine + "</nobr>", null, 0f);
                buffer.Append(parts[i].Wrapped);
            }
            string wrapped = buffer.ToString();
            height = Mathf.Ceil(body.GetPreferredValues(wrapped, width, 0f).y) + 1f;
            if (!(height > 1f && height < float.PositiveInfinity)) return false;
            if (height > available && size > 10f) continue;
            body.text = wrapped;
            if (height > available)
            {
                body.overflowMode = TextOverflowModes.Ellipsis;
                height = available;
            }
            return true;
        }
    }

    private static void SetFeatureGuideTextRect(TMP_Text text, float y, float width, float height)
    {
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(FeatureGuideHorizontalPadding, -FeatureGuideVerticalPadding - y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static bool TryGetFeatureGuidePanelBounds(RectTransform? panel, RectTransform parent, Rect screen, out Rect bounds)
    {
        bounds = default;
        // Include inactive panels: inventory visibility and the crafting rail's
        // SetActive calls must not change the reserved right edge on open/close.
        if (panel == null || panel.rect.width <= 0f || panel.rect.height <= 0f) return false;
        panel.GetWorldCorners(FeatureGuidePanelCorners);
        Vector3 animationOffset = GetFeatureGuideAnimationOffset(panel);
        Vector2 min = parent.InverseTransformPoint(FeatureGuidePanelCorners[0] - animationOffset);
        Vector2 max = min;
        for (int i = 1; i < FeatureGuidePanelCorners.Length; i++)
        {
            Vector2 corner = parent.InverseTransformPoint(FeatureGuidePanelCorners[i] - animationOffset);
            min = Vector2.Min(min, corner);
            max = Vector2.Max(max, corner);
        }
        bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        // Preserve the reserved horizontal space during native vertical slides.
        return bounds.xMin < screen.xMax && bounds.xMax > screen.xMin;
    }

    [HarmonyPatch(typeof(InventoryGui), "Awake")]
    private static class FeatureGuideLayoutAwakePatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(InventoryGui __instance) => CaptureFeatureGuideLayout(__instance);
    }

    [HarmonyPatch(typeof(InventoryGui), "OnDestroy")]
    private static class FeatureGuideLayoutDestroyPatch
    {
        private static void Postfix(InventoryGui __instance)
        {
            if (_featureGuideLayoutGui == __instance) ClearFeatureGuideLayout();
        }
    }
}
