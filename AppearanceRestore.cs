using System.Collections.Generic;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class AllOriginalPreview
    {
        private readonly PovCharacterView _view;
        private readonly Dictionary<ItemData, (Vector2i Cell, string Registration)> _equipment = new();
        private readonly List<string> _registrations = new();
        private readonly List<AppearancePreview> _originals = new();
        private readonly List<AppearancePreview> _previous = new(_nativeAppearancePreviews);
        private bool _finished;

        private AllOriginalPreview(PovCharacterView view) => _view = view;

        private static int ChannelCount => _nativeAppearanceHarmony == null ? 0 :
            AppearanceRuntime.Channels.Length + (_nativeHandAppearanceHarmony != null ? HandRuntime.Channels.Length : 0);

        private static AppearanceChannel GetChannel(int i) => i < AppearanceRuntime.Channels.Length
            ? AppearanceRuntime.Channels[i]
            : HandRuntime.Channels[i - AppearanceRuntime.Channels.Length];

        private static bool MatchesChannel(Player player, AppearanceChannel channel, ItemData item) =>
            item.m_shared != null && channel.Accepts(item.m_shared.m_itemType) && IsEquippedAppearanceTarget(player, item) &&
            (!IsNativeHandTransmogTarget(item) || HandRuntime.PreviewChannel(player, item) == channel);

        internal static bool CanStart(PovCharacterView view)
        {
            var player = view.Player;
            for (int i = 0; i < ChannelCount; i++)
            {
                var channel = GetChannel(i);
                var item = channel.Equipped(player);
                if (item == null || !CanCommitNativeAppearance(item)) continue;
                if (GetNativeTransmogLook(player, item) == NativeLookOriginal &&
                    (FindNativeAppearancePreview(item)?.Key ?? NativeLookOriginal) == NativeLookOriginal) continue;
                if (MatchesChannel(player, channel, item)) return true;
            }
            return false;
        }

        internal static AllOriginalPreview? Start(PovCharacterView view)
        {
            var player = view.Player;
            var visual = player.GetVisEquipment();
            if (visual == null || !CanShowPathOfValheimanCharacter(player)) return null;
            var batch = new AllOriginalPreview(view);
            for (int i = 0; i < ChannelCount; i++)
            {
                var channel = GetChannel(i);
                var item = channel.Equipped(player);
                if (item == null || !MatchesChannel(player, channel, item)) continue;
                batch._equipment.Add(item, (item.m_gridPos, GetNativeTransmogRegistrationToken(player, item)));
                bool registered = GetNativeTransmogLook(player, item) != NativeLookOriginal;
                if (!registered && (FindNativeAppearancePreview(item)?.Key ?? NativeLookOriginal) == NativeLookOriginal) continue;
                var original = CreateAppearancePreview(player, visual, channel, item, item, false, null);
                if (original == null) return null;
                batch._originals.Add(original);
                // A different prefab's saved registration in the same slot must survive.
                if (registered) batch._registrations.Add(NativeTransmogSlot(item)!.Field);
            }
            if (batch._originals.Count == 0 || !OwnsNativePreview(batch._originals[0])) return null;
            _nativeAppearancePreviews.Clear();
            _nativeAppearancePreviews.AddRange(batch._originals);
            RefreshAppearanceAfterPreview(visual);
            return batch;
        }

        internal bool IsCurrent(PovCharacterView view)
        {
            if (_finished || !ReferenceEquals(_view, view) || !OwnsNativePreview(_originals[0]) ||
                _nativeAppearancePreviews.Count != _originals.Count) return false;
            int count = 0;
            var player = view.Player;
            for (int i = 0; i < ChannelCount; i++)
            {
                var channel = GetChannel(i);
                var item = channel.Equipped(player);
                if (item == null || !MatchesChannel(player, channel, item)) continue;
                if (!_equipment.TryGetValue(item, out var snapshot) || item.m_gridPos != snapshot.Cell ||
                    GetNativeTransmogRegistrationToken(player, item) != snapshot.Registration) return false;
                count++;
            }
            if (count != _equipment.Count) return false;
            foreach (var original in _originals)
                if (!ReferenceEquals(FindNativeAppearancePreview(original.Target), original)) return false;
            return true;
        }

        internal void Cancel(PovCharacterView view)
        {
            if (_finished || !ReferenceEquals(view, _view)) return;
            _finished = true;
            _nativeAppearancePreviews.Clear();
            var player = view.Player;
            foreach (var draft in _previous)
            {
                if (!OwnsNativePreview(draft) || !IsKnownNativeAppearancePreview(draft) || draft.Target.m_gridPos != draft.Cell ||
                    GetNativeTransmogRegistrationToken(player, draft.Target) != draft.Registration ||
                    !IsEquippedAppearanceTarget(player, draft.Target)) continue;
                if (IsNativeHandTransmogTarget(draft.Target)) draft.Channel = HandRuntime.PreviewChannel(player, draft.Target);
                _nativeAppearancePreviews.Add(draft);
            }
            RefreshAppearanceAfterPreview(_originals[0].Visuals);
        }

        internal bool Apply(PovCharacterView view, out string reason)
        {
            reason = "$inventoryslots_transmog_invalid_target";
            if (!CanChangeNativeAppearance(view.Player)) return false;
            reason = "$inventoryslots_transmog_registration_changed";
            if (!IsCurrent(view)) return false;
            // No callbacks during the commit. Publish the complete outfit once after every
            // staged piece still matches, even if a weapon moved from the hand to the back.
            _finished = true;
            foreach (string field in _registrations) view.Player.m_customData.Remove(field);
            _nativeAppearancePreviews.Clear();
            RefreshAfterNativeAppearanceCommit(view.Player);
            reason = "";
            return true;
        }
    }
}
