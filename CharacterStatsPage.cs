using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ItemData = ItemDrop.ItemData;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed class CharacterStatsPage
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

        // Use the same hand and ammunition selection as native combat without equipping or using either item.
        private static readonly Func<Humanoid, ItemData> GetBlocker =
            AccessTools.MethodDelegate<Func<Humanoid, ItemData>>(AccessTools.DeclaredMethod(typeof(Humanoid), "GetCurrentBlocker", Type.EmptyTypes));
        private static readonly Func<Humanoid, ItemData, ItemData> FindAmmo =
            AccessTools.MethodDelegate<Func<Humanoid, ItemData, ItemData>>(AccessTools.DeclaredMethod(typeof(Attack), "FindAmmo", new[] { typeof(Humanoid), typeof(ItemData) }));

        internal CharacterStatsPage(RectTransform parent)
        {
            _page = parent;
            _text = NewPovCharacterText(parent, "Character stats", 18f);
            _text.color = Color.white;
            ScrollableTooltipBody.Ensure(parent, _text, _scroll, null, 32f, true, false, true, true);
            _scroll.Viewport!.GetComponent<Image>().raycastTarget = true;
        }

        internal void Refresh(Player player)
        {
            _lines.Clear();
            AddSection("$inventoryslots_stats_vitals");
            AddPair("$inventoryslots_stats_health", player.GetHealth(), player.GetMaxHealth());
            AddPair("$inventoryslots_stats_stamina", player.GetStamina(), player.GetMaxStamina());
            AddPair("$inventoryslots_stats_eitr", player.GetEitr(), player.GetMaxEitr());
            AddPair("$inventoryslots_stats_weight", player.GetInventory().GetTotalWeight(), player.GetMaxCarryWeight());

            AddSection("$inventoryslots_stats_equipment");
            AddLine("$inventoryslots_stats_armor", player.GetBodyArmor().ToString("0.#"));
            ItemData? weapon = player.GetCurrentWeapon();
            if (weapon != null)
            {
                AddLine("$inventoryslots_stats_weapon", Localization.instance.Localize(weapon.m_shared.m_name));
                HitData.DamageTypes damage = weapon.GetDamage();
                if (!string.IsNullOrEmpty(weapon.m_shared.m_ammoType))
                {
                    ItemData? ammo = FindAmmo(player, weapon);
                    AddLine("$inventoryslots_stats_ammo", ammo == null ? "—" : Localization.instance.Localize(ammo.m_shared.m_name));
                    if (ammo != null) damage.Add(ammo.GetDamage());
                }
                player.GetSkills().GetRandomSkillRange(out float min, out float max, weapon.m_shared.m_skillType);
                // Chop/pickaxe measure tool damage and would inflate axes' and pickaxes' combat values.
                float baseDamage = damage.GetTotalDamage() - damage.m_chop - damage.m_pickaxe - damage.m_nonPlayer;
                AddLine("$inventoryslots_stats_weapon_range", $"{Mathf.RoundToInt(baseDamage * min)}–{Mathf.RoundToInt(baseDamage * max)}");
            }
            ItemData? blocker = GetBlocker(player);
            if (blocker != null && blocker.GetBaseBlockPower() > 0)
                AddLine("$item_blockarmor", $"{blocker.GetBlockPower(player.GetSkillFactor(Skills.SkillType.Blocking)):0.#}  ({Localization.instance.Localize(blocker.m_shared.m_name)})");

            AddSection("$inventoryslots_stats_resistances");
            HitData.DamageModifiers mods = player.GetDamageModifiers();
            _resistances.Clear();
            foreach (var type in DamageTypes)
            {
                var mod = mods.GetModifier(type);
                if (mod != HitData.DamageModifier.Normal && mod != HitData.DamageModifier.Ignore)
                    _resistances.Add(new HitData.DamageModPair { m_type = type, m_modifier = mod });
            }
            _lines.AppendLine(_resistances.Count == 0 ? "—" : Localization.instance.Localize(SE_Stats.GetDamageModifiersTooltipString(_resistances).TrimStart('\n')));

            AddSection("$inventoryslots_stats_effects");
            _effects.Clear();
            player.GetSEMan().GetHUDStatusEffects(_effects);
            if (_effects.Count == 0) _lines.Append('—');
            foreach (StatusEffect effect in _effects) _lines.AppendLine(Localization.instance.Localize(effect.m_name));

            string text = _lines.ToString().TrimEnd();
            Vector2 size = _page.rect.size;
            if (_text.text == text && size == _lastSize) return;
            _text.text = text;
            _lastSize = size;
            float width = Mathf.Max(1f, size.x - 32f);
            float height = Mathf.Max(1f, size.y - 16f);
            float preferred = _text.GetPreferredValues(text, width, Mathf.Infinity).y + 4f;
            ScrollableTooltipBody.LayoutPixelScroll(_scroll, _text, width, 16f, 8f, height,
                preferred, _scroll.Content!.anchoredPosition.y, -9f, 5f, true);
        }

        private void AddSection(string title)
        {
            if (_lines.Length > 0) _lines.Append('\n');
            _lines.Append("<color=#FFCE75><b>").Append(Localization.instance.Localize(title)).AppendLine("</b></color>");
        }

        private void AddLine(string label, string value) => _lines.Append(Localization.instance.Localize(label)).Append("   ").AppendLine(value);

        private void AddPair(string label, float current, float maximum) =>
            AddLine(label, $"{current:0.#} / {maximum:0.#}");
    }
}
