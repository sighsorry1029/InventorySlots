using System;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private void Awake()
    {
        _instance = this;
        LocalizationManager.Localizer.OnLocalizationComplete += HandleLocalizationComplete;
        LocalizationManager.Localizer.Load(this);
        bool saveOnSet = Config.SaveOnConfigSet;
        Config.SaveOnConfigSet = false;
        try
        {
            BindConfigs();
            BindItemLinksConfig();
            BindItemRuleConfigs();
            BindCharacterTabConfigs();
            BindCompatibilityConfigs();
            if (!InitializePathOfValheimanStorage()) return;
            InitializePathOfValheimanActionGate();
            EnsureDefaultYamlFiles();
            InitializeJewelcraftingSlotCompatibility();
            InitializeBackpackCompatibility();
            InitializeMagicSupremacyCompatibility();
            InitializeHipLanternCompatibility();
            InitializeEpicLootCompatibility();
            InitializeEpicLootStacking();
            InitializeYamlSync();

            InitializeValheimPlusCompatibility();
            InitializeBetterArcheryCompatibility();
            _harmony.PatchAll();
            if (!IsDedicatedServer)
            {
                if (ShowEncyclopedia) EnableBrowserPrefabTracking();
                Config.SettingChanged += HandleInventoryKeyHintConfigChanged;
                ZInput.OnInputLayoutChanged += InvalidateInventoryKeyHintBindings;
                InitializeAdmStatsCompatibility();
                InitializeNativeAppearanceRendering();
                RegisterAppearanceCommand();
                RegisterCodexCommands();
            }
            InitializeCharacterAppearanceCamera(_harmony);
            InitializePathOfValheimanCompatibility();
            ApplyMyLittleUICraftingCompatibility();
            Config.Save();
        }
        finally
        {
            Config.SaveOnConfigSet = saveOnSet;
        }

        Log.LogInfo($"{ModName} loaded.");
    }

    private Action? _unsubscribeCodexRecipes;

    private void Start()
    {
        if (!IsDedicatedServer) _unsubscribeCodexRecipes = EncyclopediaCatalog.SubscribeToDataForgeRecipes();
        if (!IsDedicatedServer && ShowEncyclopedia) CodexSourceCache.Start();
        if (_nativeHandAppearanceHarmony != null) InitializeCopiedSpearAppearance();
    }

    private void Update()
    {
        ProcessYamlHotReload();
        UpdateNativeTransmogReference();
        ApplySharedContainerConfigurationChange();

        if (IsDedicatedServer)
        {
            return;
        }

        if (_codexExport != null) AdvanceCodexExport();
        ProcessDeferredEquipmentVisuals();
        UpdateItemLinks();
        UpdateInventoryClosingLayout();
        ApplyMyLittleUICraftingCompatibility();

        if (!InventoryGui.IsVisible())
        {
            if (!IsInventoryClosingLayoutPending(InventoryGui.instance))
                UpdateMyLittleUICraftingObjectSuppression(InventoryGui.instance, shouldSuppress: false);
        }

        Player? player = Player.m_localPlayer;
        RetryPendingAppearanceAcquisition(player);
        ProcessNativeTransmogConfigChange(player);
        UpdateContainerAreaTransfer(player!);
        if (IsUnityNull(player) || player!.m_isLoading)
        {
            _containerQuickStackHoldConsumed = false;
            ClearQuickSlotsHud();
            HideQuickSlotInventoryPanels();
            ClearCustomEquipmentVisuals();
            SetHintActive(TooltipUi.HotbarSwitchHudHint, false);
            SetHintActive(TooltipUi.FeatureGuideHudHint, false);
            UpdateFeatureGuideToggleInputLayer();
            return;
        }

        ProcessDeferredInventoryStateEnsure(player);
        PollPathOfValheimanStorage(player);
        HandleFeatureGuideToggleHotkey(player);
        HandleHotbarSwitch(player);
        HandleQuickSlotHotkeys(player);
        HandleContainerQuickStackHotkey(player);
        HandleContainerRestockHotkey(player);
        UpdateQuickSlotsHud(player);
        UpdateHotbarSwitchHud();
        ApplyPinnedTooltipSlotLimit();
        RefreshJewelcraftingPinnedTooltips();
        RefreshActiveDynamicTooltipText();
        HandlePinnedTooltipHotkey();
        HandleInventoryPinnedTooltipWheel();

        if (Time.time < _nextRefreshTime)
        {
            return;
        }

        float refreshInterval = Mathf.Max(0.25f, InventoryMaintenanceInterval);
        _nextRefreshTime = Time.time + refreshInterval;
        RefreshItemNameTokens();
        RebuildStationInputTokens();
        RefreshJewelcraftingSlotDefinitionsIfNeeded(player);
        PrunePendingSlotActions(player);
        RefreshHipLanternCompatibilityState(player);
        RefreshCircletExtendedCompatibilityState(player);

        EnsureInventoryState(player, InventoryStateEnsureReason.PeriodicAudit, InventoryStateAuditLevel.HeightOnly);

        float lightAuditInterval = Mathf.Max(refreshInterval, LightSafetyAuditInterval);
        float heavyAuditInterval = Mathf.Max(lightAuditInterval, HeavySafetyAuditInterval);
        bool heavyAuditDue = _nextHeavyAuditTime <= 0f || Time.time >= _nextHeavyAuditTime;
        bool lightAuditDue = _nextLightAuditTime <= 0f || Time.time >= _nextLightAuditTime;

        if (heavyAuditDue && ShouldDelayPeriodicFullIntegrityAudit())
        {
            _nextHeavyAuditTime = Mathf.Max(Time.time + refreshInterval, InventorySafety.HeavyAuditDelayUntil);
            heavyAuditDue = false;
        }

        if (heavyAuditDue)
        {
            _nextHeavyAuditTime = Time.time + heavyAuditInterval;
            _nextLightAuditTime = Time.time + lightAuditInterval;
            EnsureInventoryState(player, InventoryStateEnsureReason.PeriodicAudit, InventoryStateAuditLevel.FullIntegrity);
        }
        else if (lightAuditDue)
        {
            _nextLightAuditTime = Time.time + lightAuditInterval;
            EnsureInventoryState(player, InventoryStateEnsureReason.PeriodicAudit, InventoryStateAuditLevel.SlotLight);
        }
    }

    private static void UpdateInventoryDialogLayering()
    {
        if (IsDedicatedServer) return;
        InventoryGui gui = InventoryGui.instance;
        if (gui == null)
        {
            PathOfValheimanTooltipLayer.Restore();
            return;
        }

        if (!InventoryGui.IsVisible() || IsInventoryPanelClosing(gui))
        {
            SetActionPanelActive(InventoryPanels.SortButtonLayer, false);
            PathOfValheimanTooltipLayer.Restore();
            return;
        }
        SetActionPanelActive(InventoryPanels.SortButtonLayer, true);
        InventoryPanels.PlayerSortHost.Follow();
        InventoryPanels.ContainerSortHost.Follow();
        PinnedTooltips.Crafting.Host.Follow(keepOnTop: true);

        RectTransform? quickPanel = null;
        if (gui.m_playerGrid != null)
            InventoryPanels.QuickSlotPanels.TryGetValue(gui.m_playerGrid.GetInstanceID(), out quickPanel);

        // Run after inventory/crafting layout and UI click handlers for this frame.
        InventoryDialogLayering.Update(gui, quickPanel, InventoryPanels.SortButtonLayer);
        UpdatePathOfValheimanTooltipLayer();
        // VNEI also repositions on tab clicks/SetupCrafting, after our panel preflight.
        LayoutPathOfValheimanCraftingTab(gui);
    }

    private static bool ShouldDelayPeriodicFullIntegrityAudit()
    {
        return InventorySafety.HeavyAuditDelayUntil > Time.time;
    }

    private void OnDisable()
    {
        FinishCodexExport();
        ClearPathOfValheimanCharacterUi();
        RestoreCraftingStationLevelLayout();
        SetActionPanelActive(PinnedTooltips.Crafting.Host.Rect, false);
        PathOfValheimanTooltipLayer.Restore();
        RestorePathOfValheimanCraftingTabs();
        ClearQuickSlotsHud();
        ClearInventoryClosingLayout();
        ResetItemLinks();
    }

    private void OnDestroy()
    {
        if (!IsDedicatedServer)
        {
            Config.SettingChanged -= HandleInventoryKeyHintConfigChanged;
            ZInput.OnInputLayoutChanged -= InvalidateInventoryKeyHintBindings;
        }
        try { _unsubscribeCodexRecipes?.Invoke(); }
        catch (Exception ex) { Log.LogWarning($"Could not unsubscribe the Codex from DataForge recipe changes: {ex.Message}"); }
        _unsubscribeCodexRecipes = null;
        _admResistance = null;
        _admFall = null;
        StopBrowserPrefabTracking();
        CodexSourceCache.Finish();
        ItemClassifierRuntime.FeastTemplates.Clear();
        ItemClassifierRuntime.FeastPrefabNames.Clear();
        ItemClassifierRuntime.FoodPrepTemplates.Clear();
        ItemClassifierRuntime.FoodPrepPrefabNames.Clear();
        ItemClassifierRuntime.FoodSource = null;
        CraftingRecipes.ResetSortKeys();
        ClearItemClassifierCaches();
        ResetNativeContainerAppearanceDiscovery();
        UnregisterAppearanceCommand();
        UnregisterCodexCommands();
        ShutdownNativeAppearanceRendering();
        CraftingRecipeRowReuse.Clear();
        ClearSuppressedCraftingScrollbars();
        RestoreCraftingStationLevelLayout();
        _pov?.Unregister();
        _walletFrame?.Restore();
        _walletFrame = null;
        PovStoragePatches.UnpatchSelf();
        PathOfValheimanStackCompatibility.Dispose();
        _pov = null;
        _povLastQuiver = null;
        _povLastBeltLantern = null;
        _povCoinsWeightless = false;
        _povCoinWeightInventory = null;
        _povTrinketsReadyPlayer = null;
        PovSlots.Clear();
        PovLoading.Clear();
        PovLoadFailed.Clear();
        ClearPathOfValheimanStoragePanels();
        ClearEquipmentPanelLayout();
        ShutdownPathOfValheimanCompatibility();
        ClearQuickSlotsHud();
        ClearInventoryClosingLayout();
        ResetItemLinks();
        ClearFeatureGuideLayout();
        ReleaseContainerActionButtonLayout();
        ClearSortButtonLayer();
        InventoryPanels.InventoryKeyHints.Clear();
        InventoryPanels.ContainerKeyHints.Clear();
        RememberFavoriteSlotItems(Player.m_localPlayer, flush: true);
        if (_featureGuideState != null) _featureGuideState.SettingChanged -= OnFeatureGuideStateChanged;
        if (_sortButtonSide != null) _sortButtonSide.SettingChanged -= OnSortButtonSideChanged;
        if (_enablePovStationSalvage != null) _enablePovStationSalvage.SettingChanged -= OnPovStationSalvageChanged;
        PendingEquipmentVisualPlayers.Clear();
        if (_craftingViewMode != null) _craftingViewMode.SettingChanged -= OnCraftingViewModeChanged;
        if (_foodForkColorMode != null) _foodForkColorMode.SettingChanged -= OnFoodForkColorModeChanged;
        DestroyCraftingListViewUi();
        ShutdownItemRules();
        DestroyRestockModeIcons();
        DestroyQuickSlotRadialIcon();
        ShutdownEpicLootCompatibility();
        ShutdownMagicSupremacyCompatibility();
        _epicLootStackingApi = null;
        CancelContainerAreaTransfer();
        SharedContainerLocalViewers.Clear();
        if (_enableSharedContainers != null)
            _enableSharedContainers.SettingChanged -= OnSharedContainerSettingChanged;
        ShutdownContainerPreview();
        LocalizationManager.Localizer.OnLocalizationComplete -= HandleLocalizationComplete;
        StopYamlWatcher();
        InventoryDefinitions.YamlMatchTokens.Clear();
        Config.Save();
    }

    private static void HandleLocalizationComplete()
    {
        unchecked
        {
            _uiLocalizationVersion++;
        }

        CraftingController.MarkSearchInputDirty();
        CraftingRecipes.ResetSortKeys();
        InvalidateCraftingRecipeView();
        CraftingController.MarkGroupRailDirty();
        ClearCraftingEnglishLocalizationCaches();
        CraftingController.MarkRecipeGridLayoutDirty();
        InvalidateFeatureGuideTextAndMeasurements();
    }
}
