using System;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // CraftFrom material contract 1 accepts at most 128 different prefabs in one payment.
    private static NativeCraftFromMaterials? CraftFromForCost(NativeTransmogCost cost) =>
        cost.PullFromContainers && cost.Items.Count <= 128 ? GetNativeCraftFromMaterials() : null;

    private static (int Owned, bool AtLeast)[] GetAppearanceMaterialStock(Player player, ItemData? target, NativeTransmogCost cost)
    {
        if (cost.Items.Count == 0) return Array.Empty<(int, bool)>();
        var stock = new (int, bool)[cost.Items.Count];
        if (CraftFromForCost(cost) is { } craftFrom)
        {
            for (int i = 0; i < stock.Length; i++)
            {
                var (prefab, required) = cost.Items[i];
                int owned = craftFrom.Count(player, target, prefab, required, out bool atLeast);
                stock[i] = (owned, atLeast);
            }
            if (ReferenceEquals(craftFrom, GetNativeCraftFromMaterials())) return stock;
        }
        var chests = cost.PullFromContainers && HasAzuCraftyBoxesCraftingSource() ? GetNativeAzuMaterialCounts(player, cost) : null;
        for (int i = 0; i < stock.Length; i++)
        {
            string prefab = cost.Items[i].Prefab;
            long owned = GetNativeTransmogOwned(player, target, prefab);
            if (chests != null && chests.TryGetValue(prefab, out int available)) owned += available;
            stock[i] = ((int)Math.Min(owned, int.MaxValue), false);
        }
        return stock;
    }

    private sealed partial class AppearanceGallery
    {
        private AppearancePreview? _payingPreview;
        private IDisposable? _materialRequest;
        private int _materialRequestId;

        private void CancelMaterialPayment()
        {
            _payingPreview = null;
            var request = _materialRequest;
            _materialRequest = null;
            request?.Dispose();
        }

        private void StartCraftFromPayment(NativeCraftFromMaterials source, AppearancePreview selection, NativeTransmogCost quote)
        {
            if (_payingPreview != null) return;
            var player = _view.Player;
            var target = selection.Target;
            var key = selection.Key;
            int variant = selection.Variant;
            string failure = "";
            string? writtenField = null;
            string? previousValue = null;
            bool committed = false;
            int requestId = ++_materialRequestId;
            _payingPreview = selection;
            _apply.interactable = false;

            bool IsCurrentRequest() => requestId == _materialRequestId && ReferenceEquals(_payingPreview, selection);

            bool Validate()
            {
                if (!IsCurrentRequest() || !CanInteract() ||
                    !ReferenceEquals(_view.Target, target) || !ReferenceEquals(FindNativeAppearancePreview(target), selection) ||
                    target.m_gridPos != selection.Cell || selection.Variant != variant ||
                    !ReferenceEquals(source, CraftFromForCost(quote))) return false;
                return TryValidateNativeTransmog(player, target, key, quote, selection.Registration, out var current, out failure, variant) &&
                    current.PullFromContainers;
            }

            void ApplyUnit(int unit, Action receipt)
            {
                if (unit != 0 || committed || !Validate()) return;
                var slot = ReadNativeTransmogSlot(player, target)!;
                player.m_customData.TryGetValue(slot.Field, out previousValue);
                SaveNativeTransmogRegistration(player, target, NativeTransmogKey(target), key, variant);
                writtenField = slot.Field;
                receipt();
                committed = true;
                ClearNativeAppearancePreview(target);
                RefreshAfterNativeAppearanceCommit(player);
            }

            void Rollback(int unit)
            {
                if (writtenField == null || committed) return;
                if (previousValue == null) player.m_customData.Remove(writtenField);
                else player.m_customData[writtenField] = previousValue;
                writtenField = null;
            }

            void Completed(int count, string result)
            {
                if (!IsCurrentRequest()) return;
                _payingPreview = null;
                _materialRequest = null;
                if (!_view.Active || _view.Closing || _view.Tab != AppearanceTab) return;
                if (count == 0 && result != "cancelled")
                {
                    if (failure.Length == 0) failure = result == "empty"
                        ? "$inventoryslots_transmog_need_materials" : "$inventoryslots_transmog_payment_interrupted";
                    player.Message(MessageHud.MessageType.Center, Localization.instance.Localize(failure));
                }
                Refresh();
            }

            try
            {
                var request = source.Request(player, target, quote, Validate, ApplyUnit, Rollback, Completed);
                if (IsCurrentRequest()) _materialRequest = request;
                else request.Dispose();
            }
            catch (Exception error)
            {
                Log.LogWarning("CraftFrom appearance payment interrupted: " + error.GetBaseException().Message);
                Completed(committed ? 1 : 0, "failed");
            }
        }
    }
}
