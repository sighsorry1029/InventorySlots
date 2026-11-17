using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using Pose = ItemDrop.ItemData.AnimationState;
using Skill = Skills.SkillType;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestModWeaponFamilies()
    {
        static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }
        var db = ObjectDB.instance;
        db.m_items.Clear();
        InvalidateNativeTransmogCatalog();
        var player = Player.m_localPlayer = new Player();
        ItemData Weapon(string id, ItemType type, Skill skill, Pose pose, ItemType mount)
        {
            var item = new ItemData { Id = id };
            var shared = item.m_shared;
            shared.m_name = "$" + id;
            shared.m_itemType = type;
            shared.m_skillType = skill;
            shared.m_animationState = pose;
            shared.m_attachOverride = mount;
            item.m_dropPrefab = new GameObject(id, new ItemDrop { m_itemData = item });
            if (pose is not (Pose.DualAxes or Pose.Knives)) item.m_dropPrefab.transform.Add("attach", rendered: true);
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }

        var spear = Weapon("SpearFlint", ItemType.OneHandedWeapon, Skill.Spears, Pose.OneHanded, ItemType.TwoHandedWeapon);
        var warpike = Weapon("WarpikeBone_TW", ItemType.OneHandedWeapon, Skill.Spears, Pose.OneHanded, ItemType.TwoHandedWeapon);
        var secondPike = Weapon("WarpikeElder_TW", ItemType.OneHandedWeapon, Skill.Spears, Pose.OneHanded, ItemType.TwoHandedWeapon);
        warpike.m_shared.m_attack.m_attackAnimation = secondPike.m_shared.m_attack.m_attackAnimation = "WarpikeMain";
        secondPike.m_shared.m_secondaryAttack.m_attackAnimation = "spear_throw";
        Check(IsNativeTransmogCompatible(warpike, secondPike) && !IsNativeTransmogCompatible(warpike, spear) &&
            !IsNativeTransmogCompatible(spear, warpike), "The primary move separates warpikes even if their secondary changes");
        string previous = "InventorySlots.Appearance.slots.v1.onehand.spear";
        player.m_customData[previous] = warpike.Id + "\n" + secondPike.Id;
        Check(GetNativeTransmogLook(player, warpike) == secondPike.Id && !player.m_customData.ContainsKey(previous),
            "An existing warpike registration moves into its independent slot");
        SaveNativeTransmogRegistration(player, spear, spear.Id, "SpearBronze");
        SaveNativeTransmogRegistration(player, warpike, warpike.Id, NativeLookOriginal);
        Check(GetNativeTransmogLook(player, spear) == "SpearBronze" && GetNativeTransmogLook(player, warpike) == NativeLookOriginal,
            "Original clears only the warpike registration, without reviving its pre-split field");
        var oldSave = new Player();
        oldSave.m_customData[previous] = spear.Id + "\n" + secondPike.Id;
        Check(GetNativeTransmogLook(oldSave, spear) == secondPike.Id &&
              oldSave.m_customData[previous] == spear.Id + "\n" + secondPike.Id && !IsNativeTransmogCompatible(spear, secondPike),
            "A regular spear keeps a saved cross-family look even when the current policy disallows its use");
        string missingPair = warpike.Id + "\nPikeFromOptionalMod";
        oldSave.m_customData[previous] = missingPair;
        Check(GetNativeTransmogLook(oldSave, warpike) == NativeLookOriginal && oldSave.m_customData[previous] == missingPair,
            "Missing optional equipment leaves the old registration recoverable");
        var latePike = Weapon("PikeFromOptionalMod", ItemType.OneHandedWeapon, Skill.Spears, Pose.OneHanded, ItemType.TwoHandedWeapon);
        latePike.m_shared.m_attack.m_attackAnimation = "WarpikeMain";
        InvalidateNativeTransmogCatalog();
        Check(GetNativeTransmogLook(oldSave, warpike) == latePike.Id,
            "An ObjectDB update rechecks a recovered optional warpike");

        var vanilla = Weapon("StaffSkeleton", ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, Pose.MagicItem, ItemType.Tool);
        var golem = Weapon("StaffGolem_TW", ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, Pose.MagicItem, ItemType.Shoulder);
        var shieldStaff = Weapon("StaffShield", ItemType.TwoHandedWeapon, Skill.BloodMagic, Pose.Staves, ItemType.Bow);
        Check(IsNativeTransmogCompatible(vanilla, golem) && IsNativeTransmogCompatible(golem, vanilla) &&
            UseOriginalSheathedAppearance(vanilla, golem) && UseOriginalSheathedAppearance(golem, vanilla) &&
            !UseOriginalSheathedAppearance(golem, golem) && !IsNativeTransmogCompatible(vanilla, shieldStaff),
            "Left blood foci share their hand look and retain the original back only across distinct mounts");

        ItemData Pair(string id, Skill skill, Pose pose, ItemType mount, bool mirror)
        {
            var item = Weapon(id, ItemType.TwoHandedWeapon, skill, pose, mount);
            var root = item.m_dropPrefab!.transform;
            root.Add(mirror ? "attach_back" : "attach_skin", rendered: true);
            root.Add("attach", rendered: true);
            if (mirror) ArmoryMirrorHashes.Add(id.GetStableHashCode());
            return item;
        }
        var scimitar = Pair("DualSwordScimitar_TW", Skill.Swords, Pose.DualAxes, ItemType.TwoHandedWeaponLeft, false);
        var swords = Pair("VADual_SwordBronze", Skill.Swords, Pose.DualAxes, ItemType.OneHandedWeapon, true);
        var clubs = Pair("VADual_Club", Skill.Clubs, Pose.DualAxes, ItemType.OneHandedWeapon, true);
        var maces = Pair("VADual_MaceIron", Skill.Clubs, Pose.DualAxes, ItemType.OneHandedWeapon, true);
        var knives = Pair("DualKnifeIron_TW", Skill.Knives, Pose.Knives, ItemType.Tool, false);
        var daggers = Pair("VAdagger_iron_2h", Skill.Knives, Pose.Knives, ItemType.Tool, false);
        var berserk = Pair("AxeBerzerkrNature", Skill.Axes, Pose.DualAxes, ItemType.Shield, false);
        var demonic = Pair("DualAxeDemonic_TW", Skill.Axes, Pose.DualAxes, ItemType.TwoHandedWeaponLeft, false);
        var scythe = Pair("DualScytheBloodthirst_TW", (Skill)78903, Pose.DualAxes, ItemType.TwoHandedWeaponLeft, false);
        var customPair = Pair("OtherCustomPair", (Skill)78903, Pose.DualAxes, ItemType.TwoHandedWeaponLeft, false);
        Check(NativeAppearanceFamily(scimitar) == "dualsword" && NativeAppearanceFamily(clubs) == "dualclub" &&
              NativeAppearanceFamily(maces) == "dualclub" && NativeAppearanceFamily(knives) == "dualknife",
            "Mirrored and skinned paired prefabs use the same public family identifiers");
        Check(GetSpecialWeaponGroupId(scythe) == "dualaxe" && NativeAppearanceFamily(scythe) == "dualaxe" && !IsNativeTransmogTarget(customPair) &&
              ReferenceEquals(NativeTransmogSlot(scythe), NativeTransmogSlot(berserk)) &&
              IsNativeTransmogCompatible(scythe, demonic) && IsNativeTransmogCompatible(demonic, berserk) &&
              IsNativeTransmogCompatible(berserk, scythe) && !IsNativeTransmogCompatible(scythe, swords) &&
              UseOriginalSheathedAppearance(berserk, scythe) && !UseOriginalSheathedAppearance(scythe, demonic),
            "Warfare scythes and demonic axes share the native dualaxe slot under same-family policy");
        var template = scythe.Clone();
        template.m_dropPrefab = null;
        Check(NativeAppearanceFamily(template, scythe.m_dropPrefab) == "dualaxe", "ObjectDB templates use their canonical prefab name");
        var scythePrefab = scythe.m_dropPrefab;
        scythe.m_dropPrefab = null;
        Check(GetSpecialWeaponGroupId(scythe) == "dualaxe" && GetSpecialWeaponGroupId(template) == null,
            "Crafting recognizes the exact Warfare template even when the recipe's item has no drop prefab");
        scythe.m_dropPrefab = scythePrefab;
        AllowCrossFamilyWeaponLooks = true;
        var heavySword = Weapon("TestGreatsword", ItemType.TwoHandedWeapon, Skill.Swords, Pose.Greatsword, ItemType.None);
        try
        {
            Check(IsNativeTransmogCompatible(scythe, heavySword) && IsNativeTransmogCompatible(heavySword, scythe),
                "Cross-family policy admits the actual skinned scythe and ordinary heavy sword");
        }
        finally { AllowCrossFamilyWeaponLooks = false; }
        TestAppearanceFamilies[customPair.Id] = "dualaxe";
        TestAppearanceFamilies[heavySword.Id] = "dualaxe";
        try
        {
            Check(GetSpecialWeaponGroupId(customPair) == null && NativeAppearanceFamily(customPair) == "dualaxe" &&
                  NativeAppearanceFamily(customPair, useOverrides: false) == null &&
                  IsNativeTransmogCompatible(customPair, berserk) && !IsNativeTransmogTarget(heavySword),
                "Explicit families admit a verified custom pair but cannot turn a single held model into a pair");
            SaveNativeTransmogRegistration(player, customPair, customPair.Id, scythe.Id);
            Check(player.m_customData["InventorySlots.Appearance.slots.v1.twohand.right.dualaxe"] == customPair.Id + "\n" + scythe.Id,
                "An overridden family keeps one registration in the existing per-character slot");
        }
        finally { TestAppearanceFamilies.Clear(); }
        Check(IsNativeTransmogCompatible(scimitar, swords) && IsNativeTransmogCompatible(swords, scimitar) &&
            IsNativeTransmogCompatible(clubs, maces) && IsNativeTransmogCompatible(knives, daggers) &&
            !IsNativeTransmogCompatible(scimitar, maces) && !IsNativeTransmogCompatible(swords, knives),
            "Each verified paired family can exchange looks in both rendering layouts without sharing another family's slot");
        maces.m_shared.m_secondaryAttack.m_attackOriginJoint = "Head";
        clubs.m_dropPrefab!.transform.GetChild(1).Add("Head");
        Check(!IsNativeTransmogCompatible(maces, clubs), "A mirrored candidate cannot shadow a real weapon's secondary attack origin");
        var unknown = Pair("UnregisteredMirror", Skill.Swords, Pose.DualAxes, ItemType.OneHandedWeapon, true);
        Check(IsNativeTransmogCompatible(scimitar, unknown), "A registered mirror uses the cached structural layout");
        ArmoryMirrorHashes.Remove(unknown.Id.GetStableHashCode());
        Check(!IsNativeTransmogTarget(unknown) && !IsNativeTransmogCompatible(swords, unknown),
            "A plain model without an active left mirror cannot be selected as a pair");
        daggers.m_dropPrefab = null;
        Check(GetAllNativeAppearanceLooks().Any(item => item.Id == daggers.Id && item.m_dropPrefab != null),
            "A paired template can enter the catalog before ItemDrop.Awake assigns its prefab");

        var modSkill = (Skill)78901;
        var newWeapon = Weapon("ModBlade", ItemType.TwoHandedWeapon, modSkill, Pose.Greatsword, ItemType.None);
        var otherBlade = Weapon("ModHook", ItemType.TwoHandedWeapon, modSkill, Pose.Scythe, ItemType.None);
        var otherSkill = Weapon("ModMallet", ItemType.TwoHandedWeapon, (Skill)78902, Pose.Greatsword, ItemType.None);
        var otherHand = Weapon("ModLeftBlade", ItemType.TwoHandedWeaponLeft, modSkill, Pose.Greatsword, ItemType.None);
        Check(GetAllNativeAppearanceLooks().Any(item => item.Id == newWeapon.Id) &&
              IsNativeTransmogCompatible(newWeapon, otherBlade) && !IsNativeTransmogCompatible(newWeapon, otherSkill),
            "Unknown mod skills enter the default catalog and ordinary weapons sharing a custom skill can exchange looks");
        SaveNativeTransmogRegistration(player, newWeapon, newWeapon.Id, otherBlade.Id);
        SaveNativeTransmogRegistration(player, otherSkill, otherSkill.Id, "OtherMalletLook");
        SaveNativeTransmogRegistration(player, otherHand, otherHand.Id, "OtherLeftLook");
        var reloaded = new Player { m_customData = new(player.m_customData) };
        Check(GetNativeTransmogLook(reloaded, newWeapon.Clone()) == otherBlade.Id, "Custom weapon slot survives a reload");
        SaveNativeTransmogRegistration(reloaded, otherBlade, otherBlade.Id, newWeapon.Id);
        Check(GetNativeTransmogLook(reloaded, newWeapon) == NativeLookOriginal &&
              GetNativeTransmogLook(reloaded, otherBlade.Clone()) == newWeapon.Id &&
              GetNativeTransmogLook(reloaded, otherSkill) == "OtherMalletLook" && GetNativeTransmogLook(reloaded, otherHand) == "OtherLeftLook",
            "Each custom hand and skill has one independent slot, including when two targets use different grips");

        var club = Weapon("TestClub", ItemType.OneHandedWeapon, Skill.Clubs, Pose.OneHanded, ItemType.None);
        var axe = Weapon("TestAxe", ItemType.OneHandedWeapon, Skill.Axes, Pose.OneHanded, ItemType.None);
        SaveNativeTransmogRegistration(player, axe, axe.Id, "OtherAxeLook");
        TestAppearanceFamilies[axe.Id] = "club";
        try
        {
            Check(NativeAppearanceFamily(axe) == "club" && ReferenceEquals(NativeTransmogSlot(axe), NativeTransmogSlot(club)) &&
                  IsNativeTransmogCompatible(club, axe) && IsNativeTransmogCompatible(axe, club) &&
                  GetNativeTransmogLook(player, axe) == NativeLookOriginal,
                "Family overrides affect strict mode on both sides without moving an old registration");
        }
        finally { TestAppearanceFamilies.Clear(); }
        Check(GetNativeTransmogLook(player, axe) == "OtherAxeLook", "The old registration is intact after an override is removed");
        player.Equipped.Add(club);
        player.GetInventory().Items.Add(club);
        var coins = new ItemData { Id = "Coins", m_stack = 3, m_gridPos = new(1, 0) };
        player.GetInventory().Items.Add(coins);
        TestCoinPrice = 1;
        RememberPickup(player, axe);
        Check(!TryApplyNativeTransmog(player, club, axe.Id, out _, 1) && coins.m_stack == 3,
            "Same-family mode rejects cross-family purchases without spending coins");
        AllowCrossFamilyWeaponLooks = true;
        try
        {
            Check(TryApplyNativeTransmog(player, club, axe.Id, out _, 1) && GetNativeTransmogLook(player, club) == axe.Id &&
                  coins.m_stack == 2, "Free mode applies a known compatible grip and charges once");
            var registration = GetNativeTransmogRegistrationToken(player, club);
            AllowCrossFamilyWeaponLooks = false;
            Check(!IsNativeTransmogCompatible(club, axe) && !TryApplyNativeTransmog(player, club, axe.Id, out _) &&
                  GetNativeTransmogRegistrationToken(player, club) == registration && coins.m_stack == 2,
                "Tightening policy preserves the paid pair but rejects reapplying it");
            AllowCrossFamilyWeaponLooks = true;
            Check(IsNativeTransmogCompatible(club, axe) && TryApplyNativeTransmog(player, club, axe.Id, out _) && coins.m_stack == 2,
                "Restoring the free policy re-enables the stored look without another charge");
        }
        finally { AllowCrossFamilyWeaponLooks = false; }
        Console.WriteLine("Mod weapon families, shared registration slots and changing weapon policies passed.");
    }
}
