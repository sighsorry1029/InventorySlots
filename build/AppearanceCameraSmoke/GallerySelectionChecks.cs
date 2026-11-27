using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;

internal static class GallerySelectionChecks
{
    private static ItemData _choice = null!;
    private static ItemData? _applied;
    private static int _payments;
    private static bool _modifier;
    private static bool _saveAllowed = true;
    private static UnityEngine.GameObject? _legPrefab;
    private static readonly Dictionary<string, ItemData> Prefabs = new(StringComparer.Ordinal);
    private static bool Save(ref bool __result) { __result = _saveAllowed; return false; }
    private static bool PrefabName(UnityEngine.Object __instance, ref string __result)
    {
        foreach (var pair in Prefabs)
            if (ReferenceEquals(__instance, pair.Value.m_dropPrefab)) { __result = pair.Key; return false; }
        return true;
    }
    private static bool LookupPrefab(string __0, ref UnityEngine.GameObject __result)
    {
        if (!Prefabs.TryGetValue(__0, out var item)) return true;
        __result = item.m_dropPrefab;
        return false;
    }
    private static bool PrefabItem(UnityEngine.GameObject __0, ref ItemData __result)
    {
        foreach (var item in Prefabs.Values)
            if (ReferenceEquals(__0, item.m_dropPrefab)) { __result = item; return false; }
        return true;
    }
    private static IReadOnlyList<ItemData> _looks = Array.Empty<ItemData>();
    private static readonly HashSet<string> _known = new(StringComparer.Ordinal);

    private static bool SkipUi() => false;
    private static bool UiName(ItemData __0, ref string __result) { __result = __0.m_shared.m_name; return false; }
    private static bool SearchNames(List<string> __0, string __1)
    {
        __0.Add(__1);
        if (__1 == "CapeLook") { __0.Add("겨울 망토"); __0.Add("Winter cape"); }
        return false;
    }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool FavoriteModifier(ref bool __result) { __result = _modifier; return false; }
    private static bool Catalog(ref IReadOnlyList<ItemData> __result) { __result = _looks; return false; }
    private static bool Acquired(string __1, ref bool __result) { __result = _known.Contains(__1); return false; }
    private static bool CharacterId(Player __0, ref string __result)
    { __result = ReferenceEquals(Player.m_localPlayer, __0) ? "gallery-player" : "other-player"; return false; }
    private static bool Pay(ItemData __1, string __2, ref bool __result)
    {
        if (__2 != _choice.m_shared.m_name) throw new InvalidOperationException("Confirmed the wrong look.");
        _applied = __1;
        _payments++;
        __result = true;
        return false;
    }

    internal static void Run(Type plugin, Harmony boundary, Player player, object view)
    {
        Type galleryType = AccessTools.Inner(plugin, "AppearanceGallery");
        object gallery = FormatterServices.GetUninitializedObject(galleryType);
        void Set(string field, object value) => AccessTools.Field(galleryType, field).SetValue(gallery, value);
        T Get<T>(string field) => (T)AccessTools.Field(galleryType, field).GetValue(gallery);
        object? Call(string name, params object[] args) => AccessTools.DeclaredMethod(galleryType, name).Invoke(gallery, args);
        MethodInfo find = AccessTools.DeclaredMethod(plugin, "FindNativeAppearancePreview");
        bool CanCancel() => (bool)Call("CanCancelPreview")!;
        bool Staged(ItemData item) => find.Invoke(null, new object[] { item }) != null;
        void Expect(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        Prefabs.Clear();
        static ItemData Gear(string key, ItemType type, int x)
        {
            var item = new ItemData
            {
                m_shared = new ItemData.SharedData { m_name = key, m_itemType = type, m_maxStackSize = 1 },
                m_gridPos = new Vector2i(x, 0), m_stack = 1,
                // Cape style lookup needs a prefab identity; other synthetic equipment has no Unity model.
                m_dropPrefab = type == ItemType.Shoulder
                    ? (UnityEngine.GameObject)FormatterServices.GetUninitializedObject(typeof(UnityEngine.GameObject)) : null!
            };
            Prefabs[key] = item;
            return item;
        }
        void Stub(Type type, string method, string replacement) =>
            boundary.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(typeof(GallerySelectionChecks), replacement));

        // Run the equipped browser, pick, cancel and apply paths with the grid,
        // acquisition lookup and final payment as boundaries. Rendering is covered by the other fixtures.
        Set("_view", view);
        var filterControls = AccessTools.Inner(plugin, "AppearanceBrowseControls");
        Set("_filters", FormatterServices.GetUninitializedObject(filterControls));
        Stub(filterControls, "Blur", nameof(SkipUi));
        Set("_suspendedPreviews", Activator.CreateInstance(AccessTools.Field(galleryType, "_suspendedPreviews").FieldType)!);
        AccessTools.Field(view.GetType(), "Gui").SetValue(view,
            FormatterServices.GetUninitializedObject(typeof(InventoryGui)));
        Set("_styles", new Dictionary<string, int>(StringComparer.Ordinal));
        Set("_quotedCost", AccessTools.Field(AccessTools.Inner(plugin, "NativeTransmogCost"), "Free").GetValue(null)!);
        Set("_columns", 4);
        Set("_browse", Activator.CreateInstance(AccessTools.Inner(plugin, "AppearanceBrowseCatalog"), true)!);
        Stub(galleryType, "Refresh", nameof(SkipUi));
        Stub(galleryType, "CanInteract", nameof(Enabled));
        Stub(plugin, "IsFavoriteModifierHeld", nameof(FavoriteModifier));
        Stub(plugin, "IsNativeTransmogAcquired", nameof(Acquired));
        Stub(plugin, "EnsureNativeTransmogCatalog", nameof(Enabled));
        Stub(plugin, "TryApplyNativeTransmog", nameof(Pay));
        Stub(plugin, "GetAllNativeAppearanceLooks", nameof(Catalog));
        Stub(plugin, "GetNativeAppearancePrefabItem", nameof(PrefabItem));
        boundary.Patch(AccessTools.DeclaredMethod(typeof(ObjectDB), "GetItemPrefab", new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(GallerySelectionChecks), nameof(LookupPrefab)));
        Stub(plugin, "GetLocalizedItemName", nameof(UiName));
        Stub(plugin, "AddCraftingSearchLocalizedNameParts", nameof(SearchNames));
        Stub(plugin, "GetPlayerId", nameof(CharacterId));
        // Keep client-state persistence in memory during this fixture.
        Stub(plugin, "EnsureClientStateLoaded", nameof(SkipUi));
        Stub(plugin, "SaveClientState", nameof(Save));
        boundary.Patch(AccessTools.PropertyGetter(typeof(UnityEngine.Object), "name"),
            prefix: new HarmonyMethod(typeof(GallerySelectionChecks), nameof(PrefabName)));

        var items = player.GetInventory().GetAllItems();
        var cape = Gear("GalleryCape", ItemType.Shoulder, 0);
        var legs = Gear("GalleryLegs", ItemType.Legs, 1);
        _legPrefab = legs.m_dropPrefab = (UnityEngine.GameObject)FormatterServices.GetUninitializedObject(typeof(UnityEngine.GameObject));
        var capeLook = Gear("CapeLook", ItemType.Shoulder, 0);
        var legLook = Gear("LegLook", ItemType.Legs, 1);
        var laterVariant = (UnityEngine.Sprite)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Sprite));
        legLook.m_shared.m_icons = new[] { null!, laterVariant };
        Expect((bool)AccessTools.Method(plugin, "HasNativeAppearanceIcon").Invoke(null, new object[] { legLook }) &&
            ReferenceEquals(AccessTools.Method(plugin, "GetAppearanceItemIcon").Invoke(null, new object[] { legLook }), laterVariant),
            "A look with an empty first icon should display its usable variant.");
        var missingLook = Gear("HelmetLook", ItemType.Helmet, 2);
        var unknown = Gear("UnknownLook", ItemType.Shoulder, 3);
        var blade = Gear("Blade", ItemType.OneHandedWeapon, 2);
        blade.m_shared.m_skillType = Skills.SkillType.Swords;
        blade.m_shared.m_animationState = ItemData.AnimationState.OneHanded;
        var bladeLook = Gear("BladeLook", ItemType.OneHandedWeapon, 2);
        bladeLook.m_shared.m_skillType = Skills.SkillType.Swords;
        bladeLook.m_shared.m_animationState = ItemData.AnimationState.OneHanded;
        var spare = Gear("Spare", ItemType.OneHandedWeapon, 3);
        spare.m_shared.m_skillType = Skills.SkillType.Swords;
        spare.m_shared.m_animationState = ItemData.AnimationState.OneHanded;
        var axeLook = Gear("AxeLook", ItemType.OneHandedWeapon, 4);
        axeLook.m_shared.m_skillType = Skills.SkillType.Axes;
        axeLook.m_shared.m_animationState = ItemData.AnimationState.OneHanded;
        var tiers = (Dictionary<string, int>)AccessTools.Field(plugin, "AppearanceTiers").GetValue(null);
        tiers.Clear();
        tiers[legLook.m_shared.m_name] = 10;
        tiers[legs.m_shared.m_name] = 10;
        _known.Clear();
        _looks = new[] { unknown, missingLook, bladeLook, axeLook, capeLook, legLook, blade, legs, cape };
        player.m_customData.Clear();
        foreach (ItemData item in _looks.Where(item => item != unknown)) _known.Add(item.m_shared.m_name);
        player.m_customData["InventorySlots.Appearance.discovered.v1"] = string.Join("\n", _known);
        items.Clear(); items.Add(cape); items.Add(legs);
        void Equip(string member, ItemData? item) => AccessTools.Field(typeof(Humanoid), member).SetValue(player, item);
        Equip("m_shoulderItem", cape);
        Equip("m_legItem", legs);
        Equip("m_helmetItem", null);
        Equip("m_rightItem", null);
        Equip("m_hiddenRightItem", blade);
        items.Add(blade);
        var browse = Get<object>("_browse");
        bool DisplaysEquippedLook(ItemData target, ItemData look) => (bool)AccessTools.DeclaredMethod(browse.GetType(), "DisplaysEquippedLook")
            .Invoke(browse, new object[] { target, look.m_shared.m_name });
        bool CanPreviewOriginal(ItemData? item) => (bool)AccessTools.DeclaredMethod(browse.GetType(), "CanPreviewOriginal")
            .Invoke(browse, new[] { player, item, find.Invoke(null, new object?[] { item }) });
        var filterType = AccessTools.Inner(plugin, "AppearanceBrowseFilter");
        object Filter(string name) => Enum.Parse(filterType, name);
        bool HasGroup(string name) =>
            ((Enum)AccessTools.Property(browse.GetType(), "EquippedGroups").GetValue(browse)).HasFlag((Enum)Filter(name));
        var sortType = AccessTools.DeclaredMethod(browse.GetType(), "Update").GetParameters()[3].ParameterType;
        void UpdateBrowse(string query = "", string sort = "TierThenGroup") => AccessTools.DeclaredMethod(browse.GetType(), "Update")
            .Invoke(browse, new object[] { player, Get<object>("_filter"), query, Enum.Parse(sortType, sort) });
        int Count() => (int)AccessTools.Property(browse.GetType(), "Count").GetValue(browse);
        var startsSection = AccessTools.DeclaredMethod(browse.GetType(), "StartsSortSection");
        bool StartsSection(int index, string mode = "On") => (bool)startsSection.Invoke(browse,
            new object[] { index, Enum.Parse(startsSection.GetParameters()[1].ParameterType, mode) });
        (string Key, ItemData Item, bool Known, bool Favorite, ItemData Target, bool Applied) Row(int i) =>
            ((string, ItemData, bool, bool, ItemData, bool))AccessTools.Property(browse.GetType(), "Item").GetValue(browse, new object[] { i });
        string[] Keys() => Enumerable.Range(0, Count()).Select(i => Row(i).Key).ToArray();
        int Find(ItemData item) => Enumerable.Range(0, Count()).Single(i => ReferenceEquals(Row(i).Item, item) && Row(i).Key == item.m_shared.m_name);
        void MixedPick(ItemData item)
        {
            int index = Find(item);
            Set("_topRow", index / 4);
            _choice = item;
            Call("Pick", index % 4);
            Expect(Get<int>("_topRow") == index / 4, "Picking a look displaced the visible row or narrowed the gallery.");
        }
        _payments = 0; _applied = null;
        bool Selected(ItemData item)
        {
            var selectedTarget = AccessTools.Field(view.GetType(), "Target").GetValue(view);
            var selection = find.Invoke(null, new[] { selectedTarget });
            return selection != null && Equals(AccessTools.Field(selection.GetType(), "Key").GetValue(selection), item.m_shared.m_name);
        }

        try
        {
            UpdateBrowse();
            Expect(!CanPreviewOriginal(null) && !CanPreviewOriginal(legs), "An empty selection or an unchanged item has no original to preview.");
            Expect(Count() == 7 && Row(6).Item == unknown && !Row(6).Known, "All compatible looks include unknown silhouettes after acquired looks.");
            Expect(Enumerable.Range(0, 3).All(i => Row(i).Applied) && Keys().Take(3).OrderBy(key => key)
                .SequenceEqual(new[] { "Blade", "GalleryCape", "GalleryLegs" }), "Each equipped original appears once in the applied group.");
            Expect(DisplaysEquippedLook(cape, cape) && !DisplaysEquippedLook(cape, capeLook),
                "A pending hide badge belongs to the currently worn look, not other compatible cape tiles.");
            Expect(ReferenceEquals(Row(Find(bladeLook)).Target, blade) && !Keys().Contains("AxeLook") && !Keys().Contains("HelmetLook"),
                "The sheathed sword accepts sword looks alone, and unworn armor is absent.");
            UpdateBrowse("UnknownLook");
            Expect(Count() == 0 && HasGroup("Melee"),
                "A name search must not expose an unknown identity or hide populated category buttons.");
            foreach (string query in new[] { "cApElOoK", "망토", "WINTER" })
            {
                UpdateBrowse(query);
                Expect(Count() == 1 && Row(0).Item == capeLook, "Only the acquired appearance should match " + query);
            }
            UpdateBrowse();
            Expect(Find(legLook) < Find(bladeLook), "Tier-first must put a higher-tier leg look above the melee family within acquired looks.");
            var equippedOrder = Keys().Take(3).ToArray();
            Expect(equippedOrder[0] == "Blade", "Applied equipment should always start in group order, even in tier mode.");
            Expect(!StartsSection(1) && !StartsSection(2) && !StartsSection(3) &&
                StartsSection(Find(bladeLook)) && !StartsSection(Find(unknown)),
                "Tier dividers compare ordinary looks within their priority block and skip applied and status transitions.");
            UpdateBrowse("", "GroupThenTier");
            Expect(Keys().Take(3).SequenceEqual(equippedOrder), "Changing sort must not move the currently equipped looks.");
            Expect(Find(bladeLook) < Find(legLook), "Group-first must put melee before armor within the same bucket.");
            Expect(!StartsSection(1) && !StartsSection(2) && !StartsSection(3) &&
                StartsSection(Math.Min(Find(legLook), Find(capeLook))),
                "Group dividers keep applied equipment together and separate groups within the acquired looks.");
            Expect(!StartsSection(1, "Groups") && StartsSection(Math.Min(Find(legLook), Find(capeLook)), "Groups"),
                "The Groups option still separates ordinary look categories and skips applied looks.");
            UpdateBrowse();
            var beforePreview = Keys();
            player.m_customData["InventorySlots.Appearance.slots.v1.cape"] = "DifferentCape\nOtherLook";
            MixedPick(capeLook); MixedPick(legLook);
            UpdateBrowse();
            Expect(beforePreview.SequenceEqual(Keys()) && Staged(cape) && Selected(legLook) && _payments == 0,
                "Unpaid previews of two worn pieces must keep order and target the last piece.");
            Call("PickSpecial", true);
            var hiddenLegs = find.Invoke(null, new object[] { legs });
            Expect(hiddenLegs != null && Equals(AccessTools.Field(hiddenLegs.GetType(), "Key").GetValue(hiddenLegs), "$hidden") && Staged(cape),
                "Hidden must affect just the last selected armor piece.");
            Call("PickSpecial", true);
            Expect(ReferenceEquals(hiddenLegs, find.Invoke(null, new object[] { legs })),
                "Hiding an already hidden preview must keep the existing draft.");
            var pendingCape = find.Invoke(null, new object[] { cape });
            Call("Suspend"); Call("Suspend");
            Expect(!Staged(legs) && !Staged(cape) && _payments == 0, "The closed gallery stops drawing both drafts without applying them.");
            Call("Resume"); Call("Resume");
            Expect(ReferenceEquals(pendingCape, find.Invoke(null, new object[] { cape })) &&
                ReferenceEquals(hiddenLegs, find.Invoke(null, new object[] { legs })) && _payments == 0,
                "Reopening restores the same hidden and donor selections without a purchase.");
            Call("Suspend");
            var replacement = legs.Clone();
            items[items.IndexOf(legs)] = replacement;
            Equip("m_legItem", replacement);
            Call("Resume");
            Expect(Staged(cape) && !Staged(legs) && !Staged(replacement),
                "Replacing equipment with an identical item while closed discards only the draft attached to the old instance.");
            items[items.IndexOf(replacement)] = legs;
            Equip("m_legItem", legs);
            MixedPick(legLook); MixedPick(unknown);
            Expect(Selected(legLook) && Staged(cape) && _payments == 0, "An unknown choice cannot replace a staged look.");
            Equip("m_legItem", null); UpdateBrowse();
            Call("Apply");
            Expect(!Keys().Contains("LegLook") && _payments == 0, "Removing the target drops its candidates and prevents payment.");
            Equip("m_legItem", legs); UpdateBrowse(); MixedPick(legLook);
            Call("Apply");
            Expect(_payments == 1 && _applied == legs && Staged(cape) && !Staged(legs),
                "Confirm applies only the most recently picked equipped piece.");
            _modifier = true; MixedPick(capeLook); MixedPick(legLook); _modifier = false; UpdateBrowse();
            Expect(Enumerable.Range(3, 2).All(i => Row(i).Favorite && !Row(i).Applied),
                "Favorite rows follow applied rows and precede ordinary acquired looks.");
            _modifier = true; MixedPick(cape); _modifier = false; UpdateBrowse();
            Expect(Row(Find(cape)).Favorite && Row(Find(cape)).Applied && Keys().Distinct().Count() == Count(),
                "An applied favorite is single, and retains both indicators.");
            Call("SetFilter", Filter("Favorites")); UpdateBrowse();
            Expect(Count() == 3 && Row(0).Item == cape && Staged(cape), "Favorite filter lost an applied bookmark or preview.");
            Equip("m_legItem", null); UpdateBrowse();
            Expect(Count() == 2 && !Keys().Contains("LegLook"), "Unequipped favorites are temporarily excluded.");
            var otherPlayer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
            var otherFavorites = (HashSet<string>)AccessTools.DeclaredMethod(plugin, "GetAppearanceLookFavorites")
                .Invoke(null, new object[] { otherPlayer });
            otherFavorites.Add("OtherLook");
            bool ClearFavorites() => (bool)AccessTools.DeclaredMethod(plugin, "ClearAppearanceLookFavorites")
                .Invoke(null, new object[] { player });
            _saveAllowed = false;
            Expect(!ClearFavorites(), "A failed save must leave this character's favorites intact.");
            _saveAllowed = true; UpdateBrowse();
            Expect(Count() == 2 && ClearFavorites() && otherFavorites.SetEquals(new[] { "OtherLook" }),
                "A successful clear must update only the active character's favorites.");
            Equip("m_legItem", legs); UpdateBrowse();
            Expect(Count() == 0 && Staged(cape), "Clearing removes even the unseen saved look and does not cancel previews.");
            Call("SetFilter", Filter("Favorites")); UpdateBrowse();
            Expect(Count() == 7, "Clicking the same filter must show all compatible gear.");
            Call("SetFilter", Filter("Melee")); UpdateBrowse();
            Expect(Count() == 2 && Enumerable.Range(0, Count()).All(i => Row(i).Item.m_shared.m_itemType == ItemType.OneHandedWeapon),
                "Melee must show just the equipped sword family.");
            Equip("m_hiddenRightItem", null); UpdateBrowse();
            Expect(Equals(AccessTools.Property(browse.GetType(), "Filter").GetValue(browse), Filter("All")) &&
                !HasGroup("Melee"), "Losing the last melee target must restore All.");
            Set("_filter", Filter("All")); Equip("m_hiddenRightItem", blade); UpdateBrowse();
            var save = AccessTools.DeclaredMethod(plugin, "SaveNativeTransmogRegistration");
            MixedPick(legs);
            Expect(CanCancel(), "An unchanged selection must not conceal another piece's pending change.");
            Expect(!CanPreviewOriginal(legs) && CanPreviewOriginal(cape), "Only the cape has an appearance to restore.");
            Call("Cancel");
            Expect(!Staged(legs) && !Staged(cape) && !CanCancel(), "Cancel must clear all drafts together.");
            MixedPick(legs);
            Expect(!CanCancel(), "An unmodified outfit has no changes to cancel.");
            var unchanged = find.Invoke(null, new object[] { legs });
            Call("PickSpecial", false);
            Expect(unchanged != null && ReferenceEquals(unchanged, find.Invoke(null, new object[] { legs })),
                "Clicking Original on an already-original item must preserve the selection.");
            save.Invoke(null, new object?[] { player, legs, "GalleryLegs", "Blade", null }); UpdateBrowse(); MixedPick(legs);
            Expect(!CanCancel(), "The fallback for an incompatible saved look already shows the original.");
            save.Invoke(null, new object?[] { player, legs, "GalleryLegs", "$hidden", null }); UpdateBrowse("", "GroupThenTier");
            const string legSlot = "InventorySlots.Appearance.slots.v1.legs";
            string savedHiddenLegs = player.m_customData[legSlot];
            int hidden = Array.IndexOf(Keys(), "$hidden");
            Expect(hidden >= 0 && Row(hidden).Applied && Row(hidden).Target == legs && !Row(Find(legs)).Applied,
                "A saved hidden piece can still be picked by its own applied tile.");
            Expect(!StartsSection(1) && !StartsSection(2), "A saved hidden piece stays in the uninterrupted applied block.");
            Set("_topRow", hidden / 4); Call("Pick", hidden % 4);
            Expect(!CanCancel() && CanPreviewOriginal(legs), "An applied hidden look can be restored even without a pending change.");
            MixedPick(capeLook);
            Set("_topRow", hidden / 4); Call("Pick", hidden % 4);
            Call("PickSpecial", false);
            var originalLeg = find.Invoke(null, new object[] { legs });
            Expect(originalLeg != null && Equals(AccessTools.Field(originalLeg.GetType(), "Key").GetValue(originalLeg), "") && Staged(cape),
                "Restoring from the hidden tile must stage only that piece's own original.");
            Expect(CanCancel() && !CanPreviewOriginal(legs), "The original preview over hidden armor can be canceled or applied once.");
            Call("PickSpecial", true);
            var hiddenAgain = find.Invoke(null, new object[] { legs });
            Expect(hiddenAgain != null && Equals(AccessTools.Field(hiddenAgain.GetType(), "Key").GetValue(hiddenAgain), "$hidden"),
                "A visible preview over a saved hidden look can be hidden again.");
            Call("Cancel");
            Expect(!Staged(legs) && !Staged(cape) && !CanCancel() && _payments == 1 &&
                player.m_customData[legSlot] == savedHiddenLegs &&
                ReferenceEquals(AccessTools.Field(view.GetType(), "Target").GetValue(view), legs),
                "Cancel must discard both drafts, preserve the saved hidden look and keep the focused equipment.");
            Call("PickSpecial", true);
            Expect(!Staged(legs), "An applied hidden look needs no new hidden preview.");
            save.Invoke(null, new object?[] { player, legs, "GalleryLegs", "LegLook", null }); UpdateBrowse();
            string savedCustomLegs = player.m_customData[legSlot];
            Expect(CanPreviewOriginal(legs), "A saved custom look with no active preview can be restored.");
            Expect(Row(Find(legLook)).Applied && !Row(Find(legs)).Applied && !Keys().Contains("$hidden"),
                "A changed registration must promote only the actual applied look.");
            Expect(DisplaysEquippedLook(legs, legLook) && !DisplaysEquippedLook(legs, legs),
                "When an equipped piece uses a donor look its applied donor tile owns the slot indicator.");
            MixedPick(legLook);
            Expect(!CanCancel(), "Previewing an already applied custom appearance gives nothing to cancel.");
            MixedPick(capeLook);
            Call("BeginAllOriginal");
            Expect(CanCancel(), "The whole-outfit preview can be canceled independently of the last selected piece.");
            Call("Cancel");
            Expect(!Staged(cape) && !Staged(legs) && !CanCancel() && _payments == 1 &&
                player.m_customData[legSlot] == savedCustomLegs,
                "Canceling All Original must discard earlier previews and preserve paid registrations.");
            MixedPick(capeLook);
            AllOriginalChecks.Run(plugin, player, view, cape, legs, blade);
            cape.m_shared.m_variants = 2;
            cape.m_shared.m_icons = new[] { laterVariant, laterVariant };
            save.Invoke(null, new object?[] { player, cape, "GalleryCape", "GalleryCape", 1 });
            UpdateBrowse();
            Expect(CanPreviewOriginal(cape), "A changed pattern on the same cape can be restored.");
            cape.m_variant = 1;
            Expect(!CanPreviewOriginal(cape), "The saved pattern already matches the equipped cape.");
            cape.m_variant = 0;
            save.Invoke(null, new object?[] { player, cape, "GalleryCape", "", null });
            items.Add(spare); Equip("m_rightItem", spare); UpdateBrowse();
            Expect(Keys().Count(key => key == "BladeLook") == 1, "An ambiguous look should have one gallery tile.");
            MixedPick(capeLook); MixedPick(bladeLook);
            Expect(CanCancel() && Get<ItemData>("_pendingLook") == bladeLook, "The unresolved target picker is cancellable.");
            Call("Cancel");
            Expect(!CanCancel() && !Staged(cape) && Get<ItemData>("_pendingLook") == null &&
                Get<object>("_pendingTargets") == null && _payments == 1,
                "Cancel must dismiss the target chooser and discard other pending looks without payment.");
            MixedPick(bladeLook);
            int payments = _payments;
            Call("Apply");
            Expect(Get<ItemData>("_pendingLook") == bladeLook && !Staged(spare) && !Staged(blade) && _payments == payments,
                "A look with multiple equipped targets must wait for the player to choose one.");
            Equip("m_rightItem", null);
            Call("PickTarget", spare);
            Expect(!Staged(spare) && Get<ItemData>("_pendingLook") == bladeLook, "A removed choice must not select another target.");
            Equip("m_rightItem", spare);
            Call("PickTarget", spare);
            Expect(Staged(spare) && !Staged(blade) && Selected(bladeLook) && _payments == payments,
                "An explicit target pick must preview only that item, without charging.");
            Call("Apply");
            Expect(_payments == payments + 1 && _applied == spare && !Staged(spare),
                "Only Apply may commit the chosen look to the selected item.");

            ItemData Weapon(string key, ItemType type, Skills.SkillType skill, ItemData.AnimationState pose, int x)
            {
                var item = Gear(key, type, x);
                item.m_shared.m_skillType = skill;
                item.m_shared.m_animationState = pose;
                return item;
            }
            var disabledSword = Weapon("SwordCheat", ItemType.OneHandedWeapon, Skills.SkillType.Swords, ItemData.AnimationState.OneHanded, 2);
            items.Clear(); items.Add(disabledSword); items.Add(spare);
            Equip("m_hiddenRightItem", disabledSword);
            _looks = new[] { spare, bladeLook };
            UpdateBrowse();
            var restoreTargets = (IReadOnlyList<ItemData>)AccessTools.Method(browse.GetType(), "TargetsAt")
                .Invoke(browse, new object[] { Find(disabledSword) });
            Expect(restoreTargets.SequenceEqual(new[] { disabledSword }), "A disabled worn original cannot donate its appearance to the other sword.");
            MixedPick(disabledSword);
            Expect(ReferenceEquals(AccessTools.Field(view.GetType(), "Target").GetValue(view), disabledSword) &&
                Get<object>("_pendingLook") == null, "A disabled sword can still select its own original appearance.");
            var openLook = Weapon("OpenGallerySword", ItemType.OneHandedWeapon, Skills.SkillType.Swords, ItemData.AnimationState.OneHanded, 4);
            var overrideField = AccessTools.Field(plugin, "_transmogOverrides");
            var previousRules = overrideField.GetValue(null);
            var pickupNames = (Dictionary<string, string?>)AccessTools.Field(plugin, "AppearancePickupNames").GetValue(null);
            pickupNames.Add("OpenGallerySword", null);
            try
            {
                var pricingType = plugin.Assembly.GetType("InventorySlots.NativeTransmogPricing", throwOnError: true);
                overrideField.SetValue(null, AccessTools.Method(pricingType, "ParseOverrides").Invoke(null,
                    new object[] { "OpenGallerySword: true, false, auto" }));
                _looks = new[] { spare, openLook }; UpdateBrowse("OpenGallerySword");
                Expect(Count() == 1 && Row(0).Known, "A discovery-free appearance can be found by name before pickup.");
                MixedPick(openLook); Call("PickTarget", disabledSword);
                Expect(Selected(openLook) && ReferenceEquals(AccessTools.Field(view.GetType(), "Target").GetValue(view), disabledSword),
                    "A disabled donor can wear a discovery-free appearance without recording a pickup.");
                Call("ClearSelection");
            }
            finally { overrideField.SetValue(null, previousRules); pickupNames.Remove("OpenGallerySword"); }
            var bow = Weapon("Bow", ItemType.Bow, Skills.SkillType.Bows, ItemData.AnimationState.Bow, 4);
            var crossbow = Weapon("Crossbow", ItemType.Bow, Skills.SkillType.Crossbows, ItemData.AnimationState.Crossbow, 5);
            var staff = Weapon("Staff", ItemType.TwoHandedWeaponLeft, Skills.SkillType.BloodMagic, ItemData.AnimationState.MagicItem, 6);
            var utility = Gear("ModelLessUtility", ItemType.Utility, 7);
            _looks = new[] { bow, crossbow, staff };
            items.Clear();
            items.AddRange(new[] { bow, crossbow, staff, utility });
            foreach (string member in new[] { "m_legItem", "m_shoulderItem", "m_rightItem", "m_hiddenRightItem" })
                Equip(member, null);
            Equip("m_leftItem", bow);
            Equip("m_utilityItem", utility);
            Set("_filter", Filter("Ranged"));
            UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "Bow" }) && HasGroup("Ranged") && HasGroup("Gear") && !HasGroup("Magic"),
                "A held bow must show its ranged group without crossbow or unheld staff looks.");
            Equip("m_leftItem", null); Equip("m_hiddenLeftItem", crossbow);
            UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "Crossbow" }), "A sheathed crossbow must replace the bow family.");
            Equip("m_hiddenLeftItem", staff); UpdateBrowse();
            Expect(!HasGroup("Ranged") && HasGroup("Magic") && Equals(AccessTools.Property(browse.GetType(), "Filter").GetValue(browse), Filter("All")),
                "Sheathing a left-hand staff must expose Magic and release the former ranged filter.");
            Set("_filter", Filter("Magic")); UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "Staff" }), "The magic filter contains the matching drawn or sheathed staff alone.");
            staff.m_shared.m_attachOverride = ItemType.Tool;
            var wizardFocus = Weapon("StaffGolem_TW", ItemType.TwoHandedWeaponLeft, Skills.SkillType.BloodMagic, ItemData.AnimationState.MagicItem, 0);
            wizardFocus.m_shared.m_attachOverride = ItemType.Shoulder;
            var barrier = Weapon("StaffShield", ItemType.TwoHandedWeapon, Skills.SkillType.BloodMagic, ItemData.AnimationState.Staves, 0);
            _looks = new[] { staff, wizardFocus, barrier };
            UpdateBrowse();
            Expect(Count() == 2 && Row(Find(wizardFocus)).Target == staff && !Keys().Contains("StaffShield"),
                "A left-hand vanilla blood focus must expose Wizardry's left-hand looks across back mounts.");
            Set("_filter", Filter("Gear")); UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "ModelLessUtility" }) && Row(0).Applied && Row(0).Target == utility,
                "A worn utility with no gallery model must have a selectable original tile.");
            MixedPick(utility);
            Call("PickSpecial", true);
            Expect(Staged(utility), "The base utility's own tile must support hide and restore.");
            Equip("m_utilityItem", null); UpdateBrowse();
            Expect(!HasGroup("Gear") && !Keys().Contains("ModelLessUtility"), "Removing the utility must release its original-only tile.");

            ItemData Spear(string name, bool warpike, int x)
            {
                var item = Weapon(name, ItemType.OneHandedWeapon, Skills.SkillType.Spears, ItemData.AnimationState.OneHanded, x);
                item.m_shared.m_attachOverride = ItemType.TwoHandedWeapon;
                item.m_shared.m_attack = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
                item.m_shared.m_attack.m_attackAnimation = warpike ? "WarpikeMain" : "spear_poke";
                return item;
            }
            var spear = Spear("SpearBronze", false, 0);
            var warpike = Spear("WarpikeBone_TW", true, 1);
            var pikeLook = Spear("WarpikeChitin_TW", true, 2);
            _looks = new[] { spear, warpike, pikeLook };
            items.Clear();
            items.AddRange(new[] { spear, warpike });
            Equip("m_hiddenLeftItem", null);
            Equip("m_rightItem", spear);
            Set("_filter", Filter("Melee")); UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "SpearBronze" }), "An ordinary spear must only show ordinary spear looks.");
            Equip("m_hiddenRightItem", warpike); UpdateBrowse();
            Expect(Count() == 3 && Row(Find(pikeLook)).Target == warpike && Row(Find(spear)).Target == spear,
                "An equipped warpike and ordinary spear must resolve to independent gallery targets.");
            Equip("m_rightItem", null);
            Equip("m_hiddenRightItem", null);
            Set("_filter", Filter("All"));

            var ranks = (Dictionary<string, (string Section, int Rank, int DividerRank)>)AccessTools.Field(browse.GetType(), "_groupRanks").GetValue(browse);
            foreach (var family in new[] { new[] { "1haxe", "battleaxe", "dualaxe" }, new[] { "1hclub", "sledge", "dualclub" },
                          new[] { "1hsword", "greatsword", "dualsword" }, new[] { "buckler", "standardshield", "towershield" } })
                Expect(family.All(id => ranks[id].Section == "melee" && ranks[id].DividerRank == ranks[family[0]].DividerRank) &&
                    ranks[family[0]].Rank < ranks[family[1]].Rank && ranks[family[1]].Rank < ranks[family[2]].Rank,
                    "Default gallery order must distinguish " + string.Join(", ", family));

            ItemData Shield(string key, float parry)
            {
                var shield = Weapon(key, ItemType.Shield, Skills.SkillType.Blocking, ItemData.AnimationState.Shield, 0);
                shield.m_shared.m_timedBlockBonus = parry;
                return shield;
            }
            var round = Shield("Round", 2f);
            var buckler = Shield("Buckler", 2.5f);
            var tower = Shield("Tower", 1f);
            var equippedShield = Shield("EquippedShield", 1.5f);
            items.Clear(); items.Add(equippedShield);
            Equip("m_leftItem", equippedShield);
            _looks = new[] { round, buckler, tower, equippedShield };
            UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "EquippedShield", "Round" }), "Only standard shield looks fit at 1.5x.");
            equippedShield.m_shared.m_timedBlockBonus = 2.5f;
            UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "EquippedShield", "Buckler" }), "A new buckler family must refresh the equipped target.");
            equippedShield.m_shared.m_timedBlockBonus = 1f;
            UpdateBrowse();
            Expect(Keys().SequenceEqual(new[] { "EquippedShield", "Tower" }), "At 1x the gallery must show tower-shield looks.");
            Equip("m_leftItem", null);

            var greatsword = Weapon("GreatswordTarget", ItemType.TwoHandedWeapon, Skills.SkillType.Swords, ItemData.AnimationState.Greatsword, 0);
            var sledge = Weapon("SledgeTarget", ItemType.TwoHandedWeapon, Skills.SkillType.Clubs, ItemData.AnimationState.TwoHandedClub, 1);
            var greatswordLook = Weapon("GreatswordLook", ItemType.TwoHandedWeapon, Skills.SkillType.Swords, ItemData.AnimationState.Greatsword, 0);
            var sledgeLook = Weapon("SledgeLook", ItemType.TwoHandedWeapon, Skills.SkillType.Clubs, ItemData.AnimationState.TwoHandedClub, 1);
            var classifyRank = AccessTools.DeclaredMethod(plugin, "GetItemPredefinedGroupRank");
            var matches = AccessTools.DeclaredMethod(plugin, "ItemMatchesPredefinedGroup");
            var displayGroup = AccessTools.DeclaredMethod(plugin, "GetDisplayItemGroupId");
            var yamlRule = AccessTools.DeclaredMethod(plugin, "ItemMatchesYamlReferenceToken");
            bool MatchesRule(ItemData item, string rule) => (bool)yamlRule.Invoke(null, new object[] { item, rule });
            foreach (var (key, skill, type, attach, attack, subgroup) in new[] {
                ("SwordGold", Skills.SkillType.Swords, ItemType.OneHandedWeapon, ItemType.None, "swing_longsword", "sword"),
                ("THSwordGold", Skills.SkillType.Swords, ItemType.TwoHandedWeapon, ItemType.None, "greatsword", "sword"),
                ("AtgeirGold", Skills.SkillType.Polearms, ItemType.TwoHandedWeapon, ItemType.Attach_Atgeir, "atgeir_attack", "polearm"),
                ("BowGold", Skills.SkillType.Bows, ItemType.Bow, ItemType.None, "bow_fire", "bow"),
                ("CrossbowGold", Skills.SkillType.Crossbows, ItemType.Bow, ItemType.Shield, "crossbow_fire", "crossbow"),
                ("AxeGold", Skills.SkillType.Axes, ItemType.OneHandedWeapon, ItemType.None, "swing_axe", "axe"),
                ("BattleaxeGold", Skills.SkillType.Axes, ItemType.TwoHandedWeapon, ItemType.None, "battleaxe_attack", "axe"),
                ("MaceGold", Skills.SkillType.Clubs, ItemType.OneHandedWeapon, ItemType.None, "swing_longsword", "club"),
                ("SledgeGold", Skills.SkillType.Clubs, ItemType.TwoHandedWeapon, ItemType.None, "swing_sledge", "club"),
                ("SpearGold", Skills.SkillType.Spears, ItemType.OneHandedWeapon, ItemType.TwoHandedWeapon, "spear_poke", "spear"),
                ("KnifeGold", Skills.SkillType.Knives, ItemType.OneHandedWeapon, ItemType.Tool, "knife_stab", "knife"),
                ("FistGold", Skills.SkillType.Unarmed, ItemType.TwoHandedWeapon, ItemType.Material, "unarmed_attack", "fists")
            })
            {
                string section = type == ItemType.Bow ? "Ranged" : "Melee";
                foreach (bool unfinished in new[] { true, false })
                {
                    var item = Gear(unfinished ? key + "Uncooked" : key, unfinished ? ItemType.Material : type, 0);
                    item.m_shared.m_skillType = skill;
                    item.m_shared.m_attachOverride = attach;
                    item.m_shared.m_attack = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
                    item.m_shared.m_attack.m_attackAnimation = attack;
                    item.m_shared.m_damages.m_pierce = 10f;
                    string expected = unfinished ? "misc" : section.ToLowerInvariant();
                    Expect((string)displayGroup.Invoke(null, new object?[] { item, null }) == expected &&
                        MatchesRule(item, subgroup) == !unfinished && MatchesRule(item, section) == !unfinished &&
                        MatchesRule(item, "material") == unfinished,
                        $"Unexpected crafting/browser section or YAML weapon/material rule for {item.m_shared.m_name}");
                }
            }
            var groupOrders = new Dictionary<string, List<string>> {
                ["melee"] = new() { "sword", "axe", "club", "knife", "spear", "polearm", "fists", "shield", "pickaxe", "tool", "tankards" }
            };
            var pairAxe = Weapon("PairAxe", ItemType.TwoHandedWeapon, Skills.SkillType.Axes, ItemData.AnimationState.DualAxes, 1);
            var battleaxe = Weapon("Battleaxe", ItemType.TwoHandedWeapon, Skills.SkillType.Axes, ItemData.AnimationState.TwoHandedClub, 2);
            var club = Weapon("Club", ItemType.OneHandedWeapon, Skills.SkillType.Clubs, ItemData.AnimationState.OneHanded, 0);
            var knife = Weapon("Knife", ItemType.OneHandedWeapon, Skills.SkillType.Knives, ItemData.AnimationState.OneHanded, 0);
            var dualSword = Weapon("PairSword", ItemType.TwoHandedWeapon, Skills.SkillType.Swords, ItemData.AnimationState.DualAxes, 0);
            var dualClub = Weapon("PairClub", ItemType.TwoHandedWeapon, Skills.SkillType.Clubs, ItemData.AnimationState.DualAxes, 0);
            var dualKnife = Weapon("PairKnife", ItemType.TwoHandedWeapon, Skills.SkillType.Knives, ItemData.AnimationState.Knives, 0);
            try
            {
                var pricing = plugin.Assembly.GetType("InventorySlots.NativeTransmogPricing", true)!;
                overrideField.SetValue(null, AccessTools.Method(pricing, "ParseOverrides").Invoke(null,
                    new object[] { "SledgeTarget: false, true, greatsword" }));
                var cases = new[] { (sledge, "sledge", "club"), (greatsword, "greatsword", "sword"),
                    (pairAxe, "dualaxe", "axe"), (battleaxe, "battleaxe", "axe"), (axeLook, "1haxe", "axe"),
                    (blade, "1hsword", "sword"), (dualSword, "dualsword", "sword"), (club, "1hclub", "club"),
                    (dualClub, "dualclub", "club"), (knife, "1hknife", "knife"), (dualKnife, "dualknife", "knife"),
                    (spear, "standardspear", "spear"), (warpike, "warpike", "spear"),
                    (buckler, "buckler", "shield"), (round, "standardshield", "shield"), (tower, "towershield", "shield") };
                var sortKey = AccessTools.DeclaredMethod(plugin, "CreateSortKey");
                foreach (var (item, family, parent) in cases)
                {
                    item.m_shared.m_attack = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
                    item.m_shared.m_attack.m_attackAnimation = family == "warpike" ? "WarpikeMain" : "swing";
                    item.m_shared.m_damages.m_blunt = 10f;
                    var key = sortKey.Invoke(null, new object[] { item, 1, "melee", family, groupOrders, true });
                    Expect((bool)matches.Invoke(null, new object[] { item, parent }) &&
                        (int)classifyRank.Invoke(null, new object[] { item, "melee", 0, groupOrders, true }) == ranks[family].Rank &&
                        (int)AccessTools.Property(key.GetType(), "DividerGroupRank").GetValue(key) == ranks[parent].DividerRank &&
                        cases.All(other => (bool)matches.Invoke(null, new object[] { item, other.Item2 }) == (other.Item2 == family)),
                        $"The exact {family} rule, broad {parent} rule and crafting rank must agree even with donor overrides.");
                }
                round.m_shared.m_timedBlockBonus = 2.5f;
                Expect(!(bool)matches.Invoke(null, new object[] { round, "standardshield" }) &&
                    (bool)matches.Invoke(null, new object[] { round, "buckler" }), "Shield rules follow a change of parry multiplier.");
                round.m_shared.m_timedBlockBonus = 2f;
            }
            finally { overrideField.SetValue(null, previousRules); }
            _looks = new[] { sledgeLook, greatswordLook, sledge, greatsword };
            items.Clear(); items.AddRange(new[] { greatsword, sledge });
            Equip("m_rightItem", greatsword);
            Equip("m_hiddenRightItem", sledge);
            player.m_customData["InventorySlots.Appearance.discovered.v1"] = "GreatswordLook\nSledgeLook";
            var crossFamily = new Harmony("appearance.smoke.cross-family-gallery");
            try
            {
                crossFamily.Patch(AccessTools.PropertyGetter(plugin, "AllowCrossFamilyWeaponLooks"),
                    prefix: new HarmonyMethod(typeof(GallerySelectionChecks), nameof(Enabled)));
                save.Invoke(null, new object?[] { player, greatsword, "GreatswordTarget", "SledgeLook", null });
                save.Invoke(null, new object?[] { player, sledge, "SledgeTarget", "GreatswordLook", null });
                UpdateBrowse("", "TierThenGroup");
                Expect(Row(0).Applied && Row(1).Applied && Keys().Take(2).SequenceEqual(new[] { "SledgeLook", "GreatswordLook" }),
                    "Cross-family applied tiles follow their equipped families.");
                var orders = (Dictionary<string, List<string>>)AccessTools.Property(plugin, "PredefinedGroupOrders").GetValue(null);
                var rankCache = AccessTools.Field(plugin, "_equipmentFamilySortRanks");
                bool hadOrder = orders.TryGetValue("melee", out var initialOrder);
                try
                {
                    orders["melee"] = new List<string> { "club", "sword" };
                    rankCache.SetValue(null, null);
                    UpdateBrowse("", "TierThenGroup");
                    Expect(Keys().Take(2).SequenceEqual(new[] { "GreatswordLook", "SledgeLook" }),
                        "Changing the family order must reorder visible applied tiles with the same catalog and equipped items.");
                }
                finally
                {
                    if (hadOrder) orders["melee"] = initialOrder!;
                    else orders.Remove("melee");
                    rankCache.SetValue(null, null);
                }
            }
            finally { crossFamily.UnpatchSelf(); }
            Equip("m_rightItem", null);
            Equip("m_hiddenRightItem", null);

            var slots = new[] { ItemType.Helmet, ItemType.Chest, ItemType.Legs, ItemType.Shoulder };
            var fields = new[] { "m_helmetItem", "m_chestItem", "m_legItem", "m_shoulderItem" };
            var setPieces = new[] { "Visor", "Coat", "Boots", "Mantle" };
            var inferredPieces = new[] { "HelmetBirch", "ArmorBirchChest", "ArmorBirchLegs", "CapeBirch" };
            var wornPieces = slots.Select(slot => "Worn" + slot).ToArray();
            var armor = new List<ItemData>();
            items.Clear();
            for (int i = 0; i < slots.Length; i++)
            {
                var worn = Gear(wornPieces[i], slots[i], i);
                worn.m_shared.m_setName = "Worn" + (slots.Length - i); // Opposite of slot order.
                items.Add(worn);
                Equip(fields[i], worn);
                var named = Gear(setPieces[i], slots[i], i);
                named.m_shared.m_setName = "Amber";
                armor.AddRange(new[] { worn, Gear(inferredPieces[i], slots[i], i), named });
            }
            var highTier = Gear("HighTierHelmet", ItemType.Helmet, 0);
            highTier.m_shared.m_setName = "Amber";
            armor.Add(highTier);
            armor.Add(Gear("Helmet", ItemType.Helmet, 0)); // Stripping the slot name leaves no set key.
            _looks = armor;
            tiers.Clear();
            foreach (var item in armor) tiers[item.m_shared.m_name] = ReferenceEquals(item, highTier) ? 2 : 1;
            player.m_customData["InventorySlots.Appearance.discovered.v1"] = string.Join("\n", armor.Select(item => item.m_shared.m_name));
            UpdateBrowse();
            Expect(Keys().SequenceEqual(wornPieces.Concat(new[] { "HighTierHelmet" }).Concat(setPieces).Concat(inferredPieces).Concat(new[] { "Helmet" })),
                "Tier mode must keep applied slot order, rank a higher tier first, then cluster declared and inferred sets in helmet/chest/legs/cape order.");
            UpdateBrowse("", "GroupThenTier");
            Expect(Keys().SequenceEqual(wornPieces.Concat(new[] { "HighTierHelmet", "Helmet", "HelmetBirch", "Visor",
                    "ArmorBirchChest", "Coat", "ArmorBirchLegs", "Boots", "CapeBirch", "Mantle" })),
                "Group mode must keep equipped slot order and use tier and localized name within each other slot.");
            var favorites = (HashSet<string>)AccessTools.DeclaredMethod(plugin, "GetAppearanceLookFavorites").Invoke(null, new object[] { player });
            favorites.Add("Boots");
            player.m_customData["InventorySlots.Appearance.discovered.v1"] =
                string.Join("\n", armor.Select(item => item.m_shared.m_name).Where(key => key != "CapeBirch"));
            UpdateBrowse();
            Expect(Keys().SequenceEqual(wornPieces.Concat(new[] { "Boots", "HighTierHelmet", "Visor", "Coat", "Mantle",
                    "HelmetBirch", "ArmorBirchChest", "ArmorBirchLegs", "Helmet", "CapeBirch" })) && Row(slots.Length).Favorite && !Row(Count() - 1).Known,
                "Tier clustering must respect the favorite, acquired and undiscovered sections.");
        }
        finally
        {
            _modifier = false;
            _saveAllowed = true;
            _legPrefab = null;
            Equip("m_utilityItem", null);
            Equip("m_hiddenLeftItem", null);
            foreach (string field in new[] { "m_helmetItem", "m_chestItem", "m_legItem", "m_shoulderItem" }) Equip(field, null);
            AccessTools.DeclaredMethod(plugin, "ClearPathOfValheimanLookPreview").Invoke(null, null);
            items.Clear();
        }
        System.Console.WriteLine("PASS: equipped gallery, whole-outfit preview cancellation, hidden restoration, search privacy, armor set ordering, applied/favorite buckets, favorite clearing and last-piece payment.");
    }
}
