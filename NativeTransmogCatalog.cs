using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using AppearanceShape = System.ValueTuple<ItemDrop.ItemData.ItemType, Skills.SkillType, ItemDrop.ItemData.AnimationState, ItemDrop.ItemData.ItemType, string>;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private static readonly Dictionary<string, int> AppearanceTiers = new(StringComparer.Ordinal);
    // A null name means another registered item shares the pickup counter.
    private static readonly Dictionary<string, string?> AppearancePickupNames = new(StringComparer.Ordinal);
    private static IReadOnlyList<ItemData> _allAppearanceLooks = Array.Empty<ItemData>();
    private static readonly Dictionary<GameObject, bool> AccessoryModels = new();
    private enum PairedModel { Unsupported, Skinned, Mirror }
    private static readonly Dictionary<GameObject, (bool Held, bool Back, PairedModel Pair, int MirrorHash)> HandModels = new();
    private static readonly Dictionary<GameObject, (ItemData Source, ItemData Look)> CanonicalAppearanceItems = new();
    private static GameObject? _appearancePlayerVisual;
    private static ObjectDB? _appearanceDb;
    private static int _appearanceLanguageVersion, _appearanceCheckedFrame;
    private static (GameObject? Prefab, ItemDrop? Drop, string? SharedName, AppearanceShape? Shape)[] _appearanceItemSnapshot =
        Array.Empty<(GameObject?, ItemDrop?, string?, AppearanceShape?)>();
    private static (Recipe? Recipe, ItemDrop? EnabledOutput)[] _appearanceRecipeSnapshot = Array.Empty<(Recipe?, ItemDrop?)>();

    internal static void InvalidateNativeTransmogCatalog()
    {
        MarkNativeTransmogReferenceDirty();
        ResetNativeTransmogRecipeIndex();
        _appearanceDb = null;
        _checkedSpearRegistration = "";
        AccessoryModels.Clear();
        HandModels.Clear();
        ResetArmoryMirrorLookup();
        CanonicalAppearanceItems.Clear();
        _appearancePlayerVisual = null;
    }

    // ObjectDB templates can be inspected before ItemDrop.Awake assigns m_dropPrefab.
    // Attaching the canonical ID to a copy keeps prefab identity out of the shared template.
    private static ItemData? GetNativeAppearancePrefabItem(GameObject prefab)
    {
        ItemData? source = prefab.GetComponent<ItemDrop>()?.m_itemData;
        if (source == null || source.m_dropPrefab == prefab) return source;
        if (!CanonicalAppearanceItems.TryGetValue(prefab, out var cached) || !ReferenceEquals(cached.Source, source) ||
            !ReferenceEquals(cached.Look.m_shared, source.m_shared) || cached.Look.m_variant != source.m_variant)
        {
            var look = source.Clone();
            look.m_dropPrefab = prefab;
            CanonicalAppearanceItems[prefab] = cached = (source, look);
        }
        return cached.Look;
    }

    private static void UpdateAppearancePlayerVisual()
    {
        Player? player = Player.m_localPlayer;
        var visual = player == null ? null : player.GetVisual();
        if (ReferenceEquals(visual, _appearancePlayerVisual)) return;
        _appearancePlayerVisual = visual;
        AccessoryModels.Clear();
        _appearanceDb = null;
    }

    private static bool IsNativeAppearanceCandidate(ItemData item, GameObject? prefab)
    {
        if (NativeTransmogSlot(item, prefab) == null) return false;
        if (IsNativeWeaponType(item.m_shared.m_itemType)) return HasVisibleNativeHeldModel(prefab);
        if (item.m_shared.m_itemType is not (ItemType.Utility or ItemType.Trinket)) return true;
        if (prefab == null) return false;
        UpdateAppearancePlayerVisual();
        if (!AccessoryModels.TryGetValue(prefab, out bool usable))
            AccessoryModels[prefab] = usable = HasNativeAccessoryModel(prefab, _appearancePlayerVisual);
        return usable;
    }

    // AttachItem takes the first eligible direct child independently for held
    // and sheathed draws. Cache only this prefab structure; Armory's registry
    // decides live whether its second-hand mirror actually owns an item.
    private static PairedModel GetPairedModel(GameObject? prefab)
    {
        if (prefab == null) return PairedModel.Unsupported;
        var model = GetNativeHandModel(prefab);
        return model.Pair == PairedModel.Mirror && !IsArmoryMirroredWeapon(model.MirrorHash) ? PairedModel.Unsupported : model.Pair;
    }

    private static bool HasVisibleNativeHeldModel(GameObject? prefab) => prefab != null && GetNativeHandModel(prefab).Held;

    private static bool HasVisibleNativeBackModel(GameObject? prefab) => prefab != null && GetNativeHandModel(prefab).Back;

    private static (bool Held, bool Back, PairedModel Pair, int MirrorHash) GetNativeHandModel(GameObject prefab)
    {
        if (HandModels.TryGetValue(prefab, out var model)) return model;
        Transform? held = null, back = null;
        var root = prefab.transform;
        for (int i = 0; i < root.childCount && (held == null || back == null); ++i)
        {
            var child = root.GetChild(i);
            if (held == null && child.name is ("attach_skin" or "attach")) held = child;
            if (back == null && child.name is ("attach_back" or "attach")) back = child;
        }
        bool heldVisible = held != null && held.GetComponentInChildren<Renderer>(true) != null;
        bool backVisible = back != null && (back == held ? heldVisible : back.GetComponentInChildren<Renderer>(true) != null);
        PairedModel pair = PairedModel.Unsupported;
        if (heldVisible && backVisible)
        {
            if (held!.name == "attach_skin") pair = PairedModel.Skinned;
            else if (back!.name == "attach_back") pair = PairedModel.Mirror;
        }
        return HandModels[prefab] = (heldVisible, backVisible, pair, pair == PairedModel.Mirror ? prefab.name.GetStableHashCode() : 0);
    }

    private static bool IsMirroredDualHandAppearance(ItemData item) =>
        item.m_shared.m_itemType == ItemType.TwoHandedWeapon && GetSpecialWeaponGroupId(item) is ("dualsword" or "dualclub") &&
        GetPairedModel(item.m_dropPrefab) == PairedModel.Mirror;

    private static bool IsSupportedDualHandAppearance(ItemData item, GameObject? prefab = null)
    {
        if (item.m_shared.m_itemType != ItemType.TwoHandedWeapon || GetSpecialWeaponGroupId(item) is not ("dualsword" or "dualclub"))
            return false;
        return GetPairedModel(prefab ?? item.m_dropPrefab) is PairedModel.Skinned or PairedModel.Mirror;
    }

    private static bool HasNativeAccessoryModel(GameObject prefab, GameObject? playerVisual)
    {
        // VisEquipment.AttachArmor only instantiates direct attach_skin / attach_<joint> children.
        var root = prefab.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            string name = child.name;
            if (name.Length <= 7 || !name.StartsWith("attach_", StringComparison.Ordinal) ||
                child.GetComponentInChildren<Renderer>(true) == null) continue;
            if (name == "attach_skin" || (playerVisual != null && Utils.FindChild(playerVisual.transform, name.Substring(7)) != null))
                return true;
        }
        return false;
    }

    internal static bool IsNativeTransmogAcquired(Player player, string key, bool recheckCatalog = false) =>
        EnsureNativeTransmogCatalog(recheckCatalog) && AppearancePickupNames.TryGetValue(key, out string? sharedName) &&
        HasNativeTransmogAcquisition(player, key, sharedName);

    internal static bool IsNativeTransmogLookAvailable(Player player, string key, bool recheckCatalog = false)
    {
        if (!IsNativeLookEnabled(key)) return false;
        if (NativeLookRequiresDiscovery(key)) return IsNativeTransmogAcquired(player, key, recheckCatalog);
        return EnsureNativeTransmogCatalog(recheckCatalog) && AppearancePickupNames.ContainsKey(key);
    }

    private static IReadOnlyList<ItemData> GetAllNativeAppearanceLooks() =>
        EnsureNativeTransmogCatalog() ? _allAppearanceLooks : Array.Empty<ItemData>();

    private static bool HasNativeAppearanceIcon(ItemData? item)
    {
        if (item?.m_shared?.m_icons is not { } icons) return false;
        foreach (var icon in icons)
            if (icon != null) return true;
        return false;
    }

    private static AppearanceShape? SnapshotAppearanceShape(ItemData? item, GameObject? prefab) =>
        item != null && HasNativeAppearanceIcon(item) && IsNativeAppearanceCandidate(item, prefab)
            ? NativeTransmogShape(item, prefab) : null;

    private static ItemDrop? EnabledAppearanceRecipeOutput(Recipe? recipe) =>
        recipe != null && recipe.m_enabled ? recipe.m_item : null;

    private static Dictionary<ItemDrop, Recipe> IndexAppearanceTierRecipes(List<Recipe>? recipes,
        out (Recipe? Recipe, ItemDrop? EnabledOutput)[] snapshot)
    {
        snapshot = new (Recipe?, ItemDrop?)[recipes?.Count ?? 0];
        var byOutput = new Dictionary<ItemDrop, Recipe>();
        for (int i = 0; i < snapshot.Length; i++)
        {
            Recipe recipe = recipes![i];
            ItemDrop? output = EnabledAppearanceRecipeOutput(recipe);
            snapshot[i] = (recipe, output);
            if (output != null && !byOutput.ContainsKey(output)) byOutput.Add(output, recipe);
        }
        return byOutput;
    }

    private static bool AppearanceTierRecipesMatch(List<Recipe>? recipes, (Recipe? Recipe, ItemDrop? EnabledOutput)[] snapshot)
    {
        if (snapshot.Length != (recipes?.Count ?? 0)) return false;
        for (int i = 0; i < snapshot.Length; i++)
        {
            Recipe recipe = recipes![i];
            var previous = snapshot[i];
            if (!ReferenceEquals(previous.Recipe, recipe) ||
                !ReferenceEquals(previous.EnabledOutput, EnabledAppearanceRecipeOutput(recipe))) return false;
        }
        return true;
    }

    private static bool AppearanceCatalogMatches(ObjectDB db)
    {
        for (int i = 0; i < _appearanceItemSnapshot.Length; i++)
        {
            var previous = _appearanceItemSnapshot[i];
            var item = previous.Drop?.m_itemData;
            if (!ReferenceEquals(previous.Prefab, db.m_items[i]) || previous.SharedName != item?.m_shared?.m_name ||
                previous.Shape != SnapshotAppearanceShape(item, previous.Prefab)) return false;
        }
        return AppearanceTierRecipesMatch(db.m_recipes, _appearanceRecipeSnapshot);
    }

    private static bool EnsureNativeTransmogCatalog(bool recheckCatalog = false)
    {
        ObjectDB db = ObjectDB.instance;
        if (db == null || db.m_items == null) return false;
        UpdateAppearancePlayerVisual();
        if (recheckCatalog)
        {
            AccessoryModels.Clear();
            HandModels.Clear();
        }
        int recipeCount = db.m_recipes?.Count ?? 0;
        int frame = Time.frameCount;
        if (_appearanceDb == db && _appearanceItemSnapshot.Length == db.m_items.Count &&
            _appearanceRecipeSnapshot.Length == recipeCount && _appearanceLanguageVersion == _uiLocalizationVersion)
        {
            if (!recheckCatalog && _appearanceCheckedFrame == frame) return true;
            if (AppearanceCatalogMatches(db))
            {
                _appearanceCheckedFrame = frame;
                return true;
            }
        }

        // Publish the cache only after every category has been rebuilt and sorted.
        ResetNativeTransmogRecipeIndex();
        _appearanceDb = null;
        _checkedSpearRegistration = "";
        AccessoryModels.Clear();
        HandModels.Clear();
        CanonicalAppearanceItems.Clear();
        AppearanceTiers.Clear();
        AppearancePickupNames.Clear();
        var uniqueOwners = new Dictionary<string, string?>(StringComparer.Ordinal);
        var recipesByOutput = IndexAppearanceTierRecipes(db.m_recipes, out _appearanceRecipeSnapshot);
        var names = new Dictionary<ItemData, string>();
        var allLooks = new List<ItemData>();
        using var resourceTierPass = new CraftingResourceTierPass();
        _appearanceItemSnapshot = new (GameObject?, ItemDrop?, string?, AppearanceShape?)[db.m_items.Count];
        for (int i = 0; i < db.m_items.Count; i++)
        {
            GameObject prefab = db.m_items[i];
            ItemDrop? drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            string? sharedName = drop?.m_itemData?.m_shared?.m_name;
            var shape = SnapshotAppearanceShape(drop?.m_itemData, prefab);
            _appearanceItemSnapshot[i] = (prefab, drop, sharedName, shape);
            if (prefab == null || drop == null || string.IsNullOrWhiteSpace(sharedName)) continue;
            string key = prefab.name;
            if (!uniqueOwners.TryGetValue(sharedName!, out string? owner)) uniqueOwners.Add(sharedName!, key);
            else if (owner != key) uniqueOwners[sharedName!] = null;
            if (!shape.HasValue || AppearanceTiers.ContainsKey(key)) continue;
            ItemData item = GetNativeAppearancePrefabItem(prefab)!;
            // Appearance registrations and the renderer resolve the canonical item ID in ObjectDB.
            if (NativeTransmogKey(item) != key) continue;
            // Loot, event and vendor gear can supply appearances without a recipe.
            recipesByOutput.TryGetValue(drop, out Recipe? recipe);
            int tier = ResourceTierByToken.Count == 0 ? int.MinValue :
                GetInventoryItemResourceTier(item, recipe);
            AppearanceTiers.Add(key, tier);
            names[item] = GetLocalizedItemName(item);
            allLooks.Add(item);
        }
        allLooks.Sort((a, b) =>
        {
            string aKey = NativeTransmogKey(a), bKey = NativeTransmogKey(b);
            int comparison = AppearanceTiers[bKey].CompareTo(AppearanceTiers[aKey]);
            if (comparison == 0) comparison = StringComparer.CurrentCultureIgnoreCase.Compare(names[a], names[b]);
            return comparison == 0 ? string.CompareOrdinal(aKey, bKey) : comparison;
        });
        foreach (ItemData item in allLooks)
        {
            string key = NativeTransmogKey(item);
            string name = item.m_shared.m_name;
            AppearancePickupNames.Add(key, uniqueOwners[name] == key ? name : null);
        }
        // Keep acquisition and admin grants for usable equipment even while its look is disabled.
        allLooks.RemoveAll(item => !IsNativeLookEnabled(NativeTransmogKey(item)));
        _allAppearanceLooks = allLooks;
        _appearanceDb = db;
        _appearanceCheckedFrame = frame;
        _appearanceLanguageVersion = _uiLocalizationVersion;
        return true;
    }
}

[HarmonyPatch(typeof(ObjectDB), "UpdateRegisters")]
internal static class NativeTransmogObjectDbPatch
{
    private static void Postfix() => InventorySlotsPlugin.InvalidateNativeTransmogCatalog();
}
