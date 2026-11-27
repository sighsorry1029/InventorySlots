using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static void ToggleCraftingRecipeTooltip(InventoryGui gui, int index)
    {
        if (!TryGetCraftingRecipePair(gui, index, out _))
        {
            return;
        }

        PinnedTooltipContext context = GetCurrentCraftingPinnedTooltipContext(gui);
        if (context == PinnedTooltipContext.None)
        {
            return;
        }

        SetPinnedTooltipContext(context);

        int existingSlot = FindCraftingPinnedTooltipSlot(index);
        if (existingSlot >= 0)
        {
            List<int> remaining = GetActiveCraftingPinnedTooltipIndices();
            remaining.RemoveAll(activeIndex => activeIndex == index);
            RebuildCraftingPinnedTooltips(gui, remaining);
            CraftingController.MarkRecipeGridLayoutDirty();
            return;
        }

        List<int> indices = GetActiveCraftingPinnedTooltipIndices();
        int activeSlots = GetActivePinnedTooltipSlotCount();
        if (indices.Count >= activeSlots)
        {
            indices.Insert(0, index);
            indices.RemoveAt(indices.Count - 1);
        }
        else
        {
            indices.Add(index);
        }

        RebuildCraftingPinnedTooltips(gui, indices);
        CraftingController.MarkRecipeGridLayoutDirty();
    }

    private static int FindCraftingPinnedTooltipSlot(int index)
    {
        for (int slot = 0; slot < PinnedTooltips.Crafting.RecipeIndices.Length; slot++)
        {
            RectTransform? panel = PinnedTooltips.Crafting.Panels[slot];
            if (panel != null &&
                !IsUnityNull(panel) &&
                panel.gameObject.activeSelf &&
                PinnedTooltips.Crafting.RecipeIndices[slot] == index)
            {
                return slot;
            }
        }

        return -1;
    }

    private static List<int> GetActiveCraftingPinnedTooltipIndices()
    {
        List<int> indices = new();
        int firstSlot = GetFirstActiveCraftingPinnedTooltipSlot();
        for (int i = PinnedTooltipSlotCount - 1; i >= firstSlot; i--)
        {
            RectTransform? panel = PinnedTooltips.Crafting.Panels[i];
            int index = PinnedTooltips.Crafting.RecipeIndices[i];
            if (panel != null && !IsUnityNull(panel) && panel.gameObject.activeSelf && index >= 0)
            {
                indices.Add(index);
            }
        }

        return indices;
    }

    private static void RebuildCraftingPinnedTooltips(InventoryGui gui, List<int> indices)
    {
        HideCraftingPinnedTooltips();
        int slot = PinnedTooltipSlotCount - 1;
        int firstSlot = GetFirstActiveCraftingPinnedTooltipSlot();
        foreach (int index in indices)
        {
            if (slot < firstSlot)
            {
                break;
            }

            PinCraftingRecipeTooltip(gui, index, slot--);
        }
    }

    private static void PinCraftingRecipeTooltip(InventoryGui gui, int index, int slot)
    {
        if (slot < 0 || slot >= PinnedTooltips.Crafting.Panels.Length || !TryGetCraftingRecipePair(gui, index, out InventoryGui.RecipeDataPair pair))
        {
            return;
        }

        PinnedTooltipContext context = GetCurrentCraftingPinnedTooltipContext(gui);
        if (context == PinnedTooltipContext.None)
        {
            return;
        }

        SetPinnedTooltipContext(context);
        RectTransform panel = EnsureCraftingPinnedTooltipPanel(gui, slot);
        HideInventoryPinnedTooltips();
        RectTransform parent = panel.parent as RectTransform ?? gui.m_crafting;
        Vector2 size = GetPinnedTooltipPanelSize(parent);
        Vector2 position = GetPinnedTooltipPosition(parent, slot, size, CraftingPinnedTooltipFixedOffset);
        SetCenteredRectLayout(panel, position, size);
        ConfigurePinnedTooltipPanelBackground(panel);
        panel.SetAsLastSibling();
        panel.gameObject.SetActive(true);
        PinnedTooltips.Crafting.RecipeIndices[slot] = index;
        bool veiledMasked = IsVeiledRecipeMasked(pair);

        if (PinnedTooltips.Crafting.Icons[slot] != null && pair.Recipe != null && pair.Recipe.m_item != null)
        {
            PinnedTooltips.Crafting.Icons[slot]!.sprite = GetCraftingRecipeIcon(pair);
            PinnedTooltips.Crafting.Icons[slot]!.color = veiledMasked ? Color.black : Color.white;
            CodexLookupTarget.Bind(PinnedTooltips.Crafting.Icons[slot]!, veiledMasked ? null : CraftingLookupPrefab(pair), lookupOnly: true);
            PinnedTooltips.Crafting.Icons[slot]!.gameObject.SetActive(true);
        }
        else if (PinnedTooltips.Crafting.Icons[slot] is { } emptyIcon) emptyIcon.gameObject.SetActive(false);

        if (PinnedTooltips.Crafting.Texts[slot] != null)
        {
            TMP_Text text = PinnedTooltips.Crafting.Texts[slot]!;
            ApplyDefaultFontAsset(text);
            ApplyTooltipSourceFont(text, "Text");
            text.enabled = true;
            text.gameObject.SetActive(true);
            text.color = Color.white;
            text.overflowMode = TextOverflowModes.Overflow;
            string body = BuildCraftingPinnedTooltipText(pair, out string topic);
            SetPinnedTooltipContent(panel, text, topic, body);
        }

        PinnedTooltipPanelUiCache cache = panel.GetComponent<PinnedTooltipPanelUiCache>();
        UpdatePinnedCraftingRecipeGrid(cache, pair, force: true);
        bool hasJewelcraftingTooltip = !veiledMasked && UpdateCraftingJewelcraftingTooltip(panel, pair, ref PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot]);
        if (hasJewelcraftingTooltip)
        {
            HideCraftingGemIconRow(ref PinnedTooltips.Crafting.GemIconRows[slot]);
        }
        else if (veiledMasked)
        {
            if (PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot] != null && !IsUnityNull(PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot]))
            {
                PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot]!.gameObject.SetActive(false);
            }

            HideCraftingGemIconRow(ref PinnedTooltips.Crafting.GemIconRows[slot]);
        }
        else
        {
            UpdateCraftingGemIconRow(cache.CraftingFooter!, pair, ref PinnedTooltips.Crafting.GemIconRows[slot],
                new Vector2(0f, cache.CraftingRecipeGridHeight + 10f), iconSize: 28f, gap: 6f);
        }

        if (PinnedTooltips.Crafting.Texts[slot] != null)
        {
            LayoutPinnedCraftingTooltip(panel, PinnedTooltips.Crafting.Texts[slot]!, slot, resetScroll: true);
        }

        CraftingController.MarkRecipeGridLayoutDirty();
    }

    private static bool UpdatePinnedCraftingRecipeGrid(PinnedTooltipPanelUiCache cache, InventoryGui.RecipeDataPair pair, bool force = false)
    {
        string signature = GetCraftingTooltipRecipeRowSignature(pair, out _);
        if (!force && cache.CraftingRecipeSignature == signature)
            return false;

        cache.CraftingRecipeGridHeight = ConfigureCraftingTooltipRecipeRow(cache.CraftingFooter!, pair, Vector2.zero, slotSize: 54f, gap: 8f);
        cache.CraftingRecipeSignature = signature;
        return true;
    }

    private static bool ShouldScrollPinnedCraftingFooter(float panelHeight, float footerHeight) =>
        panelHeight < 102f + 72f + footerHeight;

    private static void LayoutPinnedCraftingTooltip(RectTransform panel, TMP_Text text, int slot, bool resetScroll)
    {
        PinnedTooltipPanelUiCache cache = panel.GetComponent<PinnedTooltipPanelUiCache>();
        RectTransform footer = cache.CraftingFooter!;
        RectTransform? gemRow = PinnedTooltips.Crafting.GemIconRows[slot];
        bool hasGemRow = gemRow != null && gemRow.gameObject.activeSelf;
        float gridHeight = cache.CraftingRecipeGridHeight;
        Vector2 gemPosition = new(0f, gridHeight + 10f);
        if (hasGemRow && gemRow!.anchoredPosition != gemPosition)
            gemRow.anchoredPosition = gemPosition;

        // Include the panel's 18-unit bottom inset and the gap before the body.
        float footerHeight = gridHeight + (hasGemRow ? 70f : 38f);
        float panelHeight = GetPinnedTooltipPanelSize(panel.parent as RectTransform).y;
        cache.CraftingPanelHeight = panelHeight;
        bool scrollFooter = ShouldScrollPinnedCraftingFooter(panelHeight, footerHeight);
        RectTransform parent = scrollFooter ? cache.TextScrollBody.Content! : panel;
        if (footer.parent != parent)
            footer.SetParent(parent, false);
        Vector2 footerSize = new(panel.rect.width - 36f, footerHeight - 18f);
        if (scrollFooter && !Mathf.Approximately(footer.sizeDelta.y, footerSize.y))
            footer.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, footerSize.y);
        if (!scrollFooter)
            SetRectLayout(footer, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(18f, 18f), footerSize);

        float bottomReserved = scrollFooter ? 18f : footerHeight;
        ApplyPinnedTooltipDynamicTextLayout(panel, text, slot, CraftingPinnedTooltipFixedOffset, topReserved: 102f, bottomReserved,
            maxTextViewportHeight: Mathf.Max(120f, panelHeight - 102f - bottomReserved), resetScroll: resetScroll);
    }

    private static bool IsCraftingRecipeTooltipPinned(int index)
    {
        if (index < 0)
        {
            return false;
        }

        for (int i = 0; i < PinnedTooltips.Crafting.Panels.Length; i++)
        {
            RectTransform? panel = PinnedTooltips.Crafting.Panels[i];
            if (panel != null &&
                !IsUnityNull(panel) &&
                panel.gameObject.activeSelf &&
                PinnedTooltips.Crafting.RecipeIndices[i] == index)
            {
                return true;
            }
        }

        return false;
    }

    private static RectTransform EnsureCraftingPinnedTooltipPanel(InventoryGui gui, int slot)
    {
        // Keep the Crafting coordinate frame, but render outside its branch so
        // sort controls cannot cover a pinned comparison card.
        RectTransform parent = EnsureInventoryOverlayHost(gui, PinnedTooltips.Crafting.Host,
            gui.m_crafting, "CraftingPinnedTooltips", keepOnTop: true);
        RectTransform panel = EnsurePinnedTooltipPanel(parent, CraftingPinnedTooltipNamePrefix + slot, PinnedTooltips.Crafting.Panels[slot]);
        PinnedTooltips.Crafting.Icons[slot] = EnsurePinnedTooltipIcon(panel);
        PinnedTooltips.Crafting.Texts[slot] = EnsurePinnedTooltipBodyText(panel, 16f);
        PinnedTooltipPanelUiCache cache = panel.GetComponent<PinnedTooltipPanelUiCache>();
        if (cache.CraftingFooter == null)
        {
            cache.CraftingFooter = new GameObject("CraftingFooter", typeof(RectTransform)).GetComponent<RectTransform>();
            cache.CraftingFooter.SetParent(panel, false);
        }
        PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot] = FindJewelcraftingTooltipRoot(panel);
        PinnedTooltips.Crafting.GemIconRows[slot] = cache.CraftingFooter.Find(CraftingGemIconRowName) as RectTransform;

        PinnedTooltips.Crafting.Panels[slot] = panel;
        return panel;
    }

    private static void HideCraftingPinnedTooltips()
    {
        for (int i = 0; i < PinnedTooltips.Crafting.Panels.Length; i++)
        {
            HideCraftingPinnedTooltip(i);
        }
    }

    private static void HideCraftingPinnedTooltip(int slot)
    {
        if (slot < 0 || slot >= PinnedTooltips.Crafting.Panels.Length)
        {
            return;
        }

        if (PinnedTooltips.Crafting.Panels[slot] != null && !IsUnityNull(PinnedTooltips.Crafting.Panels[slot]))
        {
            ResetPinnedTooltipTextScrollState(PinnedTooltips.Crafting.Panels[slot]!);
            PinnedTooltips.Crafting.Panels[slot]!.gameObject.SetActive(false);
        }

        if (PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot] != null && !IsUnityNull(PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot]))
        {
            PinnedTooltips.Crafting.JewelcraftingTooltipRoots[slot]!.gameObject.SetActive(false);
        }

        if (PinnedTooltips.Crafting.GemIconRows[slot] != null && !IsUnityNull(PinnedTooltips.Crafting.GemIconRows[slot]))
        {
            PinnedTooltips.Crafting.GemIconRows[slot]!.gameObject.SetActive(false);
        }

        PinnedTooltips.Crafting.RecipeIndices[slot] = -1;
        CraftingController.MarkRecipeGridLayoutDirty();
    }

    private static string BuildCraftingPinnedTooltipText(InventoryGui.RecipeDataPair pair, out string topic)
    {
        string displayName = GetCraftingRecipeDisplayName(pair);
        string itemTooltip = GetCraftingRecipeTooltip(pair);
        topic = $"<color=#FFD36A>{displayName}</color>";
        return itemTooltip;
    }
}
