using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string CustomEquipmentVisualItemZdoPrefix = "InventorySlots_CustomEquipmentVisual_Item_";
    private const string CustomEquipmentVisualVariantZdoPrefix = "InventorySlots_CustomEquipmentVisual_Variant_";
    private const string CustomEquipmentVisualQualityZdoPrefix = "InventorySlots_CustomEquipmentVisual_Quality_";
    private const string HomesteadGuid = "sighsorry.Homestead";
    private static readonly int HomesteadCircletItemKey =
        StringExtensionMethods.GetStableHashCode(HomesteadGuid + ".dvergr_circlet_item");

    private static readonly AccessTools.FieldRef<MaterialMan, MaterialPropertyBlock> MaterialManagerPropertyBlock =
        AccessTools.FieldRefAccess<MaterialMan, MaterialPropertyBlock>("m_propertyBlock");
    private static readonly HashSet<Player> PendingEquipmentVisualPlayers = new();

    private static bool IsEquipmentMaterialManagerReady()
    {
        MaterialMan manager = MaterialMan.instance;
        // Awake publishes the manager before Start creates its shared block. Registering
        // renderers in that interval permanently captures a null block in the game.
        return !IsUnityNull(manager) && MaterialManagerPropertyBlock(manager) != null;
    }

    private static void ProcessDeferredEquipmentVisuals()
    {
        if (PendingEquipmentVisualPlayers.Count == 0) return;
        PendingEquipmentVisualPlayers.RemoveWhere(player => IsUnityNull(player));
        if (PendingEquipmentVisualPlayers.Count == 0 || !IsEquipmentMaterialManagerReady()) return;

        Player[] pending = PendingEquipmentVisualPlayers.ToArray();
        PendingEquipmentVisualPlayers.Clear();
        foreach (Player player in pending)
        {
            if (IsUnityNull(player)) continue;
            if (player.m_isLoading)
            {
                PendingEquipmentVisualPlayers.Add(player);
                continue;
            }
            UpdateCustomEquipmentVisuals(player);
        }
    }

    private static readonly Func<VisEquipment, int, int, Transform, bool, bool, int, GameObject> AttachCustomItem =
        AccessTools.MethodDelegate<Func<VisEquipment, int, int, Transform, bool, bool, int, GameObject>>(
            AccessTools.Method(typeof(VisEquipment), "AttachItem", new[] { typeof(int), typeof(int), typeof(Transform), typeof(bool), typeof(bool), typeof(int) }));
    private static readonly Func<VisEquipment, int, int, int, List<GameObject>> AttachCustomArmor =
        AccessTools.MethodDelegate<Func<VisEquipment, int, int, int, List<GameObject>>>(
            AccessTools.Method(typeof(VisEquipment), "AttachArmor", new[] { typeof(int), typeof(int), typeof(int) }));

    internal static void UpdateCustomEquipmentVisuals(Player player)
    {
        if (IsDedicatedServer || IsUnityNull(player) || player!.m_isLoading)
        {
            if (!IsUnityNull(player?.m_visEquipment))
            {
                ClearCustomEquipmentVisuals(player!.m_visEquipment);
            }
            return;
        }

        VisEquipment visEquipment = player.m_visEquipment;
        if (IsUnityNull(visEquipment) || IsUnityNull(ObjectDB.instance))
        {
            if (!IsUnityNull(visEquipment))
            {
                ClearCustomEquipmentVisuals(visEquipment);
            }
            return;
        }

        Inventory inventory = ((Humanoid)player).GetInventory();
        if (inventory == null)
        {
            ClearCustomEquipmentVisuals(visEquipment);
            return;
        }

        if (!IsEquipmentMaterialManagerReady())
        {
            PendingEquipmentVisualPlayers.Add(player);
            return;
        }
        PendingEquipmentVisualPlayers.Remove(player);

        SyncBackpackCompatState(player);
        SyncMagicSupremacyCompatState(player);

        int updateSignature = ComputeCustomEquipmentVisualUpdateSignature(inventory, visEquipment);
        if (TrySkipCustomEquipmentVisualUpdate(updateSignature, out _, out _))
        {
            return;
        }

        if (!HasCustomEquipmentVisualCandidate(inventory) && !HasCustomEquipmentVisualsForOwner(visEquipment))
        {
            ClearCustomEquipmentVisualZdoValues(visEquipment);
            RememberCustomEquipmentVisualUpdate(updateSignature, 0);
            return;
        }

        List<CustomEquipmentVisualState> states = BuildCustomEquipmentVisualStatesFromInventory(player, inventory, visEquipment);
        SuppressJewelcraftingNativeVisualSlots(player, inventory);
        ApplyCustomEquipmentVisualStates(visEquipment, states);
        RememberCustomEquipmentVisualUpdate(updateSignature, states.Count);
    }

    internal static void UpdateCustomEquipmentVisualsFromZdo(VisEquipment visEquipment)
    {
        if (IsDedicatedServer || IsUnityNull(visEquipment) || IsUnityNull(ObjectDB.instance) || !IsEquipmentMaterialManagerReady())
        {
            return;
        }

        // The local inventory owns these attachments. Reading its own network snapshot
        // back through ObjectDB can discard a live visual when the template lacks m_dropPrefab.
        if (Player.m_localPlayer && Player.m_localPlayer.m_visEquipment == visEquipment)
        {
            return;
        }

        ZDO? zdo = visEquipment.m_nview != null && visEquipment.m_nview.IsValid() ? visEquipment.m_nview.GetZDO() : null;
        if (zdo == null)
        {
            ClearCustomEquipmentVisuals(visEquipment);
            return;
        }

        List<CustomEquipmentVisualState> states = new();
        foreach (SlotDefinition slot in SlotDefinitions.Where(slot => slot.Kind == SlotKind.CustomEquipment))
        {
            int itemHash = zdo.GetInt(GetCustomEquipmentVisualItemZdoKey(slot.Id));
            if (itemHash == 0)
            {
                continue;
            }

            GameObject itemPrefab = ObjectDB.instance.GetItemPrefab(itemHash);
            if (IsUnityNull(itemPrefab))
            {
                continue;
            }

            bool circlet = string.Equals(itemPrefab.name, CircletExtendedPrefabName, StringComparison.OrdinalIgnoreCase);
            // Homestead attaches its own remote circlet while this key is published.
            // Locally it controls the light on our existing root via InventorySlotsApi.
            if (circlet && HasPlugin(HomesteadGuid) && zdo.GetInt(HomesteadCircletItemKey) == itemHash)
            {
                continue;
            }

            ItemData? item = circlet ? GetNativeAppearancePrefabItem(itemPrefab) : itemPrefab.GetComponent<ItemDrop>()?.m_itemData;
            if (item?.m_shared == null || !ShouldAttachCustomEquipmentVisual(item))
            {
                continue;
            }

            int variant = zdo.GetInt(GetCustomEquipmentVisualVariantZdoKey(slot.Id));
            int quality = zdo.GetInt(GetCustomEquipmentVisualQualityZdoKey(slot.Id), 1);
            states.Add(new CustomEquipmentVisualState(
                slot.Id,
                itemHash,
                variant,
                quality,
                itemPrefab.name,
                item.m_shared.m_itemType));
        }

        ApplyCustomEquipmentVisualStates(visEquipment, states);
    }

    private static List<CustomEquipmentVisualState> BuildCustomEquipmentVisualStatesFromInventory(Player player, Inventory inventory, VisEquipment visEquipment)
    {
        List<CustomEquipmentVisualState> states = new();
        foreach (SlotDefinition slot in SlotDefinitions.Where(slot => slot.Kind == SlotKind.CustomEquipment))
        {
            ItemData? item = FindItemForSlot(player, inventory, slot);
            int itemHash = 0;
            int variant = 0;
            int quality = 0;
            if (item != null && ShouldAttachCustomEquipmentVisual(item))
            {
                itemHash = StringExtensionMethods.GetStableHashCode(item.m_dropPrefab.name);
                variant = item.m_variant;
                quality = item.m_quality;
                states.Add(new CustomEquipmentVisualState(
                    slot.Id,
                    itemHash,
                    variant,
                    quality,
                    item.m_dropPrefab.name,
                    item.m_shared.m_itemType));
            }

            SetCustomEquipmentVisualZdoValue(visEquipment, slot.Id, itemHash, variant, quality);
        }

        return states;
    }

    private static bool TrySkipCustomEquipmentVisualUpdate(int updateSignature, out int stateCount, out string outcome)
    {
        if (EquipmentVisuals.LocalPlayerUpdateFrame >= 0 &&
            EquipmentVisuals.LocalPlayerUpdateSignature == updateSignature)
        {
            stateCount = EquipmentVisuals.LocalPlayerUpdateStateCount;
            outcome = EquipmentVisuals.LocalPlayerUpdateFrame == Time.frameCount
                ? "sameFrameCached"
                : "signatureCached";
            EquipmentVisuals.LocalPlayerUpdateFrame = Time.frameCount;
            return true;
        }

        stateCount = -1;
        outcome = "";
        return false;
    }

    private static void RememberCustomEquipmentVisualUpdate(int updateSignature, int stateCount)
    {
        EquipmentVisuals.LocalPlayerUpdateFrame = Time.frameCount;
        EquipmentVisuals.LocalPlayerUpdateSignature = updateSignature;
        EquipmentVisuals.LocalPlayerUpdateStateCount = stateCount;
    }

    private static void InvalidateCustomEquipmentVisualUpdateCache()
    {
        EquipmentVisuals.LocalPlayerUpdateFrame = -1;
        EquipmentVisuals.LocalPlayerUpdateSignature = int.MinValue;
        EquipmentVisuals.LocalPlayerUpdateStateCount = 0;
    }

    private static int ComputeCustomEquipmentVisualUpdateSignature(Inventory inventory, VisEquipment visEquipment)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + InventoryDefinitions.SlotDefinitionVersion;
            hash = hash * 31 + (!IsUnityNull(visEquipment) ? visEquipment.GetInstanceID() : 0);
            hash = hash * 31 + ComputeCustomEquipmentVisualOwnerSignature(visEquipment);
            foreach (ItemData item in inventory.m_inventory)
            {
                if (item?.m_shared == null ||
                    item.m_customData == null ||
                    !item.m_customData.ContainsKey(SlotIdKey))
                {
                    continue;
                }

                string slotId = item.m_customData.TryGetValue(SlotIdKey, out string id) ? id : "";
                hash = hash * 31 + (item.m_equipped ? 1 : 0);
                hash = hash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(slotId);
                hash = hash * 31 + StringComparer.OrdinalIgnoreCase.GetHashCode(GetItemPrefabName(item));
                hash = hash * 31 + item.m_variant;
                hash = hash * 31 + item.m_quality;
                hash = hash * 31 + (int)item.m_shared.m_itemType;
            }

            return hash;
        }
    }

    private static int ComputeCustomEquipmentVisualOwnerSignature(VisEquipment visEquipment)
    {
        unchecked
        {
            int hash = 17;
            foreach (CustomEquipmentVisual visual in EquipmentVisuals.Visuals.Values)
            {
                if (!visual.IsOwnedBy(visEquipment))
                {
                    continue;
                }

                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(visual.Key);
                hash = hash * 31 + StringComparer.Ordinal.GetHashCode(visual.PrefabName);
                hash = hash * 31 + visual.Variant;
                hash = hash * 31 + visual.Quality;
            }

            return hash;
        }
    }

    private static bool HasCustomEquipmentVisualCandidate(Inventory inventory)
    {
        foreach (ItemData item in inventory.m_inventory)
        {
            if (IsInventorySlotsCustomEquipped(item) && ShouldAttachCustomEquipmentVisual(item))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasCustomEquipmentVisualsForOwner(VisEquipment visEquipment)
    {
        foreach (CustomEquipmentVisual visual in EquipmentVisuals.Visuals.Values)
        {
            if (visual.IsOwnedBy(visEquipment))
            {
                return true;
            }
        }

        return false;
    }

    private static void ClearCustomEquipmentVisualZdoValues(VisEquipment visEquipment)
    {
        foreach (SlotDefinition slot in SlotDefinitions.Where(slot => slot.Kind == SlotKind.CustomEquipment))
        {
            SetCustomEquipmentVisualZdoValue(visEquipment, slot.Id, itemHash: 0, variant: 0, quality: 0);
        }
    }

    private static void ApplyCustomEquipmentVisualStates(VisEquipment visEquipment, IEnumerable<CustomEquipmentVisualState> states)
    {
        HashSet<string> desiredKeys = new(StringComparer.Ordinal);
        bool visualsChanged = false;
        foreach (CustomEquipmentVisualState state in states)
        {
            string key = GetCustomEquipmentVisualKey(visEquipment, state);
            desiredKeys.Add(key);
            if (EquipmentVisuals.Visuals.TryGetValue(key, out CustomEquipmentVisual? existing) && existing.Matches(visEquipment, state.PrefabName, state.Variant, state.Quality))
            {
                continue;
            }

            existing?.Destroy();
            CustomEquipmentVisual visual = new(key, visEquipment, state.PrefabName, state.Variant, state.Quality);
            EquipmentVisuals.Visuals[key] = visual;
            if (!TryInitializeCustomEquipmentVisual(visEquipment, state, visual))
            {
                if (EquipmentVisuals.Visuals.TryGetValue(key, out CustomEquipmentVisual? registered) &&
                    ReferenceEquals(registered, visual))
                {
                    EquipmentVisuals.Visuals.Remove(key);
                }

                visual.Destroy();
            }
            visualsChanged = true;
        }

        foreach (string key in EquipmentVisuals.Visuals.Keys.ToList())
        {
            if (EquipmentVisuals.Visuals[key].IsOwnedBy(visEquipment) && !desiredKeys.Contains(key))
            {
                EquipmentVisuals.Visuals[key].Destroy();
                EquipmentVisuals.Visuals.Remove(key);
                visualsChanged = true;
            }
        }

        if (visualsChanged)
        {
            RefreshVisEquipmentLodGroup(visEquipment);
        }
    }

    internal static void ClearCustomEquipmentVisuals()
    {
        List<VisEquipment> owners = EquipmentVisuals.Visuals.Values
            .Select(visual => visual.Owner)
            .Where(owner => !IsUnityNull(owner))
            .Distinct()
            .ToList();

        foreach (CustomEquipmentVisual visual in EquipmentVisuals.Visuals.Values)
        {
            visual.Destroy();
        }

        EquipmentVisuals.Visuals.Clear();
        InvalidateCustomEquipmentVisualUpdateCache();

        foreach (VisEquipment owner in owners)
        {
            RefreshVisEquipmentLodGroup(owner);
        }
    }

    private static void ClearCustomEquipmentVisuals(VisEquipment visEquipment)
    {
        bool changed = false;
        foreach (string key in EquipmentVisuals.Visuals.Keys.ToList())
        {
            if (!EquipmentVisuals.Visuals[key].IsOwnedBy(visEquipment))
            {
                continue;
            }

            EquipmentVisuals.Visuals[key].Destroy();
            EquipmentVisuals.Visuals.Remove(key);
            changed = true;
        }

        if (changed)
        {
            InvalidateCustomEquipmentVisualUpdateCache();
            RefreshVisEquipmentLodGroup(visEquipment);
        }
    }

    private static void RefreshVisEquipmentLodGroup(VisEquipment visEquipment)
    {
        if (!IsUnityNull(visEquipment) && !IsUnityNull(visEquipment.m_lodGroup))
        {
            visEquipment.UpdateLodgroup();
        }
    }

    private static bool ShouldAttachCustomEquipmentVisual(ItemData item)
    {
        if (item?.m_shared == null || IsUnityNull(item.m_dropPrefab))
        {
            return false;
        }

        if (ShouldSuppressInventorySlotsCircletVisual(item))
        {
            return false;
        }

        if (ShouldSuppressInventorySlotsHipLanternVisual(item))
        {
            return false;
        }

        if (IsSmoothbrainBackpackItem(item))
        {
            return false;
        }

        if (IsAdventureBackpackItem(item))
        {
            return true;
        }

        if (IsRustyBagItem(item) || IsRustyQuiverItem(item))
        {
            return false;
        }

        if (IsMagicSupremacyBeltItem(item))
        {
            return false;
        }

        return item.m_shared.m_itemType is ItemType.Helmet or ItemType.Shoulder or ItemType.Utility or ItemType.Trinket;
    }

    private static string GetCustomEquipmentVisualKey(VisEquipment visEquipment, CustomEquipmentVisualState state)
    {
        return $"{visEquipment.GetInstanceID()}:{state.SlotId}:{state.ItemHash}";
    }

    private static bool TryInitializeCustomEquipmentVisual(
        VisEquipment visEquipment,
        CustomEquipmentVisualState state,
        CustomEquipmentVisual visual)
    {
        try
        {
            switch (state.ItemType)
            {
                case ItemType.Helmet:
                    if (!IsUnityNull(visEquipment.m_helmet))
                    {
                        GameObject instance = AttachCustomItem(visEquipment, state.ItemHash, state.Variant, visEquipment.m_helmet, true, false, state.Quality);
                        visual.Add(instance);
                    }
                    break;
                case ItemType.Shoulder:
                case ItemType.Utility:
                case ItemType.Trinket:
                    List<GameObject> instances = AttachCustomArmor(visEquipment, state.ItemHash, state.Variant, state.Quality);
                    ReorderCustomArmorBones(visEquipment, state.ItemHash, instances);
                    visual.AddRange(instances);
                    break;
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Failed to attach custom equipment visual for {state.PrefabName}: {ex.Message}");
            return false;
        }
    }

    internal static bool TryGetCustomEquipmentVisualRootsForApi(VisEquipment visEquipment, ItemData item, List<GameObject> roots)
    {
        roots.Clear();
        if (IsUnityNull(visEquipment) || item == null || IsUnityNull(item.m_dropPrefab))
        {
            return false;
        }

        string prefabName = item.m_dropPrefab.name;
        foreach (CustomEquipmentVisual visual in EquipmentVisuals.Visuals.Values)
        {
            if (!visual.Matches(visEquipment, prefabName, item.m_variant, item.m_quality))
            {
                continue;
            }

            visual.AddActiveInstancesTo(roots);
        }

        return roots.Count > 0;
    }

    private static void SetCustomEquipmentVisualZdoValue(VisEquipment visEquipment, string slotId, int itemHash, int variant, int quality)
    {
        if (IsUnityNull(visEquipment) || visEquipment.m_nview == null || !visEquipment.m_nview.IsValid() || !visEquipment.m_nview.IsOwner())
        {
            return;
        }

        ZDO zdo = visEquipment.m_nview.GetZDO();
        if (zdo == null)
        {
            return;
        }

        int itemKey = GetCustomEquipmentVisualItemZdoKey(slotId);
        int variantKey = GetCustomEquipmentVisualVariantZdoKey(slotId);
        int qualityKey = GetCustomEquipmentVisualQualityZdoKey(slotId);
        if (zdo.GetInt(qualityKey) != quality)
        {
            zdo.Set(qualityKey, quality);
        }
        if (zdo.GetInt(itemKey) != itemHash)
        {
            zdo.Set(itemKey, itemHash);
        }

        if (zdo.GetInt(variantKey) != variant)
        {
            zdo.Set(variantKey, variant);
        }
    }

    private static int GetCustomEquipmentVisualItemZdoKey(string slotId)
    {
        return StringExtensionMethods.GetStableHashCode(CustomEquipmentVisualItemZdoPrefix + slotId);
    }

    private static int GetCustomEquipmentVisualVariantZdoKey(string slotId)
    {
        return StringExtensionMethods.GetStableHashCode(CustomEquipmentVisualVariantZdoPrefix + slotId);
    }

    private static int GetCustomEquipmentVisualQualityZdoKey(string slotId)
    {
        return StringExtensionMethods.GetStableHashCode(CustomEquipmentVisualQualityZdoPrefix + slotId);
    }

    private static void ReorderCustomArmorBones(VisEquipment visEquipment, int itemPrefabHash, List<GameObject>? instances)
    {
        if (visEquipment == null || instances == null || instances.Count == 0 || ObjectDB.instance == null)
        {
            return;
        }

        try
        {
            Transform skeletonRoot = visEquipment.transform.Find("Visual/Armature/Hips");
            GameObject itemPrefab = ObjectDB.instance.GetItemPrefab(itemPrefabHash);
            if (skeletonRoot == null || itemPrefab == null)
            {
                return;
            }

            int childCount = itemPrefab.transform.childCount;
            int instanceIndex = 0;
            for (int i = 0; i < childCount; i++)
            {
                Transform itemPrefabChild = itemPrefab.transform.GetChild(i);
                if (itemPrefabChild.name.StartsWith("attach_skin"))
                {
                    if (instanceIndex >= instances.Count || instances[instanceIndex] == null)
                    {
                        continue;
                    }

                    int rendererIndex = 0;
                    SkinnedMeshRenderer[] meshRenderersToReorder = instances[instanceIndex].GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    foreach (SkinnedMeshRenderer meshRenderer in itemPrefabChild.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (rendererIndex < meshRenderersToReorder.Length)
                        {
                            SkinnedMeshRenderer meshRendererThatNeedsFix = meshRenderersToReorder[rendererIndex];
                            SetSkinnedMeshBones(meshRendererThatNeedsFix, GetBoneNames(meshRenderer), skeletonRoot);
                            rendererIndex++;
                        }
                    }
                    instanceIndex++;
                }
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Exception caught while reordering bones: {ex.Message}");
        }
    }

    private static void SetSkinnedMeshBones(SkinnedMeshRenderer skinnedMeshRenderer, string[] boneNames, Transform skeletonRoot)
    {
        Transform?[] bones = new Transform?[skinnedMeshRenderer.bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i] = FindBoneInChildren(skeletonRoot, boneNames[i]);
        }

        skinnedMeshRenderer.bones = bones!;
        skinnedMeshRenderer.rootBone = skeletonRoot;
    }

    private static string[] GetBoneNames(SkinnedMeshRenderer skinnedMeshRenderer)
    {
        List<string> list = new();
        foreach (Transform transform in skinnedMeshRenderer.bones)
        {
            list.Add(transform.name);
        }

        return list.ToArray();
    }

    private static Transform? FindBoneInChildren(Transform transform, string name)
    {
        if (transform.name == name)
        {
            return transform;
        }

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform? childTransform = FindBoneInChildren(transform.GetChild(i), name);
            if (childTransform != null)
            {
                return childTransform;
            }
        }

        return null;
    }

    private sealed class CustomEquipmentVisualState
    {
        public CustomEquipmentVisualState(
            string slotId,
            int itemHash,
            int variant,
            int quality,
            string prefabName,
            ItemType itemType)
        {
            SlotId = slotId;
            ItemHash = itemHash;
            Variant = variant;
            Quality = quality;
            PrefabName = prefabName;
            ItemType = itemType;
        }

        public string SlotId { get; }
        public int ItemHash { get; }
        public int Variant { get; }
        public int Quality { get; }
        public string PrefabName { get; }
        public ItemType ItemType { get; }
    }

    private sealed class CustomEquipmentVisual
    {
        private readonly List<GameObject> _instances = new();

        public CustomEquipmentVisual(string key, VisEquipment owner, string prefabName, int variant, int quality)
        {
            Key = key;
            Owner = owner;
            PrefabName = prefabName;
            Variant = variant;
            Quality = quality;
        }

        public string Key { get; }
        public VisEquipment Owner { get; }
        public string PrefabName { get; }
        public int Variant { get; }
        public int Quality { get; }

        public bool Matches(VisEquipment owner, string prefabName, int variant, int quality)
        {
            return !IsUnityNull(Owner) && Owner == owner && string.Equals(PrefabName, prefabName, StringComparison.Ordinal) && Variant == variant && Quality == quality;
        }

        public bool IsOwnedBy(VisEquipment owner)
        {
            return !IsUnityNull(Owner) && Owner == owner;
        }

        public void Add(GameObject? instance)
        {
            if (!IsUnityNull(instance))
            {
                _instances.Add(instance!);
            }
        }

        public void AddRange(IEnumerable<GameObject>? instances)
        {
            if (instances == null)
            {
                return;
            }

            foreach (GameObject instance in instances)
            {
                Add(instance);
            }
        }

        public void AddActiveInstancesTo(List<GameObject> roots)
        {
            foreach (GameObject instance in _instances)
            {
                if (!IsUnityNull(instance))
                {
                    roots.Add(instance);
                }
            }
        }

        public void Destroy()
        {
            foreach (GameObject instance in _instances)
            {
                if (IsUnityNull(instance))
                {
                    continue;
                }

                if (!IsUnityNull(Owner) && !IsUnityNull(Owner.m_lodGroup))
                {
                    Utils.RemoveFromLodgroup(Owner.m_lodGroup, instance);
                }

                UnityEngine.Object.Destroy(instance);
            }

            _instances.Clear();
        }
    }
}
