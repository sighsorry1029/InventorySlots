using TMPro;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly Color StationLevelGold = new(1f, .81f, 0f);

    private sealed class StationBadgeView : MonoBehaviour
    {
        internal TMP_Text Level = null!;
    }

    private static void LayoutCraftingStationNumber(TMP_Text number, RectTransform icon)
    {
        var label = number.rectTransform;
        var parent = (RectTransform)label.parent;
        var bounds = icon.rect;
        Vector2 min = new(bounds.xMin, bounds.yMin);
        Vector2 max = new(bounds.xMax, bounds.yMax);
        if (parent != icon)
        {
            min = parent.InverseTransformPoint(icon.TransformPoint(min));
            max = parent.InverseTransformPoint(icon.TransformPoint(max));
        }
        float side = Mathf.Min(max.x - min.x, max.y - min.y);
        if (side <= 0f) return;

        // Use the centered icon square, including when the surrounding recipe cell is wider.
        float right = (min.x + max.x + side) * .5f;
        float bottom = (min.y + max.y - side) * .5f;
        var parentBounds = parent.rect;
        var corner = new Vector2(1f, 0f);
        // TMP's BaselineRight puts the baseline at the vertical center of its text rect.
        // Anchor that baseline at the recipe icon's lower edge inset regardless of font size.
        float rightInset = side * (2f / 44f);
        SetRectLayout(label, corner, corner, new Vector2(1f, .5f),
            new Vector2(right - parentBounds.xMax - rightInset, bottom - parentBounds.yMin + side * .10f),
            new Vector2(side - 2f * rightInset, side));
        number.alignment = TextAlignmentOptions.BaselineRight;
        float fontSize = side * .5f; // Native station header: 32-point text on a 64-unit icon.
        if (number.enableAutoSizing)
        {
            number.fontSizeMin = fontSize * .25f;
            number.fontSizeMax = fontSize;
        }
        else number.fontSize = fontSize;
    }

    private static void SetCraftingStationBadge(RectTransform owner, RectTransform icon, string level, Color color)
    {
        owner.TryGetComponent(out StationBadgeView view);
        if (level.Length == 0)
        {
            if (view != null) view.Level.gameObject.SetActive(false);
            return;
        }

        if (view == null)
        {
            view = owner.gameObject.AddComponent<StationBadgeView>();
            view.Level = NewPovCharacterText(owner, "Required station level", 32f);
            var native = InventoryGui.instance?.m_craftingStationLevel;
            if (native != null && native.font != null)
            {
                view.Level.font = native.font;
                view.Level.fontSharedMaterial = native.fontSharedMaterial;
                view.Level.fontStyle = native.fontStyle;
                view.Level.fontWeight = native.fontWeight;
            }
            else
            {
                view.Level.outlineColor = new Color32(32, 19, 6, 255);
                view.Level.outlineWidth = .18f;
            }
            view.Level.enableAutoSizing = true;
            view.Level.textWrappingMode = TextWrappingModes.NoWrap;
        }
        LayoutCraftingStationNumber(view.Level, icon);
        view.Level.gameObject.SetActive(true);
        view.Level.text = level;
        view.Level.color = color;
    }
}
