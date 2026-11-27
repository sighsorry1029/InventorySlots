using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;

internal static class CharacterStatChecks
{
    private sealed class ConditionalAttackEffect : SE_Stats
    {
        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData) =>
            throw new InvalidOperationException("An attack was simulated while inspecting Stats");

        public override void ModifyHealthRegen(ref float multiplier) =>
            throw new InvalidOperationException("A custom regen callback was invoked while inspecting Stats");
    }

    // Substitute engine localization in this headless process so assertions address the semantic row.
    private static bool Localize(string text, ref string __result)
    {
        __result = CharacterHistoryChecks.Translate(text);
        return false;
    }

    private static T Blank<T>() where T : class => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Set(object owner, string name, object value) => AccessTools.Field(owner.GetType(), name).SetValue(owner, value);
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Stats display: " + name);
    }

    internal static readonly HashSet<KeyCode> HeldKeys = new();
    private static int _hoveredCharacter;
    private static bool FixedPosition(ref Vector2 __result) { __result = Vector2.zero; return false; }
    private static bool FixedCharacter(ref int __result, ref int line)
    {
        line = 0;
        __result = _hoveredCharacter;
        return false;
    }

    private static void CheckBreakdownShortcut(Type plugin, object page, Func<string> render)
    {
        var key = (ConfigEntry<KeyboardShortcut>)AccessTools.Field(plugin, "_statsBreakdownKey").GetValue(null);
        var original = key.Value;
        var pageType = page.GetType();
        var expanded = AccessTools.Field(pageType, "_expanded");
        var hover = AccessTools.DeclaredMethod(pageType, "UpdateHover");
        var scrollField = AccessTools.Field(pageType, "_scroll");
        var scroll = Activator.CreateInstance(scrollField.FieldType);
        AccessTools.Property(scrollField.FieldType, "Content").SetValue(scroll, Blank<RectTransform>());
        scrollField.SetValue(page, scroll);
        Set(page, "_inside", true);
        var geometry = new Harmony("inventoryslots.stats.hover-smoke");
        void Frame(bool expectExpanded, params KeyCode[] keys)
        {
            HeldKeys.Clear();
            HeldKeys.UnionWith(keys);
            bool wasExpanded = expanded.GetValue(page) != null;
            string text = render();
            _hoveredCharacter = text.IndexOf("$inventoryslots_stats_health_per_tick   ", StringComparison.Ordinal);
            Check(_hoveredCharacter >= 0, "hover fixture points to a displayed stat");
            bool changed = (bool)hover.Invoke(page, null);
            Check(changed == (wasExpanded != expectExpanded) && (expanded.GetValue(page) != null) == expectExpanded,
                $"hover with {key.GetSerializedValue()} bound and [{string.Join(", ", keys)}] held");
        }
        try
        {
            // Supply only viewport geometry and TMP hit testing. Hover, row lookup, input and config are production code.
            geometry.Patch(AccessTools.DeclaredMethod(plugin, "GetUiMousePosition"), prefix: new HarmonyMethod(typeof(CharacterStatChecks), nameof(FixedPosition)));
            geometry.Patch(AccessTools.PropertyGetter(typeof(RectTransform), "anchoredPosition"), prefix: new HarmonyMethod(typeof(CharacterStatChecks), nameof(FixedPosition)));
            geometry.Patch(AccessTools.DeclaredMethod(pageType, "HitCharacter"), prefix: new HarmonyMethod(typeof(CharacterStatChecks), nameof(FixedCharacter)));
            Frame(true, KeyCode.LeftShift);
            Frame(true, KeyCode.LeftShift);
            Frame(false);
            Frame(true, KeyCode.RightShift);
            key.SetSerializedValue("F8 + LeftControl");
            Frame(false, KeyCode.RightShift);
            Frame(false, KeyCode.F8);
            Frame(true, KeyCode.RightControl, KeyCode.F8);
            Frame(false, KeyCode.LeftControl);
            Frame(true, KeyCode.LeftControl, KeyCode.F8);
            key.Value = KeyboardShortcut.Empty;
            Frame(false, KeyCode.LeftShift, KeyCode.LeftControl, KeyCode.F8);

            var history = AccessTools.Field(pageType, "_historyData");
            history.SetValue(page, FormatterServices.GetUninitializedObject(history.FieldType));
            foreach (string language in new[] { "English", "Korean" })
                CharacterHistoryChecks.WithLanguage(plugin.Assembly, language, () =>
                {
                    string hint = CharacterHistoryChecks.Translate("$inventoryslots_stats_sources_hint");
                    Check(hint.Contains("{key}"), language + " sources hint contains the key placeholder");
                    key.Value = original;
                    Check(render().Contains(hint.Replace("{key}", "Shift")), language + " default hint");
                    key.SetSerializedValue("F8 + LeftControl");
                    Check(render().Contains(hint.Replace("{key}", "Ctrl + F8")), language + " rebound hint");
                    key.Value = KeyboardShortcut.Empty;
                    string disabled = render();
                    Check(!disabled.Contains(hint.Replace("{key}", "")) && !disabled.Contains("F8") &&
                        !disabled.Contains("Shift") && disabled.Contains("<link=\"history-jump\">"), language + " unbound hint and history link");
                });
        }
        finally
        {
            Set(page, "_historyData", null!);
            Set(page, "_inside", false);
            HeldKeys.Clear();
            key.Value = original;
            geometry.UnpatchSelf();
        }
    }

    // Opaque aggregate supplied by a compatible provider. The UI must not decode it or
    // re-interpret per-source vanilla tiers when calculating the final display.
    private const HitData.DamageModifier Combined = (HitData.DamageModifier)523456;
    private static bool _readResistance;
    public static bool ReadResistance(HitData.DamageType type, HitData.DamageModifier grade, out float taken)
    {
        taken = (type, grade) switch
        {
            (HitData.DamageType.Fire, Combined) => 1.3f,
            (HitData.DamageType.Frost, HitData.DamageModifier.Resistant) => 0.4f,
            (HitData.DamageType.Lightning, HitData.DamageModifier.Immune) => 0.1f,
            (HitData.DamageType.Spirit, HitData.DamageModifier.Ignore) => 0f,
            (HitData.DamageType.Poison, Combined) => 1f,
            _ => -1f
        };
        return _readResistance && taken >= 0f;
    }
    public static bool ReadFall(out float cap, out float distance) { cap = 200f; distance = 36f; return true; }

    private static void CheckAdmRows(Type plugin, Player player, Func<string> render, Func<string, string> expand)
    {
        var resistance = AccessTools.Field(plugin, "_admResistance");
        var fall = AccessTools.Field(plugin, "_admFall");
        var binder = AccessTools.DeclaredMethod(plugin, "BindAdmQuery");
        object? bind(FieldInfo field, string name) =>
            binder.MakeGenericMethod(field.FieldType).Invoke(null, new object[] { typeof(CharacterStatChecks), name });
        var oldResistance = resistance.GetValue(null);
        var oldFall = fall.GetValue(null);
        var oldBase = player.m_damageModifiers;
        try
        {
            var r = bind(resistance, nameof(ReadResistance));
            var f = bind(fall, nameof(ReadFall));
            Check(r != null && f != null && bind(fall, nameof(ReadResistance)) == null,
                "ADM numeric APIs bind only matching signatures");
            foreach (var lang in new[] { "English", "Korean" })
                CharacterHistoryChecks.WithLanguage(plugin.Assembly, lang, () =>
                {
                    string tr(string key) => CharacterHistoryChecks.Translate("$inventoryslots_stats_" + key);
                    string amount(string key, params object[] args) => string.Format(tr(key), args);
                    var frost = "$inventory_frost   " + amount("adm_reduced", 40, 60);
                    var cap = tr("adm_fall_cap") + "   " + amount("adm_fall_value", 200, 36);
                    Check(!cap.Contains("$") && !frost.Contains("$inventoryslots"), "ADM labels exist in " + lang);

                    resistance.SetValue(null, r);
                    fall.SetValue(null, f);
                    _readResistance = true;
                    player.m_damageModifiers.m_fire = player.m_damageModifiers.m_poison = Combined;
                    player.m_damageModifiers.m_lightning = HitData.DamageModifier.Immune;
                    player.m_damageModifiers.m_spirit = HitData.DamageModifier.Ignore;
                    string text = render();
                    Check(text.Contains(frost) && text.Contains("$inventory_fire   " + amount("adm_increased", 130, 30)) &&
                        !text.Contains("$inventory_poison   "), "ADM final aggregate/weakness and cancellation");
                    Check(text.Contains("$inventory_lightning   " + amount("adm_reduced", 10, 90)) &&
                        text.Contains("$inventory_spirit   " + tr("adm_ignored")), "capped immunity differs from ignored damage");
                    Check(text.Contains(cap) && expand(cap).Contains(tr("adm_fall_detail")), "cap height is distinct from effect multiplier");
                    string detail = expand(frost);
                    Check(detail.Contains(tr("observed_sources")) && detail.Contains("Helm · Weak") && detail.Contains("Buff · Resistant") &&
                        !detail.Contains("⇒") && !detail.Contains(((int)Combined).ToString()), "ADM Shift shows sources without vanilla reconstruction");

                    fall.SetValue(null, null);
                    Check(!render().Contains(cap) && render().Contains(frost), "missing fall API does not hide resistance");
                    fall.SetValue(null, f);
                    player.m_damageModifiers = oldBase;
                    _readResistance = false;
                    string handedOff = render();
                    Check(handedOff.Contains(cap) && handedOff.Contains("$inventory_dmgmod:") && !handedOff.Contains(frost),
                        "PoV-style resistance hand-off keeps fall profile and vanilla resistance row");
                    resistance.SetValue(null, null);
                    fall.SetValue(null, null);
                    Check(!render().Contains(cap), "absent ADM preserves existing Stats");
                });
        }
        finally
        {
            _readResistance = false;
            player.m_damageModifiers = oldBase;
            resistance.SetValue(null, oldResistance);
            fall.SetValue(null, oldFall);
        }
    }

    private static void CheckWheelOffsets(Type pageType)
    {
        var method = AccessTools.DeclaredMethod(pageType, "GetWheelOffset");
        var modeType = method.GetParameters()[6].ParameterType;
        var row = Enum.Parse(modeType, "Row");
        var page = Enum.Parse(modeType, "Page");
        var lines = new[] {
            new TMP_LineInfo { baseline = -14f }, new TMP_LineInfo { baseline = -33f },
            new TMP_LineInfo { baseline = -60f }, new TMP_LineInfo { baseline = -76f },
            new TMP_LineInfo { baseline = -109f }, new TMP_LineInfo { baseline = -133f }
        };
        float Move(float offset, int steps, object mode) =>
            (float)method.Invoke(null, new object[] { offset, 90f, 36f, lines, lines.Length, steps, mode });

        Check(Move(0f, 1, row) == 19f && Move(19f, 1, row) == 46f,
            "wheel steps follow visual line baselines, including variable-size text");
        Check(Move(30f, 1, row) == 46f && Move(30f, -1, row) == 19f,
            "after dragging between lines the wheel moves to the next or previous line");
        Check(Move(0f, 3, row) == 62f && Move(62f, -2, row) == 19f,
            "batched wheel ticks move the matching number of lines");
        Check(Move(62f, 1, row) == 90f && Move(90f, -1, row) == 62f && Move(0f, -1, row) == 0f,
            "line scrolling clamps at either end and can leave a partially filled last page");
        Check(Move(7f, 1, page) == 43f && Move(7f, 2, page) == 79f && Move(79f, -2, page) == 7f,
            "page scrolling uses the visible height per tick from the current position");
        Check(Move(79f, 1, page) == 90f && Move(7f, -1, page) == 0f,
            "page scrolling clamps at either end");
    }

    internal static void Run(Type plugin, Assembly game)
    {
        var pageType = plugin.GetNestedType("CharacterStatsPage", BindingFlags.NonPublic)!;
        CheckWheelOffsets(pageType);
        var page = FormatterServices.GetUninitializedObject(pageType);
        foreach (var name in new[] { "_lines", "_skills", "_sets", "_resistances", "_effects", "_rows" })
        {
            var field = AccessTools.Field(pageType, name);
            field.SetValue(page, Activator.CreateInstance(field.FieldType));
        }
        var player = Blank<Player>();
        var inventory = Blank<Inventory>();
        var effects = Blank<SEMan>();
        var items = new List<ItemDrop.ItemData>();
        var foods = new List<Player.Food>();
        var statuses = new List<StatusEffect>();
        var hashes = new HashSet<int>();
        var equipment = new float[11];
        Set(player, "m_inventory", inventory);
        Set(player, "m_seman", effects);
        Set(player, "m_foods", foods);
        Set(player, "m_maxStamina", 50f);
        player.m_staminaRegen = 5f;
        player.m_staminaRegenTimeMultiplier = 1f;
        player.m_eiterRegen = 2f;
        Set(player, "m_equipmentModifierValues", equipment);
        Set(player, "m_coverPercentage", 0.75f);
        Set(player, "m_underRoof", true);
        Set(inventory, "m_inventory", items);
        Set(effects, "m_statusEffects", statuses);
        Set(effects, "m_statusEffectsHashSet", hashes);
        var describe = AccessTools.DeclaredMethod(pageType, "Describe");
        string render() => (string)describe.Invoke(page, new object[] { player });
        var lookup = AccessTools.DeclaredMethod(pageType, "RowAt");
        object rowAt(int offset) => lookup.Invoke(page, new object[] { offset });
        string expand(string label)
        {
            Set(page, "_expanded", null!);
            string collapsed = render();
            int offset = collapsed.IndexOf(label, StringComparison.Ordinal);
            Check(offset >= 0, "missing hover row " + label);
            var id = rowAt(offset);
            Check(id != null, "row is selectable " + label);
            Set(page, "_expanded", id!);
            return render();
        }
        var loc = Assembly.Load("assembly_guiutils").GetType("Localization", true)!;
        var instance = AccessTools.Field(loc, "m_instance");
        object previous = instance.GetValue(null);
        var boundary = new Harmony("inventoryslots.stats.localization-smoke");
        float originalWorldRegen = Game.m_staminaRegenRate;
        try
        {
            Game.m_staminaRegenRate = 1.5f;
            boundary.Patch(AccessTools.Method(loc, "Localize", new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(CharacterStatChecks), nameof(Localize)));
            instance.SetValue(null, FormatterServices.GetUninitializedObject(loc));
            CheckBreakdownShortcut(plugin, page, render);
            string empty = render();
            Check(empty.Contains("75%") && empty.Contains("stats_roof"), "cached cover and roof");
            Check(!empty.Contains("stats_attack") && !empty.Contains("stats_vitals") && !empty.Contains("stats_sets"), "empty character hides neutral sections");
            Check(empty.Contains("stats_health_per_tick   0  (×1)") && empty.Contains("stats_eitr_per_second   0  (×1)")
                && empty.Contains("stats_stamina_per_second   7.5–15  (×1.5)"), "no food or Eitr capacity; world stamina rate");

            var first = Blank<SE_Stats>();
            var second = Blank<SE_Stats>();
            first.m_healthRegenMultiplier = 1.5f;
            second.m_healthRegenMultiplier = 0.5f;
            first.m_staminaRegenMultiplier = 0.5f;
            second.m_staminaRegenMultiplier = 1.5f;
            first.m_eitrRegenMultiplier = 2f;
            second.m_eitrRegenMultiplier = 0.5f;
            first.m_mods = new List<HitData.DamageModPair>();
            second.m_mods = new List<HitData.DamageModPair>();
            first.m_name = "Set effect";
            Set(first, "m_nameHash", 47);
            second.m_name = "Buff";
            Set(second, "m_nameHash", 48);
            // Unity's liveness checks only need a nonzero native handle for these fixtures.
            Set(first, "m_CachedPtr", new IntPtr(1));
            var icon = Blank<UnityEngine.Sprite>();
            Set(icon, "m_CachedPtr", new IntPtr(1));
            first.m_icon = icon;
            first.m_modifyAttackSkill = Skills.SkillType.All;
            first.m_damageModifier = 1.10f;
            second.m_modifyAttackSkill = Skills.SkillType.Swords;
            second.m_damageModifier = 1.20f;
            first.m_percentigeDamageModifiers.m_fire = second.m_percentigeDamageModifiers.m_fire = 0.10f;
            first.m_raiseSkill = Skills.SkillType.All;
            first.m_raiseSkillModifier = 0.5f;
            second.m_raiseSkill = Skills.SkillType.Swords;
            second.m_raiseSkillModifier = 0.2f;
            first.m_speedModifier = 0.2f;
            second.m_swimSpeedModifier = 0.15f;
            first.m_jumpModifier.y = 0.25f;
            second.m_blockStaminaUseModifier = -0.25f;
            second.m_blockStaminaUseFlatValue = -2f;
            second.m_mods.Add(new HitData.DamageModPair { m_type = HitData.DamageType.Frost, m_modifier = HitData.DamageModifier.Resistant });
            equipment[0] = -0.10f;
            equipment[5] = 0.20f;
            statuses.Add(first);
            statuses.Add(second);
            var conditional = Blank<ConditionalAttackEffect>();
            conditional.m_name = "Custom";
            Set(conditional, "m_nameHash", 49);
            conditional.m_healthRegenMultiplier = 10f;
            conditional.m_staminaRegenMultiplier = conditional.m_eitrRegenMultiplier = 1f;
            conditional.m_percentigeDamageModifiers.m_fire = 2f;
            conditional.m_noiseModifier = -0.3f;
            conditional.m_mods = new List<HitData.DamageModPair>();
            statuses.Add(conditional);
            var shared = Blank<ItemDrop.ItemData.SharedData>();
            shared.m_name = "Helm";
            shared.m_eitrRegenModifier = 0.25f;
            shared.m_setName = "Test set";
            shared.m_setStatusEffect = first;
            shared.m_setSize = 2;
            shared.m_damageModifiers = new List<HitData.DamageModPair>();
            var helm = Blank<ItemDrop.ItemData>();
            helm.m_shared = shared;
            helm.m_equipped = true;
            Set(player, "m_helmetItem", helm);
            items.Add(helm);
            Set(player, "m_maxEitr", 30f);
            foreach (float regen in new[] { 2f, 4f })
            {
                var foodItem = Blank<ItemDrop.ItemData>();
                foodItem.m_shared = Blank<ItemDrop.ItemData.SharedData>();
                foodItem.m_shared.m_name = "Food " + regen;
                foodItem.m_shared.m_foodRegen = regen;
                foods.Add(new Player.Food { m_item = foodItem });
            }

            string modified = render();
            Check(modified.Contains("stats_food_healing   6") && modified.Contains("stats_health_per_tick   4.5  (×0.75)")
                && modified.Contains("stats_stamina_per_second   7.5–15  (×1.5)")
                && modified.Contains("stats_eitr_per_second   2.5–5  (×1.25)"), "food ticks, ordered recovery bonuses and equipment Eitr");
            Check(modified.Contains("$inventory_fire   +21%"), "fire damage stacks multiplicatively");
            Check(modified.Contains("stats_all_attacks   +10%") && modified.Contains("+32%"), "all and sword attack totals");
            Check(modified.Contains("stats_all_skills   +50%") && modified.Contains("+70%"), "all and sword XP totals");
            Check(modified.Contains("$se_blockstamina   -10%") && modified.Contains("stats_block_flat   -2"), "multiplicative cost and separate flat block cost");
            Check(modified.Contains("stats_jog   +8%") && modified.Contains("stats_run   +2%") && modified.Contains("stats_swim   +25%") && modified.Contains("stats_jump_force   +25%"), "land, run, swim and vertical jump modifiers");
            Check(modified.Contains("stats_noise   -30%"), "inherits standard noise even when overriding attack");
            Check(modified.Contains("1/2") && modified.Contains("stats_inactive"), "incomplete equipped set");
            Check(modified.Contains("inventory_frost") && modified.Contains("stats_effects</b></color>" + Environment.NewLine + "Set effect"), "final resistance and HUD effect name");

            var legs = Blank<ItemDrop.ItemData>();
            legs.m_shared = shared;
            legs.m_equipped = true;
            items.Add(legs);
            Set(player, "m_legItem", legs);
            Check(render().Contains("2/2 · $inventoryslots_stats_inactive"), "set complete before its effect is active");
            hashes.Add(47);
            string complete = render();
            Check(complete.Contains("2/2 · $inventoryslots_stats_active") && complete.IndexOf("2/2", StringComparison.Ordinal) == complete.LastIndexOf("2/2", StringComparison.Ordinal), "active set appears once");

            // Two equipped items can grant the same SE. Test both gear names and the set, but only
            // one multiplication for this SE. A custom attack override must never be called here.
            shared.m_equipStatusEffect = first;
            legs.m_shared = Blank<ItemDrop.ItemData.SharedData>();
            legs.m_shared.m_name = "Legs";
            legs.m_shared.m_setName = shared.m_setName;
            legs.m_shared.m_equipStatusEffect = first;
            legs.m_shared.m_damageModifiers = new List<HitData.DamageModPair>();
            string damage = expand("$inventory_fire   +21%");
            Check(damage.Contains("× 1.1 (Set effect [Legs / Helm / Test set]) × 1.1 (Buff) ⇒ +21%"), "two providers, one set buff, two actual damage multipliers");
            int explanation = damage.IndexOf("× 1.1 (Buff)", StringComparison.Ordinal);
            Check(Equals(rowAt(explanation), rowAt(damage.IndexOf("$inventory_fire   ", StringComparison.Ordinal))) &&
                  !Equals(rowAt(explanation), rowAt(damage.IndexOf("stats_jump_force   ", StringComparison.Ordinal))), "expanded text and later rows preserve hit targets");
            Check(rowAt(damage.IndexOf("$inventoryslots_stats_damage_types", StringComparison.Ordinal)) == null, "section headings cannot open a formula");

            shared.m_movementModifier = equipment[0] = 0.1f;
            first.m_speedModifier = -0.1f;
            second.m_speedModifier = 0.2f;
            string run = expand("stats_run   +26.5%");
            Check(run.Contains("10% × 1.5 (Helm)") && run.Contains("− 10% (Set effect") && run.Contains("+ 20% (Buff)") && run.Contains("⇒ +26.5%"), "run uses gear and effect factors");
            Check(expand("$se_blockstamina   ").Contains("20% ($inventoryslots_stats_other)"), "unattributed gear modifier is labelled");
            string healing = expand("stats_health_per_tick   ");
            Check(healing.Contains("2 (Food 2) + 4 (Food 4)") && healing.Contains("× 0.5 (Buff)") && healing.Contains("⇒ 4.5  (×0.75)"), "food names and ordered regen effects");
            shared.m_damageModifiers.Add(new HitData.DamageModPair { m_type = HitData.DamageType.Frost, m_modifier = HitData.DamageModifier.Weak });
            string frost = expand("$inventory_dmgmod:");
            // The isolated host has no initialized platform dictionary; grades use their English fallback.
            Check(frost.Contains("Helm · Weak") && frost.Contains("Buff · Resistant") && frost.Contains("⇒ Resistant"), "resistance grades and resolved result");
            AccessTools.DeclaredMethod(pageType, "Blur").Invoke(page, null);
            Check(!render().Contains("⇒"), "leaving the page clears the expansion");
            CheckAdmRows(plugin, player, render, expand);

            statuses.Clear();
            foods.Clear();
            Set(player, "m_maxEitr", 0f);
            hashes.Clear();
            items.Clear();
            Set(player, "m_helmetItem", null!);
            Set(player, "m_legItem", null!);
            Array.Clear(equipment, 0, equipment.Length);
            Check(render() == empty, "removing gear and effects clears old rows");
            CharacterHistoryChecks.Run(pageType, page);
        }
        finally
        {
            Game.m_staminaRegenRate = originalWorldRegen;
            instance.SetValue(null, previous);
            boundary.UnpatchSelf();
        }
        System.Console.WriteLine("PASS: Stats row/page wheel offsets, configurable hover shortcut and localized hints, totals and breakdowns, row targeting, shared gear/set effects, regeneration, resistances and unknown modifiers on game Mono.");
    }
}
