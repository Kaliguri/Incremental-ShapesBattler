using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Sim.Kinetic;

namespace ShapesBattler.Meta
{
    /// <summary>Что дерево даёт попытке: снимок силы героя для боя и плата за попытку для итогов.</summary>
    public readonly struct ProgressionSnapshot
    {
        public ProgressionSnapshot(KineticLoadout loadout, double attemptGold)
        {
            Loadout = loadout;
            AttemptGold = attemptGold;
        }

        /// <summary>Сила героя: всё, что бой знает о прокачке.</summary>
        public KineticLoadout Loadout { get; }

        /// <summary>Золото, которое попытка приносит при любом исходе.</summary>
        public double AttemptGold { get; }
    }

    /// <summary>
    /// Накладывает купленные уровни узлов и бонусы за максимум на силу голого кинетика и собирает
    /// <see cref="KineticLoadout"/>.
    /// </summary>
    /// <remarks>
    /// Кор «толпа — данные»: бой читает снимок, а не дерево; эта функция — единственный мост между ними. Узлы
    /// «скоро» пропускаются: их механики в бою нет (ГД-решение 2026-11-22/15). Стат, который бой не умеет, у
    /// покупаемого узла — ошибка авторинга, она бросается здесь и ловится тестом контента, а не теряется молча.
    /// Бонус за максимальный уровень — тот же словарь статов, что и уровни (ГД-решение 2026-11-23/32): он
    /// накладывается после всех уровней узла и только у узла, прокачанного до конца.
    /// </remarks>
    public static class LoadoutBuilder
    {
        /// <summary>Стат, который бой уже умеет читать.</summary>
        public static bool Supports(UpgradeStat stat)
        {
            switch (stat)
            {
                case UpgradeStat.MaxHp:
                case UpgradeStat.DodgeChance:
                case UpgradeStat.KillGold:
                case UpgradeStat.AttemptGold:
                case UpgradeStat.PunchDamage:
                case UpgradeStat.PunchTempo:
                case UpgradeStat.PunchImpulse:
                case UpgradeStat.MaxShield:
                case UpgradeStat.ShieldRegen:
                case UpgradeStat.MaxMana:
                case UpgradeStat.ManaRegen:
                case UpgradeStat.FistDamage:
                case UpgradeStat.FistWidth:
                case UpgradeStat.FistCooldown:
                case UpgradeStat.VortexUnlock:
                case UpgradeStat.VortexDuration:
                case UpgradeStat.VortexRadius:
                case UpgradeStat.VortexCooldown:
                case UpgradeStat.DestructionUnlock:
                case UpgradeStat.DestructionDuration:
                case UpgradeStat.DestructionRadius:
                case UpgradeStat.DestructionCooldown:
                case UpgradeStat.NegationUnlock:
                case UpgradeStat.NegationRadius:
                case UpgradeStat.NegationCooldown:
                case UpgradeStat.ReturnDamage:
                case UpgradeStat.OrderUnlock:
                case UpgradeStat.OrderCooldown:
                case UpgradeStat.DashUnlock:
                case UpgradeStat.ImpaleUnlock:
                case UpgradeStat.CollapseUnlock:
                case UpgradeStat.ShiftUnlock:
                case UpgradeStat.SlashUnlock:
                case UpgradeStat.BulletUnlock:
                case UpgradeStat.StasisUnlock:
                    return true;
                default:
                    return false;
            }
        }

        /// <param name="baseLoadout">Сила голого героя.</param>
        /// <param name="nodes">Узлы дерева.</param>
        /// <param name="levelOf">Купленный уровень узла по id.</param>
        /// <param name="baseAttemptGold">Плата за попытку без прокачки.</param>
        public static ProgressionSnapshot Build(KineticLoadout baseLoadout, IReadOnlyList<UpgradeNode> nodes, Func<string, int> levelOf, double baseAttemptGold)
        {
            if (nodes == null) throw new ArgumentNullException(nameof(nodes));
            if (levelOf == null) throw new ArgumentNullException(nameof(levelOf));

            KineticLoadout loadout = baseLoadout;
            double attemptGold = baseAttemptGold;
            foreach (UpgradeNode node in nodes)
            {
                if (node.ComingSoon) continue;

                int level = Math.Min(levelOf(node.Id), node.MaxLevel);
                for (int i = 0; i < level; i++) Apply(node, node.Stat, node.Levels[i].Value, ref loadout, ref attemptGold);
                if (node.HasBonus && level == node.MaxLevel && level > 0) Apply(node, node.BonusStat, node.BonusValue, ref loadout, ref attemptGold);
            }

            loadout.Validate();
            return new ProgressionSnapshot(loadout, attemptGold);
        }

        private static void Apply(UpgradeNode node, UpgradeStat stat, float value, ref KineticLoadout loadout, ref double attemptGold)
        {
            ref KineticRules rules = ref loadout.Rules;
            ref KineticSkillRules skills = ref loadout.Rules.Skills;
            switch (stat)
            {
                case UpgradeStat.MaxHp:
                    rules.HeroMaxHp += value;
                    break;
                case UpgradeStat.DodgeChance:
                    rules.DodgeChance = Math.Min(1f, rules.DodgeChance + value);
                    break;
                case UpgradeStat.KillGold:
                    loadout.GoldMultiplier += value;
                    break;
                case UpgradeStat.AttemptGold:
                    attemptGold += value;
                    break;
                case UpgradeStat.PunchDamage:
                    rules.PunchDamage += value;
                    break;
                case UpgradeStat.PunchTempo:
                    rules.PunchInterval *= 1f - value;
                    break;
                case UpgradeStat.PunchImpulse:
                    rules.PunchImpulse += value;
                    break;
                case UpgradeStat.MaxShield:
                    rules.HeroMaxShield += value;
                    break;
                case UpgradeStat.ShieldRegen:
                    rules.ShieldRegen += value;
                    break;
                case UpgradeStat.MaxMana:
                    rules.HeroMaxMana += value;
                    break;
                case UpgradeStat.ManaRegen:
                    rules.ManaRegen += value;
                    break;
                case UpgradeStat.FistDamage:
                    skills.FistDamage += value;
                    break;
                case UpgradeStat.FistWidth:
                    skills.FistWidth += value;
                    break;
                case UpgradeStat.FistCooldown:
                    skills.FistCooldown *= 1f - value;
                    break;
                case UpgradeStat.VortexUnlock:
                    loadout.Skills |= KineticSkillSet.Tornado;
                    break;
                case UpgradeStat.VortexDuration:
                    skills.VortexDuration += value;
                    break;
                case UpgradeStat.VortexRadius:
                    skills.VortexRadius += value;
                    skills.VortexTopRadius += value;
                    break;
                case UpgradeStat.VortexCooldown:
                    skills.VortexCooldown *= 1f - value;
                    break;
                case UpgradeStat.DestructionUnlock:
                    loadout.Skills |= KineticSkillSet.Destruction;
                    break;
                case UpgradeStat.DestructionDuration:
                    skills.DestructionDuration += value;
                    break;
                case UpgradeStat.DestructionRadius:
                    skills.DestructionRadius += value;
                    break;
                case UpgradeStat.DestructionCooldown:
                    skills.DestructionCooldown *= 1f - value;
                    break;
                case UpgradeStat.NegationUnlock:
                    loadout.Skills |= KineticSkillSet.NegationWave;
                    break;
                case UpgradeStat.NegationRadius:
                    skills.NegationRadius += value;
                    break;
                case UpgradeStat.NegationCooldown:
                    skills.NegationCooldown *= 1f - value;
                    break;
                case UpgradeStat.ReturnDamage:
                    skills.ReturnDamageMultiplier += value;
                    break;
                case UpgradeStat.OrderUnlock:
                    loadout.Orders = true;
                    break;
                case UpgradeStat.DashUnlock:
                    loadout.Skills |= KineticSkillSet.EnergyDash;
                    break;
                case UpgradeStat.ImpaleUnlock:
                    loadout.Skills |= KineticSkillSet.Impale;
                    break;
                case UpgradeStat.CollapseUnlock:
                    loadout.Skills |= KineticSkillSet.Collapse;
                    break;
                case UpgradeStat.ShiftUnlock:
                    loadout.Skills |= KineticSkillSet.Shift;
                    break;
                case UpgradeStat.SlashUnlock:
                    loadout.Skills |= KineticSkillSet.VengefulSlash;
                    break;
                case UpgradeStat.BulletUnlock:
                    loadout.Skills |= KineticSkillSet.TelekineticBullet;
                    break;
                case UpgradeStat.StasisUnlock:
                    loadout.Skills |= KineticSkillSet.Stasis;
                    break;
                case UpgradeStat.OrderCooldown:
                    rules.OrderCooldown -= value;
                    break;
                default:
                    throw new NotSupportedException($"'{node.Id}' is buyable, but the battle does not read {stat} yet: mark it coming soon.");
            }
        }
    }
}
