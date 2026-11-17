using ItemData = ItemDrop.ItemData;
using ItemType = ItemDrop.ItemData.ItemType;
using Animation = ItemDrop.ItemData.AnimationState;
using Skill = Skills.SkillType;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    internal static void TestHandAppearances()
    {
        static void Check(bool value, string label)
        {
            if (!value) throw new Exception(label);
        }

        var db = ObjectDB.instance;
        db.m_items.Clear();
        db.m_recipes.Clear();
        var player = Player.m_localPlayer = new Player();
        var bag = player.GetInventory().Items;
        Game.instance = null;
        TestCoinPrice = 2;

        ItemData Register(string id, ItemType type, Skill skill, Animation animation)
        {
            var item = new ItemData { Id = id };
            item.m_shared.m_itemType = type;
            item.m_shared.m_skillType = skill;
            item.m_shared.m_animationState = animation;
            item.m_shared.m_name = "$" + id;
            item.m_dropPrefab = new GameObject(id, new ItemDrop { m_itemData = item });
            item.m_dropPrefab.transform.Add("attach", rendered: true);
            db.m_items.Add(item.m_dropPrefab);
            return item;
        }

        ItemData Carry(ItemData template)
        {
            var item = template.Clone();
            item.m_gridPos = new(bag.Count, 0);
            bag.Add(item);
            return item;
        }

        var sword = Carry(Register("IronSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded));
        var axe = Carry(Register("IronAxe", ItemType.OneHandedWeapon, Skill.Axes, Animation.OneHanded));
        var shield = Carry(Register("WoodShield", ItemType.Shield, Skill.Blocking, Animation.Shield));
        var swordLook = Register("BronzeSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        var axeLook = Register("BronzeAxe", ItemType.OneHandedWeapon, Skill.Axes, Animation.OneHanded);
        var shieldLook = Register("IronShield", ItemType.Shield, Skill.Blocking, Animation.Shield);
        var wrongGrip = Register("WrongGrip", ItemType.OneHandedWeapon, Skill.Swords, Animation.DualAxes);
        var wrongMount = Register("WrongMount", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        wrongMount.m_shared.m_attachOverride = ItemType.Bow;
        var tool = Register("Hammer", ItemType.Tool, Skill.Clubs, Animation.OneHanded);
        var stacked = Register("StackedSword", ItemType.OneHandedWeapon, Skill.Swords, Animation.OneHanded);
        stacked.m_shared.m_maxStackSize = 5;
        var knife = Register("KnifeFlint", ItemType.OneHandedWeapon, Skill.Knives, Animation.Unarmed);
        var knifeLook = Register("KnifeBlackMetal", ItemType.OneHandedWeapon, Skill.Knives, Animation.Unarmed);
        knife.m_shared.m_attachOverride = knifeLook.m_shared.m_attachOverride = ItemType.Tool;
        var twins = Register("KnifeSkollAndHati", ItemType.TwoHandedWeapon, Skill.Knives, Animation.Knives);
        var spear = Register("SpearFlint", ItemType.OneHandedWeapon, Skill.Spears, Animation.OneHanded);
        var spearLook = Register("SpearElderbark", ItemType.OneHandedWeapon, Skill.Spears, Animation.OneHanded);
        spear.m_shared.m_attachOverride = spearLook.m_shared.m_attachOverride = ItemType.TwoHandedWeapon;
        var coins = Carry(Register("Coins", ItemType.Other, Skill.None, Animation.Unarmed));
        coins.m_stack = 10;
        InvalidateNativeTransmogCatalog();

        IEnumerable<ItemData> Compatible(ItemData target) =>
            GetAllNativeAppearanceLooks().Where(look => target.Id != look.Id && IsNativeTransmogCompatible(target, look));
        player.Equipped.UnionWith(new[] { sword, shield });
        Check(Compatible(sword).Select(NativeTransmogKey).ToHashSet().SetEquals(new[] { swordLook.Id, wrongMount.Id }) &&
            UseOriginalSheathedAppearance(sword, wrongMount),
            "A visible same-family sword can have a different back mount and retain the original sheathed model");
        Check(Compatible(shield).Select(NativeTransmogKey).SequenceEqual(new[] { shieldLook.Id }) &&
            !IsNativeTransmogTarget(tool), "Shields form a separate family and general tools stay out of the catalog");
        Check(Compatible(knife).Select(NativeTransmogKey).SequenceEqual(new[] { knifeLook.Id }) &&
            !IsNativeTransmogTarget(twins), "Vanilla single knives with unarmed pose and Tool mount can exchange looks; paired knives cannot");
        Check(Compatible(spear).Select(NativeTransmogKey).SequenceEqual(new[] { spearLook.Id }),
            "Vanilla one-handed spears can share their two-handed back mount");
        Check(!TryApplyNativeTransmog(player, sword, swordLook.Id, out _, 2),
            "A weapon source must have been acquired before purchase");
        foreach (var source in new[] { swordLook, axeLook, shieldLook, wrongGrip, wrongMount }) RememberPickup(player, source);
        foreach (var invalid in new[] { axeLook.Id, shieldLook.Id, wrongGrip.Id, NativeLookHidden })
            Check(!TryApplyNativeTransmog(player, sword, invalid, out _), "Rejected weapon look " + invalid);
        Check(!TryApplyNativeTransmog(player, shield, NativeLookHidden, out _) && coins.m_stack == 10,
            "Rejecting an incompatible or hidden hand look does not charge the player");
        string swordQuote = GetNativeTransmogRegistrationToken(player, sword);
        player.Equipped.Remove(sword);
        player.Equipped.Add(axe);
        Check(TryApplyNativeTransmog(player, axe, axeLook.Id, out _, 2), "The equipped axe can acquire its own look");
        player.Equipped.Remove(axe);
        player.Equipped.Add(sword);
        Check(TryApplyNativeTransmog(player, sword, swordLook.Id, out _, 2, swordQuote) &&
            TryApplyNativeTransmog(player, shield, shieldLook.Id, out _, 2) && coins.m_stack == 4,
            "An axe registration must not invalidate the sword quote; sword, axe and shield each charge once");
        var saved = new Player { m_customData = new(player.m_customData) };
        Check(GetNativeTransmogLook(saved, sword.Clone()) == swordLook.Id &&
            GetNativeTransmogLook(saved, shield.Clone()) == shieldLook.Id &&
            GetNativeTransmogLook(saved, axe.Clone()) == axeLook.Id && GetNativeTransmogLook(new Player(), axe) == NativeLookOriginal,
            "Registered models persist per family and per character across copies");
        Check(TryApplyNativeTransmog(player, sword, NativeLookOriginal, out _, 0) &&
            GetNativeTransmogLook(player, axe) == axeLook.Id && GetNativeTransmogLook(player, shield) == shieldLook.Id &&
            GetNativeTransmogLook(player, sword) == NativeLookOriginal && coins.m_stack == 4,
            "Restoring the sword must preserve the shield and axe and cost no coins");

        var invisible = new ItemData { Id = "NoHeldAxe", m_shared = axeLook.m_shared };
        invisible.m_dropPrefab = new GameObject(invisible.Id, new ItemDrop { m_itemData = invisible });
        invisible.m_dropPrefab.transform.Add("attach_back", rendered: true);
        db.m_items.Add(invisible.m_dropPrefab);
        AllowCrossFamilyWeaponLooks = true;
        try
        {
            Check(Compatible(sword).Contains(axeLook) && !Compatible(sword).Contains(shieldLook) &&
                !GetAllNativeAppearanceLooks().Contains(invisible) && !IsNativeTransmogCompatible(sword, invisible),
                "A different melee family can supply a look; shields and a back-only prefab cannot dress the sword");
        }
        finally { AllowCrossFamilyWeaponLooks = false; }

        ItemData NewShield(string id, float parryBonus)
        {
            var item = Register(id, ItemType.Shield, Skill.Blocking, Animation.Shield);
            item.m_shared.m_timedBlockBonus = parryBonus;
            RememberPickup(player, item);
            return item;
        }

        var tower = Carry(NewShield("Tower", 1f));
        var towerLook = NewShield("OtherTower", 0f);
        var buckler = Carry(NewShield("Buckler", 2.5f));
        var bucklerLook = NewShield("OtherBuckler", 2.01f);
        var secondBuckler = Carry(NewShield("SecondBuckler", 3f));
        var medium = NewShield("TwoTimesShield", 2f);
        Check(NativeAppearanceFamily(tower) == "towershield" && NativeAppearanceFamily(towerLook) == "towershield" &&
              NativeAppearanceFamily(bucklerLook) == "buckler" && NativeAppearanceFamily(medium) == "shield",
            "Shield families use the vanilla parry-capable threshold and the strict above-two buckler threshold");
        var modifiedBuckler = buckler.Clone();
        modifiedBuckler.m_shared = new ItemData.SharedData { m_itemType = ItemType.Shield, m_timedBlockBonus = 1 };
        Check(NativeAppearanceFamily(modifiedBuckler) == "buckler", "Changing an equipped copy's stats preserves the base prefab's shield family");
        TestCoinPrice = 0;
        player.Equipped.UnionWith(new[] { tower, buckler, secondBuckler });
        Check(TryApplyNativeTransmog(player, buckler, bucklerLook.Id, out _, 0) &&
              TryApplyNativeTransmog(player, tower, towerLook.Id, out _, 0) &&
              GetNativeTransmogLook(player, secondBuckler) == NativeLookOriginal &&
              GetNativeTransmogLook(player, buckler) == bucklerLook.Id && GetNativeTransmogLook(player, shield) == shieldLook.Id,
            "Equipping another shield does not overwrite the buckler, standard shield or tower registration");
        var subtypes = new[] { (Target: shield, Look: medium), (Target: buckler, Look: bucklerLook), (Target: tower, Look: towerLook) };
        var jointedLook = NewShield("ShieldWithStrikeOrigin", 1.5f);
        jointedLook.m_dropPrefab!.transform.GetChild(0).Add("ShieldStrike");
        var backOnlyLook = new ItemData { Id = "BackOnlyTower", m_shared = towerLook.m_shared };
        backOnlyLook.m_dropPrefab = new GameObject(backOnlyLook.Id, new ItemDrop { m_itemData = backOnlyLook });
        backOnlyLook.m_dropPrefab.transform.Add("attach_back", rendered: true);
        TestCoinPrice = 1;
        try
        {
            foreach (bool allow in new[] { false, true })
            {
                AllowCrossFamilyWeaponLooks = allow;
                foreach (var target in subtypes)
                    foreach (var candidate in subtypes)
                        Check(IsNativeTransmogCompatible(target.Target, candidate.Look) == (allow || target == candidate),
                            $"Unexpected shield compatibility for {target.Target.Id} and {candidate.Look.Id} with cross-family set to {allow}");
            }
            tower.m_shared.m_secondaryAttack.m_attackOriginJoint = "ShieldStrike";
            Check(!IsNativeTransmogCompatible(tower, jointedLook) && IsNativeTransmogCompatible(tower, medium) &&
                  !IsNativeTransmogCompatible(buckler, backOnlyLook) && !IsNativeTransmogCompatible(buckler, axeLook) &&
                  !IsNativeTransmogCompatible(sword, towerLook),
                "Cross-family shields still require a visible shield model and preserve the original secondary attack joint");
            Check(TryApplyNativeTransmog(player, buckler, towerLook.Id, out _, 1) && coins.m_stack == 3 &&
                  GetNativeTransmogLook(player, buckler) == towerLook.Id && GetNativeTransmogLook(player, tower) == towerLook.Id &&
                  GetNativeTransmogLook(player, shield) == shieldLook.Id,
                "Purchasing a tower look for a buckler updates only the buckler registration");
            string paid = GetNativeTransmogRegistrationToken(player, buckler);
            AllowCrossFamilyWeaponLooks = false;
            Check(!TryApplyNativeTransmog(player, buckler, towerLook.Id, out _) &&
                  GetNativeTransmogRegistrationToken(player, buckler) == paid && coins.m_stack == 3,
                "Disabling cross-family hides the combination and retains the paid registration");
            AllowCrossFamilyWeaponLooks = true;
            Check(TryApplyNativeTransmog(player, buckler, towerLook.Id, out _) && coins.m_stack == 3,
                "Enabling cross-family restores the paid shield look without a second charge");
        }
        finally { AllowCrossFamilyWeaponLooks = false; TestCoinPrice = 0; }
        Check(TryApplyNativeTransmog(player, secondBuckler, bucklerLook.Id, out _, 0) &&
              GetNativeTransmogLook(player, buckler) == NativeLookOriginal &&
              GetNativeTransmogLook(player, secondBuckler) == bucklerLook.Id &&
              GetNativeTransmogLook(player, tower) == towerLook.Id && GetNativeTransmogLook(player, shield) == shieldLook.Id,
            "Confirming another buckler replaces only the target prefab in the buckler slot");
        TestAppearanceFamilies[bucklerLook.Id] = "shield";
        TestAppearanceFamilies[tower.Id] = "sledge";
        TestAppearanceFamilies[sword.Id] = "buckler";
        try
        {
            Check(IsNativeTransmogCompatible(shield, bucklerLook) && !IsNativeTransmogCompatible(buckler, bucklerLook) &&
                  !IsNativeTransmogTarget(tower) && !IsNativeTransmogTarget(sword),
                "Admins can reclassify a shield within the three shield families; a weapon cannot impersonate a shield or vice versa");
        }
        finally { TestAppearanceFamilies.Clear(); }

        Console.WriteLine("Hand appearance compatibility, acquisition, independent saves and payments passed.");
    }
}
