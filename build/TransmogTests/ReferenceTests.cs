using UnityEngine;
using ItemType = ItemDrop.ItemData.ItemType;
using Skill = Skills.SkillType;

internal class ZNet
{
    internal static ZNet? instance;
    internal bool Host;
    internal bool IsServer() => Host;
}

namespace InventorySlots
{
    public sealed partial class InventorySlotsPlugin
    {
        private static readonly int[] _transmogPrices = { 10, 20, 30 };
        private static readonly Dictionary<string, NativeTransmogPricing.Override> _transmogOverrides = new();
        private sealed class ReferencePrice { internal int Value => 50; }
        private static readonly ReferencePrice _nativeUnclassifiedPrice = new();
        private static string ConfigDirectoryPath = "";
        private const string DefaultTransmogYaml = "# Example\n";
        private static readonly string? _appliedTransmogYaml = null;
        private static bool UsesVanillaContainerProtocol;
        private static class ConfigSync { internal static bool IsSourceOfTruth = true; }
        private static int _localRuleLoads;
        private static void ReloadNativeTransmogYaml() => _localRuleLoads++;
        private static string _verifiedLocalTransmogYaml = DefaultTransmogYaml;
        private sealed class ReferenceSync { internal void AssignLocalValue(string yaml) { } }
        private static readonly ReferenceSync _syncedTransmogYaml = new();
        private static bool ApplyNativeTransmogYaml(string yaml, ObjectDB db) => true;

        internal static void TestNativeAppearanceReference()
        {
            static void Check(bool valid, string label)
            {
                if (!valid) throw new Exception(label);
            }
            var db = ObjectDB.instance;
            db.m_items.Clear();
            db.m_recipes.Clear();
            TestAppearanceFamilies.Clear();
            TestMaterials.Clear();
            _transmogOverrides.Clear();
            ResourceTierByToken.Clear();
            CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
            NativeTransmogMaterialPercent = 10;
            Player.m_localPlayer = null!;
            var rig = new GameObject("Player");
            rig.transform.Add("Hips");
            Game.instance = new Game { m_playerPrefab = rig };
            ZNetScene.instance = new ZNetScene();
            ZNet.instance = new ZNet();
            Time.realtimeSinceStartup = 5;

            ItemDrop Register(string id, ItemType type, int tier)
            {
                var drop = new ItemDrop();
                drop.m_itemData.Id = id;
                drop.m_itemData.m_shared.m_itemType = type;
                drop.m_itemData.m_shared.m_name = id;
                var obj = new GameObject(id, drop);
                db.m_items.Add(obj);
                if (tier != int.MinValue) ResourceTierByToken[id] = tier;
                return drop;
            }
            var ore = Register("Ore", ItemType.Other, 1);
            var resin = Register("Resin", ItemType.Other, 0);
            Register("Coins", ItemType.Other, int.MinValue);
            Register("LateHelm", ItemType.Helmet, 2);
            var mapped = Register("ZHelm", ItemType.Helmet, 0);
            var first = Register("AHelm", ItemType.Helmet, int.MinValue);
            var foundryChest = Register("ArmorDeepNorthHeavyChest", ItemType.Chest, int.MinValue);
            var gold = Register("Gold", ItemType.Other, 2);
            Recipe DisabledRecipe(ItemDrop output) => new()
            {
                m_enabled = false, m_item = output,
                m_resources = new[] { new Piece.Requirement { m_resItem = gold, m_amount = 10 } }
            };
            db.m_recipes.Add(DisabledRecipe(mapped));
            var disabledFirst = DisabledRecipe(first);
            db.m_recipes.Add(disabledFirst);
            db.m_recipes.Add(new Recipe
            {
                m_item = first, m_resources = new[]
                {
                    new Piece.Requirement { m_resItem = ore, m_amount = 15 },
                    new Piece.Requirement { m_resItem = resin, m_amount = 1 }
                }
            });
            var mold = Register("MoldArmorGoldChest", ItemType.Other, 2);
            var trophy = Register("TrophyDeer", ItemType.Trophy, 0);
            var upgrader = Register("Upgrader7Armor", ItemType.Other, 2);
            db.m_recipes.Add(new Recipe
            {
                m_item = foundryChest, m_noCraftOnlyUpgrade = true,
                m_resources = new[]
                {
                    new Piece.Requirement { m_resItem = gold, m_amount = 20, m_amountPerLevel = 15 },
                    new Piece.Requirement { m_resItem = mold, m_amount = 1 },
                    new Piece.Requirement { m_resItem = trophy, m_amount = 1 },
                    new Piece.Requirement { m_resItem = upgrader, m_amount = 1, m_upgraderResource = true },
                    new Piece.Requirement { m_resItem = Register("UpgradeOre", ItemType.Other, 5), m_amountPerLevel = 3 }
                }
            });
            var noIcon = Register("NoIcon", ItemType.Helmet, int.MinValue);
            noIcon.m_itemData.m_shared.m_icons = Array.Empty<object>();
            Register("EmptySprites", ItemType.Tool, int.MinValue).m_itemData.m_shared.m_icons = new object[2];
            Register("FW_InvisibleHelm", ItemType.Helmet, int.MinValue).m_itemData.m_shared.m_icons = null!;
            var variant = Register("VariantIcon", ItemType.Helmet, int.MinValue);
            variant.m_itemData.m_shared.m_icons = new object[] { null!, new object() };
            db.m_recipes.Add(DisabledRecipe(variant));
            Register("CapeTest", ItemType.Shoulder, 0);
            Register("HelmetDverger", ItemType.Helmet, 1);
            Register("FW_TestHelm", ItemType.Helmet, 1);
            Register("SP_TestHelm", ItemType.Helmet, 1);
            Register("fw_TestHelm", ItemType.Helmet, 1);
            Register("HipBelt", ItemType.Utility, int.MinValue);
            db.GetItemPrefab("HipBelt")!.transform.Add("attach_Hips", rendered: true);
            Register("NoMesh", ItemType.Utility, int.MinValue);
            string modFamily = FormattableString.Invariant($"weapon.{(int)ItemType.TwoHandedWeapon}.78902.0");
            string otherModFamily = FormattableString.Invariant($"weapon.{(int)ItemType.TwoHandedWeapon}.78901.0");
            var weapons = new (string Id, ItemType Type, Skill Skill, float Parry, string Family)[]
            {
                ("AxeStone", ItemType.OneHandedWeapon, Skill.Axes, 1.5f, "axe"),
                ("Battleaxe", ItemType.TwoHandedWeapon, Skill.Axes, 1.5f, "battleaxe"),
                ("MaceBronze", ItemType.OneHandedWeapon, Skill.Clubs, 1.5f, "club"),
                ("SledgeWood", ItemType.TwoHandedWeapon, Skill.Clubs, 1.5f, "sledge"),
                ("SwordIron", ItemType.OneHandedWeapon, Skill.Swords, 1.5f, "sword"),
                ("SwordIronFire", ItemType.OneHandedWeapon, Skill.Swords, 1.5f, "sword"),
                ("THSwordKrom", ItemType.TwoHandedWeapon, Skill.Swords, 1.5f, "greatsword"),
                ("ShieldBronzeBuckler", ItemType.Shield, Skill.Blocking, 2.5f, "buckler"),
                ("ShieldWood", ItemType.Shield, Skill.Blocking, 2f, "shield"),
                ("ShieldWoodTower", ItemType.Shield, Skill.Blocking, 1f, "towershield"),
                ("ModMallet", ItemType.TwoHandedWeapon, (Skill)78902, 1.5f, modFamily),
                ("ModBlade", ItemType.TwoHandedWeapon, (Skill)78901, 1.5f, otherModFamily),
                ("BowHuntsman", ItemType.Bow, Skill.Bows, 1.5f, "bow"),
                ("CrossbowArbalest", ItemType.Bow, Skill.Crossbows, 1.5f, "crossbow"),
                ("StaffFireball", ItemType.TwoHandedWeapon, Skill.ElementalMagic, 1.5f, "elementalmagic"),
                ("StaffSkeleton", ItemType.TwoHandedWeaponLeft, Skill.BloodMagic, 1.5f, "bloodmagic"),
            };
            foreach (var weapon in weapons)
            {
                var item = Register(weapon.Id, weapon.Type, 1).m_itemData;
                item.m_shared.m_skillType = weapon.Skill;
                item.m_shared.m_timedBlockBonus = weapon.Parry;
                db.GetItemPrefab(weapon.Id)!.transform.Add("attach", rendered: true);
            }
            InvalidateNativeTransmogCatalog();

            ConfigDirectoryPath = Directory.CreateTempSubdirectory("InventorySlots_reference_").FullName;
            string editable = Path.Combine(ConfigDirectoryPath, "Transmog.yml");
            string generated = Path.Combine(ConfigDirectoryPath, NativeTransmogReferenceFileName);
            try
            {
                const string editableRule = "AHelm: true, true, auto, coins=9";
                File.WriteAllText(editable, editableRule);
                void Tick() { Time.realtimeSinceStartup += 2; UpdateNativeTransmogReference(); }
                Tick(); Tick();
                Check(_localRuleLoads == 0 && !File.Exists(generated), "Connecting or waiting for a modded server never loads local rules");
                UsesVanillaContainerProtocol = true;
                ConfigSync.IsSourceOfTruth = false;
                Tick(); Tick();
                Check(_localRuleLoads == 0, "A synchronized server always owns its rules");
                ConfigSync.IsSourceOfTruth = true;
                Tick(); Tick();
                Check(_localRuleLoads == 1 && !File.Exists(generated), "Confirmed vanilla connection activates local rules without writing a reference");
                ZNet.instance.Host = true;
                Tick(); Tick();
                string contents = File.ReadAllText(generated);
                var rules = NativeTransmogPricing.ParseOverrides(contents);
                Check(rules["SwordIronFire"].LookEnabled && !rules["SwordIronFire"].RequireDiscovery && rules["SwordIron"].RequireDiscovery,
                    "The generated reference marks only the designated sword as discovery-free by default");
                Check(rules.Count == 11 + weapons.Length && rules["AHelm"].Materials!["Ore"] == 2 &&
                    rules["ZHelm"].Materials == null && rules["HipBelt"].Family == "utility", "Standalone host generation with no local player; recipe, no-recipe and bone attachment");
                Check(contents.Contains("AHelm: true, true, helmet, Ore:2, Coins:10  # recipe; coins=20") &&
                      contents.Contains("ArmorDeepNorthHeavyChest: true, true, chest, Gold:2  # upgrade-only base materials;") &&
                      rules["ArmorDeepNorthHeavyChest"].Materials!.Count == 1,
                    "Reference rows distinguish direct and upgrade-only sources and show eligible quality-one costs");
                Check(!rules["CapeTest"].LookEnabled && !rules["FW_TestHelm"].LookEnabled && !rules["SP_TestHelm"].LookEnabled &&
                      rules["fw_TestHelm"].LookEnabled && rules["FW_TestHelm"].RequireDiscovery,
                    "Default disabled looks stay copyable and follow exact case-sensitive IDs and prefixes");
                Check(!rules["HelmetDverger"].LookEnabled && rules["HelmetDverger"].RequireDiscovery,
                    "HelmetDverger defaults to false, true in the generated reference");
                foreach (var weapon in weapons)
                    Check(rules[weapon.Id].Family == weapon.Family &&
                          contents.Contains("# Group " + weapon.Family + Environment.NewLine),
                        $"The generated group and its copyable override row must identify {weapon.Id} as {weapon.Family}");
                Check(!contents.Contains("NoIcon") && !contents.Contains("EmptySprites") && !contents.Contains("FW_InvisibleHelm") &&
                      rules.ContainsKey("VariantIcon") && contents.Contains("# NoMesh: true, true, auto") && contents.Contains("skill="),
                    "Both supported and unsupported iconless entries are omitted, a later variant icon is sufficient, and other unsupported items give diagnostics");
                static string[] Groups(string text) => text.Split(Environment.NewLine)
                    .Where(line => line.StartsWith("# Group ", StringComparison.Ordinal))
                    .Select(line => line["# Group ".Length..]).ToArray();
                Check(Groups(contents).SequenceEqual(new[]
                    {
                        "sword", "greatsword", "axe", "battleaxe", "club", "sledge",
                        "buckler", "shield", "towershield", otherModFamily, modFamily, "bow", "crossbow",
                        "elementalmagic", "bloodmagic", "helmet", "chest", "cape", "utility", "unsupported"
                    }), "Host reference follows semantic family order in each major section, retains custom weapons and places diagnostics last");
                string[] helmIds = rules.Keys.Where(id => rules[id].Family == "helmet").ToArray();
                Check(helmIds.SequenceEqual(new[] { "ZHelm", "AHelm", "FW_TestHelm", "HelmetDverger", "SP_TestHelm", "fw_TestHelm", "LateHelm", "VariantIcon" }),
                    "Each family contains ascending resource tiers, unknown tiers last and ordinal prefab IDs within a tier");
                db.m_items.Reverse();
                Check(BuildNativeTransmogReference(db, rig) == contents, "Registration order does not change the exported text");
                Check(File.ReadAllText(editable) == editableRule, "Generated output preserves edited config");
                _nativeRecipeMaterialBlacklist = new("gOLd, OrE");
                TestMaterials["AHelm"] = new Dictionary<string, int> { ["Ore"] = 3, ["TrophyDeer"] = 1 };
                MarkNativeTransmogReferenceDirty();
                Tick(); Tick();
                string filtered = File.ReadAllText(generated);
                var filteredRules = NativeTransmogPricing.ParseOverrides(filtered);
                Check(filteredRules["ArmorDeepNorthHeavyChest"].Materials == null && filtered.Contains("# coin fallback:") &&
                    filteredRules["AHelm"].Materials!["Ore"] == 3 && filteredRules["AHelm"].Materials!["TrophyDeer"] == 1 &&
                    File.ReadAllText(editable) == editableRule, "The host exports coin fallback for filtered inference and the full explicit override");
                TestMaterials.Remove("AHelm");
                _nativeRecipeMaterialBlacklist = new("");
                foreach (var mode in new[] { NativeTransmogCostMode.Free, NativeTransmogCostMode.PoV })
                {
                    CurrentTransmogCostMode = mode;
                    MarkNativeTransmogReferenceDirty();
                    Tick(); Tick();
                    string fixedPrices = File.ReadAllText(generated);
                    var fixedRules = NativeTransmogPricing.ParseOverrides(fixedPrices);
                    Check(fixedPrices.Contains("# Cost Mode: " + mode) && fixedRules.Count == rules.Count &&
                        fixedRules["AHelm"].Materials == null && fixedRules["ArmorDeepNorthHeavyChest"].Materials == null &&
                        File.ReadAllText(editable) == editableRule, "Fixed costs leave copyable family rules independent of a recipe or currency");
                    if (mode == NativeTransmogCostMode.PoV)
                        Check(fixedPrices.Contains("PT_RuneOfGuise") && fixedPrices.Contains("unavailable"),
                            "The fixed rune reference names its currency and reports it unavailable when the prefab is missing");
                }
                CurrentTransmogCostMode = NativeTransmogCostMode.Materials;
                DefaultAppearanceRequiresDiscovery = false;
                _transmogOverrides["AHelm"] = NativeTransmogPricing.ParseOverrides(editableRule)["AHelm"];
                MarkNativeTransmogReferenceDirty();
                Tick(); Tick();
                var noDefault = NativeTransmogPricing.ParseOverrides(File.ReadAllText(generated));
                Check(noDefault["AHelm"].Coins == 9 && noDefault["AHelm"].Materials!["Coins"] == 5 &&
                    noDefault["AHelm"].Materials!["Ore"] == 2, "An explicit coin price changes the inferred share in the generated reference");
                Check(noDefault["AHelm"].RequireDiscovery && !noDefault["ZHelm"].RequireDiscovery &&
                    !noDefault["FW_TestHelm"].LookEnabled && !noDefault["FW_TestHelm"].RequireDiscovery &&
                    File.ReadAllText(editable) == editableRule, "Reference uses the current global default and preserves explicit prefab flags");
                _transmogOverrides.Remove("AHelm");
                DefaultAppearanceRequiresDiscovery = true;
                MarkNativeTransmogReferenceDirty();
                Tick(); Tick();
                Check(File.ReadAllText(generated) == contents, "Restoring discovery restores the generated flags exactly");
                File.SetLastWriteTimeUtc(generated, new DateTime(2001, 4, 12, 0, 0, 0, DateTimeKind.Utc));
                DateTime unchanged = File.GetLastWriteTimeUtc(generated);
                Tick(); MarkNativeTransmogReferenceDirty(); Tick();
                Check(ReferenceEquals(_nativeReferenceReadyDb, db), "A price or recipe edit keeps the ready world for validating subsequent hot reloads");
                Tick();
                Check(unchanged == File.GetLastWriteTimeUtc(generated), "Stable generation and identical rebuild do not touch reference");
                PredefinedGroupOrders.TryGetValue("melee", out var previousMeleeOrder);
                try
                {
                    PredefinedGroupOrders["melee"] = new() { "battleaxe", "towershield", "shield", "axe", "sword" };
                    _equipmentFamilySortRanks = null;
                    MarkNativeTransmogReferenceDirty();
                    Tick(); Tick();
                    Check(Groups(File.ReadAllText(generated)).Take(5).SequenceEqual(new[] { "buckler", "shield", "towershield", "axe", "battleaxe" }),
                        "The host moves whole weapon groups together even if individual family names appear earlier in YAML");
                }
                finally
                {
                    if (previousMeleeOrder == null) PredefinedGroupOrders.Remove("melee");
                    else PredefinedGroupOrders["melee"] = previousMeleeOrder;
                    _equipmentFamilySortRanks = null;
                    MarkNativeTransmogReferenceDirty();
                    Tick(); Tick();
                }
                Check(File.ReadAllText(generated) == contents, "Restoring the world group order restores the exact reference");
                unchanged = File.GetLastWriteTimeUtc(generated);
                var shield = db.GetItemPrefab("ShieldWood")!.Drop.m_itemData;
                shield.m_shared.m_timedBlockBonus = 1.75f;
                Tick(); Tick(); Tick();
                Check(unchanged == File.GetLastWriteTimeUtc(generated), "A parry adjustment within one shield family leaves the reference untouched");
                shield.m_shared.m_timedBlockBonus = 2.25f;
                Tick(); Tick(); Tick();
                Check(NativeTransmogPricing.ParseOverrides(File.ReadAllText(generated))["ShieldWood"].Family == "buckler",
                    "The host detects an in-place prefab parry change across shield families without an ObjectDB event or a local player");
                Register("ModHelm", ItemType.Helmet, 2);
                Tick(); Tick();
                Check(File.ReadAllText(generated).Contains("ModHelm: true, true, helmet"), "Late item registration regenerates reference");
                const string enableNpcLook = "FW_TestHelm: true, false, helmet";
                _transmogOverrides["FW_TestHelm"] = NativeTransmogPricing.ParseOverrides(enableNpcLook)["FW_TestHelm"];
                noIcon.m_itemData.m_shared.m_icons = new object[] { new object() };
                InvalidateNativeTransmogCatalog();
                Tick(); Tick();
                var updated = NativeTransmogPricing.ParseOverrides(File.ReadAllText(generated));
                Check(updated["FW_TestHelm"].LookEnabled && !updated["FW_TestHelm"].RequireDiscovery && updated.ContainsKey("NoIcon"),
                    "Rebuilding the reference exports active policy overrides and includes equipment that gained a registered icon");

                void CheckTier(string id, int tier, int coins)
                {
                    string[] lines = File.ReadAllLines(generated);
                    int row = Array.FindIndex(lines, line => line.StartsWith(id + ":", StringComparison.Ordinal));
                    string heading = tier == int.MinValue ? "# Tier unclassified" : $"# Tier {tier + 1}";
                    Check(row >= 0 && lines.Take(row).Last(line => line.StartsWith("# Tier ", StringComparison.Ordinal)) == heading &&
                          lines[row].EndsWith($"coins={coins}", StringComparison.Ordinal), $"Host reference for {id} must show {heading} and {coins} coins");
                    Time.frameCount++;
                    Check(EnsureNativeTransmogCatalog() && AppearanceTiers.TryGetValue(id, out int actual) && actual == tier,
                        $"The runtime catalog for {id} must match {heading}");
                }
                CheckTier("VariantIcon", int.MinValue, 50);
                CheckTier("ZHelm", 0, 10);
                CheckTier("AHelm", 1, 20);
                CheckTier("ArmorDeepNorthHeavyChest", 2, 30);
                disabledFirst.m_enabled = true;
                Tick(); Tick();
                CheckTier("AHelm", 2, 30);
                disabledFirst.m_enabled = false;
                Tick(); Tick();
                CheckTier("AHelm", 1, 20);
            }
            finally
            {
                DefaultAppearanceRequiresDiscovery = true;
                _transmogOverrides.Clear();
                if (File.Exists(generated)) File.Delete(generated);
                if (File.Exists(editable)) File.Delete(editable);
                Directory.Delete(ConfigDirectoryPath);
            }
            Console.WriteLine("Host-only appearance reference generation, copyable rules, unsupported diagnostics and update checks passed.");
        }
    }
}
