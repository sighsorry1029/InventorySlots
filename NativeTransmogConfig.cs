using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BepInEx.Configuration;
using ServerSync;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private const string TransmogConfigSection = "11 - Appearance";
    private const string NativeTransmogFileName = "Transmog.yml";
    private const string TransmogDiscoveryInstructions =
        "# 2. requireDiscovery: true requires a character discovery or admin grant. With false the look is available immediately at its usual price.";
    private const string TransmogDefaultInstructions =
        "# Unlisted items follow Require Appearance Discovery. Copying a row here sets its discovery flag explicitly.\n" +
        "# Most prefabs can supply looks. The FW_ and SP_ prefixes and these individual looks are disabled by default:";
    private const string TransmogFixedCostInstructions =
        "# Free and PoV ignore per-prefab costs. Free charges nothing. PoV charges one Rune of Guise for another item's look.\n";
    private const string DefaultTransmogYaml = "# Copy appearance rules from Transmog.reference.yml and edit them here. Prefab IDs are case-sensitive.\n" +
        "# Prefab: lookEnabled, requireDiscovery, family, optional costs\n" +
        "# 1. lookEnabled: true lets other equipment use this look. With false, the item can still wear compatible looks.\n" +
        TransmogDiscoveryInstructions + "\n" +
        "# 3. family: use the group from the reference or auto to keep the detected family.\n" +
        "# Costs: omit materials for recipe pricing, enter Material:quantity pairs, or use free for zero material cost. coins=N sets the coin price.\n" +
        TransmogFixedCostInstructions +
        TransmogDefaultInstructions + "\n" +
        "# ShieldKnight, ShieldIronSquare, CapeTest, PickaxeStone, SledgeCheat, SwordCheat, IceShoes, IceSkates, HelmetDverger.\n" +
        NativeTransmogPricing.DiscoveryExceptionNote + "\n" +
        "# DualAxeDemonic_TW: true, true, dualaxe, Iron:3, SurtlingCore:2, Bloodbag:2\n" +
        "# HelmetBronze: true, false, auto, coins=25\n";
    // A full Int32 price needs an integer text field. A float slider rounds int.MaxValue to 2147483648.
    private sealed class NonnegativeCoinPrice : AcceptableValueBase
    {
        internal NonnegativeCoinPrice() : base(typeof(int)) { }
        public override object Clamp(object value) => Math.Max(0, (int)value);
        public override bool IsValid(object value) => value is int price && price >= 0;
        public override string ToDescriptionString() => "# Minimum coin price: 0";
    }
    private const string DefaultTierPrices = "10,20,30,40,50,60,70,80,90";
    private static ConfigEntry<Toggle> _showAppearanceTab = null!;
    private static ConfigEntry<Toggle> _requireAppearanceDiscovery = null!;
    private static ConfigEntry<Toggle> _discoverAppearancesFromOpenContainers = null!;
    private static ConfigEntry<Toggle> _allowCrossFamilyWeaponLooks = null!;
    private static ConfigEntry<Toggle> _showOtherPlayersOriginalEquipment = null!;
    private static ConfigEntry<SortDividerMode> _showAppearanceSortDividers = null!;
    private static ConfigEntry<CraftingScrollMode> _appearanceGridScrollMode = null!;
    private static ConfigEntry<Toggle> _hideSlotPanelsInAppearance = null!;
    private static ConfigEntry<string> _nativeTierPrices = null!;
    private static ConfigEntry<int> _nativeUnclassifiedPrice = null!;
    private static ConfigEntry<NativeTransmogCostMode> _nativeTransmogCostMode = null!;
    private static ConfigEntry<int> _nativeTransmogMaterialPercent = null!;
    private static int[] _transmogPrices = NativeTransmogPricing.ParseTierPrices(DefaultTierPrices);
    private static Dictionary<string, NativeTransmogPricing.Override> _transmogOverrides = new(StringComparer.Ordinal);
    private static string? _appliedTransmogYaml;
    private static string _verifiedLocalTransmogYaml = DefaultTransmogYaml;
    private static CustomSyncedValue<string> _syncedTransmogYaml = null!;
    private static bool _transmogYamlReloadQueued;
    private static int _transmogVisualRefreshPending;
    private static int _discardAppearancePreviewsPending;

    private static bool ShowAppearanceTab => _showAppearanceTab?.Value == Toggle.On;
    private static NativeTransmogCostMode CurrentTransmogCostMode => _nativeTransmogCostMode.Value;
    private static bool NativeTransmogUsesMaterials => CurrentTransmogCostMode == NativeTransmogCostMode.Materials;
    private static bool HasNativeAppearanceOverrides { get; set; }
    private static int NativeTransmogMaterialPercent => _nativeTransmogMaterialPercent.Value;
    private static string? GetNativeAppearanceFamilyOverride(string key) =>
        _transmogOverrides.TryGetValue(key, out var rule) ? rule.Family : null;
    private static IReadOnlyDictionary<string, int>? GetNativeMaterialOverride(string key) =>
        _transmogOverrides.TryGetValue(key, out var rule) ? rule.Materials : null;
    internal static bool IsNativeLookEnabled(string key) =>
        _transmogOverrides.TryGetValue(key, out var rule) ? rule.LookEnabled : NativeTransmogPricing.DefaultLookEnabled(key);
    private static bool DefaultAppearanceRequiresDiscovery => _requireAppearanceDiscovery?.Value != Toggle.Off;
    internal static bool NativeLookRequiresDiscovery(string key) =>
        _transmogOverrides.TryGetValue(key, out var rule) ? rule.RequireDiscovery :
            NativeTransmogPricing.DefaultRequiresDiscovery(key, DefaultAppearanceRequiresDiscovery);
    internal static bool DiscoverAppearancesFromOpenContainers => _discoverAppearancesFromOpenContainers?.Value == Toggle.On;
    internal static bool AllowCrossFamilyWeaponLooks => _allowCrossFamilyWeaponLooks?.Value == Toggle.On;
    internal static bool HideSlotPanelsInAppearance => _hideSlotPanelsInAppearance?.Value == Toggle.On;
    internal static bool ShowOtherPlayersOriginalEquipment
    {
        get => _showOtherPlayersOriginalEquipment?.Value == Toggle.On;
        set => _showOtherPlayersOriginalEquipment.Value = value ? Toggle.On : Toggle.Off;
    }

    private static void BindNativeTransmogConfig()
    {
        _showAppearanceTab = OrderedConfigEntry(TransmogConfigSection, "Show Appearance Tab", Toggle.On,
            "Show the Appearance tab. Hiding it cancels previews and keeps applied looks. Client setting.",
            order: 1000, synchronizedSetting: false);
        _showAppearanceTab.SettingChanged += (_, _) =>
        {
            if (!ShowAppearanceTab) Interlocked.Exchange(ref _discardAppearancePreviewsPending, 1);
        };
        _requireAppearanceDiscovery = OrderedConfigEntry(TransmogConfigSection, "Require Appearance Discovery", Toggle.On,
            "Require characters to discover an item before using its appearance. SwordIronFire, TankardOdin, HelmetOdin and CapeOdin are available without discovery by default. The second flag in each Transmog.yml entry overrides the default for that prefab. Synced with server.", 998);
        _requireAppearanceDiscovery.SettingChanged += (_, _) => NativeTransmogRulesChanged();
        _discoverAppearancesFromOpenContainers = OrderedConfigEntry(TransmogConfigSection, "Discover Appearances From Open Containers", Toggle.On,
            "Permanently discover equipment appearances shown in a container the character opens, just as when carrying the item. Synced with server.", 997);
        _discoverAppearancesFromOpenContainers.SettingChanged += (_, _) => Interlocked.Exchange(ref _transmogVisualRefreshPending, 1);
        _allowCrossFamilyWeaponLooks = OrderedConfigEntry(TransmogConfigSection, "Allow Cross-Family Melee Looks", Toggle.Off,
            "Allow compatible melee weapons with the same equipped item type to exchange looks across families, and shields to exchange looks across buckler, standard and tower shield families. Off limits looks to the equipped family. Each family remembers one registration. Synced with server.", 995);
        _allowCrossFamilyWeaponLooks.SettingChanged += (_, _) => Interlocked.Exchange(ref _transmogVisualRefreshPending, 1);
        _showOtherPlayersOriginalEquipment = OrderedConfigEntry(TransmogConfigSection, "Show Original Equipment on Other Players", Toggle.Off,
            "Show the underlying equipment of other players using InventorySlots appearance changes, when their client supplies the original equipment. Not synced with server.",
            970, synchronizedSetting: false);
        _showAppearanceSortDividers = OrderedConfigEntry(TransmogConfigSection, "Show Appearance Sort Dividers", SortDividerMode.On,
            SortDividerOptions + " Applies to the Appearance gallery. Client setting.", order: 969, synchronizedSetting: false);
        _showAppearanceSortDividers.SettingChanged += (_, _) => RequestCharacterPageRefresh(AppearanceTab);
        _appearanceGridScrollMode = OrderedConfigEntry(TransmogConfigSection, "Appearance Grid Scroll Mode", CraftingScrollMode.Page,
            "Scroll the Appearance grid by one row or one visible page per wheel step. Applies immediately on this client.", order: 968, synchronizedSetting: false);
        _hideSlotPanelsInAppearance = OrderedConfigEntry(TransmogConfigSection, "Hide Slot Panels in Appearance", Toggle.On,
            "Hide the equipment and quick slot panels in the inventory while the Appearance tab is open. Client setting.", order: 967, synchronizedSetting: false);
        _nativeTierPrices = OrderedConfigEntry(TransmogConfigSection, "Coins per Tier", DefaultTierPrices,
            "Coin prices for applying acquired looks, in ResourceMap.yml tier order. Restoring the original look, hiding armor or accessories, and re-equipping registered gear are free. Synced with server.", 990);
        _nativeUnclassifiedPrice = OrderedConfigEntry(TransmogConfigSection, "Unclassified Coins", 50,
            new ConfigDescription("Coin price for an appearance with no mapped tier or no price for its tier. Synced with server.",
                new NonnegativeCoinPrice()), 980);
        _nativeTransmogCostMode = OrderedConfigEntry(TransmogConfigSection, "Cost Mode", NativeTransmogCostMode.Materials,
            "Materials uses Transmog.yml ingredients or the look's recipe, falling back to its coin price. Coins uses its configured coin price. Free applies looks at no cost. PoV charges one Path of Valheiman Rune of Guise per applied look and requires the rune prefab. Original and Hidden are always free. Synced with server.", 994);
        _nativeTransmogMaterialPercent = OrderedConfigEntry(TransmogConfigSection, "Recipe Cost Percent", 10,
            new ConfigDescription("Percentage of each eligible ingredient per crafted item. Quantities round to the nearest unit (halves round up). " +
                "Each ingredient type that rounds to zero contributes an equal share of the look's coin price. A 0% recipe cost is free. Synced with server.",
                new AcceptableValueRange<int>(0, 100)), 993);
        var recipeBlacklist = OrderedConfigEntry(TransmogConfigSection, "Appearance Recipe Material Blacklist", string.Empty,
            "Exclude additional ingredient prefab names from automatic appearance recipe costs. Separate names with commas, semicolons or newlines. " +
            "Patterns match the entire name, ignore case and allow * as a wildcard. Automatic costs always skip Mold* and *_mold. " +
            "Explicit material prices in Transmog.yml can use these prefabs. Synced with server.", 992);
        void ReadRecipeBlacklist()
        {
            _nativeRecipeMaterialBlacklist = new NativeTransmogRecipeBlacklist(recipeBlacklist.Value);
            NativeTransmogRulesChanged();
        }
        recipeBlacklist.SettingChanged += (_, _) => ReadRecipeBlacklist();
        ReadRecipeBlacklist();
        _nativeTierPrices.SettingChanged += (_, _) => ReadNativeTierPrices();
        _nativeUnclassifiedPrice.SettingChanged += (_, _) => NativeTransmogRulesChanged();
        _nativeTransmogMaterialPercent.SettingChanged += (_, _) => NativeTransmogRulesChanged();
        _nativeTransmogCostMode.SettingChanged += (_, _) => NativeTransmogRulesChanged();
        ReadNativeTierPrices();
    }

    private static void ReadNativeTierPrices()
    {
        try { _transmogPrices = NativeTransmogPricing.ParseTierPrices(_nativeTierPrices.Value); }
        catch (FormatException error)
        {
            // The synced config entry can contain invalid text on every peer.
            // A newly joined client must resolve it exactly like the host.
            _transmogPrices = NativeTransmogPricing.ParseTierPrices(DefaultTierPrices);
            Log.LogWarning("Using the default Transmog tier prices: " + error.Message);
        }
        NativeTransmogRulesChanged();
    }

    private static void NativeTransmogRulesChanged()
    {
        MarkNativeTransmogReferenceDirty();
        Interlocked.Exchange(ref _transmogVisualRefreshPending, 1);
    }

    private static bool NativeTransmogInventoryBusy(Player player) =>
        IsInventoryLoadPreserving(player.GetInventory()) || InventorySafety.RestoringSlotBackup ||
        InventorySafety.EnsuringInventoryState || IsPathOfValheimanMutationPending(player);

    private static void ProcessNativeTransmogConfigChange(Player? player)
    {
        // A closed inventory can still hold suspended previews. Discard them on the main thread.
        if (Volatile.Read(ref _discardAppearancePreviewsPending) != 0 &&
            Interlocked.Exchange(ref _discardAppearancePreviewsPending, 0) != 0)
            _povCharacterView?.Gallery?.ReleaseTarget();

        if (Volatile.Read(ref _transmogVisualRefreshPending) == 0 || player == null || FavoriteMemoryAccess.IsLoading(player) ||
            Interlocked.Exchange(ref _transmogVisualRefreshPending, 0) == 0) return;
        if (_povCharacterView is { Active: true } view && ReferenceEquals(view.Player, player))
            view.RefreshAt = 0f;
        _nativeAppearancePreviews.RemoveAll(preview => !IsKnownNativeAppearancePreview(preview));
        RefreshCommittedNativeAppearance(player);
    }

    private static int NativeTransmogPriceForKey(string key)
    {
        int tier = EnsureNativeTransmogCatalog() && AppearanceTiers.TryGetValue(key, out int mapped) ? mapped : -1;
        return NativeTransmogPricing.GetPrice(key, tier, _transmogOverrides, _transmogPrices, _nativeUnclassifiedPrice.Value);
    }

    private static void ValidateNativeMaterialOverrides(ObjectDB db, Dictionary<string, NativeTransmogPricing.Override> rules)
    {
        foreach (var entry in rules)
            if (entry.Value.Materials is { } materials)
                foreach (string material in materials.Keys)
                    if (!IsNativeTransmogPaymentMaterial(db, material, out string reason))
                        throw new InvalidDataException($"{entry.Key}: {material}: {reason}");
    }

    private static bool ApplyNativeTransmogYaml(string yaml, ObjectDB? validateWith = null, bool loadingLocalFile = false)
    {
        try
        {
            bool changed = _appliedTransmogYaml != yaml;
            var rules = changed ? NativeTransmogPricing.ParseOverrides(yaml) : _transmogOverrides;
            if (loadingLocalFile && validateWith == null)
                foreach (var rule in rules.Values)
                    if (rule.Materials is { Count: > 0 })
                    {
                        // Re-read the local file when a host or a confirmed vanilla connection has its world registry.
                        return false;
                    }
            if (validateWith != null)
            {
                ValidateNativeMaterialOverrides(validateWith, rules);
                _verifiedLocalTransmogYaml = yaml;
            }
            if (!changed) return true;
            _transmogOverrides = rules;
            HasNativeAppearanceOverrides = rules.Values.Any(rule => rule.Family != null);
            _appliedTransmogYaml = yaml;
            InvalidateNativeTransmogCatalog();
            Interlocked.Exchange(ref _transmogVisualRefreshPending, 1);
            return true;
        }
        catch (Exception error)
        {
            Log.LogWarning("Could not apply Transmog.yml: " + error.Message);
            return false;
        }
    }

    private static void InitializeNativeTransmogYaml()
    {
        _syncedTransmogYaml = new CustomSyncedValue<string>(ConfigSync, "InventorySlotsTransmogYaml", "");
        _syncedTransmogYaml.ValueChanged += () => ApplyNativeTransmogYaml(_syncedTransmogYaml.Value);
        ReloadNativeTransmogYaml();
    }

    private static void ReloadNativeTransmogYaml()
    {
        if (ZNet.instance != null && !OwnsNativeTransmogWorldRules()) return;
        try
        {
            string path = Path.Combine(ConfigDirectoryPath, NativeTransmogFileName);
            string text = File.Exists(path) ? File.ReadAllText(path) : DefaultTransmogYaml;
            var readyDb = ZNet.instance != null && _nativeReferenceReadyDb == ObjectDB.instance
                ? _nativeReferenceReadyDb : null;
            if (ApplyNativeTransmogYaml(text, readyDb, loadingLocalFile: true)) _syncedTransmogYaml.AssignLocalValue(text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.LogWarning("Transmog.yml is busy; retrying: " + error.Message);
            QueueYamlReload(false, false, reloadTransmog: true);
        }
    }
}
