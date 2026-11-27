using Animation = ItemDrop.ItemData.AnimationState;
using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using Skill = Skills.SkillType;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestExtendedEquipmentAppearances()
    {
        static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        var player = Player.m_localPlayer = new Player();
        player.GetVisual().transform.Add("Hips").Add("Spine");
        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        InvalidateNativeTransmogCatalog();
        Game.instance = null;
        TestCoinPrice = 1;

        ItemData Register(string id, ItemType type, Skill skill = Skill.None, Animation animation = Animation.Unarmed,
            string heldNode = "attach")
        {
            var item = new ItemData { Id = id };
            item.m_shared.m_name = "$" + id;
            item.m_shared.m_itemType = type;
            item.m_shared.m_skillType = skill;
            item.m_shared.m_animationState = animation;
            item.m_dropPrefab = new GameObject(id, new ItemDrop { m_itemData = item });
            if (IsNativeWeaponType(type) && animation is not (Animation.DualAxes or Animation.Knives))
                item.m_dropPrefab.transform.Add(heldNode, rendered: true);
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }

        var families = new (string Family, ItemType Type, Skill Skill, Animation Animation)[]
        {
            ("greatsword", ItemType.TwoHandedWeapon, Skill.Swords, Animation.Greatsword),
            ("battleaxe", ItemType.TwoHandedWeapon, Skill.Axes, Animation.TwoHandedAxe),
            ("sledge", ItemType.TwoHandedWeapon, Skill.Clubs, Animation.TwoHandedClub),
            ("polearm", ItemType.TwoHandedWeapon, Skill.Polearms, Animation.Atgeir),
            ("bow", ItemType.Bow, Skill.Bows, Animation.Bow),
            ("crossbow", ItemType.Bow, Skill.Crossbows, Animation.Crossbow),
            ("elementalmagic", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Staves),
            ("bloodmagic", ItemType.TwoHandedWeapon, Skill.BloodMagic, Animation.Staves),
            ("bloodmagic", ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, Animation.MagicItem),
            ("sword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded),
            ("axe", ItemType.OneHandedWeapon, Skill.Axes, Animation.OneHanded),
            ("club", ItemType.OneHandedWeapon, Skill.Clubs, Animation.OneHanded),
            ("shield", ItemType.Shield, Skill.Blocking, Animation.Shield),
        };
        var pairs = families.Select(f => (
            Target: Register($"Worn{f.Type}{f.Skill}", f.Type, f.Skill, f.Animation),
            Look: Register($"Look{f.Type}{f.Skill}", f.Type, f.Skill, f.Animation)
        )).ToList();
        for (int i = 0; i < pairs.Count; i++)
            Check(NativeAppearanceFamily(pairs[i].Target) == families[i].Family, $"Expected {families[i].Family} for {pairs[i].Target.Id}");
        ItemData RegisterDualAxe(string id)
        {
            var item = Register(id, ItemType.TwoHandedWeapon, Skill.Axes, Animation.DualAxes);
            item.m_shared.m_attachOverride = ItemType.Shield;
            item.m_dropPrefab!.transform.Add("attach_skin", rendered: true);
            item.m_dropPrefab.transform.Add("attach", rendered: true);
            return item;
        }
        var dualAxe = RegisterDualAxe("AxeBerzerkrNature");
        var dualLook = RegisterDualAxe("AxeBerzerkrLightning");
        var pickaxe = Register("PickaxeIron", ItemType.TwoHandedWeapon, Skill.Pickaxes, Animation.TwoHandedClub);
        var pickaxeLook = Register("PickaxeAntler", ItemType.TwoHandedWeapon, Skill.Pickaxes, Animation.TwoHandedClub);
        pairs.Add((dualAxe, dualLook));
        pairs.Add((pickaxe, pickaxeLook));
        foreach (var pair in pairs)
        {
            foreach (var other in pairs)
                Check(IsNativeTransmogCompatible(pair.Target, other.Look) == (other == pair),
                    $"Unexpected equipment match for {pair.Target.Id} and {other.Look.Id}");
            Check(IsNativeHandTransmogTarget(pair.Target) && !CanHideNativeTransmog(pair.Target),
                $"Hand family must render and cannot be hidden: {pair.Target.Id}");
        }
        var otherDualMount = RegisterDualAxe("DualAxesOnTwoHandMount");
        otherDualMount.m_shared.m_attachOverride = ItemType.None;
        var modPickaxe = Register("PickaxeWithAxePose", ItemType.TwoHandedWeapon, Skill.Pickaxes, Animation.TwoHandedAxe);
        Check(IsNativeTransmogCompatible(dualAxe, otherDualMount) && IsNativeTransmogCompatible(otherDualMount, dualAxe) &&
              UseOriginalSheathedAppearance(dualAxe, otherDualMount) && UseOriginalSheathedAppearance(otherDualMount, dualAxe),
            "Skinned dual axes on different stow mounts share held appearances and keep their original stowed model");
        Check(IsNativeTransmogTarget(modPickaxe) && IsNativeTransmogCompatible(modPickaxe, pickaxe) &&
              IsNativeTransmogCompatible(pickaxe, modPickaxe) && NativeTransmogSlot(modPickaxe) == NativeTransmogSlot(pickaxe),
            "A mod pickaxe with a different grip uses the same family and exchanges ordinary held models");
        var jointedDualAxe = RegisterDualAxe("JointedDualAxes");
        jointedDualAxe.m_shared.m_attack.m_attackOriginJoint = "StrikeOrigin";
        jointedDualAxe.m_dropPrefab!.transform.GetChild(0).Add("StrikeOrigin");
        Check(!IsNativeTransmogCompatible(jointedDualAxe, dualLook),
            "The paired axe's held skinned mesh cannot lose its primary attack origin during a swap");
        var greatsword = pairs.Single(pair => pair.Target.m_shared.m_animationState == Animation.Greatsword).Target;
        Check(!IsNativeTransmogCompatible(dualAxe, greatsword) && !IsNativeTransmogCompatible(greatsword, dualAxe),
            "Default policy separates a pair of axes from a greatsword");
        AllowCrossFamilyWeaponLooks = true;
        try
        {
            Check(IsNativeTransmogCompatible(dualAxe, greatsword) && IsNativeTransmogCompatible(greatsword, dualAxe) &&
                  UseOriginalSheathedAppearance(dualAxe, greatsword) && UseOriginalSheathedAppearance(greatsword, dualAxe),
                "Free mode swaps a skinned pair and a single greatsword while preserving each original back mount");
            Check(!IsNativeTransmogCompatible(jointedDualAxe, greatsword),
                "Free mode still protects a paired weapon's model-provided attack origin");
        }
        finally { AllowCrossFamilyWeaponLooks = false; }
        var fireStaff = pairs.First(p => p.Target.m_shared.m_skillType == Skill.ElementalMagic);
        var differentHand = Register("LeftStaff", ItemType.TwoHandedWeaponLeft, Skill.ElementalMagic, Animation.Staves);
        var differentPose = Register("OtherPose", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.MagicItem);
        var differentMount = Register("OtherMount", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Staves);
        differentMount.m_shared.m_attachOverride = ItemType.Attach_Atgeir;
        foreach (var mismatch in new[] { differentHand, differentPose, differentMount })
            Check(!IsNativeTransmogCompatible(fireStaff.Target, mismatch), $"Staff cannot borrow {mismatch.Id}");
        var lightning = Register("Lightning", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Crossbow);
        var lightningLook = Register("SecondLightning", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Crossbow);
        lightning.m_shared.m_attachOverride = lightningLook.m_shared.m_attachOverride = ItemType.Attach_Atgeir;
        Check(IsNativeTransmogCompatible(lightning, lightningLook) && !IsNativeTransmogCompatible(lightning, fireStaff.Look),
            "A lightning staff with crossbow stance only shares looks with matching staves");
        var customStaff = Register("CustomStaff", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Staves);
        customStaff.m_shared.m_attack.m_attackOriginJoint = "Emitter";
        customStaff.m_dropPrefab!.transform.GetChild(0).Add("Emitter");
        Check(!IsNativeTransmogCompatible(customStaff, fireStaff.Look),
            "Replacing a model must not remove an attachment joint used by its actual attack");
        var customLook = Register("CustomStaffLook", ItemType.TwoHandedWeapon, Skill.ElementalMagic, Animation.Staves, "attach_skin");
        customLook.m_dropPrefab!.transform.GetChild(0).Add("Spine");
        fireStaff.Target.m_shared.m_secondaryAttack.m_attackOriginJoint = "Spine";
        Check(!IsNativeTransmogCompatible(fireStaff.Target, customLook) && IsNativeTransmogCompatible(fireStaff.Target, fireStaff.Look),
            "A look cannot shadow the original character joint used for a secondary attack");

        var utility = Register("EquippedUtility", ItemType.Utility);
        var belt = Register("VisibleBelt", ItemType.Utility);
        belt.m_dropPrefab!.transform.Add("attach_Hips").Add("BeltMesh", rendered: true);
        var trinket = Register("EquippedTrinket", ItemType.Trinket);
        var pendant = Register("VisiblePendant", ItemType.Trinket);
        pendant.m_dropPrefab!.transform.Add("attach_skin", rendered: true);
        pendant.m_dropPrefab = null; // ObjectDB can expose this template before ItemDrop.Awake.
        var effect = Register("StatusEffectOnly", ItemType.Utility);
        effect.m_dropPrefab!.transform.Add("drop", rendered: true);
        effect.m_shared.m_name = belt.m_shared.m_name;
        var oldBelt = Register("HistoricBelt", ItemType.Utility);
        oldBelt.m_dropPrefab!.transform.Add("attach_Hips", rendered: true);
        var empty = Register("EmptyAttachment", ItemType.Utility);
        empty.m_dropPrefab!.transform.Add("attach_Spine");
        var missingJoint = Register("MissingJoint", ItemType.Trinket);
        missingJoint.m_dropPrefab!.transform.Add("attach_NonexistentJoint", rendered: true);
        Player.m_localPlayer = null!;
        Check(GetAllNativeAppearanceLooks().All(item => item.Id != belt.Id),
            "Joint-mounted looks wait for the local player model during startup");
        Player.m_localPlayer = player;
        var catalog = GetAllNativeAppearanceLooks().ToDictionary(NativeTransmogKey);
        Check(catalog.ContainsKey(pendant.Id), "A catalog look can resolve an uninitialized registry template");
        pendant = catalog[pendant.Id];
        Check(catalog.ContainsKey(belt.Id) &&
              IsNativeTransmogCompatible(utility, belt) && IsNativeTransmogCompatible(trinket, pendant) &&
              !IsNativeTransmogCompatible(utility, pendant) && !IsNativeTransmogCompatible(trinket, belt),
            "Visible utility and trinket looks can dress even a model-less target in their own slot");
        foreach (var excluded in new[] { utility, trinket, effect, empty, missingJoint })
        {
            var target = excluded.m_shared.m_itemType == ItemType.Utility ? utility : trinket;
            Check(!catalog.ContainsKey(excluded.Id) && !IsNativeTransmogCompatible(target, excluded),
                $"Catalog and compatibility must exclude invisible look {excluded.Id}");
        }
        Game.instance = new Game { Profile = new PlayerProfile { Id = player.Id } };
        var pickups = Game.instance.Profile.m_playerStats[0].m_itemPickupStats;
        pickups[belt.m_shared.m_name] = 1;
        pickups[oldBelt.m_shared.m_name] = 1;
        RememberPickup(player, effect);
        Check(IsNativeTransmogAcquired(player, oldBelt.Id) && !IsNativeTransmogAcquired(player, belt.Id) &&
              !IsNativeTransmogAcquired(player, effect.Id),
            "An old pickup reveals its unique visible belt; a shared pickup and an invisible prefab cannot stand in for it");
        pairs.Add((utility, belt));
        pairs.Add((trinket, pendant));

        var inventory = player.GetInventory().Items;
        var coins = new ItemData { Id = "Coins", m_gridPos = new(0, 0), m_stack = pairs.Count + 1 };
        inventory.Add(coins);
        foreach (var pair in pairs)
        {
            pair.Target.m_gridPos = new(inventory.Count, 0);
            inventory.Add(pair.Target);
            player.Equipped.Add(pair.Target);
            Check(!TryApplyNativeTransmog(player, pair.Target, pair.Look.Id, out _, 1),
                $"Unacquired look {pair.Look.Id} must stay locked");
            if (pair.Look != pendant && pair.Look != pickaxeLook)
            {
                RememberPickup(player, pair.Look);
                Check(IsNativeTransmogAcquired(player, pair.Look.Id), $"Picking up {pair.Look.Id} unlocks its look");
            }
        }
        Check(TrySetNativeAppearanceAdminGrants(player, true, out var changed) && changed > 0 &&
              !IsNativeTransmogAcquired(player, effect.Id),
            "The appearance command grants supported looks and keeps invisible equipment excluded");
        foreach (var pair in pairs)
        {
            Check(IsNativeTransmogAcquired(player, pair.Look.Id) && TryApplyNativeTransmog(player, pair.Target, pair.Look.Id, out _, 1),
                $"Acquired look {pair.Look.Id} applies to an equipped, compatible target");
        }
        Check(coins.m_stack == 1, "All new equipment uses the same application price");
        var saved = new Player { m_customData = new(player.m_customData) };
        var rightBloodStaff = pairs.Single(p => p.Target.m_shared.m_skillType == Skill.BloodMagic &&
            p.Target.m_shared.m_itemType == ItemType.TwoHandedWeapon);
        foreach (var pair in pairs)
        {
            string expected = pair == rightBloodStaff ? NativeLookOriginal : pair.Look.Id;
            Check(GetNativeTransmogLook(saved, pair.Target.Clone()) == expected,
                $"Expected the most recent registration for the public family of {pair.Target.Id} after a character reload");
        }
        var leftBloodFocus = pairs.Single(p => p.Target.m_shared.m_skillType == Skill.BloodMagic &&
            p.Target.m_shared.m_itemType == ItemType.TwoHandedWeaponLeft);
        Check(GetNativeTransmogRegistrationToken(saved, rightBloodStaff.Target) == GetNativeTransmogRegistrationToken(saved, leftBloodFocus.Target) &&
            !IsNativeTransmogCompatible(rightBloodStaff.Target, leftBloodFocus.Look),
            "The left and right blood weapons share one registration but retain physical-hand compatibility checks");
        var battleaxe = pairs.Single(pair => pair.Target.m_shared.m_animationState == Animation.TwoHandedAxe);
        var existingSave = new Player();
        existingSave.m_customData["InventorySlots.Appearance.slots.v1.twohand.right.axe"] = $"{battleaxe.Target.Id}\n{battleaxe.Look.Id}";
        Check(GetNativeTransmogLook(existingSave, battleaxe.Target) == battleaxe.Look.Id &&
              GetNativeTransmogLook(existingSave, dualAxe) == NativeLookOriginal,
            "Existing battleaxe registrations still apply only to the original weapon");
        var greatswordLook = pairs.Single(pair => pair.Target == greatsword).Look;
        AllowCrossFamilyWeaponLooks = true;
        TestCoinPrice = 0;
        try
        {
            Check(TryApplyNativeTransmog(player, dualAxe, greatswordLook.Id, out _, 0) &&
                  GetNativeTransmogLook(player, dualAxe) == greatswordLook.Id &&
                  GetNativeTransmogLook(player, greatsword) == greatswordLook.Id &&
                  !IsNativeTransmogCompatible(pairs.Single(p => NativeAppearanceFamily(p.Target) == "axe").Target, battleaxe.Look),
                "Cross-family payment changes the target dualaxe slot; 1H and 2H axes retain their physical-hand restrictions");
        }
        finally { AllowCrossFamilyWeaponLooks = false; TestCoinPrice = 1; }
        Check(TryApplyNativeTransmog(player, dualAxe, NativeLookOriginal, out _, 0) &&
              GetNativeTransmogLook(player, dualAxe) == NativeLookOriginal &&
              GetNativeTransmogLook(player, battleaxe.Target) == battleaxe.Look.Id &&
              GetNativeTransmogLook(player, pickaxe) == pickaxeLook.Id && coins.m_stack == 1,
            "Restoring the paired axes preserves the battleaxe and pickaxe registrations");
        Check(TrySetNativeAppearanceAdminGrants(player, false, out _) &&
              !IsNativeTransmogAcquired(player, pendant.Id) && GetNativeTransmogLook(player, trinket) == pendant.Id,
            "Revoking a trinket grant preserves the paid registration");
        Check(CanHideNativeTransmog(utility) && CanHideNativeTransmog(trinket) &&
              TryApplyNativeTransmog(player, utility, NativeLookHidden, out _, 0) &&
              TryApplyNativeTransmog(player, utility, NativeLookOriginal, out _, 0) &&
              GetNativeTransmogLook(player, trinket) == pendant.Id && coins.m_stack == 1,
            "Hiding and restoring one accessory is free and leaves the other slot intact");

        Console.WriteLine("Extended equipment families, wearable models, acquisitions, grants, payments and registration reload passed.");
    }
}
