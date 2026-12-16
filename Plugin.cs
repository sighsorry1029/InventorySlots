using InventoryLocalization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;
using Requirement = Piece.Requirement;

namespace InventorySlots;

[BepInPlugin(ModGUID, ModName, ModVersion)]
[BepInDependency(BrowserJotunnGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(BetterArcheryGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("sighsorry.STUWard", BepInDependency.DependencyFlags.SoftDependency)]
[BepInIncompatibility("Azumatt.AzuExtendedPlayerInventory")]
[BepInIncompatibility("shudnal.ExtraSlots")]
[BepInIncompatibility("shudnal.ExtraSlotsCustomSlots")]
[BepInIncompatibility("randyknapp.mods.equipmentandquickslots")]
[BepInIncompatibility("com.bruce.valheim.comfyquickslots")]
[BepInIncompatibility("goldenrevolver.quick_stack_store")]
[BepInDependency("treextr.pathofvalheiman", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("Azumatt.AzuCraftyBoxes", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(NativeCraftFromGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(AdmGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("org.bepinex.plugins.jewelcrafting", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("vapok.mods.adventurebackpacks", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("org.bepinex.plugins.backpacks", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("RustyMods.RustyBags", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("Dreanegade.Magic_Supremacy", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(EpicLootGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(TooltipExpansionGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(CurrencyPocketGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(MyLittleUIGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(ValheimPlusGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(RecycleNReclaimGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(VeiledRecipesGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(CircletExtendedGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(HipLanternGuid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed partial class InventorySlotsPlugin : BaseUnityPlugin
{
    private const int BaseRows = ClientStateCore.DefaultLastExpandableRows;
    private const int InventoryWidth = 8;
    private const int MaxSupportedExtraRows = 5;
    private const int MaxProgressionExtraRows = 3;
    private const string SlotIdKey = "InventorySlotsSlotId";
    private const string EquippedByKey = "InventorySlotsEquippedBy";
    private const string BackupKey = "InventorySlotsBackup";
    private const string UpgradeFavoriteItemIdKey = "InventorySlotsUpgradeFavoriteId";
    private const string ExtraSlotsEquippedByKey = "ExtraSlotsEquippedBy";
    private const string ExtraSlotsEquippedSlotKey = "ExtraSlotsEquippedSlot";
    private const string ExtraSlotsEquippedWeaponShieldKey = "ExtraSlotsEquippedWeaponShield";
    private const string JewelcraftingRingSlotId = "jewelcrafting.ring";
    private const string JewelcraftingNecklaceSlotId = "jewelcrafting.necklace";
    private const string AdventureBackpackSlotId = "adventurebackpacks.backpack";
    private const string SmoothbrainBackpackSlotId = "smoothbrainbackpacks.backpack";
    private const string RustyBagSlotId = "rustybags.bag";
    private const string RustyQuiverSlotId = "rustybags.quiver";
    private const string MagicSupremacyBeltSlotId = "magicsupremacy.belt";
    // Keep our YAML/save ID stable; Magic Supremacy's native equipment slot is tome.
    private const string MagicSupremacyNativeTomeSlotId = "tome";
    private const string HipLanternSlotId = "hiplantern.lantern";
    private const string MultiUserChestIgnoreZdoKey = "MUC_Ignore";
    private const string ConfigDirectoryName = "InventorySlots";
    private const string YamlFileName = "InventorySlots.yml";
    private const string ResourceMapFileName = "ResourceMap.yml";
    private const string ClientStateFileName = "ClientState.yml";
    private const string CustomSlotPanelName = "InventorySlots_CustomSlotPanel";
    private const string QuickSlotPanelName = "InventorySlots_QuickSlotPanel";
    private const string SlotPanelDragBorderName = "InventorySlots_DragBorder";
    private const string PlayerStatPanelHostName = "InventorySlots_PlayerStatPanelHost";
    private const string InventorySortPanelName = "InventorySlots_InventorySortPanel";
    private const string InventoryTrashPanelName = "InventorySlots_TrashPanel";
    private const string CurrencyPocketPanelName = "CoinPocketUI";
    private const int CurrencyPocketInventoryRow = 4;
    private const float CurrencyPocketOutsideGap = 6f;
    private const string QuickSlotsHotkeyBarName = "InventorySlots_QuickSlotsHotKeyBar";
    private const string FavoriteKeyHintName = "InventorySlots_FavoriteKeyHint";
    private const string PinnedTooltipKeyHintName = "InventorySlots_PinnedTooltipKeyHint";
    private const string InventoryPinnedTooltipNamePrefix = "InventorySlots_InventoryPinnedTooltip_";
    private const string InventoryPinnedJewelcraftingTooltipRootName = "InventorySlots_JewelcraftingTooltipRoot";
    private const string InventoryPinnedTooltipMarkerName = "InventorySlots_PinnedTooltipMarker";
    private const string FavoriteBorderName = "InventorySlots_FavoriteBorder";
    private const float FavoriteBorderThickness = 2f;
    private const float QuickSlotsHudSlotBackgroundAlpha = 0.25f;
    private const int CustomSlotPanelRows = 3;
    private const int QuickSlotPanelColumns = 3;
    private const int QuickSlotPanelRows = 3;
    private const float SidePanelGapColumns = 1.45f;
    // The native player background starts 14 units above its first slot.
    private const float SidePanelBackgroundPadding = 14f;
    private const float PlayerStatPanelGap = -8f;
    private const int HotbarRowsToSwitch = 2;
    private const float ContainerActionPairButtonWidthMultiplier = 1f;
    private const float SortButtonOutsideGap = 1f;
    private const float ContainerHoverHoldDuration = 0.5f;
    private const int PinnedTooltipSlotCount = 3;
    private const float PinnedTooltipFixedPanelGap = 15f;
    private const float InventoryMaintenanceInterval = 1f;
    private const float LightSafetyAuditInterval = 5f;
    private const float HeavySafetyAuditInterval = 30f;
    private const float HeavySafetyAuditActivityDelay = 2f;
    private const float PendingSlotActionTimeout = 30f;
    private const float InventoryPinnedJewelcraftingReservedHeight = 190f;
    private const string ProgressiveSlotsConfigSection = "2 - Progressive Slots";
    private const string InventoryClientConfigSection = "3 - Inventory & Containers";
    private const string CraftingConfigSection = "4 - Crafting";
    private const string TooltipConfigSection = "5 - Tooltips & Chat";
    private const string HudConfigSection = "6 - HUD & Guide";
    private const string InventoryButtonsConfigSection = "7 - Inventory Buttons";
    private const string KeyboardMouseConfigSection = "8 - Keyboard & Mouse";
    private const string ControllerInputConfigSection = "9 - Controller Input";
    private static readonly Vector2 HotbarSwitchHintOffset = new(0f, -32f);
    private static readonly Color HotbarSwitchHintColor = new(174f / 255f, 224f / 255f, 1f, 1f);
    private const float HotbarSwitchHintFontSize = 16f;
    private static readonly Color InventoryWheelHintColor = new(174f / 255f, 224f / 255f, 1f, 1f);
    private static readonly Vector2 PinnedTooltipFixedPanelSize = new(345f, 600f);
    private static readonly Vector2 InventoryPinnedTooltipFixedOffset = new(828f, -384f);
    private static readonly Vector2 CraftingPinnedTooltipFixedOffset = new(-900f, 0f);
    private static readonly Vector2 QuickSlotsPanelFixedOffset = new(
        ClientStateCore.DefaultQuickSlotsPanelX,
        ClientStateCore.DefaultQuickSlotsPanelY);
    private static readonly Vector2 EquipmentSlotsPanelFixedOffset = new(
        ClientStateCore.DefaultEquipmentSlotsPanelX,
        ClientStateCore.DefaultEquipmentSlotsPanelY);
    private static readonly Vector2 PlayerStatPanelsFixedOffset = Vector2.zero;
    private static readonly Vector2 ArmorPanelFixedOffset = new(-5f, 15f);
    private static readonly Vector2 WeightPanelFixedOffset = new(-5f, -5f);
    private static readonly Vector2 SynergyPanelFixedOffset = new(-5f, -25f);
    private static readonly Vector2 InventorySortButtonFixedOffset = new(2f, 2f);
    private static readonly Vector2 ContainerSortButtonFixedOffset = Vector2.zero;
    private const float ContainerWeightPanelFixedYOffset = 200f;

    internal static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource(ModName);

    private readonly Harmony _harmony = new(ModGUID);
    private static InventorySlotsPlugin _instance = null!;

    internal static bool IsDedicatedServer => SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                                             (Application.isBatchMode && string.Equals(Paths.ProcessName, "valheim_server", StringComparison.OrdinalIgnoreCase));
    public enum Toggle
    {
        [ConfigChoice("value_off", "Off")] Off,
        [ConfigChoice("value_on", "On")] On
    }

    public enum CraftingHoverTooltipMode
    {
        [ConfigChoice("value_full", "Full")] Full,
        [ConfigChoice("value_titleonly", "Title only")] TitleOnly,
        [ConfigChoice("value_off", "Off")] Off
    }

    public enum InventoryRowsDisplayMode
    {
        [ConfigChoice("value_fixed", "Fixed")] Fixed,
        [ConfigChoice("value_expandable", "Expandable")] Expandable
    }

    public enum PinnedTooltipSlotMode
    {
        [ConfigChoice("value_one", "1")] One = 1,
        [ConfigChoice("value_two", "2")] Two = 2,
        [ConfigChoice("value_three", "3")] Three = 3
    }

    public enum PlayerStatBarLengthScaling
    {
        [ConfigChoice("value_linear", "Linear")] Linear,
        [ConfigChoice("value_logarithmic", "Logarithmic")] Logarithmic
    }

    public enum GamepadUiScrollSource
    {
        [ConfigChoice("value_rightsticky", "Right stick up/down")] RightStickY,
        [ConfigChoice("value_dpadvertical", "D-pad up/down")] DPadVertical,
        [ConfigChoice("value_rightstickyordpadvertical", "Right stick or D-pad up/down")] RightStickYOrDPadVertical
    }

    public enum ControllerDPadHotkeyMode
    {
        [ConfigChoice("value_inventorynavigation", "Inventory navigation")] InventoryNavigation,
        [ConfigChoice("value_hotkeys", "Hotkeys")] Hotkeys,
        [ConfigChoice("value_hotkeyswhileholdingmodifier", "Hotkeys while holding modifier")] HotkeysWhileHoldingModifier
    }

    public enum ControllerHotkeyAction
    {
        Off,
        JoyButtonA,
        JoyButtonB,
        JoyButtonX,
        JoyButtonY,
        JoyLBumper,
        JoyRBumper,
        JoyLTrigger,
        JoyRTrigger,
        JoyBack,
        JoyStart,
        JoyLStick,
        JoyRStick,
        JoyDPadUp,
        JoyDPadDown,
        JoyDPadLeft,
        JoyDPadRight,
        JoyHotbarUse,
        JoyAltKeys,
        AltPlace,
        JoyUse
    }

}

