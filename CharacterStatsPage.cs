using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;
using RowId = (string Section, string Key, int Subject, int Variant);

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class CharacterStatsPage
    {
        private readonly RectTransform _page;
        private readonly TMP_Text _text;
        private readonly ScrollableTooltipBodyState _scroll = new();
        private readonly List<StatusEffect> _effects = new();
        private readonly List<HitData.DamageModPair> _resistances = new();
        private readonly StringBuilder _lines = new();
        private Vector2 _lastSize;
        private static readonly HitData.DamageType[] DamageTypes =
        {
            HitData.DamageType.Blunt, HitData.DamageType.Slash, HitData.DamageType.Pierce,
            HitData.DamageType.Fire, HitData.DamageType.Frost, HitData.DamageType.Lightning,
            HitData.DamageType.Poison, HitData.DamageType.Spirit, HitData.DamageType.Chop,
            HitData.DamageType.Pickaxe, HitData.DamageType.NonPlayer
        };

        private readonly SortedList<Skills.SkillType, CharacterStatModifiers.SkillBonus> _skills = new();
        private readonly HashSet<(string Name, int Parts, int Effect)> _sets = new();
        private string? _section;
        private string _rowSection = "";
        private readonly List<StatRow> _rows = new();
        private RowId? _expanded, _displacedRow;
        private bool _inside, _probed, _reveal;
        private bool _displaced;
        private float? _anchorY;
        private int _anchorCharacter;
        private Vector2 _probePosition;
        private float _probeOffset;
        private int _detailStart, _detailLength;

        private readonly struct StatRow
        {
            internal readonly RowId Id;
            internal readonly int Start, End, Grade;
            internal readonly string? Value;
            internal StatRow(string section, string key, int subject, int start, int end, string? value, int grade) =>
                (Id, Start, End, Value, Grade) = ((section, key, subject, section == "$inventoryslots_stats_sets" ? grade : 0), start, end, value, grade);
        }
        private static readonly Func<Humanoid, string, int> CountSet =
            AccessTools.MethodDelegate<Func<Humanoid, string, int>>(AccessTools.DeclaredMethod(typeof(Humanoid), "GetSetCount", new[] { typeof(string) }));
        private static readonly AccessTools.FieldRef<Player, float> Cover = AccessTools.FieldRefAccess<Player, float>("m_coverPercentage");
        private static readonly AccessTools.FieldRef<Player, bool> UnderRoof = AccessTools.FieldRefAccess<Player, bool>("m_underRoof");

        internal CharacterStatsPage(RectTransform parent)
        {
            _page = parent;
            _text = NewPovCharacterText(parent, "Character stats", 18f);
            _text.color = Color.white;
            ScrollableTooltipBody.Ensure(parent, _text, _scroll, null, 32f, true, false, true, true);
            _scroll.Viewport!.GetComponent<Image>().raycastTarget = true;
            var pointer = _scroll.Viewport.gameObject.AddComponent<UIInputHandler>();
            pointer.m_onPointerEnter += _ => _inside = true;
            pointer.m_onPointerExit += _ => _inside = false;
            pointer.m_onLeftClick += _ => ClickHistoryLink();
            _scroll.Viewport.gameObject.AddComponent<WheelInput>().Page = this;
            _scroll.Scrollbar!.gameObject.AddComponent<WheelInput>().Page = this;
        }

        // The viewport and floating scrollbar are separate pointer targets; dragging still uses Unity's controls.
        private sealed class WheelInput : MonoBehaviour, IScrollHandler
        {
            internal CharacterStatsPage Page = null!;
            public void OnScroll(PointerEventData eventData) => Page.Scroll(eventData);
        }

        private void Scroll(PointerEventData eventData)
        {
            if (!_scroll.ScrollRect!.isActiveAndEnabled) return;
            int steps = GetDiscreteVerticalWheelSteps(eventData);
            if (steps == 0) return;
            var mode = _statsScrollMode.Value;
            if (mode == CraftingScrollMode.Row && _text.havePropertiesChanged) _text.ForceMeshUpdate();
            var info = _text.textInfo;
            float height = _scroll.Viewport!.rect.height;
            var content = _scroll.Content!;
            float maxScroll = Mathf.Max(0f, content.rect.height - height);
            float offset = GetWheelOffset(content.anchoredPosition.y, maxScroll, height, info.lineInfo, info.lineCount, steps, mode);
            _scroll.ScrollRect.StopMovement();
            ScrollableTooltipBody.ApplyPixelScrollPosition(_scroll, offset, maxScroll);
            ConsumeMouseUiScrollForCurrentFrame();
            eventData.Use();
        }

        private static float GetWheelOffset(float offset, float maxScroll, float viewportHeight,
            TMP_LineInfo[] lines, int lineCount, int steps, CraftingScrollMode mode)
        {
            offset = Mathf.Clamp(offset, 0f, maxScroll);
            if (steps == 0 || maxScroll <= 0f) return offset;
            if (mode == CraftingScrollMode.Page)
                return Mathf.Clamp(offset + steps * viewportHeight, 0f, maxScroll);
            if (lineCount == 0) return offset;

            // Line heights vary with wrapping, headings and expanded details.
            int direction = steps > 0 ? 1 : -1;
            for (int i = direction > 0 ? 1 : lineCount - 1; i >= 0 && i < lineCount; i += direction)
            {
                float boundary = lines[0].baseline - lines[i].baseline;
                if ((boundary - offset) * direction <= 0.01f) continue;
                steps -= direction;
                if (steps == 0) return Mathf.Clamp(boundary, 0f, maxScroll);
            }
            return direction > 0 ? maxScroll : 0f;
        }

        internal void Blur()
        {
            _historyRefreshAt = 0f;
            if (SearchFocused) _historySearch!.DeactivateInputField();
            _inside = _probed = _reveal = _displaced = false;
            _expanded = null;
            _anchorY = null;
        }

        internal bool UpdateHover()
        {
            if (!_inside || SearchFocused || !_statsBreakdownKey.Value.IsKeyHeld())
            {
                _probed = _displaced = _reveal = false;
                _anchorY = null;
                bool changed = _expanded.HasValue;
                _expanded = null;
                return changed;
            }
            Vector2 mouse = GetUiMousePosition();
            float offset = _scroll.Content!.anchoredPosition.y;
            bool scrolled = !Mathf.Approximately(offset, _probeOffset);
            if (_probed && mouse == _probePosition && !scrolled) return false;
            _probed = true;
            _probePosition = mouse;
            _probeOffset = offset;
            int index = HitCharacter(mouse, out int line);
            var next = RowAt(index);
            if (_displaced && !scrolled && next == _displacedRow) return false;
            _displaced = false;
            if (_expanded == next) return false;
            _anchorY = null;
            if (_expanded.HasValue && next.HasValue)
            {
                int raw = index >= _detailStart + _detailLength ? index - _detailLength : index;
                _anchorCharacter = raw - _rows.Find(row => row.Id == next).Start;
                _anchorY = ViewportY(_text.textInfo.lineInfo[line].baseline);
            }
            _expanded = next;
            _reveal = next.HasValue;
            return true;
        }

        private int HitCharacter(Vector2 mouse, out int line)
        {
            Camera? camera = _text.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _text.canvas.worldCamera;
            line = TMP_TextUtilities.FindIntersectingLine(_text, mouse, camera);
            var info = _text.textInfo;
            return line >= 0 && line < info.lineCount && info.lineInfo[line].firstCharacterIndex < info.characterCount
                ? info.characterInfo[info.lineInfo[line].firstCharacterIndex].index : -1;
        }

        private RowId? RowAt(int index)
        {
            if (_detailLength > 0 && index >= _detailStart)
            {
                if (index < _detailStart + _detailLength) return _expanded;
                index -= _detailLength;
            }
            foreach (var row in _rows)
                if (index >= row.Start && index < row.End) return row.Id;
            return null;
        }

        internal void Refresh(Player player)
        {
            string history = GetHistoryText();
            string live = Describe(player);
            Vector2 size = _page.rect.size;
            bool contentChanged = live != _lastLiveText || history != _lastHistoryText;
            if (!contentChanged && size == _lastSize && _historyAnchor == null) return;
            if (contentChanged)
            {
                _text.text = live + history;
                _lastLiveText = live;
                _lastHistoryText = history;
            }
            _lastSize = size;
            float width = Mathf.Max(1f, size.x - 32f);
            float top = LayoutHistorySearch(width);
            float height = Mathf.Max(1f, size.y - top - 8f);
            float preferred = _text.GetPreferredValues(_text.text, width, Mathf.Infinity).y + 4f;
            var layout = ScrollableTooltipBody.LayoutPixelScroll(_scroll, _text, width, 16f, top, height,
                preferred, _scroll.Content!.anchoredPosition.y, -9f, 5f, true);
            if (_historyAnchor != null)
            {
                if (layout.NeedsScroll) ScrollToHistoryLink(_historyAnchor, layout);
                _historyAnchor = null;
            }
            else if (_reveal && _detailLength > 0)
            {
                _text.ForceMeshUpdate();
                if (layout.NeedsScroll) RevealDetail(layout);
                // At a scroll limit the old row position may be impossible to preserve. Only
                // choose a different row after the pointer leaves the line moved underneath it.
                _displacedRow = RowAt(HitCharacter(_probePosition, out _));
                _displaced = _displacedRow != _expanded;
            }
            _reveal = false;
            if (_probed) _probeOffset = _scroll.Content!.anchoredPosition.y;
        }

        // Scroll just enough to read an expansion at the edge. Keep the total in view even
        // when a long list of sources takes more than a viewport.
        private void RevealDetail(ScrollableTooltipBodyLayoutResult layout)
        {
            var info = _text.textInfo;
            int start = _rows.Find(row => row.Id == _expanded).Start;
            int source = -1, anchor = -1, detail = -1;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (ch.index >= _detailStart + _detailLength) break;
                if (ch.index < start) continue;
                if (ch.index < _detailStart)
                {
                    if (source < 0) source = ch.lineNumber;
                    if (anchor < 0 && ch.index >= start + _anchorCharacter) anchor = ch.lineNumber;
                }
                else detail = ch.lineNumber;
            }
            if (source < 0 || detail < 0) return;
            var viewport = _scroll.Viewport!;
            float spaceAbove = viewport.rect.yMax - ViewportY(info.lineInfo[source].ascender);
            float clipped = viewport.rect.yMin - ViewportY(info.lineInfo[detail].descender);
            float align = _anchorY.HasValue && anchor >= 0 ? _anchorY.Value - ViewportY(info.lineInfo[anchor].baseline) : 0f;
            float move = Mathf.Min(spaceAbove, Mathf.Max(align, clipped));
            if (Mathf.Abs(move) > 0.5f)
                ScrollableTooltipBody.ApplyPixelScrollPosition(_scroll, Mathf.Clamp(layout.ScrollOffset + move, 0f, layout.MaxScroll), layout.MaxScroll);
        }

        private float ViewportY(float y) => _scroll.Viewport!.InverseTransformPoint(_text.rectTransform.TransformPoint(0f, y, 0f)).y;

        private string Describe(Player player)
        {
            _lines.Clear();
            string shortcut = _statsBreakdownKey.Value.GetDisplayText();
            if (shortcut.Length > 0)
                _lines.Append("<size=85%><color=#D0C8B8>").Append(Localize("$inventoryslots_stats_sources_hint").Replace("{key}", shortcut)).Append("</color></size>");
            if (_historyData != null)
            {
                if (_lines.Length > 0) _lines.Append("   ");
                _lines.Append("<size=85%><link=\"history-jump\"><color=#FFCE75>").Append(Localize("$inventoryslots_stats_history_jump")).Append("</color></link></size>");
            }
            if (_lines.Length > 0) _lines.AppendLine();
            _rows.Clear();
            _detailLength = 0;
            _skills.Clear();
            var mods = new CharacterStatModifiers();
            SEMan effects = player.GetSEMan();
            foreach (var effect in effects.GetStatusEffects())
                if (effect is SE_Stats stats) mods.Add(stats, _skills);

            AppendSets(player, effects);
            AppendRegeneration(player, mods);
            AppendCombat(player, mods);
            AppendMovement(player, mods);
            AppendSkills();
            Section("$inventoryslots_stats_environment");
            AddLine("$inventoryslots_stats_cover", $"{Cover(player):0%} · " +
                Localize(UnderRoof(player) ? "$inventoryslots_stats_roof" : "$inventoryslots_stats_no_roof"));
            Percent("$inventoryslots_stats_noise", mods.Noise);
            Percent("$inventoryslots_stats_stealth", mods.Stealth);
            Percent("$inventoryslots_stats_fall_damage", mods.Fall - 1f);
            if (TryGetAdmFallDamageStats(out float maxBaseDamage, out float capDistanceMeters))
                AddLine("$inventoryslots_stats_adm_fall_cap",
                    string.Format(Localize("$inventoryslots_stats_adm_fall_value"), maxBaseDamage, capDistanceMeters));

            Section("$inventoryslots_stats_effects");
            _effects.Clear();
            effects.GetHUDStatusEffects(_effects);
            foreach (var effect in _effects) AddLine(effect.m_name, subject: effect.NameHash());

            if (_expanded.HasValue)
            {
                int index = _rows.FindIndex(row => row.Id == _expanded);
                if (index >= 0)
                {
                    var row = _rows[index];
                    string detail = new StatSources(player).Describe(row);
                    if (detail.Length > 0)
                    {
                        string insert = "\n<size=85%><color=#D0C8B8>" + detail + "</color></size>";
                        _detailStart = row.End;
                        _detailLength = insert.Length;
                        _lines.Insert(row.End, insert);
                    }
                }
                else _expanded = null;
            }

            return _lines.ToString().TrimEnd();
        }

        private void AppendSets(Player player, SEMan effects)
        {
            Section("$inventoryslots_stats_sets");
            _sets.Clear();
            foreach (var item in player.GetInventory().GetAllItems())
            {
                var data = item.m_shared;
                if (!item.m_equipped || data.m_setSize <= 1 || string.IsNullOrEmpty(data.m_setName) || !data.m_setStatusEffect) continue;
                var effect = data.m_setStatusEffect;
                int hash = effect.NameHash();
                if (!_sets.Add((data.m_setName, data.m_setSize, hash))) continue;
                // GetSetCount already includes InventorySlots equipment through the projection patch.
                int count = CountSet(player, data.m_setName);
                if (count <= 0) continue;
                bool active = count >= data.m_setSize && effects.HaveStatusEffect(hash);
                string name = Localize(data.m_setName);
                string bonus = Localize(effect.m_name);
                if (bonus.Length > 0 && bonus != name) name += " · " + bonus;
                AddLine(name, $"{count}/{data.m_setSize} · " +
                    Localize(active ? "$inventoryslots_stats_active" : "$inventoryslots_stats_inactive"), hash, data.m_setName, data.m_setSize);
            }
        }

        private void AppendRegeneration(Player player, CharacterStatModifiers mods)
        {
            Section("$inventoryslots_stats_regen");
            float foodHealing = 0f;
            foreach (var food in player.GetFoods())
                foodHealing += food.m_item.m_shared.m_foodRegen;
            AddLine("$inventoryslots_stats_food_healing", foodHealing.ToString("0.##"));
            float health = foodHealing > 0f ? Math.Max(0f, foodHealing * mods.HealthRegen) : 0f;
            AddLine("$inventoryslots_stats_health_per_tick", $"{health:0.##}  (×{mods.HealthRegen:0.##})");

            void rate(string label, float full, float empty, float multiplier)
            {
                full *= multiplier;
                empty *= multiplier;
                string low = Math.Min(full, empty).ToString("0.##");
                string high = Math.Max(full, empty).ToString("0.##");
                string range = low == high ? low : $"{low}–{high}";
                AddLine(label, $"{range}  (×{multiplier:0.##})");
            }

            float stamina = player.GetMaxStamina() > 0f ? player.m_staminaRegen : 0f;
            rate("$inventoryslots_stats_stamina_per_second", stamina, stamina * (1f + player.m_staminaRegenTimeMultiplier),
                mods.StaminaRegen * Game.m_staminaRegenRate);
            float eitr = player.GetMaxEitr() > 0f ? player.m_eiterRegen : 0f;
            rate("$inventoryslots_stats_eitr_per_second", eitr, 2f * eitr, mods.EitrRegen + player.GetEquipmentEitrRegenModifier());
        }

        private void AppendCombat(Player player, CharacterStatModifiers mods)
        {
            Section("$inventoryslots_stats_attack");
            float commonDamage = _skills.TryGetValue(Skills.SkillType.All, out var common) ? common.Damage : 1f;
            Percent("$inventoryslots_stats_all_attacks", commonDamage - 1f, subject: (int)Skills.SkillType.All);
            for (int i = 0; i < _skills.Count; i++)
            {
                var type = _skills.Keys[i];
                var bonus = _skills.Values[i];
                if (type != Skills.SkillType.All && bonus.Damage != 1f)
                    Percent(SkillName(type), commonDamage * bonus.Damage - 1f, showZero: true, subject: (int)type);
            }

            Section("$inventoryslots_stats_damage_types");
            var damage = mods.Damage;
            Percent("$inventoryslots_stats_untyped", damage.m_damage - 1f);
            Percent("$inventory_blunt", damage.m_blunt - 1f);
            Percent("$inventory_slash", damage.m_slash - 1f);
            Percent("$inventory_pierce", damage.m_pierce - 1f);
            Percent("$inventory_fire", damage.m_fire - 1f);
            Percent("$inventory_frost", damage.m_frost - 1f);
            Percent("$inventory_lightning", damage.m_lightning - 1f);
            Percent("$inventory_poison", damage.m_poison - 1f);
            Percent("$inventory_spirit", damage.m_spirit - 1f);
            Percent("$inventory_chop", damage.m_chop - 1f);
            Percent("$inventory_pickaxe", damage.m_pickaxe - 1f);
            Percent("$inventoryslots_stats_nonplayer", damage.m_nonPlayer - 1f);

            Section("$inventoryslots_stats_defense");
            Percent("$inventoryslots_stats_parry", mods.Parry - 1f);
            Percent("$inventoryslots_stats_stagger", mods.Stagger);
            Percent("$inventoryslots_stats_heat", player.GetEquipmentHeatResistanceModifier());

            Section("$inventoryslots_stats_resistances");
            HitData.DamageModifiers resistances = player.GetDamageModifiers();
            foreach (var type in DamageTypes)
            {
                var mod = resistances.GetModifier(type);
                if (mod == HitData.DamageModifier.Normal) continue;
                if (TryGetAdmPlayerResistance(type, mod, out float taken))
                {
                    if (Mathf.Approximately(taken, 1f)) continue; // A configurable tier or a sum can be neutral.
                    string value = mod == HitData.DamageModifier.Ignore
                        ? Localize("$inventoryslots_stats_adm_ignored")
                        : string.Format(Localize(taken < 1f ? "$inventoryslots_stats_adm_reduced" : "$inventoryslots_stats_adm_increased"),
                            taken * 100f, Math.Abs(taken - 1f) * 100f);
                    AddLine(type == HitData.DamageType.NonPlayer ? "$inventoryslots_stats_nonplayer" : "$inventory_" + type.ToString().ToLowerInvariant(),
                        value, subject: (int)type, key: "adm_resist", grade: (int)mod);
                }
                else if (mod != HitData.DamageModifier.Ignore)
                {
                    _resistances.Clear();
                    _resistances.Add(new HitData.DamageModPair { m_type = type, m_modifier = mod });
                    AddLine(SE_Stats.GetDamageModifiersTooltipString(_resistances).Trim(), subject: (int)type, key: "resist", grade: (int)mod);
                }
            }
        }

        private void AppendMovement(Player player, CharacterStatModifiers mods)
        {
            Section("$inventoryslots_stats_movement");
            // Equipment and passive effects on level ground in still air; no skill, terrain or attack slowdown.
            float equipment = player.GetEquipmentMovementModifier();
            Percent("$inventoryslots_stats_jog", (1f + equipment) * mods.LandSpeed - 1f);
            Percent("$inventoryslots_stats_run", (1f + equipment * 1.5f) * mods.LandSpeed - 1f);
            Percent("$inventoryslots_stats_swim", mods.SwimSpeed - 1f);
            Percent("$inventoryslots_stats_jump_force", mods.JumpForce);

            Section("$inventoryslots_stats_stamina_costs");
            void cost(string label, float gear, float effect) =>
                Percent(label, Math.Max(0f, (1f + gear) * (1f + effect)) - 1f);
            cost("$se_attackstamina", player.GetEquipmentAttackStaminaModifier(), mods.AttackCost);
            Percent("$se_blockstamina", (1f + player.GetEquipmentBlockStaminaModifier()) * (1f + mods.BlockCost) - 1f);
            Number("$inventoryslots_stats_block_flat", mods.FlatBlockCost);
            cost("$se_dodgestamina", player.GetEquipmentDodgeStaminaModifier() - equipment, mods.DodgeCost);
            cost("$se_jumpstamina", player.GetEquipmentJumpStaminaModifier() - equipment, mods.JumpCost);
            Percent("$se_runstamina", Math.Max(0f, (1f - equipment) * (1f + player.GetEquipmentRunStaminaModifier()) * (1f + mods.RunCost)) - 1f);
            cost("$se_swimstamina", player.GetEquipmentSwimStaminaModifier(), mods.SwimCost);
            cost("$se_sneakstamina", player.GetEquipmentSneakStaminaModifier(), mods.SneakCost);
            cost("$inventoryslots_stats_build", player.GetEquipmentHomeItemModifier(), mods.BuildCost);
        }

        private void AppendSkills()
        {
            _skills.TryGetValue(Skills.SkillType.All, out var common);
            Section("$inventoryslots_stats_skill_levels");
            Number("$inventoryslots_stats_all_skills", common.Levels, subject: (int)Skills.SkillType.All);
            for (int i = 0; i < _skills.Count; i++)
                if (_skills.Keys[i] != Skills.SkillType.All && _skills.Values[i].Levels != 0f)
                    Number(SkillName(_skills.Keys[i]), common.Levels + _skills.Values[i].Levels, showZero: true, subject: (int)_skills.Keys[i]);
            Section("$inventoryslots_stats_skill_xp");
            Percent("$inventoryslots_stats_all_skills", common.Experience, subject: (int)Skills.SkillType.All);
            for (int i = 0; i < _skills.Count; i++)
                if (_skills.Keys[i] != Skills.SkillType.All && _skills.Values[i].Experience != 0f)
                    Percent(SkillName(_skills.Keys[i]), common.Experience + _skills.Values[i].Experience, showZero: true, subject: (int)_skills.Keys[i]);
        }

        private static string SkillName(Skills.SkillType type) =>
            LocalizeUi("$skill_" + type.ToString().ToLowerInvariant(), type.ToString());
        private static string Localize(string label) => Localization.instance.Localize(label);
        private void Percent(string label, float delta, bool showZero = false, int subject = 0) => Number(label, delta * 100f, showZero, "%", subject);
        private void Number(string label, float value, bool showZero = false, string unit = "", int subject = 0)
        {
            if (Math.Abs(value) < 0.05f)
            {
                if (!showZero) return;
                value = 0f;
            }
            AddLine(label, value.ToString("+0.#;-0.#;0") + unit, subject);
        }

        // Defer headings until their first visible row so sections with only neutral modifiers disappear.
        private void Section(string title) => _rowSection = _section = title;
        private void AddLine(string label, string? value = null, int subject = 0, string? key = null, int grade = 0)
        {
            if (_section != null)
            {
                if (_lines.Length > 0) _lines.Append('\n');
                _lines.Append("<color=#FFCE75><b>").Append(Localize(_section)).AppendLine("</b></color>");
                _section = null;
            }
            int start = _lines.Length;
            _lines.Append(Localize(label));
            if (value != null) _lines.Append("   ").Append(value);
            _rows.Add(new StatRow(_rowSection, key ?? label, subject, start, _lines.Length, value, grade));
            _lines.AppendLine();
        }
    }
}
