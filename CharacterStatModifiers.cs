using System;
using System.Collections.Generic;

namespace InventorySlots;

// Read the standard passive modifiers without simulating an attack, skill gain or movement action.
internal struct CharacterStatModifiers
{
    internal HitData.DamageTypes Damage = new()
    {
        m_damage = 1, m_blunt = 1, m_slash = 1, m_pierce = 1, m_fire = 1, m_frost = 1,
        m_lightning = 1, m_poison = 1, m_spirit = 1, m_chop = 1, m_pickaxe = 1, m_nonPlayer = 1
    };
    internal float Parry = 1f, Stagger, Noise, Stealth, Fall = 1f;
    internal float HealthRegen = 1f, StaminaRegen = 1f, EitrRegen = 1f;
    internal float LandSpeed = 1f, SwimSpeed = 1f, JumpForce;
    internal float AttackCost, BlockCost, FlatBlockCost, DodgeCost, JumpCost, RunCost, SwimCost, SneakCost, BuildCost;

    internal struct SkillBonus
    {
        internal float Damage = 1f;
        internal float Levels, Experience;
        public SkillBonus() { }
    }

    public CharacterStatModifiers() { }

    // A derived effect can replace one vanilla formula while inheriting all the others.
    // Its custom callback could depend on a hit, consume a charge or change player state.
    private static readonly Dictionary<Type, HashSet<string>> ReplacedMethods = new();

    private static HashSet<string>? Replacements(SE_Stats effect)
    {
        Type type = effect.GetType();
        if (type == typeof(SE_Stats)) return null;
        if (ReplacedMethods.TryGetValue(type, out var methods)) return methods;
        methods = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in type.GetMethods())
        {
            if (method.DeclaringType != typeof(SE_Stats) && method.DeclaringType != typeof(StatusEffect) &&
                method.Name.StartsWith("Modify", StringComparison.Ordinal) &&
                method.GetBaseDefinition().DeclaringType == typeof(StatusEffect))
                methods.Add(method.Name);
        }
        ReplacedMethods.Add(type, methods);
        return methods;
    }

    internal static bool UsesStandard(SE_Stats effect, string method) => Replacements(effect)?.Contains(method) != true;

    internal void Add(SE_Stats effect, SortedList<Skills.SkillType, SkillBonus> skills)
    {
        var replaced = Replacements(effect);
        bool uses(string method) => replaced == null || !replaced.Contains(method);
        void skill(Skills.SkillType type, float damage, float levels, float experience)
        {
            if (type == Skills.SkillType.None || (damage == 1f && levels == 0f && experience == 0f)) return;
            if (!skills.TryGetValue(type, out var bonus)) bonus = new SkillBonus();
            bonus.Damage *= damage;
            bonus.Levels += levels;
            bonus.Experience += experience;
            skills[type] = bonus;
        }

        if (uses(nameof(SE_Stats.ModifyAttack)))
        {
            Damage.Modify(effect.m_percentigeDamageModifiers);
            skill(effect.m_modifyAttackSkill, effect.m_damageModifier, 0f, 0f);
        }
        if (uses(nameof(SE_Stats.ModifySkillLevel)) && effect.m_skillLevel != Skills.SkillType.None)
        {
            skill(effect.m_skillLevel, 1f, effect.m_skillLevelModifier, 0f);
            skill(effect.m_skillLevel2, 1f, effect.m_skillLevelModifier2, 0f);
        }
        if (uses(nameof(SE_Stats.ModifyRaiseSkill))) skill(effect.m_raiseSkill, 1f, 0f, effect.m_raiseSkillModifier);
        if (uses(nameof(SE_Stats.ModifyTimedBlockBonus))) Parry *= 1f + effect.m_timedBlockBonus;
        if (uses(nameof(SE_Stats.ModifyHealthRegen))) HealthRegen = ApplyRegenMultiplier(HealthRegen, effect.m_healthRegenMultiplier);
        if (uses(nameof(SE_Stats.ModifyStaminaRegen))) StaminaRegen = ApplyRegenMultiplier(StaminaRegen, effect.m_staminaRegenMultiplier);
        if (uses(nameof(SE_Stats.ModifyEitrRegen))) EitrRegen = ApplyRegenMultiplier(EitrRegen, effect.m_eitrRegenMultiplier);
        if (uses(nameof(SE_Stats.ModifyStagger))) Stagger += effect.m_staggerModifier;
        if (uses(nameof(SE_Stats.ModifyNoise))) Noise += effect.m_noiseModifier;
        if (uses(nameof(SE_Stats.ModifyStealth))) Stealth += effect.m_stealthModifier;
        if (uses(nameof(SE_Stats.ModifyFallDamage))) Fall = Math.Max(0f, Fall + effect.m_fallDamageModifier);
        if (uses(nameof(SE_Stats.ModifySpeed)))
        {
            LandSpeed = Math.Max(0f, LandSpeed + effect.m_speedModifier);
            SwimSpeed = Math.Max(0f, SwimSpeed + effect.m_speedModifier * 0.5f + effect.m_swimSpeedModifier);
        }
        if (uses(nameof(SE_Stats.ModifyJump))) JumpForce += effect.m_jumpModifier.y;
        if (uses(nameof(SE_Stats.ModifyAttackStaminaUsage))) AttackCost += effect.m_attackStaminaUseModifier;
        if (uses(nameof(SE_Stats.ModifyBlockStaminaUsage)))
        {
            BlockCost += effect.m_blockStaminaUseModifier;
            FlatBlockCost += effect.m_blockStaminaUseFlatValue;
        }
        if (uses(nameof(SE_Stats.ModifyDodgeStaminaUsage))) DodgeCost += effect.m_dodgeStaminaUseModifier;
        if (uses(nameof(SE_Stats.ModifyJumpStaminaUsage))) JumpCost += effect.m_jumpStaminaUseModifier;
        if (uses(nameof(SE_Stats.ModifyRunStaminaDrain))) RunCost += effect.m_runStaminaDrainModifier;
        if (uses(nameof(SE_Stats.ModifySwimStaminaUsage))) SwimCost += effect.m_swimStaminaUseModifier;
        if (uses(nameof(SE_Stats.ModifySneakStaminaUsage))) SneakCost += effect.m_sneakStaminaUseModifier;
        if (uses(nameof(SE_Stats.ModifyHomeItemStaminaUsage))) BuildCost += effect.m_homeItemStaminaUseModifier;
    }

    // SE_Stats adds bonuses and multiplies penalties in active-effect order.
    private static float ApplyRegenMultiplier(float current, float multiplier) =>
        multiplier > 1f ? current + (multiplier - 1f) : current * multiplier;
}
