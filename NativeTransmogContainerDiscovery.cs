namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static Inventory? _appearanceContainerInventory;
    private static Player? _appearanceContainerViewer;
    private static bool _appearanceContainerDirty;

    private static void UpdateNativeContainerAppearanceDiscovery(InventoryGui gui, Player player)
    {
        // UpdateContainer has now displayed the accepted inventory, including a shared
        // chest whose contents the local player can view without owning the network object.
        if (!DiscoverAppearancesFromOpenContainers || gui == null || gui != InventoryGui.instance ||
            player == null || player != Player.m_localPlayer || !player.IsOwner() ||
            ShouldBlockContainerPreviewInteraction(gui) || gui.m_container == null ||
            !gui.m_container.gameObject.activeInHierarchy || gui.ContainerGrid == null ||
            !gui.ContainerGrid.gameObject.activeInHierarchy ||
            ContainerAreaGuiAnimator(gui)?.GetBool("visible") != true)
        {
            ResetNativeContainerAppearanceDiscovery();
            return;
        }

        Container? container = ContainerAreaGuiContainer(gui);
        if (container == null || container.GetInventory() is not { } inventory ||
            !ReferenceEquals(inventory, gui.ContainerGrid.GetInventory()) ||
            GetContainerAreaView(container) == null ||
            !(container.IsOwner() || SharedContainerLocalViewers.Contains(container) && IsSharedContainerEnabled(container)))
        {
            ResetNativeContainerAppearanceDiscovery();
            return;
        }

        if (!ReferenceEquals(inventory, _appearanceContainerInventory) || !ReferenceEquals(player, _appearanceContainerViewer))
        {
            ResetNativeContainerAppearanceDiscovery();
            _appearanceContainerInventory = inventory;
            _appearanceContainerViewer = player;
            inventory.m_onChanged += MarkNativeContainerAppearanceDirty;
            _appearanceContainerDirty = true;
        }
        if (!_appearanceContainerDirty || FavoriteMemoryAccess.IsLoading(player) || NativeTransmogInventoryBusy(player)) return;
        _appearanceContainerDirty = false;
        RecordNativeAppearanceInventory(player, inventory);
    }

    private static void MarkNativeContainerAppearanceDirty() => _appearanceContainerDirty = true;

    private static void ResetNativeContainerAppearanceDiscovery()
    {
        if (_appearanceContainerInventory == null) return;
        _appearanceContainerInventory.m_onChanged -= MarkNativeContainerAppearanceDirty;
        _appearanceContainerInventory = null;
        _appearanceContainerViewer = null;
        _appearanceContainerDirty = false;
    }
}
