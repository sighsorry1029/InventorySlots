using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;

internal static class PoVCharacterChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NativeDestroy(IntPtr target, float delay);
    private static int engineDestroyCalls;
    private static readonly NativeDestroy DestroyStub = (_, __) => engineDestroyCalls++;
    [DllImport("mono-2.0-bdwgc.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mono_add_internal_call(string name, IntPtr method);
    private static bool Ready(Player player, ref bool __result) { __result = ReferenceEquals(player, Player.m_localPlayer); return false; }
    private static bool SkipHud() => false;
    private static bool EchoKey(string __0, ref string __result) { __result = __0; return false; }
    private static bool BaseReturns(out int __1, out int __2) { __1 = 12; __2 = 2; return false; }
    private static bool Share(string __0, ref float __result)
    { if (__0 != "disenchant.corrupted-share") return true; __result = 0.25f; return false; }

    internal static void Run(Type plugin, Assembly pov, Action<bool, string> check)
    {
        // Mono resolves this engine-only call while JITting native Dispose,
        // even though the fixture has no Unity root and must not destroy one.
        mono_add_internal_call("UnityEngine.Object::Destroy_Injected", Marshal.GetFunctionPointerForDelegate(DestroyStub));
        var boundary = new Harmony("smoke.pov.character.engine-boundaries");
        Player oldPlayer = Player.m_localPlayer;
        try
        {
            // PoV may still supply Skills/Stats. Its Looks API no longer owns the
            // gallery, billing or committed appearance data.
            check(plugin.Assembly.GetType("InventorySlots.PathOfValheimanLooksBridge") == null,
                "Standalone Appearance does not bind PoV appearance or rune purchases");
            Type viewType = plugin.GetNestedType("PovCharacterView", BindingFlags.NonPublic)!;
            object view = Activator.CreateInstance(viewType, true)!;
            boundary.Patch(plugin.GetMethod("CanShowPathOfValheimanCharacter", Static), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(Ready)));
            boundary.Patch(plugin.GetProperty("NativeTransmogEnabled", Static)!.GetGetMethod(true), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(Enable)));
            Player player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
            player.m_customData = new Dictionary<string, string>();
            Player.m_localPlayer = player;
            var inventory = new Inventory("Character smoke", null, 8, 4);
            AccessTools.Field(typeof(Humanoid), "m_inventory").SetValue(player, inventory);
            var item = new ItemData { m_shared = new ItemData.SharedData(), m_gridPos = new Vector2i(2, 2) };
            item.m_shared.m_itemType = ItemData.ItemType.Helmet;
            item.m_shared.m_maxStackSize = 1;
            inventory.GetAllItems().Add(item);
            item.m_customData["valheiman.equipment.v1.look"] = "hidden";
            viewType.GetField("Player", Instance)!.SetValue(view, player);
            viewType.GetField("Target", Instance)!.SetValue(view, item);
            viewType.GetField("TargetCell", Instance)!.SetValue(view, item.m_gridPos);
            bool Valid() => (bool)plugin.GetMethod("ValidatePathOfValheimanLookTarget", Static)!.Invoke(null, new[] { view })!;
            // The fixture exercises eligibility while skipping installation of the renderer in this Unity-free process.
            AccessTools.Field(plugin, "_nativeAppearanceHarmony").SetValue(null, boundary);
            AccessTools.Field(plugin, "_nativeHandAppearanceHarmony").SetValue(null, boundary);
            AccessTools.Field(plugin, "_nativeAccessoryAppearanceHarmony").SetValue(null, boundary);
            check(!Valid(), "A backpack item cannot become an Appearance target");
            void Equip(string member) => AccessTools.Field(typeof(Humanoid), member).SetValue(player, item);
            Equip("m_helmetItem");
            check(Valid(), "A worn helmet is available independently of PoV equipment metadata");
            foreach (var slot in new[] { ItemData.ItemType.Chest, ItemData.ItemType.Legs, ItemData.ItemType.Shoulder })
            {
                item.m_shared.m_itemType = slot;
                Equip(slot == ItemData.ItemType.Shoulder ? "m_shoulderItem" : slot == ItemData.ItemType.Chest ? "m_chestItem" : "m_legItem");
                check(Valid(), "Standalone selection accepts worn " + slot);
            }
            item.m_shared.m_itemType = ItemData.ItemType.Shield;
            item.m_shared.m_skillType = Skills.SkillType.Blocking;
            item.m_shared.m_animationState = ItemData.AnimationState.Shield;
            Equip("m_leftItem");
            check(Valid(), "A held shield can be selected independently of PoV storage");
            item.m_shared.m_itemType = ItemData.ItemType.OneHandedWeapon;
            item.m_shared.m_skillType = Skills.SkillType.Swords;
            item.m_shared.m_animationState = ItemData.AnimationState.OneHanded;
            Equip("m_hiddenRightItem");
            check(Valid(), "A sheathed one-handed sword can be selected for Appearance");
            item.m_shared.m_itemType = ItemData.ItemType.Bow;
            item.m_shared.m_skillType = Skills.SkillType.Crossbows;
            item.m_shared.m_animationState = ItemData.AnimationState.Crossbow;
            check(Valid(), "A held crossbow uses the left-hand Appearance channel");
            item.m_shared.m_itemType = ItemData.ItemType.TwoHandedWeaponLeft;
            item.m_shared.m_skillType = Skills.SkillType.BloodMagic;
            item.m_shared.m_animationState = ItemData.AnimationState.MagicItem;
            AccessTools.Field(typeof(Humanoid), "m_leftItem").SetValue(player, null);
            check(!Valid(), "A left-hand staff cannot use the occupied right-back channel");
            Equip("m_hiddenLeftItem");
            check(Valid(), "A sheathed left-hand blood-magic staff can be selected");
            item.m_shared.m_itemType = ItemData.ItemType.Utility;
            check(!Valid(), "A utility carried outside its equipped visual channel cannot be selected");
            Equip("m_utilityItem");
            check(Valid(), "A utility in the vanilla equipment channel can be selected");
            item.m_shared.m_itemType = ItemData.ItemType.Trinket;
            check(!Valid(), "An unmatched trinket cannot use the utility channel");
            Equip("m_trinketItem");
            check(Valid(), "A trinket in the vanilla equipment channel can be selected");
            item.m_shared.m_itemType = ItemData.ItemType.Helmet;
            item.m_shared.m_maxStackSize = 2;
            check(!Valid(), "Stackable mod equipment stays outside the supported armor gallery");
            item.m_shared.m_maxStackSize = 1;
            check(item.m_customData["valheiman.equipment.v1.look"] == "hidden", "Looking at legacy armor does not rewrite PoV metadata");
            inventory.GetAllItems().Remove(item);
            check(!Valid(), "Removed target invalidates the selection");
            inventory.GetAllItems().Add(item.Clone());
            check(!Valid(), "Replacement in the same cell cannot receive an operation for the old reference");
            inventory.GetAllItems().Clear(); inventory.GetAllItems().Add(item);
            item.m_gridPos = new Vector2i(3, 2);
            check(!Valid(), "Moved target invalidates the original selection");
            item.m_gridPos = new Vector2i(2, 2);
            Player.m_localPlayer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
            check(!Valid(), "Character switch invalidates the old selection");
            Player.m_localPlayer = player;
            CheckChangedRegistration(plugin, view, item, player, boundary, check);
            Type factoryType = plugin.Assembly.GetType("InventorySlots.PathOfValheimanCharacterPanelFactory", true)!;
            foreach (bool skills in new[] { true, false })
            {
                object factory = factoryType.GetConstructor(Instance, null, new[] { typeof(Assembly), typeof(bool) }, null)!.Invoke(new object[] { pov, skills });
                check(factory != null, "Original " + (skills ? "Skills" : "Stats") + " constructor/lifecycle contracts bind without publicizing PoV");
                Type nativeType = pov.GetType(skills ? "PassiveTree.Gems.GemBoardPanel" : "PassiveTree.UI.CharacterSheet", true)!;
                object native = FormatterServices.GetUninitializedObject(nativeType);
                foreach (string fieldName in new[] { "_show", "_fit", "_tick", "_dispose" })
                {
                    var method = (MethodInfo)factoryType.GetField(fieldName, Instance)!.GetValue(factory)!;
                    Type delegateType = fieldName == "_show" ? typeof(Action<bool>) : fieldName == "_tick" ? typeof(Action<Player>) :
                        fieldName == "_fit" ? typeof(Action<UnityEngine.Vector2, UnityEngine.Vector2>) : typeof(Action);
                    check(Delegate.CreateDelegate(delegateType, native, method) != null, "Original Mono binds internal view " + fieldName + " as a closed delegate");
                }
                if (skills)
                {
                    FieldInfo current = nativeType.GetField("Current", Static)!;
                    object? saved = current.GetValue(null);
                    try
                    {
                        current.SetValue(null, native);
                        nativeType.GetMethod("Dispose")!.Invoke(native, null);
                        check(current.GetValue(null) == null, "GemBoard Dispose releases its own singleton without moving gems");
                        object other = FormatterServices.GetUninitializedObject(nativeType);
                        current.SetValue(null, other);
                        nativeType.GetMethod("Dispose")!.Invoke(native, null);
                        check(ReferenceEquals(current.GetValue(null), other), "GemBoard Dispose cannot clear a different view owner");
                    }
                    finally { current.SetValue(null, saved); }
                }
            }
            check(engineDestroyCalls == 0, "Null-root native lifecycle checks never invoke Unity destruction");

            plugin.GetMethod("BindPathOfValheimanCrafting", Static)!.Invoke(null, new object[] { pov });
            var returns = (Delegate?)plugin.GetField("_povTypedDisenchantReturns", Static)!.GetValue(null);
            if (returns != null)
            {
                Type native = pov.GetType("PassiveTree.Loot.Disenchant", true)!;
                boundary.Patch(native.GetMethod("Returns", new[] { typeof(ItemData), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }),
                    prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(BaseReturns)));
                boundary.Patch(pov.GetType("PassiveTree.Tunables", true)!.GetMethod("Of", Static, null, new[] { typeof(string) }, null),
                    prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(Share)));
                object?[] args = { item, null, 0, 0 };
                returns.DynamicInvoke(args);
                check((string)args[1]! == "PT_AzuriteDust" && (int)args[2]! == 12 && (int)args[3]! == 2, "Bound typed preview uses original ordinary dust wrapper");
                item.m_customData["pt.corrupt"] = "1";
                returns.DynamicInvoke(args);
                check((string)args[1]! == "PT_CorruptedAzuriteDust" && (int)args[2]! == 3 && (int)args[3]! == 2, "Bound typed preview preserves original corrupted dust and scaled count");
            }
        }
        finally
        {
            AccessTools.Field(plugin, "_nativeAppearanceHarmony").SetValue(null, null);
            AccessTools.Field(plugin, "_nativeHandAppearanceHarmony").SetValue(null, null);
            AccessTools.Field(plugin, "_nativeAccessoryAppearanceHarmony").SetValue(null, null);
            boundary.UnpatchSelf();
            Player.m_localPlayer = oldPlayer;
        }
    }

    private static bool Enable(ref bool __result) { __result = true; return false; }

    private static void CheckChangedRegistration(Type plugin, object view, ItemData target, Player player, Harmony boundary, Action<bool, string> check)
    {
        Type galleryType = plugin.GetNestedType("AppearanceGallery", BindingFlags.NonPublic)!;
        object gallery = FormatterServices.GetUninitializedObject(galleryType);
        galleryType.GetField("_view", Instance)!.SetValue(gallery, view);
        var find = AccessTools.DeclaredMethod(plugin, "FindNativeAppearancePreview");
        var draft = Activator.CreateInstance(find.ReturnType, true)!;
        var drafts = (System.Collections.IList)AccessTools.Field(plugin, "_nativeAppearancePreviews").GetValue(null)!;
        AccessTools.Field(draft.GetType(), "Target").SetValue(draft, target);
        AccessTools.Field(draft.GetType(), "Key").SetValue(draft, "TestLook");
        AccessTools.Field(draft.GetType(), "Registration").SetValue(draft, "");
        drafts.Add(draft);
        plugin.GetMethod("SaveNativeTransmogRegistration", Static)!.Invoke(null, new object[]
            { player, target, "OtherHelmet", "$hidden", null });
        // No rendered UI or HUD in the fixture. Exercise the production click,
        // slot snapshot and cancellation while keeping screen-only boundaries out.
        boundary.Patch(galleryType.GetMethod("CanInteract", Instance), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(Enable)));
        boundary.Patch(galleryType.GetMethod("Refresh", Instance), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(SkipHud)));
        boundary.Patch(plugin.GetMethod("AppearanceText", Static), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(EchoKey)));
        boundary.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Message)), prefix: new HarmonyMethod(typeof(PoVCharacterChecks), nameof(SkipHud)));
        galleryType.GetMethod("Apply", Instance)!.Invoke(gallery, null);
        check(find.Invoke(null, new object[] { target }) == null,
            "An actual gallery click cancels a preview with a stale registration");
        object[] registration = { player, target, "", "" };
        bool registered = (bool)plugin.GetMethod("TryGetNativeTransmogRegistration", Static)!.Invoke(null, registration)!;
        check(registered && (string)registration[2] == "OtherHelmet" && (string)registration[3] == "$hidden",
            "A stale click preserves a replacement registration for a different helmet");
        check(plugin.GetMethod("TrySelectPathOfValheimanAppearanceItem", Static) == null,
            "Character Appearance does not intercept inventory item selection");
    }
}
