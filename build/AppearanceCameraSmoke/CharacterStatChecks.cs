using System;
using System.Collections;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class CharacterStatChecks
{
    internal static void Run(Type plugin, Assembly game)
    {
        Type page = plugin.GetNestedType("CharacterStatsPage", BindingFlags.NonPublic)!;
        Type type(string name) => game.GetType(name, true)!;
        object blank(string name) => FormatterServices.GetUninitializedObject(type(name));
        static void set(object o, string name, object value) => AccessTools.Field(o.GetType(), name).SetValue(o, value);
        static object field(object o, string name) => AccessTools.Field(o.GetType(), name).GetValue(o);
        static void expect(bool ok, string name) { if (!ok) throw new Exception("Stats contract: " + name); }
        object player = blank("Player");
        object inventory = blank("Inventory");
        object effects = blank("SEMan");
        object ammunition = blank("ItemDrop+ItemData");
        object weapon = blank("ItemDrop+ItemData");
        object shield = blank("ItemDrop+ItemData");
        object bowShared = blank("ItemDrop+ItemData+SharedData");
        object ammoShared = blank("ItemDrop+ItemData+SharedData");
        set(bowShared, "m_ammoType", "arrows");
        set(ammoShared, "m_ammoType", "arrows");
        set(weapon, "m_shared", bowShared);
        set(ammunition, "m_shared", ammoShared);
        set(player, "m_inventory", inventory);
        set(player, "m_leftItem", shield);
        set(player, "m_ammoItem", ammunition);
        var items = (IList)Activator.CreateInstance(AccessTools.Field(type("Inventory"), "m_inventory").FieldType)!;
        items.Add(ammunition);
        set(inventory, "m_inventory", items);
        expect(AccessTools.DeclaredMethod(type("Humanoid"), "GetCurrentBlocker").IsPrivate, "original blocker visibility");
        var findAmmoMethod = AccessTools.DeclaredMethod(type("Attack"), "FindAmmo");
        expect(findAmmoMethod.IsPrivate && findAmmoMethod.IsStatic, "original ammo visibility");
        var findAmmo = (Delegate)AccessTools.Field(page, "FindAmmo").GetValue(null);
        var getBlocker = (Delegate)AccessTools.Field(page, "GetBlocker").GetValue(null);
        expect(ReferenceEquals(shield, getBlocker.DynamicInvoke(player)), "production blocker delegate reads left hand");
        expect(ReferenceEquals(ammunition, findAmmo.DynamicInvoke(player, weapon)), "production ammo delegate reads compatible equipped ammo");
        set(bowShared, "m_ammoType", "");
        expect(findAmmo.DynamicInvoke(player, weapon) == null, "weapon without an ammo type does not select ammunition");
        expect(items.Count == 1, "no ammunition was consumed");

        set(player, "m_nview", blank("ZNetView"));
        set(player, "m_health", 53f);
        set(player, "m_seman", effects);
        set(effects, "m_statusEffects", Activator.CreateInstance(AccessTools.Field(type("SEMan"), "m_statusEffects").FieldType)!);
        set(player, "m_stamina", 31f); set(player, "m_maxStamina", 64f);
        set(player, "m_eitr", 8f); set(player, "m_maxEitr", 17f);
        set(player, "m_maxCarryWeight", 300f); set(inventory, "m_totalWeight", 42f);
        // The fixture owns this isolated Mono process. Character.GetHealth uses
        // its no-ZDO fallback and Game's global weight multiplier is 1 here.
        AccessTools.Field(type("Game"), "m_carryWeightRate").SetValue(null, 1f);
        float read(object o, string method) => (float)AccessTools.Method(o.GetType(), method, Type.EmptyTypes).Invoke(o, null);
        expect(read(player, "GetHealth") == 53 && read(player, "GetMaxHealth") == 53, "health");
        expect(read(player, "GetStamina") == 31 && read(player, "GetMaxStamina") == 64, "stamina");
        expect(read(player, "GetEitr") == 8 && read(player, "GetMaxEitr") == 17, "eitr");
        expect(read(inventory, "GetTotalWeight") == 42 && read(player, "GetMaxCarryWeight") == 300, "carry weight");
        expect(read(player, "GetBodyArmor") == 0, "unequipped armor");
        object baseModifiers = field(player, "m_damageModifiers");
        Type modifier = type("HitData+DamageModifier");
        set(baseModifiers, "m_frost", Enum.Parse(modifier, "Resistant"));
        set(player, "m_damageModifiers", baseModifiers);
        object result = AccessTools.Method(type("Character"), "GetDamageModifiers").Invoke(player, new object?[] { null });
        expect(field(result, "m_frost").ToString() == "Resistant", "native damage modifier path");
        System.Console.WriteLine("PASS: Stats private ammo/blocker delegates and original public health, stamina, eitr, weight, armor and resistance reads on game Mono.");
    }
}
