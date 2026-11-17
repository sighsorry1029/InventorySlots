using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

public class MessageHud { public enum MessageType { Center } }
public class Localization
{
    public static readonly Localization instance = new();
    public string Localize(string key) => key;
}

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private const int AppearanceTab = 0;
        private sealed record AppearancePreview(ItemData Target, string Key, string Registration, Vector2i Cell)
        {
            internal int Variant;
        }
        private static AppearancePreview? TestPreview;
        private static AppearancePreview? FindNativeAppearancePreview(ItemData target) =>
            ReferenceEquals(target, TestPreview?.Target) ? TestPreview : null;
        private static void ClearNativeAppearancePreview(ItemData target)
        {
            if (ReferenceEquals(target, TestPreview?.Target)) TestPreview = null;
        }

        private sealed partial class AppearanceGallery
        {
            private sealed class TestView(Player player, ItemData target)
            {
                internal readonly Player Player = player;
                internal ItemData Target = target;
                internal bool Active = true, Closing = false;
                internal int Tab = AppearanceTab;
            }
            private sealed class TestButton { internal bool interactable = true; }
            private readonly TestView _view;
            private readonly TestButton _apply = new();
            private bool CanInteract() => _view.Active && !_view.Closing && _view.Tab == AppearanceTab;
            private void Refresh() => _apply.interactable = _payingPreview == null;
            private AppearanceGallery(Player player, ItemData target) { _view = new(player, target); }

            internal static void CheckMaterialPayment(Player player, ItemData target, ItemData look, ItemData ore)
            {
                static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
                var gallery = new AppearanceGallery(player, target);
                var bag = player.GetInventory();
                var personal = ore.Clone();
                personal.m_stack = 3;
                bag.Items.Add(personal);
                var chest = new Container();
                var chestOre = ore.Clone();
                chestOre.m_stack = 20;
                chest.Bag.Items.Add(chestOre);
                TestAzuSource = true;
                TestAzuChests.Add((chest, new() { ore.Id }));
                CraftFrom.API.Installed = true;
                CraftFrom.API.ChestStock = 7;
                TestMaterials[look.Id] = new Dictionary<string, int> { [ore.Id] = 5 };
                var price = GetNativeTransmogCost(look);
                var external = GetNativeCraftFromMaterials()!;
                Check(GetAppearanceMaterialStock(player, target, price).Single() == (10, false),
                    "The CraftFrom preview includes the backpack and takes precedence when both providers exist.");
                CraftFrom.API.ChestStock = 400;
                Check(GetAppearanceMaterialStock(player, target, price).Single() == (256, true),
                    "Expose the provider count as a lower bound at saturation.");
                Check(GetAppearanceMaterialStock(player, target, NativeTransmogCost.Free).Length == 0 &&
                    GetAppearanceMaterialStock(player, target, NativeTransmogCost.Coins(7)).Single() == (0, false) &&
                    GetAppearanceMaterialStock(player, target, NativeTransmogCost.PoVRune).Single() == (0, false),
                    "Fixed prices and free looks never inherit a provider's stock.");
                CraftFrom.API.FailLargePreview = true;
                var largePrice = NativeTransmogCost.Materials(new Dictionary<string, int> { [ore.Id] = 300 });
                Check(GetAppearanceMaterialStock(player, target, largePrice).Single() == (23, false),
                    "When the active adapter fails during a count, show the complete stock of the surviving provider.");
                CraftFrom.API.FailLargePreview = false;
                NativeCraftFromRuntime.ReflectionFailed = false;
                external = GetNativeCraftFromMaterials()!;
                string CurrentLook() => GetNativeTransmogLook(player, target);
                AppearancePreview Fresh() => new(target, look.Id, GetNativeTransmogRegistrationToken(player, target), target.m_gridPos) { Variant = 2 };
                void Start()
                {
                    TestPreview = Fresh();
                    gallery.StartCraftFromPayment(external, TestPreview, price);
                }
                Action Finish() => CraftFrom.API.Finish ?? throw new Exception("Missing deferred request");
                int before = CraftFrom.API.Receipts;
                Start();
                int calls = CraftFrom.API.Calls;
                gallery.StartCraftFromPayment(external, TestPreview!, price);
                Check(CraftFrom.API.Calls == calls && !gallery._apply.interactable && CurrentLook() == NativeLookOriginal,
                    "An in-flight request blocks reentry and leaves the appearance pending.");
                gallery._view.Target = new ItemData();
                Finish()();
                Check(CraftFrom.API.Receipts == before && CurrentLook() == NativeLookOriginal &&
                    gallery._apply.interactable, "A changed target cancels payment before registration.");
                gallery._view.Target = target;

                Start();
                TestPreview!.Variant = 1;
                Finish()();
                Check(CraftFrom.API.Receipts == before && CurrentLook() == NativeLookOriginal,
                    "A style changed while a payment waits invalidates its captured appearance.");

                Start();
                TestMaterials[look.Id] = new Dictionary<string, int> { [ore.Id] = 8 };
                Finish()();
                Check(CurrentLook() == NativeLookOriginal && CraftFrom.API.Receipts == before &&
                    player.LastMessage == "$inventoryslots_transmog_price_changed", "A late price change rejects the old quote.");
                TestMaterials[look.Id] = new Dictionary<string, int> { [ore.Id] = 5 };
                Start();
                target.m_gridPos = new(1, 0);
                Finish()();
                target.m_gridPos = new(0, 0);
                Check(CurrentLook() == NativeLookOriginal && CraftFrom.API.Receipts == before,
                    "Moving the gear invalidates the pending request.");

                Start();
                NativeCraftFromRuntime.Api = null;
                Finish()();
                Check(CurrentLook() == NativeLookOriginal && CraftFrom.API.Receipts == before,
                    "A changed provider identity cannot confirm an outstanding request.");
                external = GetNativeCraftFromMaterials()!;
                Start();
                var late = Finish();
                var lateCancellation = CraftFrom.API.ReportCancellation!;
                gallery.CancelMaterialPayment();
                Check(CraftFrom.API.Finish == null, "Cancelling disposes the provider's request.");
                gallery.StartCraftFromPayment(external, TestPreview!, price);
                lateCancellation();
                Check(ReferenceEquals(TestPreview, gallery._payingPreview) && gallery._materialRequest != null,
                    "A cancelled provider's deferred completion cannot clear a new request for the same staged preview.");
                gallery.CancelMaterialPayment();
                Start();
                var next = gallery._payingPreview;
                late();
                Check(ReferenceEquals(next, gallery._payingPreview) && CraftFrom.API.Receipts == before &&
                    CurrentLook() == NativeLookOriginal, "A late callback cannot modify a replacement request.");

                CraftFrom.API.RejectReceipt = true;
                Finish()();
                Check(CraftFrom.API.Rollbacks > 0 && CurrentLook() == NativeLookOriginal && TestPreview != null,
                    "When a receipt fails, remove the attempted registration and retain the unpaid preview.");
                SaveNativeTransmogRegistration(player, target, NativeTransmogKey(target), NativeLookHidden);
                Start();
                Finish()();
                Check(CurrentLook() == NativeLookHidden && CraftFrom.API.Receipts == before,
                    "A failed receipt also restores a previously registered appearance.");
                SaveNativeTransmogRegistration(player, target, NativeTransmogKey(target), look.Id, 1);
                string previousStyle = GetNativeTransmogRegistrationToken(player, target);
                Start();
                Finish()();
                Check(GetNativeTransmogRegistrationToken(player, target) == previousStyle &&
                    GetNativeTransmogVariant(player, target, look) == 1 && CraftFrom.API.Receipts == before,
                    "A failed payment for another pattern restores the exact previous style registration.");
                CraftFrom.API.RejectReceipt = false;
                Start();
                Finish()();
                Check(CurrentLook() == look.Id && TestPreview == null && CraftFrom.API.Receipts == before + 1 &&
                    gallery._payingPreview == null && personal.m_stack == 3 && chestOre.m_stack == 20 &&
                    GetNativeTransmogVariant(player, target, look) == 2,
                    "One receipt registers the applied look and style, consumes the preview and leaves debiting to CraftFrom.");
            }
        }

        internal static void CheckGalleryMaterialPayment()
        {
            var db = ObjectDB.instance;
            db.m_items.Clear();
            db.m_recipes.Clear();
            InvalidateNativeTransmogCatalog();
            var player = Player.m_localPlayer = new Player();
            ItemData Prefab(string id, ItemType type)
            {
                var drop = new ItemDrop();
                var item = drop.m_itemData;
                item.Id = id;
                item.m_shared.m_name = "$item_" + id;
                item.m_shared.m_itemType = type;
                item.m_dropPrefab = new GameObject(id, drop);
                db.m_items.Add(item.m_dropPrefab);
                return item;
            }
            var target = Prefab("AsyncCape", ItemType.Shoulder).Clone();
            player.GetInventory().Items.Add(target);
            player.Equipped.Add(target);
            var look = Prefab("AsyncCapeLook", ItemType.Shoulder);
            target.m_shared.m_variants = look.m_shared.m_variants = 3;
            target.m_shared.m_icons = look.m_shared.m_icons = new object[] { new(), new(), new() };
            RememberPickup(player, look);
            CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
            try
            {
                AppearanceGallery.CheckMaterialPayment(player, target, look, Prefab("AsyncOre", ItemType.Other));
            }
            finally
            {
                TestPreview = null;
                TestAzuSource = false;
                TestAzuChests.Clear();
                TestMaterials.Remove(look.Id);
                CurrentTransmogCostMode = NativeTransmogCostMode.Coins;
                CraftFrom.API.Installed = CraftFrom.API.FailLargePreview = CraftFrom.API.RejectReceipt = false;
                CraftFrom.API.Finish = null;
                CraftFrom.API.ReportCancellation = null;
                NativeCraftFromRuntime.Api = null;
                NativeCraftFromRuntime.ReflectionFailed = false;
            }
            Console.WriteLine("Appearance gallery provider routing and asynchronous material payment checks passed.");
        }
    }
}
