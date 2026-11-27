using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using ItemData = ItemDrop.ItemData;
using AnimationState = ItemDrop.ItemData.AnimationState;
using ItemType = ItemDrop.ItemData.ItemType;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const int MaxItemClassifierCacheItems = 2048;
    private sealed class ItemClassification
    {
        public readonly Dictionary<string, bool> BuiltInGroupMatches = new(StringComparer.OrdinalIgnoreCase);
        public bool? FoodSection;
        public bool BigGroupResolved;
        public string BigGroupId = "";
    }

    private sealed class ItemClassifierRuntimeState
    {
        public readonly Dictionary<string, ItemClassification> Cache = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> FeastPrefabNames = new(StringComparer.Ordinal);
        public HashSet<ItemData> FeastTemplates = new();
        public HashSet<string> FoodPrepPrefabNames = new(StringComparer.Ordinal);
        public HashSet<ItemData> FoodPrepTemplates = new();
        public (int Scene, int Prefabs, int Db, int Items)? FoodSource;
        public int Version;
        public int AppliedVersion = -1;
        public int Epoch;
    }

    // Only used by synchronous, read-only recipe classification passes. Never
    // retain ItemData references across frames, mutations or inventory sessions.
    private sealed class ItemClassificationPass : IDisposable, IEqualityComparer<ItemData>
    {
        private readonly ItemClassificationPass? _previous = _itemClassificationPass;
        private readonly Dictionary<ItemData, ItemClassification> _items;
        private int _epoch = ItemClassifierRuntime.Epoch;

        internal ItemClassificationPass()
        {
            _items = new Dictionary<ItemData, ItemClassification>(this);
            _itemClassificationPass = this;
        }

        internal Dictionary<ItemData, ItemClassification> Items
        {
            get
            {
                // An inner pass may invalidate the classifier while a parent is suspended.
                if (_epoch != ItemClassifierRuntime.Epoch)
                {
                    _items.Clear();
                    _epoch = ItemClassifierRuntime.Epoch;
                }
                return _items;
            }
        }

        public bool Equals(ItemData? x, ItemData? y) => ReferenceEquals(x, y);
        public int GetHashCode(ItemData item) => RuntimeHelpers.GetHashCode(item);
        public void Dispose() => _itemClassificationPass = _previous;
    }

    private static ItemClassificationPass? _itemClassificationPass;

    private static readonly ItemClassifierRuntimeState ItemClassifierRuntime = new();
    private static readonly Dictionary<string, Func<ItemData, bool>> BuiltInGroupMatchers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["all"] = _ => true,
        ["healthfood"] = MatchHealthFoodCategory,
        ["staminafood"] = MatchStaminaFoodCategory,
        ["eitrfood"] = MatchEitrFoodCategory,
        ["consumable"] = MatchConsumableCategory,
        ["mead"] = MatchMeadCategory,
        ["potion"] = MatchPotionCategory,
        ["meadbase"] = MatchMeadBaseCategory,
        ["feast"] = MatchFeastCategory,
        ["foodprep"] = MatchFoodPrepCategory,
        ["bait"] = item => MatchAmmoCategory(item) && IsFishingBaitAmmoType(GetAmmoType(item)),
        ["fish"] = item => item.m_shared.m_itemType == ItemType.Fish,
        ["tankards"] = MatchTankardCategory,
        ["trophy"] = item => item.m_shared.m_itemType == ItemType.Trophy,
        ["valuable"] = item => item.m_shared.m_value > 0,
        ["material"] = MatchMaterialCategory,
        ["melee"] = MatchMeleeCategory,
        ["ranged"] = MatchRangedCategory,
        ["magic"] = MatchMagicCategory,
        ["armor"] = MatchArmorCategory,
        ["equipment"] = MatchArmorCategory,
        ["food"] = MatchOrdinaryFood,
        ["misc"] = MatchMiscCategory,
        ["legs"] = MatchLegsCategory,
        ["chest"] = MatchChestCategory,
        ["helmet"] = MatchHelmetCategory,
        ["cape"] = MatchCapeCategory,
        ["utility"] = MatchUtilityCategory,
        ["trinket"] = MatchTrinketCategory,
        ["shield"] = MatchShieldCategory,
        ["axe"] = MatchAxeCategory,
        ["club"] = MatchClubCategory,
        ["knife"] = MatchKnifeCategory,
        ["pickaxe"] = MatchPickaxeCategory,
        ["polearm"] = MatchPolearmCategory,
        ["spear"] = MatchSpearCategory,
        ["sword"] = MatchSwordCategory,
        ["fists"] = MatchFistsCategory,
        ["bow"] = MatchBowWeaponCategory,
        ["crossbow"] = MatchCrossbowWeaponCategory,
        ["elementalmagic"] = MatchElementalMagicCategory,
        ["bloodmagic"] = MatchBloodMagicCategory,
        ["tool"] = MatchToolCategory,
        ["bomb"] = MatchBombCategory,
        ["arrow"] = MatchArrowAmmo,
        ["bolt"] = MatchBoltAmmo,
        ["ammo"] = MatchAmmoCategory
    };

    private static string GetInventoryItemBigGroupId(ItemData item)
    {
        if (item?.m_shared == null)
        {
            return "";
        }

        ItemClassification classification = GetItemClassification(item);
        if (classification.BigGroupResolved)
        {
            return classification.BigGroupId;
        }

        foreach (string section in ItemGroupRegistry.InventorySortSections)
        {
            if (ItemMatchesTopLevelGroup(item, section))
            {
                classification.BigGroupId = section;
                classification.BigGroupResolved = true;
                return classification.BigGroupId;
            }
        }

        classification.BigGroupId = "";
        classification.BigGroupResolved = true;
        return classification.BigGroupId;
    }

    private static bool ItemMatchesBuiltInPredefinedGroup(ItemData item, string groupId)
    {
        string id = NormalizeGroupId(groupId);
        if (item?.m_shared == null) return false;
        // A shield's registered prefab and a modded weapon's wielding data can change independently
        // of the general classifier cache. Resolve exact equipment rules from the current item.
        if (ItemGroupRegistry.MeleeFamilyIds.Contains(id))
            return GetMeleeFamilyId(item) == id;
        if (!BuiltInGroupMatchers.ContainsKey(id))
        {
            return false;
        }

        ItemClassification classification = GetItemClassification(item);
        if (!classification.BuiltInGroupMatches.TryGetValue(id, out bool matches))
        {
            matches = ItemMatchesBuiltInPredefinedGroupUncached(item, id);
            classification.BuiltInGroupMatches[id] = matches;
        }
        if (matches) return true;
        // A modded family can use a different skill, for example Warfare's dual scythe.
        if (id == "melee") return GetMeleeFamilyId(item) != null;
        return ItemGroupRegistry.MeleeFamilyOrder.TryGetValue(id, out var families) &&
               Array.IndexOf(families, GetMeleeFamilyId(item)) >= 0;
    }

    private static bool ItemMatchesBuiltInPredefinedGroupUncached(ItemData item, string id)
    {
        return BuiltInGroupMatchers.TryGetValue(id, out Func<ItemData, bool> matcher) && matcher(item);
    }

    private static int GetItemClassifierCacheVersion()
    {
        RefreshFoodItems();
        return ItemClassifierRuntime.Version;
    }

    // Retain the native values for comparisons. Formatting this key for every unchanged
    // item on a browser revisit would allocate numeric strings and an array per item.
    internal readonly record struct ItemClassifierInputs
    {
        private readonly string _prefab, _shared, _attackAnimation, _ammo, _consumeEffect;
        private readonly ItemType _type, _attach;
        private readonly Skills.SkillType _skill;
        private readonly AnimationState _animation;
        private readonly Attack.AttackType _attack;
        private readonly int _stack, _value;
        private readonly float _health, _stamina, _eitr, _damage;
        private readonly bool _feast, _foodPrep;

        internal ItemClassifierInputs(ItemData item)
        {
            var shared = item.m_shared;
            _prefab = GetItemPrefabName(item);
            _shared = GetSharedName(item);
            _type = shared.m_itemType;
            _skill = shared.m_skillType;
            _attach = shared.m_attachOverride;
            _animation = shared.m_animationState;
            _attack = shared.m_attack.m_attackType;
            _attackAnimation = GetAttackAnimation(item);
            _ammo = GetAmmoType(item);
            _consumeEffect = shared.m_consumeStatusEffect != null ? shared.m_consumeStatusEffect.name : "";
            _stack = shared.m_maxStackSize;
            _value = shared.m_value;
            _health = shared.m_food;
            _stamina = shared.m_foodStamina;
            _eitr = shared.m_foodEitr;
            _damage = GetTotalDamage(item);
            _feast = ItemClassifierRuntime.FeastTemplates.Contains(item);
            _foodPrep = ItemClassifierRuntime.FoodPrepTemplates.Contains(item);
        }

        internal string ToCacheKey() => string.Join("|", new[]
        {
            _prefab, _shared, _type.ToString(), _skill.ToString(), _attach.ToString(), _animation.ToString(),
            _attack.ToString(), _attackAnimation, _ammo, _consumeEffect,
            _stack.ToString(CultureInfo.InvariantCulture), _value.ToString(CultureInfo.InvariantCulture),
            FormatClassifierFloat(_health), FormatClassifierFloat(_stamina), FormatClassifierFloat(_eitr),
            FormatClassifierFloat(_damage), _feast ? "feast" : "", _foodPrep ? "foodprep" : ""
        });
    }

    private static string GetItemClassifierCacheKey(ItemData item) => new ItemClassifierInputs(item).ToCacheKey();

    private static string FormatClassifierFloat(float value) =>
        value.ToString("R", CultureInfo.InvariantCulture);

    private static void ClearItemClassifierCaches()
    {
        ItemClassifierRuntime.Cache.Clear();
        ItemClassifierRuntime.AppliedVersion = ItemClassifierRuntime.Version;
        unchecked { ItemClassifierRuntime.Epoch++; }
    }

    private static ItemClassification GetItemClassification(ItemData item)
    {
        EnsureItemClassifierCacheFresh();
        Dictionary<ItemData, ItemClassification>? pass = _itemClassificationPass?.Items;
        if (pass != null && pass.TryGetValue(item, out ItemClassification hit)) return hit;
        string itemKey = GetItemClassifierCacheKey(item);
        if (ItemClassifierRuntime.Cache.TryGetValue(itemKey, out ItemClassification cached))
        {
            if (pass != null) pass[item] = cached;
            return cached;
        }

        if (ItemClassifierRuntime.Cache.Count >= MaxItemClassifierCacheItems)
        {
            ItemClassifierRuntime.Cache.Clear();
        }

        ItemClassification classification = new();
        ItemClassifierRuntime.Cache[itemKey] = classification;
        if (pass != null) pass[item] = classification;
        return classification;
    }

    private static void EnsureItemClassifierCacheFresh()
    {
        int version = GetItemClassifierCacheVersion();
        if (ItemClassifierRuntime.AppliedVersion == version)
        {
            return;
        }

        ItemClassifierRuntime.Cache.Clear();
        ItemClassifierRuntime.AppliedVersion = version;
        unchecked { ItemClassifierRuntime.Epoch++; }
    }

    private static bool MatchMeleeCategory(ItemData item) =>
        (!MatchNativeRangedCategory(item) && !MatchNativeMagicCategory(item) &&
         (MatchNativeMeleeCategory(item) || MatchToolCategory(item) || MatchTankardCategory(item))) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "melee");

    private static bool MatchRangedCategory(ItemData item) =>
        MatchNativeRangedCategory(item) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "ranged");

    private static bool MatchesRangedDisplaySection(ItemData item) =>
        ItemMatchesTopLevelGroup(item, "ranged") && (!MatchAmmoCategory(item) ||
            MatchRangedWeaponOrProjectile(item) || MatchConfiguredCustomGroupInCraftingGroup(item, "ranged"));

    private static bool MatchMagicCategory(ItemData item) =>
        MatchNativeMagicCategory(item) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "magic");

    private static bool MatchNativeMeleeCategory(ItemData item) =>
        MatchSwordCategory(item) ||
        MatchKnifeCategory(item) ||
        MatchClubCategory(item) ||
        MatchPolearmCategory(item) ||
        MatchSpearCategory(item) ||
        MatchAxeCategory(item) ||
        MatchFistsCategory(item) ||
        MatchShieldCategory(item);

    private static bool MatchNativeRangedCategory(ItemData item) =>
        MatchRangedWeaponOrProjectile(item) || MatchRangedGenericAmmo(item);

    private static bool MatchRangedWeaponOrProjectile(ItemData item) =>
        MatchBowWeaponCategory(item) ||
        MatchCrossbowWeaponCategory(item) ||
        MatchArrowAmmo(item) ||
        MatchBoltAmmo(item) ||
        MatchBombCategory(item);

    private static bool MatchNativeMagicCategory(ItemData item) =>
        HasWeaponSkill(item, Skills.SkillType.ElementalMagic) || HasWeaponSkill(item, Skills.SkillType.BloodMagic);

    private static bool MatchArmorCategory(ItemData item) =>
        MatchHelmetCategory(item) ||
        MatchChestCategory(item) ||
        MatchLegsCategory(item) ||
        MatchCapeCategory(item) ||
        MatchUtilityCategory(item) ||
        MatchTrinketCategory(item) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "armor");

    private static bool MatchFoodSection(ItemData item) =>
        IsMealOrCustomFood(item) || ItemMatchesPredefinedGroup(item, "foodprep");

    private static bool IsMealOrCustomFood(ItemData item) =>
        IsNativeFoodCategory(item) ||
        MatchFeastCategory(item) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "food");

    private static bool MatchOrdinaryFood(ItemData item) =>
        IsNativeFoodCategory(item) && !MatchFeastCategory(item);

    private static bool MatchHealthFoodCategory(ItemData item) =>
        MatchOrdinaryFood(item) &&
        TryGetDominantFoodStat(item, out FoodStat stat) &&
        stat == FoodStat.Health;

    private static bool MatchStaminaFoodCategory(ItemData item) =>
        MatchOrdinaryFood(item) &&
        TryGetDominantFoodStat(item, out FoodStat stat) &&
        stat == FoodStat.Stamina;

    private static bool MatchEitrFoodCategory(ItemData item) =>
        MatchOrdinaryFood(item) &&
        TryGetDominantFoodStat(item, out FoodStat stat) &&
        stat == FoodStat.Eitr;

    private static bool IsNativeFoodCategory(ItemData item) =>
        item.m_shared.m_itemType == ItemType.Consumable &&
        (item.m_shared.m_food > 0f || item.m_shared.m_foodStamina > 0f || item.m_shared.m_foodEitr > 0f);

    private static bool ItemMatchesStationInput(HashSet<string> stationInputTokens, ItemData item)
    {
        if (stationInputTokens.Count == 0 || item?.m_shared == null)
        {
            return false;
        }

        foreach (string token in GetItemIdentityTokens(item))
        {
            if (stationInputTokens.Contains(token))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> GetItemIdentityTokens(ItemData item)
    {
        string prefabName = GetItemPrefabName(item);
        if (!string.IsNullOrWhiteSpace(prefabName)) yield return prefabName;
        string normalizedPrefab = NormalizeResourceToken(prefabName);
        if (!string.IsNullOrWhiteSpace(normalizedPrefab)) yield return normalizedPrefab;
        string sharedName = item.m_shared.m_name ?? "";
        if (!string.IsNullOrWhiteSpace(sharedName)) yield return sharedName;
    }

    private static bool MatchConsumableCategory(ItemData item) =>
        (!MatchMeadBaseCategory(item) && (MatchMeadCategory(item) || MatchPotionCategory(item))) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "consumable");

    private static bool MatchMeadCategory(ItemData item) =>
        !MatchMeadBaseCategory(item) &&
        ItemMatchesStationInput(FermenterOutputTokens, item);

    // Reject ineligible kinds before the more expensive food/conversion checks.
    // Food/mead exclusions still apply to eligible and YAML-defined items.
    private static bool MatchPotionCategory(ItemData item) =>
        (item.m_shared.m_itemType == ItemType.Material || item.m_shared.m_itemType == ItemType.Consumable) &&
        item.m_shared.m_consumeStatusEffect != null &&
        !IsMealOrCustomFood(item) &&
        !MatchMeadCategory(item) &&
        !MatchMeadBaseCategory(item);

    private static bool MatchMeadBaseCategory(ItemData item) =>
        ItemMatchesStationInput(FermenterInputTokens, item) ||
        MatchConfiguredCustomGroupInCraftingGroup(item, "meadbase");

    private static bool MatchToolCategory(ItemData item) =>
        (item.m_shared.m_itemType != ItemType.Material &&
            (item.m_shared.m_itemType == ItemType.Tool || MatchTorchCategory(item) ||
             item.m_shared.m_animationState == AnimationState.FishingRod ||
             item.m_shared.m_skillType is Skills.SkillType.Pickaxes or Skills.SkillType.Fishing or Skills.SkillType.Farming) ||
         MatchConfiguredCustomGroupInCraftingGroup(item, "tool")) &&
        !IsMealOrCustomFood(item) &&
        !MatchConsumableCategory(item) &&
        !MatchMeadBaseCategory(item);

    private static bool MatchMiscCategory(ItemData item) =>
        MatchConfiguredCustomGroupInCraftingGroup(item, "misc") || IsRemainingMiscItem(item);

    private static bool MatchMaterialCategory(ItemData item) =>
        item.m_shared.m_itemType == ItemType.Material &&
        !ItemMatchesPredefinedGroup(item, "valuable") &&
        !MatchConfiguredCustomGroupInCraftingGroup(item, "misc") &&
        IsRemainingMiscItem(item);

    private static bool IsRemainingMiscItem(ItemData item) =>
        !ItemMatchesTopLevelGroup(item, "melee") &&
        !MatchesRangedDisplaySection(item) &&
        !MatchMagicCategory(item) &&
        !MatchArmorCategory(item) &&
        !MatchFoodSection(item) &&
        !MatchConsumableCategory(item) &&
        !ItemMatchesPredefinedGroup(item, "meadbase");

    private static bool MatchArrowAmmo(ItemData item) =>
        !HasAttackAnimation(item) &&
        (string.Equals(GetAmmoType(item), "$ammo_arrows", StringComparison.Ordinal) ||
         ItemIdentityStartsWith(item, "Arrow")) &&
        GetTotalDamage(item) > 0f;

    private static bool MatchBoltAmmo(ItemData item) =>
        !HasAttackAnimation(item) &&
        (string.Equals(GetAmmoType(item), "$ammo_bolts", StringComparison.Ordinal) ||
         ItemIdentityStartsWith(item, "Bolt")) &&
        GetTotalDamage(item) > 0f;

    private static bool MatchRangedGenericAmmo(ItemData item) =>
        MatchAmmoCategory(item) &&
        !MatchArrowAmmo(item) &&
        !MatchBoltAmmo(item) &&
        !IsNonCombatAmmo(item);

    private static bool MatchAmmoCategory(ItemData item) =>
        item.m_shared.m_itemType == ItemType.Ammo ||
        item.m_shared.m_itemType == ItemType.AmmoNonEquipable;

    private static bool MatchHelmetCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Helmet);

    private static bool MatchChestCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Chest);

    private static bool MatchLegsCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Legs);

    private static bool MatchCapeCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Shoulder);

    private static bool MatchUtilityCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Utility);

    private static bool MatchTrinketCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Trinket);

    private static bool MatchSwordCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Swords);

    private static bool MatchAxeCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Axes);

    private static bool MatchClubCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Clubs);

    private static bool MatchKnifeCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Knives);

    private static bool MatchSpearCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Spears);

    private static bool MatchPolearmCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Polearms) ||
        (item.m_shared.m_itemType != ItemType.Material && IsItemTypeOrAttach(item, ItemType.Attach_Atgeir));

    private static bool MatchPickaxeCategory(ItemData item) =>
        HasWeaponSkill(item, Skills.SkillType.Pickaxes);

    private static bool MatchBowWeaponCategory(ItemData item) =>
        (item.m_shared.m_skillType != Skills.SkillType.Crossbows &&
         item.m_shared.m_skillType != Skills.SkillType.ElementalMagic &&
         item.m_shared.m_skillType != Skills.SkillType.BloodMagic &&
         item.m_shared.m_itemType == ItemType.Bow) ||
        IsSkillAttack(item, Skills.SkillType.Bows);

    private static bool MatchCrossbowWeaponCategory(ItemData item) =>
        HasWeaponSkill(item, Skills.SkillType.Crossbows) && !MatchAmmoCategory(item) &&
        (item.m_shared.m_itemType == ItemType.Bow || HasAttackAnimation(item));

    private static bool MatchTorchCategory(ItemData item) =>
        IsItemTypeOrAttach(item, ItemType.Torch);

    private static bool MatchTankardCategory(ItemData item) =>
        item.m_shared.m_itemType == ItemType.OneHandedWeapon &&
        string.Equals(GetAttackAnimation(item), "emote_drink", StringComparison.Ordinal);

    private static bool IsNonCombatAmmo(ItemData item)
    {
        string ammoType = GetAmmoType(item);
        return IsFishingBaitAmmoType(ammoType) ||
               string.Equals(ammoType, "mead", StringComparison.OrdinalIgnoreCase) ||
               ammoType.IndexOf("spell", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsFishingBaitAmmoType(string ammoType) =>
        string.Equals(ammoType, "$item_fishingbait", StringComparison.OrdinalIgnoreCase);

    private static bool ItemIdentityStartsWith(ItemData item, string prefix)
    {
        foreach (string value in new[] { GetItemPrefabName(item), StripLocalizationToken(GetSharedName(item)) })
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchFeastCategory(ItemData item)
    {
        RefreshFoodItems();
        return ItemClassifierRuntime.FeastTemplates.Contains(item) ||
               ItemClassifierRuntime.FeastPrefabNames.Contains(GetItemPrefabName(item));
    }

    private static bool MatchFoodPrepCategory(ItemData item)
    {
        RefreshFoodItems();
        return (ItemClassifierRuntime.FoodPrepTemplates.Contains(item) ||
                ItemClassifierRuntime.FoodPrepPrefabNames.Contains(GetItemPrefabName(item))) &&
               !IsMealOrCustomFood(item);
    }

    private static void RefreshFoodItems(bool force = false)
    {
        ZNetScene? scene = ZNetScene.instance;
        ObjectDB? db = ObjectDB.instance;
        var source = (scene != null ? scene.GetInstanceID() : 0, scene != null ? scene.m_prefabs?.Count ?? -1 : -1,
                      db != null ? db.GetInstanceID() : 0, db != null ? db.m_items?.Count ?? -1 : -1);
        if (!force && ItemClassifierRuntime.FoodSource == source) return;

        var prefabs = new HashSet<GameObject>();
        if (scene != null && scene.m_prefabs != null) prefabs.UnionWith(scene.m_prefabs);
        if (db != null && db.m_items != null) prefabs.UnionWith(db.m_items);

        var feastTargets = new HashSet<ItemDrop>();
        var cookingStations = new HashSet<CookingStation>();
        var components = new List<CookingStation>();
        foreach (var prefab in prefabs)
        {
            if (prefab == null) continue;
            prefab.GetComponentsInChildren(true, components);
            cookingStations.UnionWith(components);
            foreach (var feast in prefab.GetComponentsInChildren<Feast>(includeInactive: true))
            {
                if (feast == null) continue;
                var owner = feast.GetComponent<ItemDrop>();
                // A vanilla Feast serves its own ItemDrop after Awake. Mods can point to a separate serving.
                if (owner != null) feastTargets.Add(owner);
                if (feast.m_foodItem != null) feastTargets.Add(feast.m_foodItem);
            }
        }
        var templates = new HashSet<ItemData>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in feastTargets) Register(target, templates, names);
        foreach (var prefab in prefabs)
        {
            if (prefab == null || !prefab.TryGetComponent<ItemDrop>(out var drop)) continue;
            var shared = drop.m_itemData?.m_shared;
            if (shared?.m_itemType == ItemType.Material && shared.m_appendToolTip != null && feastTargets.Contains(shared.m_appendToolTip))
                Register(drop, templates, names);
        }

        var prepTemplates = new HashSet<ItemData>();
        var prepNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var station in cookingStations)
        {
            if (station == null || station.m_conversion == null) continue;
            foreach (var conversion in station.m_conversion)
            {
                if (conversion?.m_from == null || conversion.m_to == null) continue;
                var output = conversion.m_to.m_itemData;
                if (output?.m_shared != null && (IsNativeFoodCategory(output) || templates.Contains(output) ||
                        MatchConfiguredCustomGroupInCraftingGroup(output, "food")))
                    Register(conversion.m_from, prepTemplates, prepNames);
            }
        }

        ItemClassifierRuntime.FoodSource = source;
        if (templates.SetEquals(ItemClassifierRuntime.FeastTemplates) && names.SetEquals(ItemClassifierRuntime.FeastPrefabNames) &&
            prepTemplates.SetEquals(ItemClassifierRuntime.FoodPrepTemplates) && prepNames.SetEquals(ItemClassifierRuntime.FoodPrepPrefabNames)) return;
        ItemClassifierRuntime.FeastTemplates = templates;
        ItemClassifierRuntime.FeastPrefabNames = names;
        ItemClassifierRuntime.FoodPrepTemplates = prepTemplates;
        ItemClassifierRuntime.FoodPrepPrefabNames = prepNames;
        ItemClassifierRuntime.Version++;
        ClearCraftingRecipeCaches();

        static void Register(ItemDrop drop, HashSet<ItemData> templates, HashSet<string> names)
        {
            if (drop.m_itemData == null) return;
            templates.Add(drop.m_itemData);
            string prefabName = CleanPrefabName(drop.name);
            if (prefabName.Length > 0) names.Add(prefabName);
        }
    }

    private static bool MatchBombCategory(ItemData item) =>
        item.m_shared.m_itemType == ItemType.OneHandedWeapon &&
        item.m_shared.m_animationState == AnimationState.Unarmed &&
        item.m_shared.m_attack.m_attackType == Attack.AttackType.Projectile &&
        string.Equals(GetAttackAnimation(item), "throw_bomb", StringComparison.Ordinal);

    private static bool MatchElementalMagicCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.ElementalMagic);

    private static bool MatchBloodMagicCategory(ItemData item) =>
        HasWeaponSkill(item, Skills.SkillType.BloodMagic) &&
        HasAttackAnimation(item);

    private static bool MatchFistsCategory(ItemData item) =>
        IsSkillAttack(item, Skills.SkillType.Unarmed);

    private static bool MatchShieldCategory(ItemData item) =>
        item.m_shared.m_itemType != ItemType.Material &&
        (IsItemTypeOrAttach(item, ItemType.Shield) || item.m_shared.m_skillType == Skills.SkillType.Blocking);

    private static bool MatchConfiguredCustomGroupInCraftingGroup(ItemData item, string craftingGroupId)
    {
        if (item?.m_shared == null) return false;
        if (GetMatchingSectionPrefab(item, craftingGroupId) != null) return true;
        if (PredefinedGroupDefinitions.Count == 0 ||
            !PredefinedGroupOrders.TryGetValue(craftingGroupId, out var order)) return false;
        // Also used while discovering cooking inputs. Only inspect literal additions here:
        // running the automatic subgroup predicates could re-enter the classifier.
        bool Matches(string group) => (craftingGroupId != "food" || group != "foodprep") && MatchesListedGroupMembers(item, group);
        foreach (string group in order)
            if (Matches(group)) return true;
        // Omitting a built-in subgroup from the display order does not break its ancestry.
        if (ItemGroupRegistry.SectionsById.TryGetValue(craftingGroupId, out var section))
            foreach (string group in section.Subgroups)
                if (PredefinedGroupDefinitions.ContainsKey(group) && !order.Contains(group) && Matches(group)) return true;
        return false;
    }

    // Unfinished foundry items can retain the finished weapon's skill, attack and damage.
    private static bool HasWeaponSkill(ItemData item, Skills.SkillType skillType) =>
        item.m_shared.m_itemType != ItemType.Material && item.m_shared.m_skillType == skillType;

    private static bool IsSkillAttack(ItemData item, Skills.SkillType skillType) =>
        HasWeaponSkill(item, skillType) && HasDamagingAttack(item);

    private static bool HasDamagingAttack(ItemData item) => HasAttackAnimation(item) && GetTotalDamage(item) > 0f;

    private static bool IsItemTypeOrAttach(ItemData item, ItemType itemType) =>
        item.m_shared.m_itemType == itemType ||
        item.m_shared.m_attachOverride == itemType;

    internal static bool TryGetDominantFoodStat(ItemData item, out FoodStat stat)
    {
        return FoodStatCore.TryGetDominant(item.m_shared.m_food, item.m_shared.m_foodStamina, item.m_shared.m_foodEitr, out stat);
    }

    internal static bool TryGetSlotForkDominantFoodStat(ItemData item, out FoodStat stat)
    {
        if (item?.m_shared == null)
        {
            stat = FoodStat.None;
            return false;
        }

        ItemData.SharedData shared = item.m_shared;
        return FoodStatCore.TryGetSlotForkDominant(
            shared.m_itemType == ItemType.Consumable,
            shared.m_food,
            shared.m_foodStamina,
            shared.m_foodEitr,
            out stat,
            CurrentFoodForkColorMode);
    }

    private static string GetAttackAnimation(ItemData item) => item.m_shared.m_attack.m_attackAnimation ?? "";
    private static string GetAmmoType(ItemData item) => item.m_shared.m_ammoType ?? "";
    private static string GetSharedName(ItemData item) => item.m_shared.m_name ?? "";
    private static bool HasAttackAnimation(ItemData item) => !string.IsNullOrEmpty(GetAttackAnimation(item));
    private static float GetTotalDamage(ItemData item) => item.m_shared.m_damages.GetTotalDamage();
}
