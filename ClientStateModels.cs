using System;
using System.Collections.Generic;

namespace InventorySlots;

internal sealed class InventorySlotsFavoriteSlot
{
    public int X { get; set; }
    public int Y { get; set; }
    public string Prefab { get; set; } = "";
}

internal sealed class InventorySlotsClientState
{
    public InventorySlotsClientInventoryState Inventory { get; set; } = new();
    public Dictionary<string, InventorySlotsClientPlayerState> Players { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed class InventorySlotsClientInventoryState
{
    public int LastExpandableRows { get; set; } = ClientStateCore.DefaultLastExpandableRows;
    public int AppearanceGridColumns { get; set; } = ClientStateCore.MaxGridColumns;
    public int CodexGridColumns { get; set; } = ClientStateCore.MaxGridColumns;
    public InventorySlotsClientPanelPosition EquipmentSlotsPanelPosition { get; set; } = new(
        ClientStateCore.DefaultEquipmentSlotsPanelX,
        ClientStateCore.DefaultEquipmentSlotsPanelY);
    public InventorySlotsClientPanelPosition QuickSlotsPanelPosition { get; set; } = new(
        ClientStateCore.DefaultQuickSlotsPanelX,
        ClientStateCore.DefaultQuickSlotsPanelY);
    // An explicitly placed panel can coincide with the default coordinates.
    // It must not then receive PoV's automatic ring spacing on release/reload.
    public bool QuickSlotsPanelManuallyPlaced { get; set; }
    public InventorySlotsClientPanelPosition? QuickSlotsHudPosition { get; set; }
    public float QuickSlotsHudElementSpace { get; set; } = ClientStateCore.DefaultQuickSlotsHudElementSpace;
}

internal sealed class InventorySlotsClientPanelPosition
{
    public InventorySlotsClientPanelPosition()
    {
    }

    public InventorySlotsClientPanelPosition(float x, float y)
    {
        X = x;
        Y = y;
    }

    public float X { get; set; }
    public float Y { get; set; }
}

internal sealed class InventorySlotsClientPlayerState
{
    public List<InventorySlotsFavoriteSlot> FavoriteSlots { get; set; } = new();
    public List<string> CraftingFavorites { get; set; } = new();
    public List<string> UpgradeFavorites { get; set; } = new();
    public HashSet<string> AppearanceFavorites { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> EncyclopediaFavorites { get; set; } = new(StringComparer.Ordinal);
    public CraftingRecipeSortMode? EncyclopediaSort { get; set; }
    public CodexListSort? EncyclopediaListSort { get; set; }
}

internal enum CodexListSort { Group, Tier, Mod }
