using System.Linq;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // Better Archery expects a spacer and three ammo cells in the final row.
    // Keep InventorySlots' nine regular rows and every equipment index stable.
    private const string QuiverLayoutKey = ModGUID + ".BetterArcheryRow";
    private static BetterArcheryQuiverApi? _managedQuiver;
    private static int BetterArcheryExtraRows(int width) =>
        _managedQuiver != null && width == InventoryWidth ? 2 : 0;

    private static int GetQuiverStorageRow() => GetFixedRegularRows() + GetSlotTailRows(InventoryWidth) + 1;

    private static bool IsManagedQuiverSlot(Vector2i pos) =>
        _managedQuiver != null && pos.y >= GetFixedRegularRows() && (uint)pos.x < 3 && pos.y == GetQuiverStorageRow();

    private static bool SyncBetterArcheryQuiver(Player player, Inventory inventory)
    {
        if (_managedQuiver == null || player != Player.m_localPlayer || inventory.GetWidth() != InventoryWidth)
            return false;

        int row = GetQuiverStorageRow();
        if (_managedQuiver.Row != row)
        {
            _managedQuiver.Row = row;
            InvalidateInventoryPlacementCaches();
        }

        // A YAML reload or server sync can resize the equipment tail. Only
        // relocate ammo from a row we previously assigned to this player.
        NativeInventoryRows state = NativeRowCache.GetValue(player, static _ => new NativeInventoryRows());
        int previous = state.QuiverRow;
        state.QuiverRow = row;
        return previous > 0 && previous != row && !player.m_isLoading &&
               MoveQuiverContents(inventory, previous, row);
    }

    private static void RecordBetterArcheryQuiverRow(Player player)
    {
        if (_managedQuiver != null)
            player.m_customData[QuiverLayoutKey] = GetQuiverStorageRow().ToString();
    }

    private static void RestoreBetterArcheryQuiverRow(Player player)
    {
        if (_managedQuiver == null || player != Player.m_localPlayer) return;
        Inventory inventory = player.GetInventory();
        if (inventory.GetWidth() != InventoryWidth) return;
        int row = GetQuiverStorageRow();
        int previous;
        if (player.m_customData.TryGetValue(QuiverLayoutKey, out string stored))
        {
            if (!int.TryParse(stored, out previous) || previous <= GetFixedRegularRows()) return;
        }
        else
        {
            // Older saves have no provenance tag. Only treat the first three
            // native quiver cells as ammunition storage with an equipped quiver.
            if (!inventory.GetAllItems().Any(i => i.m_equipped && i.m_dropPrefab && i.m_dropPrefab.name == "LeatherQuiver")) return;
            previous = GetNativeInventoryRows(player) + 1;
            if (previous >= GetFixedRegularRows()) return;
        }

        if (previous != row) MoveQuiverContents(inventory, previous, row);
    }

    private static bool MoveQuiverContents(Inventory inventory, int previous, int row)
    {
        bool changed = false;
        for (int x = 0; x < 3; x++)
        {
            ItemData? item = inventory.GetItemAt(x, previous);
            if (item?.m_shared?.m_itemType != ItemData.ItemType.Ammo || inventory.GetItemAt(x, row) != null)
                continue;
            item.m_gridPos = new Vector2i(x, row);
            changed = true;
        }
        return changed;
    }

    // InventorySlots owns capacity, resizing and grave transfer. Better Archery
    // retains equipment, HUD, selection, controls and its three grid elements.
    private static bool UseNativePlayerOperation(Player __0, ref bool __result)
    {
        if (_managedQuiver == null || __0 != Player.m_localPlayer) return true;
        __result = true;
        return false;
    }

    private static bool UseSlotCapacity(Inventory __0, ref bool __result)
    {
        if (_managedQuiver == null || !TryGetLocalPlayerInventory(__0, out _)) return true;
        __result = false;
        return false;
    }

    private static bool AllowBetterArcheryRepair(Player __0) =>
        _managedQuiver == null || __0 != Player.m_localPlayer;

    private static bool AllowBetterArcheryGraveCleanup() => !Player.m_localPlayer;

    private static int QuiverDisplayRows(int original)
    {
        var player = Player.m_localPlayer;
        if (_managedQuiver == null || !player) return original;
        return GetInventoryViewportRows(GetUsableRegularRows(player));
    }
}
