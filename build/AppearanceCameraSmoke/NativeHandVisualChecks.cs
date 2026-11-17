using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using Animation = ItemDrop.ItemData.AnimationState;
using Skill = Skills.SkillType;

internal static class NativeHandVisualChecks
{
    internal static readonly Dictionary<string, ItemData> Looks = new(StringComparer.Ordinal);
    private static int[] _draw = Array.Empty<int>();
    private static bool _crossFamily;
    private static bool ReadWeaponPolicy(ref bool __result) { __result = _crossFamily; return false; }

    private static bool Lookup(string __0, ref ItemData? __result)
    {
        Looks.TryGetValue(__0, out __result);
        return false;
    }

    private static bool ObserveLeft(int __0, int __1, int __2) { _draw = new[] { __0, __1, __2 }; return false; }
    private static bool ObserveRight(int __0, int __1) { _draw = new[] { __0, __1 }; return false; }
    private static bool ObserveBack(int __0, int __1, int __2, int __3, int __4)
    { _draw = new[] { __0, __1, __2, __3, __4 }; return false; }

    // This Mono host has no Unity mesh instances. The separate TransmogTests exercise the prefab hierarchy.
    private static bool SkinnedAxes(ItemData __0, ref bool __result)
    {
        if (__0.m_shared.m_animationState != Animation.DualAxes || __0.m_shared.m_skillType != Skill.Axes) return true;
        __result = true;
        return false;
    }

    private static bool PairModel(ItemData __0, ref bool __result)
    {
        if (!__0.m_shared.m_name.StartsWith("SmokePair", StringComparison.Ordinal)) return true;
        __result = true;
        return false;
    }

    private static bool MirrorModel(ItemData __0, ref bool __result)
    {
        if (!__0.m_shared.m_name.StartsWith("SmokePair", StringComparison.Ordinal)) return true;
        __result = __0.m_shared.m_name.StartsWith("SmokePairMirror", StringComparison.Ordinal);
        return false;
    }

    internal static void CheckArmoryContract(Type plugin, Assembly armory)
    {
        var setup = AccessTools.DeclaredMethod(typeof(Humanoid), "SetupVisEquipment", new[] { typeof(VisEquipment), typeof(bool) });
        var postfix = armory.GetType("ValheimArmory.patches.DualWeaponVisuals+LeftHandMirror", true)!.GetMethod("Postfix");
        var bind = AccessTools.DeclaredMethod(plugin, "FindArmoryMirrorRegistry");
        HashSet<int>? Read() => (HashSet<int>?)bind.Invoke(null, new object[] { armory });
        if (Read() != null) throw new Exception("An uninstalled Armory patch exposed mirrored equipment");
        var owner = new Harmony("MidnightsFX.ValheimArmory");
        try
        {
            owner.Patch(setup, postfix: new HarmonyMethod(postfix));
            var registry = Read() ?? throw new Exception("Missing live registry for installed Armory mirror postfix");
            var real = (HashSet<int>)AccessTools.DeclaredField(armory.GetType("ValheimArmory.patches.DualWeapons", true), "DualHashes").GetValue(null);
            int hash = "Smoke_Armory_LatePair".GetStableHashCode();
            if (!real.Add(hash)) throw new Exception("Duplicate smoke hash");
            try
            {
                if (!ReferenceEquals(real, registry) || !registry.Contains(hash)) throw new Exception("Late Armory pair was lost");
                real.Remove(hash);
                if (registry.Contains(hash)) throw new Exception("Removed Armory pair was retained");
            }
            finally { real.Remove(hash); }
        }
        finally { owner.UnpatchSelf(); }
        if (Read() != null) throw new Exception("Uninstalled Armory postfix still accepted");
        System.Console.WriteLine("PASS: actual ValheimArmory mirror postfix, live late-registered pair hashes and optional patch removal.");
    }

    internal static void Run(Type plugin, Harmony boundary, Player player, VisEquipment local,
        VisEquipment remote, object view, ZDO zdo, int maskKey)
    {
        static void Check(bool value, string label)
        {
            if (!value) throw new InvalidOperationException(label);
        }
        static ItemData Gear(string id, ItemType type, Skill skill, Animation animation) => new()
        {
            m_shared = new ItemData.SharedData { m_name = id, m_itemType = type, m_skillType = skill,
                m_animationState = animation, m_maxStackSize = 1 },
            m_quality = 3
        };
        static void Equip(Player target, string name, ItemData? gear) => AccessTools.Field(typeof(Humanoid), name).SetValue(target, gear);
        void Draw(VisEquipment visual, string method, int[] expected, params object[] args)
        {
            _draw = Array.Empty<int>();
            AccessTools.DeclaredMethod(typeof(VisEquipment), method).Invoke(visual, args);
            Check(_draw.SequenceEqual(expected),
                method + " expected [" + string.Join(",", expected) + "] but drew [" + string.Join(",", _draw) + "]");
        }
        var owner = (Harmony?)AccessTools.Field(plugin, "_nativeHandAppearanceHarmony").GetValue(null);
        Check(owner != null, "Hand rendering hooks could not initialize on original game Mono");
        foreach (var name in new[] { "SetLeftItem", "SetRightItem", "SetLeftBackItem", "SetRightBackItem",
                "SetLeftHandEquipped", "SetRightHandEquipped", "SetBackEquipped" })
        {
            var method = AccessTools.DeclaredMethod(typeof(VisEquipment), name);
            Check(Harmony.GetPatchInfo(method)?.Owners.Contains(owner!.Id) == true, "Missing hand hook " + name);
            string? observer = name switch
            {
                "SetLeftHandEquipped" => nameof(ObserveLeft), "SetRightHandEquipped" => nameof(ObserveRight),
                "SetBackEquipped" => nameof(ObserveBack), _ => null
            };
            if (observer != null)
                boundary.Patch(method, prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), observer) { priority = -1000 });
        }
        boundary.Patch(AccessTools.DeclaredMethod(plugin, "ResolveNativeLookPrefab"),
            prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), nameof(Lookup)));
        boundary.Patch(AccessTools.DeclaredMethod(plugin, "HasNativePairedAppearanceLayout"),
            prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), nameof(SkinnedAxes)));
        var sword = Gear("IronSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        var shield = Gear("IronShield", ItemType.Shield, Skill.Blocking, Animation.Shield);
        var swordLook = Gear("BronzeSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        var shieldLook = Gear("WoodShield", ItemType.Shield, Skill.Blocking, Animation.Shield);
        shield.m_shared.m_timedBlockBonus = shieldLook.m_shared.m_timedBlockBonus = 1.5f;
        Looks[swordLook.m_shared.m_name] = swordLook;
        Looks[shieldLook.m_shared.m_name] = shieldLook;
        var save = AccessTools.DeclaredMethod(plugin, "SaveNativeTransmogRegistration");
        void Register(ItemData target, string look) => save.Invoke(null, new object?[] { player, target, target.m_shared.m_name, look, null });
        Register(sword, swordLook.m_shared.m_name);
        Register(shield, shieldLook.m_shared.m_name);
        shield.m_variant = 2;
        shield.m_shared.m_variants = 4;
        shieldLook.m_shared.m_variants = 4;
        var styleIcon = (UnityEngine.Sprite)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Sprite));
        shield.m_shared.m_icons = shieldLook.m_shared.m_icons = new[] { styleIcon, styleIcon, styleIcon, styleIcon };
        Looks[shield.m_shared.m_name] = shield;
        int swordHash = sword.m_shared.m_name.GetStableHashCode(), shieldHash = shield.m_shared.m_name.GetStableHashCode();
        int bladeLook = swordLook.m_shared.m_name.GetStableHashCode(), guardLook = shieldLook.m_shared.m_name.GetStableHashCode();
        Equip(player, "m_rightItem", sword);
        Equip(player, "m_leftItem", shield);
        var axeLook = Gear("PolicyAxeLook", ItemType.OneHandedWeapon, Skill.Axes, Animation.OneHanded);
        Looks[axeLook.m_shared.m_name] = axeLook;
        var towerLook = Gear("PolicyTowerLook", ItemType.Shield, Skill.Blocking, Animation.Shield);
        towerLook.m_shared.m_timedBlockBonus = 1f;
        towerLook.m_shared.m_variants = 1;
        Looks[towerLook.m_shared.m_name] = towerLook;
        var policy = new Harmony("appearance.smoke.weapon-policy");
        try
        {
            policy.Patch(AccessTools.PropertyGetter(plugin, "AllowCrossFamilyWeaponLooks"),
                prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), nameof(ReadWeaponPolicy)));
            Register(sword, axeLook.m_shared.m_name);
            Register(shield, towerLook.m_shared.m_name);
            foreach (bool allow in new[] { true, false, true })
            {
                _crossFamily = allow;
                local.SetRightItem(swordHash, 3);
                Check(zdo.GetInt(ZDOVars.s_rightItem) == (allow ? axeLook.m_shared.m_name.GetStableHashCode() : swordHash),
                    "The owner's published hand model must follow the current policy with the same saved registration.");
                local.SetLeftItem(shieldHash, 2, 3);
                int visibleShield = allow ? towerLook.m_shared.m_name.GetStableHashCode() : shieldHash;
                int pattern = allow ? 0 : 2;
                Check(zdo.GetInt(ZDOVars.s_leftItem) == visibleShield && zdo.GetInt(ZDOVars.s_leftItemVariant) == pattern,
                    "A cross-family shield publishes the tower's available pattern or restores the original shield and pattern.");
                Draw(remote, "SetLeftHandEquipped", new[] { visibleShield, pattern, 3 }, visibleShield, pattern, 3);
            }
        }
        finally { _crossFamily = false; policy.UnpatchSelf(); }
        Register(sword, swordLook.m_shared.m_name);
        Register(shield, shieldLook.m_shared.m_name);
        local.SetRightItem(swordHash, 3);
        local.SetLeftItem(shieldHash, 2, 3);
        Check((zdo.GetInt(maskKey) & 0xf0) == 0x30 && zdo.GetInt(ZDOVars.s_rightItem) == bladeLook &&
            zdo.GetInt(ZDOVars.s_leftItem) == guardLook && zdo.GetInt(ZDOVars.s_leftItemVariant) == 2,
            "Held sword and shield must replicate the registered looks and supported shield pattern");
        Draw(remote, "SetLeftHandEquipped", new[] { guardLook, 2, 3 }, 91, 0, 3);
        Draw(remote, "SetRightHandEquipped", new[] { bladeLook, 3 }, 91, 3);
        save.Invoke(null, new object?[] { player, shield, shield.m_shared.m_name, shieldLook.m_shared.m_name, 3 });
        local.SetLeftItem(shieldHash, 2, 3);
        Check(zdo.GetInt(ZDOVars.s_leftItemVariant) == 3 && shield.m_variant == 2,
            "An explicit shield style must reach the owner ZDO while its original item pattern stays intact.");
        Draw(remote, "SetLeftHandEquipped", new[] { guardLook, 3, 3 }, 91, 0, 3);
        NativeArmorVisualChecks.ShowOriginals = true;
        Draw(remote, "SetLeftHandEquipped", new[] { shieldHash, 2, 3 }, guardLook, 3, 3);
        NativeArmorVisualChecks.ShowOriginals = false;
        save.Invoke(null, new object?[] { player, shield, shield.m_shared.m_name, shield.m_shared.m_name, 3 });
        local.SetLeftItem(shieldHash, 2, 3);
        Check(zdo.GetInt(ZDOVars.s_leftItem) == shieldHash && zdo.GetInt(ZDOVars.s_leftItemVariant) == 3,
            "An original-prefab style-only registration still publishes its selected pattern.");
        NativeArmorVisualChecks.ShowOriginals = true;
        Draw(remote, "SetLeftHandEquipped", new[] { shieldHash, 2, 3 }, shieldHash, 3, 3);
        NativeArmorVisualChecks.ShowOriginals = false;
        Register(shield, shieldLook.m_shared.m_name);
        local.SetLeftItem(shieldHash, 2, 3);
        sword.m_quality = 4;
        local.SetRightItem(swordHash, 4);
        Check(zdo.GetInt(ZDOVars.s_rightItemQuality) == 4, "The same registered mesh must accept a new quality");
        shieldLook.m_shared.m_variants = 1;
        local.SetLeftItem(shieldHash, 2, 3);
        Check(zdo.GetInt(ZDOVars.s_leftItemVariant) == 0, "A nonexistent shield pattern must reset to the look's default");
        NativeArmorVisualChecks.ShowOriginals = true;
        Draw(remote, "SetLeftHandEquipped", new[] { shieldHash, 2, 3 }, guardLook, 0, 3);
        Draw(remote, "SetRightHandEquipped", new[] { swordHash, 4 }, bladeLook, 4);
        Draw(local, "SetLeftHandEquipped", new[] { guardLook, 0, 3 }, guardLook, 0, 3);
        NativeArmorVisualChecks.ShowOriginals = false;
        shieldLook.m_shared.m_variants = 4;
        Equip(player, "m_rightItem", null);
        Equip(player, "m_leftItem", null);
        Equip(player, "m_hiddenRightItem", sword);
        Equip(player, "m_hiddenLeftItem", shield);
        local.SetRightItem(0, 0);
        local.SetLeftItem(0, 0, 0);
        local.SetRightBackItem(swordHash, 4);
        local.SetLeftBackItem(shieldHash, 2, 3);
        Check((zdo.GetInt(maskKey) & 0xf0) == 0xc0 && zdo.GetInt(ZDOVars.s_rightItem) == 0 &&
            zdo.GetInt(ZDOVars.s_leftItem) == 0 && zdo.GetInt(ZDOVars.s_rightBackItem) == bladeLook &&
            zdo.GetInt(ZDOVars.s_leftBackItem) == guardLook && zdo.GetInt(ZDOVars.s_leftBackItemVariant) == 2,
            "Sheathing both items must move the overrides, not duplicate them");
        Draw(remote, "SetBackEquipped", new[] { guardLook, bladeLook, 2, 3, 4 }, 91, 92, 0, 3, 4);
        NativeArmorVisualChecks.ShowOriginals = true;
        Draw(remote, "SetBackEquipped", new[] { shieldHash, swordHash, 2, 3, 4 }, 91, 92, 0, 3, 4);
        Draw(remote, "SetLeftHandEquipped", new[] { 0, 0, 0 }, 0, 0, 0);
        Check(zdo.GetInt(ZDOVars.s_leftBackItem) == guardLook && zdo.GetInt(ZDOVars.s_rightBackItem) == bladeLook,
            "A viewer's original preference wrote back to shared equipment");
        NativeArmorVisualChecks.ShowOriginals = false;
        var start = AccessTools.DeclaredMethod(plugin, "StartNativeAppearancePreview");
        var clear = AccessTools.DeclaredMethod(plugin, "ClearPathOfValheimanLookPreview");
        var clearTarget = AccessTools.DeclaredMethod(plugin, "ClearNativeAppearancePreview");
        void Stage(ItemData target, ItemData look, int? variant = null)
        {
            var items = player.GetInventory().GetAllItems();
            target.m_gridPos = new Vector2i(items.Count, 1);
            items.Add(target);
            AccessTools.Field(view.GetType(), "Target").SetValue(view, target);
            AccessTools.Field(view.GetType(), "TargetCell").SetValue(view, target.m_gridPos);
            start.Invoke(null, new object?[] { view, look, false, look.m_shared.m_name, variant });
        }
        Stage(shield, shield, 3);
        Draw(local, "SetBackEquipped", new[] { shieldHash, bladeLook, 3, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Draw(remote, "SetBackEquipped", new[] { guardLook, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        clearTarget.Invoke(null, new object[] { shield });
        player.GetInventory().GetAllItems().Remove(shield);
        Stage(shield, shield);
        Draw(local, "SetBackEquipped", new[] { shieldHash, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Draw(remote, "SetBackEquipped", new[] { guardLook, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Check(zdo.GetInt(ZDOVars.s_leftBackItem) == guardLook, "A stowed preview must not change the remote look");
        var bagSword = Gear("OtherSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        Stage(bagSword, swordLook);
        Draw(local, "SetRightHandEquipped", new[] { 0, 0 }, 0, 0);
        Draw(remote, "SetRightHandEquipped", new[] { 0, 0 }, 0, 0);
        Draw(local, "SetBackEquipped", new[] { shieldHash, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Equip(player, "m_hiddenLeftItem", null);
        Draw(local, "SetBackEquipped", new[] { guardLook, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Equip(player, "m_hiddenLeftItem", shield);
        clearTarget.Invoke(null, new object[] { shield });
        Draw(local, "SetBackEquipped", new[] { guardLook, bladeLook, 2, 3, 4 }, guardLook, bladeLook, 2, 3, 4);
        Draw(local, "SetRightHandEquipped", new[] { 0, 0 }, 0, 0);
        clear.Invoke(null, null);
        Draw(local, "SetRightHandEquipped", new[] { 0, 0 }, 0, 0);
        Register(shield, "");
        local.SetLeftBackItem(shieldHash, 2, 3);
        Check((zdo.GetInt(maskKey) & 0xf0) == 0x80 && zdo.GetInt(ZDOVars.s_leftBackItem) == shieldHash,
            "Restoring the shield must not disturb a stowed sword's look");
        Draw(remote, "SetBackEquipped", new[] { 91, bladeLook, 1, 3, 4 }, 91, 92, 1, 3, 4);
        Register(shield, shieldLook.m_shared.m_name);
        shield.m_variant = 0;
        local.SetLeftBackItem(shieldHash, 0, 3);
        var backChannel = AccessTools.Field(AccessTools.Inner(plugin, "HandRuntime"), "LeftBack").GetValue(null);
        int patternKey = (int)AccessTools.Field(backChannel.GetType(), "OriginalVariantKey").GetValue(backChannel);
        Check(zdo.GetInt(patternKey, -1) == 0, "A re-equipped plain shield must explicitly replace a receiver's old pattern.");
        Register(shield, "");
        local.SetLeftBackItem(shieldHash, 0, 3);
        Register(sword, "");
        Equip(player, "m_hiddenLeftItem", null);
        Equip(player, "m_hiddenRightItem", null);
        local.SetLeftBackItem(0, 0, 0);
        local.SetRightBackItem(0, 0);

        foreach (var (targetName, targetMount, lookName, lookMount) in new[]
        {
            ("StaffSkeleton", ItemType.Tool, "StaffGolem_TW", ItemType.Shoulder),
            ("StaffGolem_TW", ItemType.Shoulder, "StaffSkeleton", ItemType.Tool)
        })
        {
            ItemData Focus(string name, ItemType mount)
            {
                var focus = Gear(name, ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, Animation.MagicItem);
                focus.m_shared.m_attachOverride = mount;
                Looks[name] = focus;
                return focus;
            }
            var focus = Focus(targetName, targetMount);
            var crossMount = Focus(lookName, lookMount);
            var sameMount = Focus(targetName + "SameMount", targetMount);
            int original = targetName.GetStableHashCode(), alternate = lookName.GetStableHashCode();
            NativeArmorVisualChecks.AddOriginalPrefab(targetName);
            Equip(player, "m_leftItem", focus);
            Register(focus, lookName);
            local.SetLeftItem(original, 0, 3);
            Check(zdo.GetInt(ZDOVars.s_leftItem) == alternate, "Blood focus must use its chosen look in hand");
            Equip(player, "m_leftItem", null);
            Equip(player, "m_hiddenLeftItem", focus);
            local.SetLeftItem(0, 0, 0);
            local.SetLeftBackItem(original, 0, 3);
            Check(zdo.GetInt(ZDOVars.s_leftBackItem) == original, "Blood focus must use its own stowed model across mounts");
            int same = sameMount.m_shared.m_name.GetStableHashCode();
            Register(focus, sameMount.m_shared.m_name);
            local.SetLeftBackItem(original, 0, 3);
            Check(zdo.GetInt(ZDOVars.s_leftBackItem) == same, "Same-mount blood looks must also apply on the back");
            Stage(focus, crossMount);
            Draw(local, "SetBackEquipped", new[] { original, 0, 0, 3, 0 }, same, 0, 0, 3, 0);
            Draw(remote, "SetBackEquipped", new[] { same, 0, 0, 3, 0 }, same, 0, 0, 3, 0);
            clearTarget.Invoke(null, new object[] { focus });
            Register(focus, "");
            Equip(player, "m_hiddenLeftItem", null);
            local.SetLeftBackItem(0, 0, 0);
        }

        var families = new[]
        {
            ("Greatsword", ItemType.TwoHandedWeapon, Skill.Swords, Animation.Greatsword, false),
            ("LeftAxe", ItemType.TwoHandedWeaponLeft, Skill.Axes, Animation.TwoHandedAxe, true),
            ("PickaxeIron", ItemType.TwoHandedWeapon, Skill.Pickaxes, Animation.TwoHandedClub, false),
            ("AxeBerzerkrNature", ItemType.TwoHandedWeapon, Skill.Axes, Animation.DualAxes, false),
            ("Bow", ItemType.Bow, Skill.Bows, Animation.Bow, true),
            ("Crossbow", ItemType.Bow, Skill.Crossbows, Animation.Crossbow, true),
            ("FireStaff", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Staves, false),
            ("BloodFocus", ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, Animation.MagicItem, true)
        };
        foreach (var (family, type, skill, animation, left) in families)
        {
            var target = Gear(family, type, skill, animation);
            var look = Gear(family + "Look", type, skill, animation);
            if (animation == Animation.DualAxes)
                target.m_shared.m_attachOverride = look.m_shared.m_attachOverride = ItemType.Shield;
            // The ordinary constructor allocates a native Unity AnimationCurve.
            var attack = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
            attack.m_attackAnimation = animation == Animation.DualAxes ? "dualaxes" : skill == Skill.Pickaxes ? "swing_pickaxe" : "";
            attack.m_attackChainLevels = animation == Animation.DualAxes ? 4 : 0;
            target.m_shared.m_attack = attack;
            string originalAnimation = attack.m_attackAnimation;
            int originalChain = attack.m_attackChainLevels;
            Looks[look.m_shared.m_name] = look;
            NativeArmorVisualChecks.AddOriginalPrefab(family);
            int original = family.GetStableHashCode(), applied = look.m_shared.m_name.GetStableHashCode();
            string hand = left ? "m_leftItem" : "m_rightItem";
            string back = left ? "m_hiddenLeftItem" : "m_hiddenRightItem";
            void WriteHand(int hash)
            {
                if (left) local.SetLeftItem(hash, 0, 3);
                else local.SetRightItem(hash, 3);
            }
            void WriteBack(int hash)
            {
                if (left) local.SetLeftBackItem(hash, 0, 3);
                else local.SetRightBackItem(hash, 3);
            }
            Equip(player, hand, target);
            Register(target, look.m_shared.m_name);
            WriteHand(original);
            int heldBit = left ? 4 : 5, backBit = left ? 6 : 7;
            int heldKey = left ? ZDOVars.s_leftItem : ZDOVars.s_rightItem;
            int backKey = left ? ZDOVars.s_leftBackItem : ZDOVars.s_rightBackItem;
            Check((zdo.GetInt(maskKey) & 0xf0f0) == ((1 << heldBit) | (1 << (heldBit + 8))) &&
                zdo.GetInt(heldKey) == applied, family + " did not claim the actual held channel");
            void DrawHand(int expected)
            {
                if (left) Draw(remote, "SetLeftHandEquipped", new[] { expected, 0, 3 }, 91, 0, 3);
                else Draw(remote, "SetRightHandEquipped", new[] { expected, 3 }, 91, 3);
            }
            DrawHand(applied);
            NativeArmorVisualChecks.ShowOriginals = true;
            DrawHand(original);
            NativeArmorVisualChecks.ShowOriginals = false;
            Equip(player, hand, null);
            Equip(player, back, target);
            WriteHand(0);
            WriteBack(original);
            Check((zdo.GetInt(maskKey) & 0xf0f0) == ((1 << backBit) | (1 << (backBit + 8))) &&
                zdo.GetInt(heldKey) == 0 && zdo.GetInt(backKey) == applied, family + " did not move to its back channel");
            int[] BackDraw(int hash) => left ? new[] { hash, 92, 0, 3, 3 } : new[] { 91, hash, 0, 3, 3 };
            Draw(remote, "SetBackEquipped", BackDraw(applied), 91, 92, 0, 3, 3);
            NativeArmorVisualChecks.ShowOriginals = true;
            Draw(remote, "SetBackEquipped", BackDraw(original), 91, 92, 0, 3, 3);
            NativeArmorVisualChecks.ShowOriginals = false;
            Stage(target, target);
            Draw(local, "SetBackEquipped", BackDraw(original), 91, 92, 0, 3, 3);
            Draw(remote, "SetBackEquipped", BackDraw(applied), 91, 92, 0, 3, 3);
            clearTarget.Invoke(null, new object[] { target });
            Check(ReferenceEquals(AccessTools.Field(typeof(Humanoid), back).GetValue(player), target) &&
                ReferenceEquals(target.m_shared.m_attack, attack) && attack.m_attackAnimation == originalAnimation &&
                attack.m_attackChainLevels == originalChain && target.m_shared.m_animationState == animation,
                family + " must keep the actual equipped weapon, attack and grip after applying or previewing a look");
            if (skill == Skill.ElementalMagic)
            {
                Register(target, "GreatswordLook");
                WriteBack(original);
                Check(zdo.GetInt(backKey) == original, "A staff rendered a melee greatsword from a stale registration");
            }
            Register(target, "");
            Equip(player, back, null);
            WriteBack(0);
            Check((zdo.GetInt(maskKey) & 0xf0f0) == 0 && zdo.GetInt(backKey) == 0,
                family + " retained a display or original mask after unequipping");
        }
        boundary.Patch(AccessTools.DeclaredMethod(plugin, "IsSupportedDualHandAppearance"),
            prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), nameof(PairModel)));
        boundary.Patch(AccessTools.DeclaredMethod(plugin, "IsMirroredDualHandAppearance", new[] { typeof(ItemData) }),
            prefix: new HarmonyMethod(typeof(NativeHandVisualChecks), nameof(MirrorModel)));
        var mirrorHashes = new HashSet<int>();
        AccessTools.Field(plugin, "_armoryMirrorHashes").SetValue(null, mirrorHashes);
        AccessTools.Field(plugin, "_checkedArmoryMirror").SetValue(null, true);
        foreach (var (skill, sourceMirror, lookMirror) in new[]
        {
            (Skill.Swords, true, true), (Skill.Swords, false, true), (Skill.Swords, true, false), (Skill.Clubs, true, true)
        })
        {
            ItemData Pair(bool mirror, string suffix)
            {
                string id = "SmokePair" + (mirror ? "Mirror" : "Skinned") + skill + suffix;
                var gear = Gear(id, ItemType.TwoHandedWeapon, skill, Animation.DualAxes);
                gear.m_shared.m_attachOverride = mirror ? ItemType.OneHandedWeapon : ItemType.TwoHandedWeaponLeft;
                if (mirror) mirrorHashes.Add(id.GetStableHashCode());
                Looks[id] = gear;
                NativeArmorVisualChecks.AddOriginalPrefab(id);
                return gear;
            }
            var target = Pair(sourceMirror, "Source");
            var look = Pair(lookMirror, "Look");
            var original = target.m_shared.m_name.GetStableHashCode();
            var applied = look.m_shared.m_name.GetStableHashCode();
            int expectedLeft = lookMirror ? applied : 0, originalLeft = sourceMirror ? original : 0;
            Equip(player, "m_rightItem", target);
            Register(target, look.m_shared.m_name);
            local.SetLeftItem(0, 0, 0);
            local.SetRightItem(original, 3);
            int revisions() => (int)AccessTools.Field(typeof(NativeArmorVisualChecks), "_revisions").GetValue(null);
            int written = revisions();
            local.SetLeftItem(0, 0, 0);
            if (sourceMirror) local.SetLeftItem(original, 0, 3); // Armory's original postfix
            Check(written == revisions() && zdo.GetInt(ZDOVars.s_leftItem) == expectedLeft &&
                zdo.GetInt(ZDOVars.s_rightItem) == applied, "Stable paired-hand publication on both setters");
            NativeArmorVisualChecks.ShowOriginals = true;
            Draw(remote, "SetLeftHandEquipped", new[] { originalLeft, 0, 3 }, expectedLeft, 0, 3);
            Draw(remote, "SetRightHandEquipped", new[] { original, 3 }, applied, 3);
            NativeArmorVisualChecks.ShowOriginals = false;
            Stage(target, target);
            Draw(local, "SetLeftHandEquipped", new[] { originalLeft, 0, 3 }, expectedLeft, 0, 3);
            Draw(local, "SetRightHandEquipped", new[] { original, 3 }, applied, 3);
            Draw(remote, "SetLeftHandEquipped", new[] { expectedLeft, 0, 3 }, expectedLeft, 0, 3);
            clearTarget.Invoke(null, new object[] { target });
            Draw(local, "SetLeftHandEquipped", new[] { expectedLeft, 0, 3 }, expectedLeft, 0, 3);
            Equip(player, "m_hiddenRightItem", target);
            Equip(player, "m_rightItem", null);
            local.SetLeftItem(0, 0, 0);
            local.SetRightItem(0, 0);
            local.SetRightBackItem(original, 3);
            Check(zdo.GetInt(ZDOVars.s_leftItem) == 0 && zdo.GetInt(ZDOVars.s_rightBackItem) == applied &&
                (zdo.GetInt(maskKey) & 0x1010) == 0, "Sheathing draws one back pair and clears the left mirror");
            Register(target, "");
            Equip(player, "m_hiddenRightItem", null);
            local.SetRightBackItem(0, 0);
        }
        AccessTools.DeclaredMethod(plugin, "ResetArmoryMirrorLookup").Invoke(null, null);
        System.Console.WriteLine("PASS: mirrored and skinned dual swords in both directions, generated dual clubs, left/right originals, local previews, sheathing and steady ZDO writes.");
        System.Console.WriteLine("PASS: hand and back equipment hooks, shield patterns, quality, ownership, remote drawing, bag target rejection, stowed previews and clearing.");
        System.Console.WriteLine("PASS: original Mono held/stowed weapons including pickaxes and dual axes, original attacks, remote originals and local previews.");
    }
}
