#if INVENTORY_SLOTS
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public readonly record struct Vector3(float X, float Y, float Z)
    {
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.X * b, a.Y * b, a.Z * b);
    }
    public struct Quaternion { public static Quaternion identity => default; }
    public class Transform { public Vector3 position, forward; }
    public class GameObject
    {
        public readonly Dictionary<Type, object> Components = new();
        public T? GetComponent<T>() where T : class => Components.TryGetValue(typeof(T), out var obj) ? (T)obj : null;
    }
    public static class Object
    {
        public static GameObject? Spawned;
        public static Vector3 Position;
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            Position = position;
            Spawned = new();
            if (prefab.GetComponent<ZNetView>() != null) Spawned.Components[typeof(ZNetView)] = new ZNetView();
            return Spawned;
        }
    }
}

public class ZDO { public bool Cheated; }
internal static class CheatUtils { internal static void SetCheated(this ZDO zdo, bool value) => zdo.Cheated = value; }
public class ZNetView
{
    private readonly ZDO zdo = new();
    public bool IsValid() => true;
    public ZDO GetZDO() => zdo;
}
public class Game { public static int m_worldLevel = 2; }
public class PlayerProfile { public static bool s_bypassCheatChecks; }
public class MessageHud { public enum MessageType { Center } }
public class ItemDrop
{
    public Data m_itemData = new();
    public class Data
    {
        public GameObject? m_dropPrefab;
        public Shared m_shared = new();
        public byte m_worldLevel;
        public int m_stack = 1, m_quality = 1;
        public float m_durability;
        public bool m_cheated;
        public float GetMaxDurability() => 30 * m_quality;
        public Data Clone() => (Data)MemberwiseClone();
    }
    public class Shared { public int m_maxStackSize = 50, m_maxQuality = 1; }
}
public class Inventory
{
    public int Capacity = 50;
    public readonly List<ItemDrop.Data> Added = new();
    public bool CanAddItem(ItemDrop.Data data, int amount) => Capacity >= amount;
    public bool AddItem(ItemDrop.Data data) { Added.Add(data); Capacity -= data.m_stack; return true; }
}
public class InventoryGui { public static bool IsVisible() => true; }
public partial class Player
{
    public bool m_isLoading;
    public bool IsDead() => false;
    public string LastMessage = "";
    public void Message(MessageHud.MessageType type, string text) => LastMessage = text;
    public Transform transform = new();
    private readonly Inventory inventory = new();
    public Inventory GetInventory() => inventory;
}

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private static readonly InventorySlotsPlugin _instance = new();
        private bool isActiveAndEnabled = true;
        private static bool CodexCheatingEnabled = true, EncyclopediaKnownOnly;
        private const int EncyclopediaTab = 1;
        private enum EncyclopediaKind { Item, Piece, Creature, World }
        private sealed record EncyclopediaItem(string Id, GameObject Prefab, EncyclopediaKind Kind);
        private sealed class EncyclopediaCatalog
        {
            internal readonly Dictionary<string, EncyclopediaItem> Items = new();
            internal Action? PendingEdit;
            internal void Refresh() { PendingEdit?.Invoke(); PendingEdit = null; }
            internal static bool CanShowItem(Player player, EncyclopediaItem item, bool knownOnly) => !knownOnly;
        }
        private sealed class View
        {
            internal bool Active = true, Closing;
            internal int Tab = EncyclopediaTab;
            internal EncyclopediaCatalog LookupCatalog = new();
            internal Player Player = null!;
            internal InventoryGui Gui = new();
        }
        private static View _povCharacterView = new();
        private static bool IsInventoryPanelClosing(InventoryGui gui) => false;

        internal static void TestCodexCheats()
        {
            static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
            var player = _povCharacterView.Player = Player.m_localPlayer = new();
            ZNet.instance = new() { Server = true, Connected = true };
            var catalog = _povCharacterView.LookupCatalog;
            var item = catalog.Items["item"] = new("item", new(), EncyclopediaKind.Item);
            var original = new ItemDrop();
            item.Prefab.Components[typeof(ItemDrop)] = original;
            var inventory = player.GetInventory();
            Check(TryRequestCodexCheat(player, item, 1) && inventory.Added.Count == 1 && inventory.Added[0] is
                { m_stack: 50, m_quality: 1, m_durability: 30, m_worldLevel: 2, m_cheated: true } && original.m_itemData.m_stack == 1,
                "A host receives one complete vanilla-marked stack and the prefab template is untouched");
            inventory.Capacity = 49;
            TryRequestCodexCheat(player, item, 1);
            Check(inventory.Added.Count == 1 && player.LastMessage.EndsWith("no_space") && UnityEngine.Object.Spawned == null,
                "An insufficient inventory receives neither a partial stack nor a world drop");

            var world = catalog.Items["tree"] = new("tree", new(), EncyclopediaKind.World);
            world.Prefab.Components[typeof(ZNetView)] = new ZNetView();
            player.transform.position = new(10, 5, 10);
            player.transform.forward = new(0, 0, 1);
            TryRequestCodexCheat(player, world, 1);
            Check(UnityEngine.Object.Spawned?.GetComponent<ZNetView>()?.GetZDO().Cheated == true &&
                UnityEngine.Object.Position == new Vector3(10, 6, 12), "One world prefab uses vanilla spawn placement and cheat marking");
            var peer = new ZNetPeer { m_server = true };
            var network = ZNet.instance = new() { Peer = peer, Connected = true };
            AppearanceCommandAccess.Register(network, peer);
            UnityEngine.Object.Spawned = null;
            TryRequestCodexCheat(player, world, 1);
            catalog.PendingEdit = () => catalog.Items.Remove(world.Id);
            AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "Unbanning user " + network.UnbanRequests[0]);
            Check(UnityEngine.Object.Spawned == null, "The current blacklist is applied again after authorization");
            catalog.Items[world.Id] = world;
            TryRequestCodexCheat(player, world, 1);
            _povCharacterView.Closing = true;
            AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "Unbanning user " + network.UnbanRequests[1]);
            Check(UnityEngine.Object.Spawned == null, "Closing the Codex cancels an in-flight spawn");
            _povCharacterView.Closing = false;
            var sword = catalog.Items["SwordBronze"] = new("SwordBronze", new(), EncyclopediaKind.Item);
            var bronze = new ItemDrop();
            bronze.m_itemData.m_shared.m_maxStackSize = 1;
            bronze.m_itemData.m_shared.m_maxQuality = 4;
            sword.Prefab.Components[typeof(ItemDrop)] = bronze;
            int requested = 4;
            Check(TryRequestCodexCheat(player, sword, requested) && inventory.Added.Count == 1, "Quality-four sword awaits admin permission");
            requested = 2;
            Check(TryRequestCodexCheat(player, sword, requested) && inventory.Added.Count == 1, "Another requested quality also awaits permission");
            AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "Unbanning user " + network.UnbanRequests[3]);
            AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "Unbanning user " + network.UnbanRequests[2]);
            Check(inventory.Added.Count == 3 && inventory.Added[1] is { m_quality: 2, m_durability: 60 } &&
                inventory.Added[2] is { m_quality: 4, m_durability: 120, m_stack: 1, m_cheated: true } &&
                bronze.m_itemData.m_quality == 1, "Each admin reply grants its own selected quality and full durability");
            ZNet.instance = new() { Server = true, Connected = true };
            TryRequestCodexCheat(player, sword, 5);
            TryRequestCodexCheat(player, sword, 0);
            Check(inventory.Added[3].m_quality == 4 && inventory.Added[4].m_quality == 1, "Granted qualities stay within prefab limits");
            CodexCheatingEnabled = false;
            Check(!TryRequestCodexCheat(player, item, 1), "A disabled click is not consumed");
            CodexCheatingEnabled = true;
            EncyclopediaKnownOnly = true;
            Check(!TryRequestCodexCheat(player, item, 1), "Hidden entries cannot be granted");
            Console.WriteLine("PASS: Codex grant quality and durability, capacity, spawn, live blacklist and closed-page checks");
        }
    }
}
#endif
