using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class NativeArmorVisualChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly List<int> Drawn = new();
    internal static bool ShowOriginals;
    private static ZNetView? RemoteView;
    private static int _revisions;
    private static bool ViewerPreference(ref bool __result) { __result = ShowOriginals; return false; }
    private static bool Owner(ZNetView __instance, ref bool __result)
    { __result = !ReferenceEquals(__instance, RemoteView); return false; }
    private static bool Revision() { _revisions++; return false; }
    private static bool InventoryVisible;
    private static bool ReadVisibility(ref bool __result) { __result = InventoryVisible; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool Identity(ItemDrop.ItemData __0, ref string __result) { __result = __0.m_shared.m_name; return false; }
    private static bool ObjectEquality(object __0, object __1, ref bool __result)
    { __result = ReferenceEquals(__0, __1); return false; }
    internal static void AddOriginalPrefab(string name)
    {
        var prefabs = (Dictionary<int, UnityEngine.GameObject>)AccessTools.Field(typeof(ObjectDB), "m_itemByHash").GetValue(ObjectDB.instance);
        prefabs[name.GetStableHashCode()] = prefabs["A".GetStableHashCode()];
    }
    private static bool SkipReplication() => false;
    // This prefix runs after real appearance prefixes, recording what the Unity
    // renderer would receive, then skips the engine-only mesh/material body.
    private static int DrawnVariant;
    private static bool Observe(int __0) { Drawn.Add(__0); return false; }
    private static bool ObserveCape(int __0, int __1) { Drawn.Add(__0); DrawnVariant = __1; return false; }

    internal static void Run(Type plugin, Assembly game)
    {
        var boundary = new Harmony("appearance.smoke.renderer-boundary");
        var visualType = game.GetType("VisEquipment", true)!;
        var playerType = game.GetType("Player", true)!;
        var itemType = game.GetType("ItemDrop+ItemData", true)!;
        var netViewType = game.GetType("ZNetView", true)!;
        var zdoType = game.GetType("ZDO", true)!;
        object blank(Type t) => FormatterServices.GetUninitializedObject(t);
        static void field(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
        Action<string> requireFail = msg => throw new InvalidOperationException(msg);
        var playerField = AccessTools.Field(playerType, "m_localPlayer");
        var oldPlayer = playerField.GetValue(null);
        var dbField = AccessTools.Field(typeof(ObjectDB), "m_instance");
        var oldDb = dbField.GetValue(null);
        var viewField = AccessTools.Field(plugin, "_povCharacterView");
        var clear = AccessTools.DeclaredMethod(plugin, "ClearPathOfValheimanLookPreview");
        string[] stores = { "SetHelmetItem", "SetChestItem", "SetLegItem", "SetShoulderItem" };
        string[] draws = { "SetHelmetEquipped", "SetChestEquipped", "SetLegEquipped", "SetShoulderEquipped" };
        string[] equippedFields = { "m_helmetItem", "m_chestItem", "m_legItem", "m_shoulderItem" };
        try
        {
            boundary.Patch(AccessTools.PropertyGetter(plugin, "NativeTransmogEnabled"),
                prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Enabled)));
            // Synthetic items have no Unity model. Mesh discovery is exercised with prefab fixtures in TransmogTests.
            foreach (string probe in new[] { "HasVisibleNativeHeldModel", "HasVisibleNativeBackModel" })
                boundary.Patch(AccessTools.DeclaredMethod(plugin, probe), prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Enabled)));
            plugin.GetMethod("InitializeNativeAppearanceRendering", Static)!.Invoke(null, null);
            var owner = (Harmony?)AccessTools.Field(plugin, "_nativeAppearanceHarmony").GetValue(null);
            if (owner == null) requireFail("Original Mono could not install the native armor hooks.");
            var player = blank(playerType);
            var visual = blank(visualType);
            var remote = blank(visualType);
            var view = blank(viewField.FieldType);
            field(player, "m_visEquipment", visual);
            playerField.SetValue(null, player);
            field(view, "Player", player); field(view, "Active", true);
            viewField.SetValue(null, view);
            var inventory = (Inventory)blank(typeof(Inventory));
            var bag = new List<ItemDrop.ItemData>();
            field(inventory, "m_inventory", bag);
            field(player, "m_inventory", inventory);
            Type runtime = AccessTools.Inner(plugin, "AppearanceRuntime");
            Array channels = (Array)AccessTools.Field(runtime, "Channels").GetValue(null);
            int maskKey = (int)AccessTools.Field(runtime, "Mask").GetValue(null);
            // Fake engine identities and ownership while preserving the mod's real
            // registration lookup, original VisEquipment setter and ZDO integer store.
            var unity = Assembly.Load("UnityEngine.CoreModule").GetType("UnityEngine.Object", true)!;
            boundary.Patch(AccessTools.Method(unity, "CompareBaseObjects"), prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(ObjectEquality)));
            boundary.Patch(AccessTools.Method(plugin, "GetItemPrefabName"), prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Identity)));
            boundary.Patch(AccessTools.Method(netViewType, "IsOwner"), prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Owner)));
            boundary.Patch(AccessTools.PropertyGetter(plugin, "ShowOtherPlayersOriginalEquipment"),
                prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(ViewerPreference)));
            boundary.Patch(AccessTools.Method(zdoType, "IncreaseDataRevision"), prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Revision)));
            boundary.Patch(AccessTools.DeclaredMethod(plugin, "CanShowPathOfValheimanCharacter"),
                prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Enabled)));
            boundary.Patch(AccessTools.DeclaredMethod(typeof(InventoryGui), nameof(InventoryGui.IsVisible)),
                prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(ReadVisibility)));
            InventoryVisible = true;
            boundary.Patch(AccessTools.DeclaredMethod(typeof(VisEquipment), "UpdateEquipmentVisuals"),
                prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(SkipReplication)));
            object zdo = blank(zdoType), netView = blank(netViewType);
            RemoteView = (ZNetView)blank(netViewType);
            field(RemoteView, "m_zdo", zdo);
            field(netView, "m_zdo", zdo);
            field(visual, "m_nview", netView); field(remote, "m_nview", RemoteView);
            field(visual, "m_isPlayer", true);
            field(remote, "m_isPlayer", true);
            var prefabs = new Dictionary<int, UnityEngine.GameObject>();
            foreach (string name in new[] { "A", "IronShield", "IronSword" })
                prefabs.Add(name.GetStableHashCode(), (UnityEngine.GameObject)blank(typeof(UnityEngine.GameObject)));
            var db = (ObjectDB)blank(typeof(ObjectDB));
            field(db, "m_itemByHash", prefabs);
            dbField.SetValue(null, db);
            field(player, "m_customData", new Dictionary<string, string>());
            AccessTools.Field(plugin, "_nativeAppearanceNeedsDrawPriority").SetValue(null, true);
            var save = AccessTools.DeclaredMethod(plugin, "SaveNativeTransmogRegistration");
            int read(int key) => (int)AccessTools.DeclaredMethod(zdoType, "GetInt", new[] { typeof(int), typeof(int) })
                .Invoke(zdo, new object[] { key, 0 });
            object gear(string prefab, object slot, int quality)
            {
                object copy = blank(itemType);
                var shared = blank(AccessTools.Field(itemType, "m_shared").FieldType);
                field(shared, "m_itemType", slot); field(shared, "m_maxStackSize", 1);
                field(copy, "m_shared", shared); field(copy, "m_quality", quality);
                field(copy, "m_customData", new Dictionary<string, string>());
                field(shared, "m_name", prefab);
                return copy;
            }
            for (int i = 0; i < 4; i++)
            {
                MethodInfo draw = AccessTools.DeclaredMethod(visualType, draws[i]);
                MethodInfo store = AccessTools.DeclaredMethod(visualType, stores[i]);
                if (!Harmony.GetPatchInfo(store).Owners.Contains(owner!.Id) ||
                    !Harmony.GetPatchInfo(draw).Owners.Contains(owner.Id)) requireFail("Missing paired owner/draw hooks: " + draws[i]);
                boundary.Patch(draw, prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks),
                    draw.Name == "SetShoulderEquipped" ? nameof(ObserveCape) : nameof(Observe)) { priority = -1000 });
                object[] args = Array.ConvertAll(draw.GetParameters(), p => (object)(p.Position == 0 ? 41 : 1));
                object channel = channels.GetValue(i)!;
                object slot = AccessTools.Field(channel.GetType(), "Type").GetValue(channel);
                int hashKey = (int)AccessTools.Field(channel.GetType(), "ZdoHash").GetValue(channel);
                object first = gear("A", slot, 1), spare = gear("A", slot, 3), different = gear("B", slot, 2);
                save.Invoke(null, new object?[] { player, first, "A", "$hidden", null });
                foreach (var model in new[] { first, different, spare })
                {
                    field(player, equippedFields[i], model);
                    object[] input = Array.ConvertAll(store.GetParameters(), p => (object)(p.Position == 0 ? 41 : 1));
                    store.Invoke(visual, input);
                    bool matching = !ReferenceEquals(model, different);
                    if (((read(maskKey) & (1 << i)) != 0) != matching || read(hashKey) != (matching ? 0 : 41))
                        requireFail("Owned ZDO appearance changed on a wrong prefab or missed another copy: " + stores[i]);
                    // As a competing local cosmetic would, ask the remote renderer to draw hash 99.
                    args[0] = 99;
                    draw.Invoke(remote, args);
                    if (Drawn[Drawn.Count - 1] != (matching ? 0 : 99))
                        requireFail("Remote priority did not follow the active prefab mask: " + draws[i]);
                    ShowOriginals = true;
                    args[0] = 99;
                    draw.Invoke(remote, args);
                    if (Drawn[Drawn.Count - 1] != (matching ? "A".GetStableHashCode() : 99))
                        requireFail("Viewer did not resolve the actual hidden armor exclusively on claimed channels.");
                    draw.Invoke(visual, args);
                    if (Drawn[Drawn.Count - 1] != (matching ? 0 : 99))
                        requireFail("Viewer preference altered the equipment owner's appearance.");
                    ShowOriginals = false;
                }
                int revisions = _revisions;
                store.Invoke(visual, Array.ConvertAll(store.GetParameters(), p => (object)(p.Position == 0 ? 41 : 1)));
                if (_revisions != revisions) requireFail("Unchanged armor dirtied its network object.");
                // No independent slot-cosmetic mod is installed on this viewer. Activate
                // the otherwise dormant render hook, then check old senders and missing assets.
                AccessTools.Field(plugin, "_nativeAppearanceNeedsDrawPriority").SetValue(null, false);
                ShowOriginals = true;
                int flags = read(maskKey);
                int originalHash = "A".GetStableHashCode();
                var available = prefabs[originalHash];
                prefabs.Remove(originalHash);
                args[0] = 73;
                draw.Invoke(remote, args);
                if (Drawn[Drawn.Count - 1] != 73) requireFail("Missing original asset suppressed the received appearance.");
                prefabs.Add(originalHash, available);
                ((ZDO)zdo).Set(maskKey, flags & 255);
                args[0] = 73;
                draw.Invoke(remote, args);
                if (Drawn[Drawn.Count - 1] != 73) requireFail("A peer without original metadata did not use the received appearance.");
                ((ZDO)zdo).Set(maskKey, flags);
                draw.Invoke(remote, args);
                if (Drawn[Drawn.Count - 1] != originalHash) requireFail("Original view required another cosmetic mod.");
                ShowOriginals = false;
                AccessTools.Field(plugin, "_nativeAppearanceNeedsDrawPriority").SetValue(null, true);
                var restored = blank(playerType);
                var profileData = (Dictionary<string, string>)AccessTools.Field(playerType, "m_customData").GetValue(player);
                field(restored, "m_customData", new Dictionary<string, string>(profileData));
                var getLook = AccessTools.DeclaredMethod(plugin, "GetNativeTransmogLook", new[] { playerType, itemType });
                if (!Equals(getLook.Invoke(null, new[] { restored, spare }), "$hidden"))
                    requireFail("Rehydrating a character's saved custom data lost its registered look.");
                field(restored, "m_customData", new Dictionary<string, string>());
                if (!Equals(getLook.Invoke(null, new[] { restored, spare }), ""))
                    requireFail("An item transferred to a different character carried its look.");
                save.Invoke(null, new object?[] { player, first, "A", "", null });
                store.Invoke(visual, Array.ConvertAll(store.GetParameters(), p => (object)(p.Position == 0 ? 41 : 1)));
                if ((read(maskKey) & (1 << i)) != 0 || read(hashKey) != 41) requireFail("Clearing a matching registration left its override active.");
            }
            var start = AccessTools.DeclaredMethod(plugin, "StartNativeAppearancePreview");
            var clearTarget = AccessTools.DeclaredMethod(plugin, "ClearNativeAppearancePreview");
            void Stage(ItemDrop.ItemData target, string? name, int? variant = null)
            {
                field(view, "Target", target); field(view, "TargetCell", target.m_gridPos);
                start.Invoke(null, new object?[] { view, name == null ? null : target, name == null, name, variant });
            }
            int Render(object model, int slot)
            {
                MethodInfo draw = AccessTools.DeclaredMethod(visualType, draws[slot]);
                draw.Invoke(model, Array.ConvertAll(draw.GetParameters(), p => (object)(p.Position == 0 ? 41 : 1)));
                return Drawn[Drawn.Count - 1];
            }
            // Stage through the production entry point with real inventory item references. The
            // only engine boundary in rendering is mesh lookup; record the local and remote draw arguments.
            int[] lookHashes = new int[4];
            for (int slot = 0; slot < 4; slot++)
            {
                object channel = channels.GetValue(slot)!;
                var target = (ItemDrop.ItemData)gear("Armor" + slot, AccessTools.Field(channel.GetType(), "Type").GetValue(channel), 2);
                target.m_gridPos = new Vector2i(slot, 0);
                target.m_stack = 1;
                bag.Add(target);
                field(player, equippedFields[slot], target);
                string name = "Look" + slot;
                lookHashes[slot] = name.GetStableHashCode();
                Stage(target, name);
                for (int earlier = 0; earlier <= slot; earlier++)
                    if (Render(visual, earlier) != lookHashes[earlier] || Render(remote, earlier) != 41)
                        requireFail("Slot selection lost a previous local preview or changed a remote draw.");
            }
            var styleIcon = (UnityEngine.Sprite)blank(typeof(UnityEngine.Sprite));
            bag[3].m_shared.m_variants = 3;
            bag[3].m_shared.m_icons = new[] { styleIcon, styleIcon, styleIcon };
            Stage(bag[3], "Look3", 2);
            if (Render(visual, 3) != lookHashes[3] || DrawnVariant != 2 ||
                Render(remote, 3) != 41 || DrawnVariant != 1)
                requireFail("Selecting a cape pattern failed to stay local or preserve the remote pattern.");
            Stage(bag[3], "Look3", 3);
            if (Render(visual, 3) != lookHashes[3] || DrawnVariant != 2)
                requireFail("An invalid cape pattern replaced the last valid preview.");
            Stage(bag[3], null);
            if (Render(visual, 3) != 0 || Render(visual, 2) != lookHashes[2])
                requireFail("Hiding the cape disturbed the legs preview.");
            var phase = AccessTools.Field(view.GetType(), "ActionPhase");
            var validate = AccessTools.DeclaredMethod(plugin, "ValidatePathOfValheimanLookPreview");
            phase.SetValue(view, Enum.Parse(phase.FieldType, "Playing"));
            validate.Invoke(null, null);
            if (Render(visual, 3) != 0 || Render(visual, 2) != lookHashes[2] || Render(remote, 2) != 41)
                requireFail("Visible action mode lost the staged outfit or sent a temporary look to a remote player.");
            phase.SetValue(view, Enum.Parse(phase.FieldType, "None"));
            clearTarget.Invoke(null, new object[] { bag[2] });
            if (Render(visual, 3) != 0 || Render(visual, 2) != 41)
                requireFail("Clearing the leg selection also cleared the cape preview.");
            bag.RemoveAt(1);
            validate.Invoke(null, null);
            if (Render(visual, 1) != 41 || Render(visual, 0) != lookHashes[0] || Render(visual, 3) != 0)
                requireFail("An item removed from the inventory must release only its own preview.");
            clear.Invoke(null, null);
            for (int slot = 0; slot < 4; slot++)
                if (Render(visual, slot) != 41) requireFail("Closing retained an uncommitted armor look.");
            foreach (var target in bag)
                if (target.m_customData.Count != 0) requireFail("Preview wrote permanent item metadata.");
            if (((Player)player).m_customData.Count != 0) requireFail("Preview wrote permanent character registration.");
            System.Console.WriteLine("PASS: armor ownership, saved registrations, simultaneous local previews, scoped cancellation, missing inventory item and whole-session cleanup.");
            NativeHandVisualChecks.Run(plugin, boundary, (Player)player, (VisEquipment)visual, (VisEquipment)remote, view, (ZDO)zdo, maskKey);
            SpearThrowCaptureChecks.CheckSnapshot(plugin, (Player)player, view);
            CheckAccessories(plugin, boundary, (Player)player, (VisEquipment)visual, (VisEquipment)remote, view, (ZDO)zdo, maskKey);
            GallerySelectionChecks.Run(plugin, boundary, (Player)player, view);
        }
        finally
        {
            ShowOriginals = false; RemoteView = null; dbField.SetValue(null, oldDb);
            clear.Invoke(null, null); viewField.SetValue(null, null); playerField.SetValue(null, oldPlayer);
            plugin.GetMethod("ShutdownNativeAppearanceRendering", Static)!.Invoke(null, null);
            boundary.UnpatchSelf();
            NativeHandVisualChecks.Looks.Clear();
        }
    }

    private static void CheckAccessories(Type plugin, Harmony boundary, Player player, VisEquipment local,
        VisEquipment remote, object view, ZDO zdo, int maskKey)
    {
        var hooks = (Harmony?)AccessTools.Field(plugin, "_nativeAccessoryAppearanceHarmony").GetValue(null);
        if (hooks == null) throw new InvalidOperationException("Accessory hooks failed to install on original Mono.");
        foreach (var name in new[] { "SetUtilityItem", "SetUtilityEquipped", "SetTrinketItem", "SetTrinketEquipped" })
        {
            var method = AccessTools.DeclaredMethod(typeof(VisEquipment), name);
            if (!Harmony.GetPatchInfo(method).Owners.Contains(hooks.Id))
                throw new InvalidOperationException("Missing accessory hook on " + name);
            if (name.EndsWith("Equipped", StringComparison.Ordinal))
                boundary.Patch(method, prefix: new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Observe)) { priority = -1000 });
        }
        // The headless runtime has no skeleton or mesh. The model eligibility fixture
        // substitutes that boundary while using the real save and both VisEquipment setters.
        var wearable = AccessTools.DeclaredMethod(plugin, "HasNativeAccessoryModel");
        var wearableFixture = new HarmonyMethod(typeof(NativeArmorVisualChecks), nameof(Enabled));
        boundary.Patch(wearable, prefix: wearableFixture);
        var save = AccessTools.DeclaredMethod(plugin, "SaveNativeTransmogRegistration");
        void Register(ItemDrop.ItemData target, string look) =>
            save.Invoke(null, new object?[] { player, target, target.m_shared.m_name, look, null });
        static ItemDrop.ItemData Gear(string name, ItemDrop.ItemData.ItemType type)
        {
            AddOriginalPrefab(name);
            return new ItemDrop.ItemData
            {
                m_dropPrefab = ObjectDB.instance.GetItemPrefab(name.GetStableHashCode()),
                m_shared = new ItemDrop.ItemData.SharedData { m_name = name, m_itemType = type, m_maxStackSize = 1 }
            };
        }
        var belt = Gear("WornBelt", ItemDrop.ItemData.ItemType.Utility);
        var beltLook = Gear("AppearanceBelt", ItemDrop.ItemData.ItemType.Utility);
        var charm = Gear("WornCharm", ItemDrop.ItemData.ItemType.Trinket);
        var charmLook = Gear("AppearanceCharm", ItemDrop.ItemData.ItemType.Trinket);
        NativeHandVisualChecks.Looks[beltLook.m_shared.m_name] = beltLook;
        NativeHandVisualChecks.Looks[charmLook.m_shared.m_name] = charmLook;
        int beltHash = belt.m_shared.m_name.GetStableHashCode(), beltLookHash = beltLook.m_shared.m_name.GetStableHashCode();
        int charmHash = charm.m_shared.m_name.GetStableHashCode(), charmLookHash = charmLook.m_shared.m_name.GetStableHashCode();
        void Check(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
        void Draw(VisEquipment visual, string method, int expected)
        {
            AccessTools.DeclaredMethod(typeof(VisEquipment), method).Invoke(visual, new object[] { 87 });
            Check(Drawn[Drawn.Count - 1] == expected, method + " expected " + expected + " but drew " + Drawn[Drawn.Count - 1]);
        }
        AccessTools.Field(typeof(Humanoid), "m_utilityItem").SetValue(player, belt);
        AccessTools.Field(typeof(Humanoid), "m_trinketItem").SetValue(player, charm);
        int oldFlags = zdo.GetInt(maskKey);
        Register(belt, beltLook.m_shared.m_name);
        Register(charm, charmLook.m_shared.m_name);
        local.SetUtilityItem(beltHash);
        local.SetTrinketItem(charm.m_shared.m_name);
        int flags = oldFlags | (1 << 16) | (1 << 17) | (1 << 24) | (1 << 25);
        Check(zdo.GetInt(maskKey) == flags && zdo.GetInt(ZDOVars.s_utilityItem) == beltLookHash &&
            zdo.GetInt(ZDOVars.s_trinketItem) == charmLookHash, "Accessory look hashes or original masks did not coexist");
        Check((string)AccessTools.Field(typeof(VisEquipment), "m_trinketItem").GetValue(local) == charmLook.m_shared.m_name,
            "Vanilla SetTrinketItem must receive the actual prefab name");
        Draw(remote, "SetUtilityEquipped", beltLookHash);
        Draw(remote, "SetTrinketEquipped", charmLookHash);
        ShowOriginals = true;
        Draw(remote, "SetUtilityEquipped", beltHash);
        Draw(remote, "SetTrinketEquipped", charmHash);
        Draw(local, "SetTrinketEquipped", charmLookHash);
        ShowOriginals = false;
        int revisions = _revisions;
        local.SetUtilityItem(beltHash);
        local.SetTrinketItem(charm.m_shared.m_name);
        Check(revisions == _revisions, "Unchanged accessory projection dirtied the ZDO");

        var items = player.GetInventory().GetAllItems();
        var start = AccessTools.DeclaredMethod(plugin, "StartNativeAppearancePreview");
        foreach (var gear in new[] { belt, charm })
        {
            gear.m_gridPos = new Vector2i(items.Count, 2);
            items.Add(gear);
            AccessTools.Field(view.GetType(), "Target").SetValue(view, gear);
            AccessTools.Field(view.GetType(), "TargetCell").SetValue(view, gear.m_gridPos);
            Check(start.Invoke(null, new object?[] { view, gear, false, null, null }) != null, "Accessory original preview failed");
        }
        Draw(local, "SetUtilityEquipped", beltHash);
        Draw(local, "SetTrinketEquipped", charmHash);
        Draw(remote, "SetUtilityEquipped", beltLookHash);
        Draw(remote, "SetTrinketEquipped", charmLookHash);
        AccessTools.DeclaredMethod(plugin, "ClearPathOfValheimanLookPreview").Invoke(null, null);
        Register(charm, "$hidden");
        local.SetTrinketItem(charm.m_shared.m_name);
        Check(zdo.GetInt(ZDOVars.s_trinketItem) == 0 && (string)AccessTools.Field(typeof(VisEquipment), "m_trinketItem").GetValue(local) == "",
            "Hiding a trinket must pass the empty name to the vanilla setter");
        Register(charm, "");
        local.SetTrinketItem(charm.m_shared.m_name);
        Check(zdo.GetInt(maskKey) == (oldFlags | (1 << 16) | (1 << 24)) &&
            zdo.GetInt(ZDOVars.s_trinketItem) == charmHash, "Clearing a trinket affected the base utility override");
        Register(belt, "");
        local.SetUtilityItem(beltHash);
        Check(zdo.GetInt(maskKey) == oldFlags && zdo.GetInt(ZDOVars.s_utilityItem) == beltHash,
            "Clearing both accessories disturbed older equipment flags");
        foreach (var gear in new[] { belt, charm }) items.Remove(gear);
        AccessTools.Field(typeof(Humanoid), "m_utilityItem").SetValue(player, null);
        AccessTools.Field(typeof(Humanoid), "m_trinketItem").SetValue(player, null);
        local.SetUtilityItem(0);
        local.SetTrinketItem("");
        boundary.Unpatch(wearable, wearableFixture.method);
        System.Console.WriteLine("PASS: original Mono utility and trinket setter types, masks, remote originals, coexisting local previews, hiding and isolated clearing.");
    }
}
