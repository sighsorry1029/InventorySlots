using System;
using System.Reflection;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static bool TryRequestCodexCheat(Player player, EncyclopediaItem item, int quality)
    {
        if (!CanCheatCodexPrefab(player, item)) return false;
        AppearanceCommandAccess.RequestAction(player, allowed => CompleteCodexCheat(player, item, quality, allowed));
        return true;
    }

    private static void CompleteCodexCheat(Player player, EncyclopediaItem item, int quality, bool allowed)
    {
        if (!CanCheatCodexPrefab(player, item)) return;
        if (!allowed)
        {
            player.Message(MessageHud.MessageType.Center, "$inventoryslots_codex_cheat_denied");
            return;
        }
        if (item.Kind == EncyclopediaKind.Item)
        {
            var data = item.Prefab.GetComponent<ItemDrop>()?.m_itemData?.Clone();
            if (data?.m_shared == null || data.m_shared.m_maxStackSize < 1) return;
            data.m_dropPrefab = item.Prefab;
            data.m_stack = data.m_shared.m_maxStackSize;
            data.m_quality = Math.Max(1, Math.Min(quality, data.m_shared.m_maxQuality));
            data.m_worldLevel = (byte)Game.m_worldLevel;
            data.m_durability = data.GetMaxDurability();
            data.m_cheated = !PlayerProfile.s_bypassCheatChecks;
            var inventory = player.GetInventory();
            if (!inventory.CanAddItem(data, data.m_stack) || !inventory.AddItem(data))
                player.Message(MessageHud.MessageType.Center, "$inventoryslots_codex_cheat_no_space");
            return;
        }

        // Resolve the native spawn command's internal ZDO marker before creating the object.
        var mark = CodexSpawnMarker.SetCheated;
        if (mark == null && item.Prefab.GetComponent<ZNetView>() != null)
        {
            player.Message(MessageHud.MessageType.Center, "$inventoryslots_codex_cheat_spawn_unavailable");
            return;
        }
        var position = player.transform.position + player.transform.forward * 2f + Vector3.up;
        var spawned = UnityEngine.Object.Instantiate(item.Prefab, position, Quaternion.identity);
        if (spawned.GetComponent<ZNetView>() is { } view && view.IsValid())
            mark?.Invoke(view.GetZDO(), !PlayerProfile.s_bypassCheatChecks);
    }

    private static bool CanCheatCodexPrefab(Player player, EncyclopediaItem item)
    {
        if (_instance == null || !_instance.isActiveAndEnabled || !CodexCheatingEnabled ||
            player == null || !ReferenceEquals(player, Player.m_localPlayer) || player.m_isLoading || player.IsDead() ||
            item.Prefab == null || _povCharacterView is not { Active: true, Closing: false, Tab: EncyclopediaTab } view ||
            !ReferenceEquals(view.Player, player) || !InventoryGui.IsVisible() || IsInventoryPanelClosing(view.Gui) ||
            view.LookupCatalog is not { } catalog) return false;

        catalog.Refresh();
        return catalog.Items.TryGetValue(item.Id, out var current) && current.Kind == item.Kind &&
            ReferenceEquals(current.Prefab, item.Prefab) && EncyclopediaCatalog.CanShowItem(player, current, EncyclopediaKnownOnly);
    }

    private static class CodexSpawnMarker
    {
        internal static readonly Action<ZDO, bool>? SetCheated = typeof(ZDO).Assembly.GetType("CheatUtils")?
            .GetMethod("SetCheated", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(ZDO), typeof(bool) }, null)?
            .CreateDelegate(typeof(Action<ZDO, bool>)) as Action<ZDO, bool>;
    }
}
