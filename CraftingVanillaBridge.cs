using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static bool CanReuseNativeCraftingRows(InventoryGui gui) =>
        !IsDedicatedServer && gui != null && gui == InventoryGui.instance && Player.m_localPlayer != null &&
        gui.m_recipeListRoot != null && gui.m_recipeElementPrefab != null &&
        !IsPathOfValheimanCraftingWindowActive(gui) && IsNativeCraftingRecipeTab(gui);

    // Show rebuilds before the inventory hierarchy becomes active, so both
    // native row paths must use local tab selection rather than visibility.
    private static bool IsNativeCraftingRecipeTab(InventoryGui gui) =>
        IsCraftingPrimaryTabSelected(gui) &&
        !IsPathOfValheimanSalvageTab(gui) && !IsJewelcraftingCraftingRedesignTab(gui) &&
        !IsRecycleNReclaimReclaimTabActive(gui) && !HasActiveForeignCraftingTab(gui, includeHiddenInventory: true);

    internal static GameObject? PrepareCraftingRecipeListRebuild(InventoryGui gui)
    {
        if (IsDedicatedServer || gui == null || gui != InventoryGui.instance || Player.m_localPlayer == null ||
            gui.m_recipeListRoot == null) return null;
        if (IsPathOfValheimanCraftingWindowActive(gui)) return null;

        if (!IsNativeCraftingRecipeTab(gui))
        {
            // The previous close may have kept our native rows suppressed. Give
            // foreign rebuilds their original input UI state before they run.
            if (_craftingVanillaRecipeElementsHidden)
            {
                SetCraftingVanillaRecipeElementsVisible(gui, visible: true);
                _craftingVanillaRecipeElementsHidden = false;
            }
            return null;
        }

        GameObject root = gui.m_recipeListRoot.gameObject;
        if (!root.activeSelf) return null;
        root.SetActive(false);
        // Do not mark the rows hidden: vanilla is about to create new row objects.
        return root;
    }

    internal static void RestoreFailedCraftingRecipeListRebuild(InventoryGui gui, GameObject? changedRoot)
    {
        // Restore only the exact hierarchy changed by this invocation. Never
        // swallow the original exception or restore over a replacement GUI/root.
        try
        {
            if (gui == InventoryGui.instance && changedRoot != null && gui.m_recipeListRoot != null &&
                gui.m_recipeListRoot.gameObject == changedRoot) changedRoot.SetActive(true);
        }
        catch (Exception error)
        {
            Log.LogWarning($"Crafting recipe UI cleanup failed: {error.Message}");
        }
    }

    private static bool IsForeignCraftingUiTransform(InventoryGui gui, Transform transform)
    {
        if (transform == null || gui.m_crafting == null || !transform.IsChildOf(gui.m_crafting))
        {
            return false;
        }

        if (IsOwnedCraftingUiTransform(transform))
        {
            return false;
        }

        if (IsKnownVanillaCraftingTransform(gui, transform))
        {
            return false;
        }

        return HasForeignCraftingUiAncestor(gui, transform);
    }

    private static bool HasForeignCraftingUiAncestor(InventoryGui gui, Transform transform)
    {
        if (IsVneiUiTransform(transform, gui.m_crafting))
        {
            return true;
        }

        Transform? cursor = transform;
        while (cursor != null && cursor != gui.m_crafting)
        {
            string lowerName = cursor.name.ToLowerInvariant();
            if (lowerName.Contains("jewelcrafting") ||
                lowerName.Contains("augment") ||
                lowerName.Contains("synergy"))
            {
                return true;
            }

            foreach (MonoBehaviour behaviour in cursor.GetComponents<MonoBehaviour>())
            {
                Type? type = behaviour != null ? behaviour.GetType() : null;
                string ns = type?.Namespace ?? "";
                if (ns.StartsWith("Jewelcrafting", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            cursor = cursor.parent;
        }

        return false;
    }

    private static bool IsKnownVanillaCraftingTransform(InventoryGui gui, Transform transform)
    {
        if (transform == gui.m_recipeListRoot)
        {
            return true;
        }

        if (gui.m_availableRecipes != null)
        {
            foreach (InventoryGui.RecipeDataPair pair in gui.m_availableRecipes)
            {
                Transform? recipeElement = pair.InterfaceElement != null && !IsUnityNull(pair.InterfaceElement)
                    ? pair.InterfaceElement.transform
                    : null;
                if (recipeElement != null && transform.IsChildOf(recipeElement))
                {
                    return true;
                }
            }
        }

        foreach (Transform? root in GetKnownVanillaCraftingRoots(gui))
        {
            if (root != null && !IsUnityNull(root) && transform.IsChildOf(root))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<Transform?> GetKnownVanillaCraftingRoots(InventoryGui gui)
    {
        yield return gui.m_recipeListScroll != null ? gui.m_recipeListScroll.transform : null;
        yield return gui.m_recipeIcon != null ? gui.m_recipeIcon.transform : null;
        yield return gui.m_recipeName != null ? gui.m_recipeName.transform : null;
        yield return gui.m_recipeDecription != null ? gui.m_recipeDecription.transform : null;
        yield return gui.m_itemCraftType != null ? gui.m_itemCraftType.transform : null;
        yield return gui.m_variantButton != null ? gui.m_variantButton.transform : null;
        yield return gui.m_minStationLevelIcon != null ? gui.m_minStationLevelIcon.transform : null;
        yield return gui.m_minStationLevelText != null ? gui.m_minStationLevelText.transform : null;
        yield return gui.m_craftButton != null ? gui.m_craftButton.transform : null;
        yield return gui.m_repairButton != null ? gui.m_repairButton.transform : null;
        yield return gui.m_repairButtonGlow != null ? gui.m_repairButtonGlow.transform : null;
        yield return gui.m_tabCraft != null ? gui.m_tabCraft.transform : null;
        yield return gui.m_tabUpgrade != null ? gui.m_tabUpgrade.transform : null;
    }

    private static bool IsOwnedCraftingUiTransform(Transform transform)
    {
        if (transform == null)
        {
            return false;
        }

        if (transform.name.StartsWith("InventorySlots_", StringComparison.Ordinal))
        {
            return true;
        }

        bool Under(RectTransform? root) => root != null && !IsUnityNull(root) && transform.IsChildOf(root);
        return Under(_craftingRecipeGrid) || Under(CraftingUi.TooltipRecipeOverlay) ||
               Under(_craftingRecipeScrollbar) || Under(_craftingGroupRail) || Under(_craftingCountInputRect) ||
               Under(CraftingUi.SearchInputRect) || Under(_craftingSortModeButtonGroup) || Under(_craftingViewButton) ||
               Under(_craftingListDetails.Root) || Under(_craftingControlsBackground);
    }

    private static bool IsVneiCraftingTransform(Transform? transform)
    {
        InventoryGui? gui = InventoryGui.instance;
        if (transform == null || gui == null || IsUnityNull(gui) || gui.m_crafting == null || !transform.IsChildOf(gui.m_crafting))
        {
            return false;
        }

        return IsVneiUiTransform(transform, stopAt: gui.m_crafting);
    }

    private static bool IsVneiCraftingTabActive(InventoryGui gui)
    {
        if (gui.m_tabCraft == null || gui.m_tabUpgrade == null)
        {
            return false;
        }

        Transform? tabRoot = gui.m_tabCraft.transform.parent;
        if (tabRoot == null)
        {
            return false;
        }

        foreach (Button button in tabRoot.GetComponentsInChildren<Button>(includeInactive: true))
        {
            if (button == null ||
                IsUnityNull(button) ||
                button == gui.m_tabCraft ||
                button == gui.m_tabUpgrade ||
                button.interactable ||
                !button.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (IsVneiUiTransform(button.transform, stopAt: tabRoot.parent))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsVneiUiTransform(Transform? transform, Transform? stopAt = null)
    {
        for (Transform? cursor = transform; cursor != null && cursor != stopAt; cursor = cursor.parent)
        {
            string lowerName = cursor.name.ToLowerInvariant();
            if (lowerName.Contains("vnei"))
            {
                return true;
            }

            foreach (MonoBehaviour behaviour in cursor.GetComponents<MonoBehaviour>())
            {
                Type? type = behaviour != null ? behaviour.GetType() : null;
                string ns = type?.Namespace ?? "";
                string assemblyName = type?.Assembly.GetName().Name ?? "";
                if (ns.StartsWith("VNEI", StringComparison.Ordinal) ||
                    assemblyName.IndexOf("VNEI", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void SetCraftingVanillaDetailVisible(InventoryGui gui, bool visible)
    {
        if (gui.m_recipeIcon != null)
        {
            gui.m_recipeIcon.gameObject.SetActive(visible);
        }

        if (gui.m_recipeName != null)
        {
            gui.m_recipeName.gameObject.SetActive(visible);
        }

        if (gui.m_recipeDecription != null)
        {
            gui.m_recipeDecription.gameObject.SetActive(visible);
        }

        if (gui.m_itemCraftType != null)
        {
            gui.m_itemCraftType.gameObject.SetActive(visible);
        }

        if (gui.m_variantButton != null)
        {
            gui.m_variantButton.gameObject.SetActive(visible);
        }

        if (gui.m_minStationLevelIcon != null)
        {
            gui.m_minStationLevelIcon.gameObject.SetActive(visible);
        }

        if (gui.m_minStationLevelText != null)
        {
            gui.m_minStationLevelText.gameObject.SetActive(visible);
        }
    }

    private static void EnsureCraftingVanillaRecipeElementsHidden(InventoryGui gui)
    {
        if (_craftingVanillaRecipeElementsHidden &&
            (gui.m_recipeListRoot == null || IsUnityNull(gui.m_recipeListRoot) || !gui.m_recipeListRoot.gameObject.activeSelf))
        {
            return;
        }

        SetCraftingVanillaRecipeListRootVisible(gui, visible: false);
        SetCraftingVanillaRecipeElementsVisible(gui, visible: false);
        _craftingVanillaRecipeElementsHidden = true;
    }

    internal static void InvalidateCraftingVanillaHiddenState()
    {
        _craftingVanillaRecipeElementsHidden = false;
        _craftingVanillaPanelBackgroundsHidden = false;
    }

    private static void SetCraftingVanillaRecipeListRootVisible(InventoryGui gui, bool visible)
    {
        if (gui.m_recipeListRoot != null && !IsUnityNull(gui.m_recipeListRoot))
        {
            gui.m_recipeListRoot.gameObject.SetActive(visible);
        }
    }

    private static void SetCraftingVanillaRecipeElementsVisible(InventoryGui gui, bool visible)
    {
        SetCraftingVanillaRecipeListRootVisible(gui, visible);

        if (gui.m_availableRecipes == null)
        {
            return;
        }

        foreach (InventoryGui.RecipeDataPair pair in gui.m_availableRecipes)
        {
            if (pair.InterfaceElement != null && !IsUnityNull(pair.InterfaceElement))
            {
                pair.InterfaceElement.SetActive(visible);
            }
        }
    }

    private static void EnsureCraftingVanillaPanelBackgroundsHidden(InventoryGui gui)
    {
        SuppressCraftingRequiredStationLevelOriginalBackground(gui);

        if (_craftingVanillaPanelBackgroundsHidden && CraftingVanillaPanelBackgroundStates.Count > 0)
        {
            return;
        }

        SetCraftingVanillaPanelBackgroundsVisible(gui, visible: false);
        _craftingVanillaPanelBackgroundsHidden = true;
    }

    private static void SetCraftingVanillaPanelBackgroundsVisible(InventoryGui gui, bool visible)
    {
        if (visible)
        {
            foreach (KeyValuePair<Image, bool> state in CraftingVanillaPanelBackgroundStates.ToArray())
            {
                Image image = state.Key;
                if (image == null || IsUnityNull(image))
                {
                    continue;
                }

                image.enabled = state.Value;
            }

            CraftingVanillaPanelBackgroundStates.Clear();
            _craftingVanillaPanelBackgroundsHidden = false;
            return;
        }

        foreach (Image image in FindCraftingVanillaPanelBackgroundImages(gui))
        {
            if (image == null || IsUnityNull(image))
            {
                continue;
            }

            if (!CraftingVanillaPanelBackgroundStates.ContainsKey(image))
            {
                CraftingVanillaPanelBackgroundStates[image] = image.enabled;
            }

            image.enabled = false;
        }
    }

    private static IEnumerable<Image> FindCraftingVanillaPanelBackgroundImages(InventoryGui gui)
    {
        if (gui.m_crafting == null)
        {
            yield break;
        }

        var yielded = new HashSet<Image>();
        var scanRoots = new HashSet<Transform>();
        var fieldSubtrees = new List<Transform>(4);
        foreach (string panelName in new[] { "RecipeList", "Decription", "Description" })
        {
            Transform? panel = gui.m_crafting.Find(panelName);
            if (panel == null)
            {
                continue;
            }

            scanRoots.Add(panel);
            Image? panelImage = panel.GetComponent<Image>();
            if (panelImage != null && ShouldHideCraftingPanelBackgroundImage(gui, panelImage) && yielded.Add(panelImage))
            {
                yield return panelImage;
            }
        }

        foreach (Transform? anchor in new[]
                 {
                     gui.m_recipeListRoot,
                     gui.m_recipeListScroll != null ? gui.m_recipeListScroll.transform : null,
                     gui.m_minStationLevelIcon != null ? gui.m_minStationLevelIcon.transform : null,
                     gui.m_minStationLevelText != null ? gui.m_minStationLevelText.transform : null
                 })
        {
            Transform? outermostParent = null;
            for (Transform? cursor = anchor; cursor != null && cursor != gui.m_crafting; cursor = cursor.parent)
            {
                // The images on the anchor and its ancestors qualify regardless of name.
                foreach (Image image in cursor.GetComponents<Image>())
                {
                    if (ShouldHideCraftingPanelBackgroundImage(gui, image) && yielded.Add(image))
                        yield return image;
                }
                Transform? parent = cursor.parent;
                if (parent != null && parent != gui.m_crafting)
                    outermostParent = parent;
            }

            // Every parent scan for this field was contained in the outermost one.
            // A direct child of the crafting panel only contributes its own Images.
            if (outermostParent == null) continue;
            if (outermostParent.IsChildOf(gui.m_crafting)) scanRoots.Add(outermostParent);
            else if (gui.m_crafting.IsChildOf(outermostParent)) scanRoots.Add(gui.m_crafting);
            else continue;
            fieldSubtrees.Add(anchor!);
        }

        bool UnderField(Transform candidate)
        {
            foreach (Transform field in fieldSubtrees)
                if (field != null && candidate.IsChildOf(field)) return true;
            return false;
        }

        // Named panels and fields often select the same branch containing every recipe row.
        foreach (Transform root in scanRoots)
        {
            if (root == null || (root != gui.m_crafting && scanRoots.Contains(gui.m_crafting))) continue;
            foreach (Image image in root.GetComponentsInChildren<Image>(includeInactive: true))
            {
                if (image == null || yielded.Contains(image)) continue;
                Transform candidate = image.transform;
                if ((UnderField(candidate) || IsCraftingBackgroundLikeImage(candidate)) &&
                    ShouldHideCraftingPanelBackgroundImage(gui, image) && yielded.Add(image))
                    yield return image;
            }
        }
    }

    private static bool ShouldHideCraftingPanelBackgroundImage(InventoryGui gui, Image image)
    {
        if (image == null || IsUnityNull(image) || image == gui.m_minStationLevelIcon)
        {
            return false;
        }

        Transform transform = image.transform;
        if (transform == gui.m_crafting || !transform.IsChildOf(gui.m_crafting))
        {
            return false;
        }

        if (gui.m_recipeListScroll != null && transform.IsChildOf(gui.m_recipeListScroll.transform))
        {
            return false;
        }

        return !IsOwnedCraftingUiTransform(transform);
    }

    private static bool IsCraftingBackgroundLikeImage(Transform imageTransform)
    {
        string lowerName = imageTransform.name.ToLowerInvariant();
        return lowerName.Contains("bkg") ||
               lowerName.Contains("background") ||
               lowerName.Contains("frame") ||
               lowerName.Contains("border") ||
               lowerName.Contains("panel");
    }

}
