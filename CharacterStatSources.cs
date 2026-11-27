using System;
using System.Collections.Generic;
using HarmonyLib;
using ItemData = ItemDrop.ItemData;
using Grade = HitData.DamageModifier;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class CharacterStatsPage
    {
        // Constructed only for the expanded row. Inspect the same active slots that the game's
        // modifier getters use. Holstered weapons and the ammo slot do not grant these modifiers.
        private sealed class StatSources
        {
            private readonly Player _player;
            private readonly List<(ItemData Item, bool Armor, bool Trinket)> _gear = new();
            private static readonly AccessTools.FieldRef<Humanoid, ItemData>[] Slots =
            {
                Slot("m_chestItem"), Slot("m_legItem"), Slot("m_helmetItem"), Slot("m_shoulderItem"),
                Slot("m_leftItem"), Slot("m_rightItem"), Slot("m_utilityItem"), Slot("m_trinketItem")
            };

            private static AccessTools.FieldRef<Humanoid, ItemData> Slot(string name) =>
                AccessTools.FieldRefAccess<Humanoid, ItemData>(name);

            internal StatSources(Player player)
            {
                _player = player;
                for (int i = 0; i < Slots.Length; ++i)
                {
                    var item = Slots[i](player);
                    if (item?.m_shared != null) _gear.Add((item, i < 4, i == 7));
                }
                if (ReferenceEquals(player, Player.m_localPlayer))
                    foreach (var item in GetCustomEquippedItems(player))
                        if (item?.m_shared != null && !_gear.Exists(slot => ReferenceEquals(slot.Item, item))) _gear.Add((item, true, false));
            }

            private static string Name(string text) => string.IsNullOrEmpty(text) ? "?" : Localize(text);
            private static string Other => Localize("$inventoryslots_stats_other");
            private static string Base => Localize("$inventoryslots_stats_base");
            private static string N(float value) => value.ToString("0.###");

            private string EffectName(StatusEffect effect)
            {
                var names = new List<string>();
                void include(string name) { if (!names.Contains(name)) names.Add(name); }
                foreach (var slot in _gear)
                {
                    var data = slot.Item.m_shared;
                    if (data.m_equipStatusEffect && data.m_equipStatusEffect.NameHash() == effect.NameHash())
                        include(Name(data.m_name));
                    if (!slot.Trinket && data.m_setSize > 1 && !string.IsNullOrEmpty(data.m_setName) && data.m_setStatusEffect &&
                        data.m_setStatusEffect.NameHash() == effect.NameHash() &&
                        CountSet(_player, data.m_setName) >= data.m_setSize) include(Name(data.m_setName));
                }
                string title = Name(effect.m_name);
                return names.Count == 0 ? title : $"{title} [{string.Join(" / ", names)}]";
            }

            private string ActiveEffect(StatusEffect effect)
            {
                string provider = EffectName(effect);
                int hash = effect.NameHash();
                if (hash == SEMan.s_statusEffectCold || hash == SEMan.s_statusEffectFreezing)
                    provider += " · " + Localize("$inventoryslots_stats_cold_source");
                else if (hash == SEMan.s_statusEffectShelter || hash == SEMan.s_statusEffectCampFire || hash == SEMan.s_statusEffectResting)
                    provider += " · " + Localize("$inventoryslots_stats_shelter_source");
                else if (provider == Name(effect.m_name))
                    provider = Localize("$inventoryslots_stats_unrecorded_source");
                if (!string.IsNullOrWhiteSpace(effect.m_tooltip)) provider += " · " + Localize(effect.m_tooltip);
                return provider;
            }

            // Keep parentheses when a multiplication follows a sum. A trace also retains
            // cancelling sources, which matters when another term keeps the total row visible.
            private sealed class Formula
            {
                internal float Value;
                internal string Text;
                private bool _sum;
                internal Formula(float value, string? text = null) { Value = value; Text = text ?? N(value); }
                internal void Add(float delta, string source, bool percent = true, float scale = 1f)
                {
                    if (delta == 0f || scale == 0f) return;
                    float magnitude = Math.Abs(delta) * (percent ? 100f : 1f);
                    string amount = N(magnitude) + (percent ? "%" : "");
                    if (Math.Abs(scale) != 1f) amount += " × " + N(Math.Abs(scale));
                    Text += (delta * scale < 0f ? " − " : " + ") + amount + " (" + source + ")";
                    Value += delta * scale;
                    _sum = true;
                }
                internal void Multiply(float factor, string source)
                {
                    if (factor == 1f) return;
                    Text = Grouped + " × " + N(factor) + " (" + source + ")";
                    Value *= factor;
                    _sum = false;
                }
                internal void Floor()
                {
                    if (Value >= 0f) return;
                    Text = "max(0, " + Text + ")";
                    Value = 0f;
                    _sum = false;
                }
                internal string Grouped => _sum ? "(" + Text + ")" : Text;
            }

            private void Gear(Formula result, Func<ItemData.SharedData, float> read, float total, float scale = 1f, bool eitr = false)
            {
                float known = 0f;
                foreach (var slot in _gear)
                {
                    if (eitr && slot.Trinket) continue;
                    float value = read(slot.Item.m_shared);
                    if (value == 0f) continue;
                    result.Add(value, Name(slot.Item.m_shared.m_name), scale: scale);
                    known += value;
                }
                if (Math.Abs(total - known) > 0.00001f) result.Add(total - known, Other, scale: scale);
            }

            private enum Operation { Add, Flat, Multiply, Regen, NonnegativeAdd }

            private Formula Effects(string method, Func<SE_Stats, float> read, Operation operation = Operation.Add, float start = 1f)
            {
                var result = new Formula(start);
                foreach (var status in _player.GetSEMan().GetStatusEffects())
                {
                    if (status is not SE_Stats effect || !CharacterStatModifiers.UsesStandard(effect, method)) continue;
                    float value = read(effect);
                    if (operation is Operation.Multiply or Operation.Regen)
                    {
                        if (value == 1f) continue;
                        if (operation == Operation.Regen && value > 1f) result.Add(value - 1f, EffectName(effect));
                        else result.Multiply(value, EffectName(effect));
                    }
                    else if (value != 0f)
                    {
                        result.Add(value, EffectName(effect), operation != Operation.Flat);
                        if (operation == Operation.NonnegativeAdd) result.Floor();
                    }
                }
                return result;
            }

            private static string Product(bool floor, params Formula[] factors)
            {
                float value = 1f;
                var parts = new List<string>();
                foreach (var factor in factors)
                {
                    value *= factor.Value;
                    if (factor.Text != "1") parts.Add(factor.Grouped);
                }
                string product = parts.Count == 0 ? "1" : string.Join(" × ", parts);
                return floor && value < 0f ? "max(0, " + product + ")" : product;
            }

            private Formula Food()
            {
                var food = new Formula(0f);
                foreach (var entry in _player.GetFoods())
                    food.Add(entry.m_item.m_shared.m_foodRegen, Name(entry.m_item.m_shared.m_name), false);
                return food;
            }

            private string Regen(string key)
            {
                if (key is "$inventoryslots_stats_health_per_tick" or "$inventoryslots_stats_food_healing")
                {
                    var food = Food();
                    if (key == "$inventoryslots_stats_food_healing") return food.Text;
                    food.Floor();
                    var multiplier = Effects(nameof(SE_Stats.ModifyHealthRegen), se => se.m_healthRegenMultiplier, Operation.Regen);
                    return Product(true, food, multiplier);
                }
                bool stamina = key == "$inventoryslots_stats_stamina_per_second";
                Formula rate;
                float full, empty, capacity;
                if (stamina)
                {
                    rate = Effects(nameof(SE_Stats.ModifyStaminaRegen), se => se.m_staminaRegenMultiplier, Operation.Regen);
                    rate.Multiply(Game.m_staminaRegenRate, Localize("$inventoryslots_stats_world"));
                    capacity = _player.GetMaxStamina();
                    full = _player.m_staminaRegen;
                    empty = full * (1f + _player.m_staminaRegenTimeMultiplier);
                }
                else
                {
                    rate = Effects(nameof(SE_Stats.ModifyEitrRegen), se => se.m_eitrRegenMultiplier, Operation.Regen);
                    Gear(rate, data => data.m_eitrRegenModifier, _player.GetEquipmentEitrRegenModifier(), eitr: true);
                    capacity = _player.GetMaxEitr();
                    full = _player.m_eiterRegen;
                    empty = full * 2f;
                }
                string range = capacity <= 0f ? "0 (" + Localize("$inventoryslots_stats_capacity_zero") + ")" :
                    $"{N(full)}–{N(empty)} ({Base})";
                return range + " × " + rate.Grouped;
            }

            private string Move(string key)
            {
                if (key == "$inventoryslots_stats_jump_force")
                    return Effects(nameof(SE_Stats.ModifyJump), se => se.m_jumpModifier.y, start: 0f).Text;
                if (key == "$inventoryslots_stats_swim")
                    return Effects(nameof(SE_Stats.ModifySpeed), se => se.m_speedModifier * 0.5f + se.m_swimSpeedModifier, Operation.NonnegativeAdd).Text;
                var gear = new Formula(1);
                Gear(gear, data => data.m_movementModifier, _player.GetEquipmentMovementModifier(), key == "$inventoryslots_stats_run" ? 1.5f : 1f);
                return Product(false, gear, Effects(nameof(SE_Stats.ModifySpeed), se => se.m_speedModifier, Operation.NonnegativeAdd));
            }

            private string Cost(string key)
            {
                var gear = new Formula(1);
                string cost(Func<ItemData.SharedData, float> gearField, float total, string method, Func<SE_Stats, float> effect, bool floor = true)
                {
                    Gear(gear, gearField, total);
                    return Product(floor, gear, Effects(method, effect));
                }
                switch (key)
                {
                    case "$se_attackstamina": return cost(d => d.m_attackStaminaModifier, _player.GetEquipmentAttackStaminaModifier(), nameof(SE_Stats.ModifyAttackStaminaUsage), s => s.m_attackStaminaUseModifier);
                    case "$se_blockstamina": return cost(d => d.m_blockStaminaModifier, _player.GetEquipmentBlockStaminaModifier(), nameof(SE_Stats.ModifyBlockStaminaUsage), s => s.m_blockStaminaUseModifier, false);
                    case "$inventoryslots_stats_block_flat": return Effects(nameof(SE_Stats.ModifyBlockStaminaUsage), s => s.m_blockStaminaUseFlatValue, Operation.Flat, 0).Text;
                    case "$se_dodgestamina":
                        Gear(gear, d => d.m_movementModifier, _player.GetEquipmentMovementModifier(), -1f);
                        return cost(d => d.m_dodgeStaminaModifier, _player.GetEquipmentDodgeStaminaModifier(), nameof(SE_Stats.ModifyDodgeStaminaUsage), s => s.m_dodgeStaminaUseModifier);
                    case "$se_jumpstamina":
                        Gear(gear, d => d.m_movementModifier, _player.GetEquipmentMovementModifier(), -1f);
                        return cost(d => d.m_jumpStaminaModifier, _player.GetEquipmentJumpStaminaModifier(), nameof(SE_Stats.ModifyJumpStaminaUsage), s => s.m_jumpStaminaUseModifier);
                    case "$se_runstamina":
                        Gear(gear, d => d.m_movementModifier, _player.GetEquipmentMovementModifier(), -1f);
                        var run = new Formula(1);
                        Gear(run, d => d.m_runStaminaModifier, _player.GetEquipmentRunStaminaModifier());
                        return Product(true, gear, run, Effects(nameof(SE_Stats.ModifyRunStaminaDrain), s => s.m_runStaminaDrainModifier));
                    case "$se_swimstamina": return cost(d => d.m_swimStaminaModifier, _player.GetEquipmentSwimStaminaModifier(), nameof(SE_Stats.ModifySwimStaminaUsage), s => s.m_swimStaminaUseModifier);
                    case "$se_sneakstamina": return cost(d => d.m_sneakStaminaModifier, _player.GetEquipmentSneakStaminaModifier(), nameof(SE_Stats.ModifySneakStaminaUsage), s => s.m_sneakStaminaUseModifier);
                    default: return cost(d => d.m_homeItemsStaminaModifier, _player.GetEquipmentHomeItemModifier(), nameof(SE_Stats.ModifyHomeItemStaminaUsage), s => s.m_homeItemStaminaUseModifier);
                }
            }

            private string Skill(string section, Skills.SkillType type)
            {
                bool matches(Skills.SkillType skill) => skill == Skills.SkillType.All || skill == type;
                if (section == "$inventoryslots_stats_attack")
                    return Effects(nameof(SE_Stats.ModifyAttack), s => matches(s.m_modifyAttackSkill) ? s.m_damageModifier : 1f, Operation.Multiply).Text;
                if (section == "$inventoryslots_stats_skill_xp")
                    return Effects(nameof(SE_Stats.ModifyRaiseSkill), s => matches(s.m_raiseSkill) ? s.m_raiseSkillModifier : 0f, start: 0f).Text;
                return Effects(nameof(SE_Stats.ModifySkillLevel), s => s.m_skillLevel == Skills.SkillType.None ? 0f :
                    (matches(s.m_skillLevel) ? s.m_skillLevelModifier : 0f) + (matches(s.m_skillLevel2) ? s.m_skillLevelModifier2 : 0f), Operation.Flat, 0f).Text;
            }

            private static float DamageBonus(HitData.DamageTypes damage, string key) => key switch
            {
                "$inventory_blunt" => damage.m_blunt, "$inventory_slash" => damage.m_slash,
                "$inventory_pierce" => damage.m_pierce, "$inventory_fire" => damage.m_fire,
                "$inventory_frost" => damage.m_frost, "$inventory_lightning" => damage.m_lightning,
                "$inventory_poison" => damage.m_poison, "$inventory_spirit" => damage.m_spirit,
                "$inventory_chop" => damage.m_chop, "$inventory_pickaxe" => damage.m_pickaxe,
                "$inventoryslots_stats_nonplayer" => damage.m_nonPlayer, _ => damage.m_damage
            };

            private string Resistance(HitData.DamageType type, Grade final, bool additive)
            {
                var known = _player.m_damageModifiers;
                var parts = new List<string>();
                string grade(Grade mod) => Enum.IsDefined(typeof(Grade), mod)
                    ? LocalizeUi("$inventory_" + mod.ToString().ToLowerInvariant(), mod.ToString())
                    : Localize("$inventoryslots_stats_custom_grade");
                if (known.GetModifier(type) != Grade.Normal) parts.Add(Base + " · " + grade(known.GetModifier(type)));
                void apply(List<HitData.DamageModPair> mods, string source)
                {
                    foreach (var entry in mods)
                        if (entry.m_type == type) parts.Add(source + " · " + grade(entry.m_modifier));
                    if (!additive) known.Apply(mods);
                }
                foreach (var slot in _gear)
                    if (slot.Armor && slot.Item.m_shared.m_damageModifiers is { Count: > 0 } mods)
                        apply(mods, Name(slot.Item.m_shared.m_name));
                foreach (var status in _player.GetSEMan().GetStatusEffects())
                    if (status is SE_Stats se && CharacterStatModifiers.UsesStandard(se, nameof(SE_Stats.ModifyDamageMods)) && se.m_mods is { Count: > 0 })
                        apply(se.m_mods, EffectName(se));
                // These are observed sources, not a reconstruction of ADM's stacking or player floor.
                if (additive)
                    return parts.Count == 0 ? Localize("$inventoryslots_stats_no_resistance_source") :
                        Localize("$inventoryslots_stats_observed_sources") + " " + string.Join(" / ", parts);
                if (known.GetModifier(type) != final || parts.Count == 0) parts.Add(Other);
                return string.Join(" / ", parts) + " ⇒ " + grade(final);
            }

            internal string Describe(StatRow row)
            {
                var (section, key, subject, _) = row.Id;
                string formula;
                switch (section)
                {
                    case "$inventoryslots_stats_sets":
                        var parts = new List<string>();
                        foreach (var slot in _gear)
                            if (slot.Item.m_shared.m_setName == key) parts.Add(Name(slot.Item.m_shared.m_name));
                        if (parts.Count < CountSet(_player, key)) parts.Add(Other);
                        formula = string.Join(" + ", parts);
                        break;
                    case "$inventoryslots_stats_regen": formula = Regen(key); break;
                    case "$inventoryslots_stats_movement": formula = Move(key); break;
                    case "$inventoryslots_stats_stamina_costs": formula = Cost(key); break;
                    case "$inventoryslots_stats_skill_levels":
                    case "$inventoryslots_stats_skill_xp":
                    case "$inventoryslots_stats_attack": formula = Skill(section, (Skills.SkillType)subject); break;
                    case "$inventoryslots_stats_damage_types":
                        formula = Effects(nameof(SE_Stats.ModifyAttack), s => 1f + DamageBonus(s.m_percentigeDamageModifiers, key), Operation.Multiply).Text;
                        break;
                    case "$inventoryslots_stats_resistances": return Resistance((HitData.DamageType)subject, (Grade)row.Grade, key == "adm_resist");
                    case "$inventoryslots_stats_effects":
                        foreach (var effect in _player.GetSEMan().GetStatusEffects())
                            if (effect.NameHash() == subject)
                                return ActiveEffect(effect);
                        return "";
                    default:
                        switch (key)
                        {
                            case "$inventoryslots_stats_parry": formula = Effects(nameof(SE_Stats.ModifyTimedBlockBonus), s => 1f + s.m_timedBlockBonus, Operation.Multiply).Text; break;
                            case "$inventoryslots_stats_stagger": formula = Effects(nameof(SE_Stats.ModifyStagger), s => s.m_staggerModifier, start: 0).Text; break;
                            case "$inventoryslots_stats_heat":
                                var heat = new Formula(0);
                                Gear(heat, d => d.m_heatResistanceModifier, _player.GetEquipmentHeatResistanceModifier());
                                formula = heat.Text;
                                break;
                            case "$inventoryslots_stats_noise": formula = Effects(nameof(SE_Stats.ModifyNoise), s => s.m_noiseModifier, start: 0).Text; break;
                            case "$inventoryslots_stats_stealth": formula = Effects(nameof(SE_Stats.ModifyStealth), s => s.m_stealthModifier, start: 0).Text; break;
                            case "$inventoryslots_stats_fall_damage": formula = Effects(nameof(SE_Stats.ModifyFallDamage), s => s.m_fallDamageModifier, Operation.NonnegativeAdd).Text; break;
                            case "$inventoryslots_stats_adm_fall_cap": return Localize("$inventoryslots_stats_adm_fall_detail");
                            case "$inventoryslots_stats_cover": return Localize("$inventoryslots_stats_cover_source");
                            default: return "";
                        }
                        break;
                }
                return formula + " ⇒ " + row.Value;
            }
        }
    }
}
