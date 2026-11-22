using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Sim.Battle;

namespace ShapesBattler.Meta
{
    /// <summary>Что дерево даёт попытке: снимок силы мага для боя и плата за попытку для итогов.</summary>
    public readonly struct ProgressionSnapshot
    {
        public ProgressionSnapshot(HeroLoadout loadout, double attemptGold)
        {
            Loadout = loadout;
            AttemptGold = attemptGold;
        }

        /// <summary>Сила мага: всё, что бой знает о прокачке.</summary>
        public HeroLoadout Loadout { get; }

        /// <summary>Золото, которое попытка приносит при любом исходе.</summary>
        public double AttemptGold { get; }
    }

    /// <summary>
    /// Накладывает купленные уровни узлов на силу голого мага и собирает <see cref="HeroLoadout"/>.
    /// </summary>
    /// <remarks>
    /// Кор «толпа — данные»: бой читает снимок, а не дерево; эта функция — единственный мост между ними. Узлы
    /// «скоро» пропускаются: их механики в бою нет (ГД-решение 2026-11-22/15). Стат, который бой не умеет, у
    /// покупаемого узла — ошибка авторинга, она бросается здесь и ловится тестом контента, а не теряется молча.
    /// </remarks>
    public static class LoadoutBuilder
    {
        /// <summary>Стат, который бой уже умеет читать.</summary>
        public static bool Supports(UpgradeStat stat)
        {
            switch (stat)
            {
                case UpgradeStat.FireballDamage:
                case UpgradeStat.FireballCooldown:
                case UpgradeStat.MaxHp:
                case UpgradeStat.DodgeChance:
                case UpgradeStat.DashDistance:
                case UpgradeStat.CounterShot:
                case UpgradeStat.KillGold:
                case UpgradeStat.AttemptGold:
                case UpgradeStat.FireballPierce:
                case UpgradeStat.FireballExplosion:
                case UpgradeStat.FireballCount:
                case UpgradeStat.HpRegen:
                case UpgradeStat.ConeUnlock:
                case UpgradeStat.ConeDamage:
                case UpgradeStat.ConeAngle:
                case UpgradeStat.ConeRange:
                case UpgradeStat.ConeCooldown:
                case UpgradeStat.HailUnlock:
                case UpgradeStat.HailArrows:
                case UpgradeStat.HailDamage:
                case UpgradeStat.HailCooldown:
                    return true;
                default:
                    return false;
            }
        }

        /// <param name="baseLoadout">Сила голого мага.</param>
        /// <param name="nodes">Узлы дерева.</param>
        /// <param name="levelOf">Купленный уровень узла по id.</param>
        /// <param name="baseAttemptGold">Плата за попытку без прокачки.</param>
        public static ProgressionSnapshot Build(HeroLoadout baseLoadout, IReadOnlyList<UpgradeNode> nodes, Func<string, int> levelOf, double baseAttemptGold)
        {
            if (nodes == null) throw new ArgumentNullException(nameof(nodes));
            if (levelOf == null) throw new ArgumentNullException(nameof(levelOf));

            HeroLoadout loadout = baseLoadout;
            double attemptGold = baseAttemptGold;
            foreach (UpgradeNode node in nodes)
            {
                if (node.ComingSoon) continue;

                int level = Math.Min(levelOf(node.Id), node.MaxLevel);
                for (int i = 0; i < level; i++) Apply(node, node.Levels[i].Value, ref loadout, ref attemptGold);
            }

            loadout.Validate();
            return new ProgressionSnapshot(loadout, attemptGold);
        }

        /// <summary>Вклад-счётчик (цели, снаряды, стрелы) обязан быть целым: дробь — ошибка авторинга.</summary>
        private static int Count(UpgradeNode node, float value)
        {
            int count = (int)Math.Round(value);
            if (Math.Abs(value - count) > 1e-4f) throw new InvalidOperationException($"'{node.Id}' adds {value} of {node.Stat}, a count must be whole.");
            return count;
        }

        private static void Apply(UpgradeNode node, float value, ref HeroLoadout loadout, ref double attemptGold)
        {
            switch (node.Stat)
            {
                case UpgradeStat.FireballDamage:
                    loadout.FireballDamage += value;
                    break;
                case UpgradeStat.FireballCooldown:
                    loadout.FireballCooldown *= 1f - value;
                    break;
                case UpgradeStat.MaxHp:
                    loadout.MaxHp += value;
                    break;
                case UpgradeStat.DodgeChance:
                    loadout.DodgeChance += value;
                    break;
                case UpgradeStat.DashDistance:
                    loadout.DashDistance += value;
                    break;
                case UpgradeStat.CounterShot:
                    loadout.CounterShot = true;
                    break;
                case UpgradeStat.KillGold:
                    loadout.GoldMultiplier += value;
                    break;
                case UpgradeStat.AttemptGold:
                    attemptGold += value;
                    break;
                case UpgradeStat.FireballPierce:
                    loadout.FireballPierce += Count(node, value);
                    break;
                case UpgradeStat.FireballExplosion:
                    loadout.ExplosionRadius += value;
                    break;
                case UpgradeStat.FireballCount:
                    loadout.FireballCount += Count(node, value);
                    break;
                case UpgradeStat.HpRegen:
                    loadout.HpRegen += value;
                    break;
                case UpgradeStat.ConeUnlock:
                    loadout.ConeEnabled = true;
                    break;
                case UpgradeStat.ConeDamage:
                    loadout.ConeDamage += value;
                    break;
                case UpgradeStat.ConeAngle:
                    loadout.ConeAngle += value;
                    break;
                case UpgradeStat.ConeRange:
                    loadout.ConeRange += value;
                    break;
                case UpgradeStat.ConeCooldown:
                    loadout.ConeCooldown *= 1f - value;
                    break;
                case UpgradeStat.HailUnlock:
                    loadout.HailEnabled = true;
                    break;
                case UpgradeStat.HailArrows:
                    loadout.HailArrows += Count(node, value);
                    break;
                case UpgradeStat.HailDamage:
                    loadout.HailDamage += value;
                    break;
                case UpgradeStat.HailCooldown:
                    loadout.HailCooldown *= 1f - value;
                    break;
                default:
                    throw new NotSupportedException($"'{node.Id}' is buyable, but the battle does not read {node.Stat} yet: mark it coming soon.");
            }
        }
    }
}
