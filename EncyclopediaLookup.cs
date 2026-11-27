using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventorySlots;

// Attached to the graphic that represents the prefab, including nested material and station icons.
internal sealed class CodexLookupTarget : MonoBehaviour, ICanvasRaycastFilter
{
    internal GameObject? Prefab;
    internal string? Id;
    private bool _lookupOnly;

    internal static void Bind(Component surface, GameObject? prefab, string? id = null, bool lookupOnly = false)
    {
        var target = surface.GetComponent<CodexLookupTarget>();
        if (target == null)
        {
            if (prefab == null && string.IsNullOrEmpty(id) && !lookupOnly) return;
            target = surface.gameObject.AddComponent<CodexLookupTarget>();
        }
        target.Prefab = prefab;
        target.Id = id;
        target._lookupOnly = lookupOnly;
        if (lookupOnly && surface is Graphic graphic) graphic.raycastTarget = true;
    }

    // Pinned portraits and gems normally let mouse clicks through to the inventory below them.
    internal static Transform? HitUnderPointer(EventSystem events, Vector2 position)
    {
        var hits = new List<RaycastResult>();
        _querying = true;
        try { events.RaycastAll(new PointerEventData(events) { position = position }, hits); }
        finally { _querying = false; }
        return hits.Count == 0 ? null : hits[0].gameObject.transform;
    }

    private static bool _querying;
    public bool IsRaycastLocationValid(Vector2 point, Camera camera) => !_lookupOnly || _querying;
}

public sealed partial class InventorySlotsPlugin
{
    private static void HandleCodexLookup(PovCharacterView view)
    {
        if (!_codexLookupKey.Value.IsKeyDown() || !CanUseCharacterTab(view, EncyclopediaTab) ||
            !ShowEncyclopedia || view.Closing || IsFeatureGuideHotkeyBlocked(view.Player) ||
            PovCharacterCraftTimer(view.Gui) >= 0f || PovCharacterDragItem(view.Gui) != null || PovCharacterDragGo(view.Gui) != null) return;
        if (Chainloader.PluginInfos.TryGetValue("com.maxsch.valheim.vnei", out var plugin) && plugin.Instance != null &&
            plugin.Instance.Config.TryGetEntry<KeyboardShortcut>("Hotkeys", "View Recipe Hotkey", out var other) &&
            other.Value.IsKeyDown()) return;

        try { OpenHoveredCodexEntry(view); }
        catch (Exception error) { Log.LogWarning("Could not open the hovered Codex entry: " + error.GetBaseException().Message); }
    }

    private static void OpenHoveredCodexEntry(PovCharacterView view)
    {
        var events = EventSystem.current;
        if (events == null) return;
        var hit = CodexLookupTarget.HitUnderPointer(events, GetUiMousePosition());
        if (hit == null) return;
        bool inCodex = view.Active && view.Tab == EncyclopediaTab;
        string? id = HoveredCodexPrefab(view.Gui, hit, inventoryOnly: inCodex);
        if (string.IsNullOrEmpty(id)) return;
        var catalog = view.LookupCatalog ??= new EncyclopediaCatalog();
        catalog.Refresh();
        bool knownOnly = EncyclopediaKnownOnly;
        if (!catalog.Items.TryGetValue(id!, out var item) || !EncyclopediaCatalog.CanShowItem(view.Player, item, knownOnly) ||
            !EncyclopediaCatalog.HasVisibleRoute(view.Player, item, knownOnly)) return;

        view.LookupTarget = id;
        try
        {
            if (inCodex) RefreshCharacterPage(view);
            else SelectCharacterNavigation(view, EncyclopediaTab);
        }
        finally { view.LookupTarget = null; }
    }

    private static string? HoveredCodexPrefab(InventoryGui gui, Transform hit, bool inventoryOnly)
    {
        for (Transform node = hit; node != null; node = node.parent)
        {
            if (node.TryGetComponent<CodexLookupTarget>(out var target))
                return inventoryOnly ? null : target.Id ?? CodexPrefabId(target.Prefab);
            if (node.TryGetComponent<CraftingRecipeGridMarker>(out var row))
                return !inventoryOnly && row.LookupPrefab != null && TryGetCraftingRecipePair(gui, row.Index, out var pair) &&
                    !IsVeiledRecipeMasked(pair) && CraftingLookupPrefab(pair) == row.LookupPrefab ? CodexPrefabId(row.LookupPrefab) : null;
            if (node.TryGetComponent<UIInputHandler>(out var handler))
                return TryGetInventoryGridItemFromHandler(gui.m_playerGrid, handler, out var item, out _) ||
                       TryGetInventoryGridItemFromHandler(gui.m_containerGrid, handler, out item, out _) ? GetItemPrefabName(item!) : null;
            if (!inventoryOnly && (node == gui.m_craftingStationIcon?.transform || node == gui.m_craftingStationLevelRoot))
                return CodexPrefabId(Player.m_localPlayer?.GetCurrentCraftingStation()?.gameObject);
            // A style selector or fold button can sit inside an item. It has its own meaning.
            if (node.GetComponent<Selectable>() != null) break;
        }
        return null;
    }

    private static GameObject? CraftingLookupPrefab(InventoryGui.RecipeDataPair pair) => pair.ItemData != null
        ? pair.ItemData.m_dropPrefab : pair.Recipe?.m_item?.m_itemData.m_dropPrefab ?? pair.Recipe?.m_item?.gameObject;

    private static string? CodexPrefabId(GameObject? prefab)
    {
        if (prefab == null) return null;
        if (prefab.GetComponent<CraftingStation>() != null)
            prefab = prefab.GetComponentInParent<Piece>()?.gameObject ?? prefab.GetComponentInParent<ZNetView>()?.gameObject ?? prefab;
        return CleanPrefabName(prefab.name);
    }
}
