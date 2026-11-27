using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

internal sealed class Container : Component
{
    public string m_name = "";
    public DropTable? m_defaultItems;
    internal readonly Inventory Bag = new();
    internal bool Shared;
    internal ZNetView? View = new();
    public bool IsOwner() => View!.Owner;
    public Inventory GetInventory() => Bag;
}

internal sealed class ZNetView
{
    internal bool Owner;
}

internal sealed class InventoryGrid
{
    internal readonly GameObject gameObject = new("Container grid");
    internal Inventory? Displayed;
    public Inventory? GetInventory() => Displayed;
}

internal sealed class InventoryGui
{
    internal static InventoryGui? instance;
    internal Container? Current;
    internal bool Preview;
    internal readonly InventoryGrid ContainerGrid = new();
    internal readonly Panel m_container = new();
    internal readonly Animator m_animator = new();

    internal sealed class Panel
    {
        internal GameObject gameObject = new("Container panel");
    }

    internal sealed class Animator
    {
        internal bool Visible = true;
        public bool GetBool(string name) => name == "visible" && Visible;
    }
}

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private static bool DiscoverAppearancesFromOpenContainers;
        private static readonly HashSet<Container> SharedContainerLocalViewers = new();
        private static bool IsSharedContainerEnabled(Container container) => container.Shared;
        private static ZNetView? GetContainerAreaView(Container container) => container.View;
        private static bool ShouldBlockContainerPreviewInteraction(InventoryGui gui) => gui.Preview;
        private static Container? ContainerAreaGuiContainer(InventoryGui gui) => gui.Current;
        private static InventoryGui.Animator ContainerAreaGuiAnimator(InventoryGui gui) => gui.m_animator;

        internal static void TestContainerAppearanceDiscovery()
        {
            int checks = 0;
            void Check(bool pass, string label)
            {
                if (!pass) throw new Exception(label);
                checks++;
            }
            static ItemData Item(string id, ItemType type = ItemType.Helmet, int stack = 1) =>
                new() { Id = id, m_shared = new() { m_itemType = type, m_name = "$item_same" }, m_stack = stack };

            var player = Player.m_localPlayer = new Player();
            var gui = InventoryGui.instance = new InventoryGui();
            var chest = new Container { View = new ZNetView { Owner = true } };
            var bag = chest.Bag;
            var helm = Item("HelmetA");
            bag.Items.AddRange([helm, helm.Clone(), Item("Stone", ItemType.Other), Item("Ghost", stack: 0)]);
            int nativeNotifications = 0;
            bag.m_onChanged += () => nativeNotifications++;
            bool Known(string id) => HasNativeTransmogAcquisition(player, id, null);
            void Tick() => UpdateNativeContainerAppearanceDiscovery(gui, player);
            void Display(Container container)
            {
                gui.Current = container;
                gui.ContainerGrid.Displayed = container.Bag;
            }

            try
            {
                Display(chest);
                DiscoverAppearancesFromOpenContainers = false;
                Tick();
                Check(bag.Reads == 0 && !Known("HelmetA"), "Disabled chest discovery does not scan even an open chest");
                DiscoverAppearancesFromOpenContainers = true;
                gui.Preview = true;
                Tick();
                gui.Preview = false;
                gui.m_container.gameObject.activeInHierarchy = false;
                Tick();
                gui.m_container.gameObject.activeInHierarchy = true;
                gui.ContainerGrid.gameObject.activeInHierarchy = false;
                Tick();
                gui.ContainerGrid.gameObject.activeInHierarchy = true;
                gui.m_animator.Visible = false;
                Tick();
                gui.m_animator.Visible = true;
                chest.View = null;
                Tick();
                Check(bag.Reads == 0 && !Known("HelmetA"), "A visible virtual container with no network view cannot query ownership or grant discovery");
                chest.View = new ZNetView();
                Tick();
                chest.View.Owner = true;
                gui.ContainerGrid.Displayed = new Inventory();
                Tick();
                gui.ContainerGrid.Displayed = bag;
                gui.Current = null;
                Tick();
                Display(chest);
                UpdateNativeContainerAppearanceDiscovery(gui, new Player());
                player.IsOwned = false;
                Tick();
                player.IsOwned = true;
                InventoryBusy = true;
                Tick();
                InventoryBusy = false;
                Check(bag.Reads == 0 && !Known("HelmetA"), "Preview, hidden UI, rejected ownership, stale grid and transient players cannot discover appearances");

                Tick();
                Check(bag.Reads == 1 && Known("HelmetA") && !Known("HelmetB") && !Known("Stone") && !Known("Ghost"),
                    "The accepted UI discovers exact positive equipment prefabs, never a shared-name alias or resource");
                Check(player.m_customData.Count == 1 && player.m_customData[AcquiredAppearanceKey] == "HelmetA" &&
                      player.GetInventory().Items.Count == 0 && bag.Items.Count == 4 && player.KnownRecipes.Count == 0,
                    "Chest discovery persists once in the carried-equipment record without moving items or learning vanilla recipes");
                for (int i = 0; i < 10; i++) Tick();
                Check(bag.Reads == 1, "Idle frames do not scan the open chest");

                bag.Items[0] = Item("HelmetB");
                bag.m_onChanged?.Invoke();
                bag.m_onChanged?.Invoke();
                Tick();
                Check(nativeNotifications == 2 && bag.Reads == 2 && Known("HelmetB"), "A same-size replacement is discovered once and existing callbacks keep working");
                var shared = new Container { Shared = true };
                shared.Bag.Items.Add(Item("SharedCape", ItemType.Shoulder));
                Display(shared);
                Tick();
                Check(shared.Bag.Reads == 0 && !Known("SharedCape"), "A shared chest requires an approved local viewer");
                SharedContainerLocalViewers.Add(shared);
                Tick();
                Check(shared.Bag.Reads == 1 && Known("SharedCape"), "An approved and displayed shared chest can teach a non-owner");
                bag.m_onChanged?.Invoke();
                Tick();
                Check(shared.Bag.Reads == 1 && bag.m_onChanged?.GetInvocationList().Length == 1, "Switching chests releases the first subscription");

                DiscoverAppearancesFromOpenContainers = false;
                Tick();
                shared.Bag.Items.Add(Item("OtherHelmet"));
                shared.Bag.m_onChanged?.Invoke();
                Tick();
                Check(shared.Bag.m_onChanged == null && !Known("OtherHelmet") && Known("SharedCape"), "Switching Off stops new discoveries and keeps earlier ones");
                player.GetInventory().Items.Add(helm.Clone());
                player.GetInventory().Items.Add(Item("CarriedOnly"));
                RecordCarriedNativeAppearances(player);
                player = Player.m_localPlayer = new Player { m_customData = new(player.m_customData) };
                Check(Known("HelmetA") && Known("HelmetB") && Known("SharedCape") && Known("CarriedOnly") &&
                      player.m_customData[AcquiredAppearanceKey].Split('\n').Length == 4,
                    "Reloading a character preserves the joint record with no duplicate for looking then picking up");
            }
            finally
            {
                DiscoverAppearancesFromOpenContainers = false;
                ResetNativeContainerAppearanceDiscovery();
                SharedContainerLocalViewers.Clear();
                InventoryBusy = false;
                InventoryGui.instance = null;
            }
            Console.WriteLine($"Opened-container appearance discovery: {checks} checks passed.");
        }
    }
}
