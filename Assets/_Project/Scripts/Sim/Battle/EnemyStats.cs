using System;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Как враг наносит урон.</summary>
    public enum EnemyAttackMode
    {
        /// <summary>Бьёт телом, когда стоит вплотную к магу.</summary>
        Contact = 0,

        /// <summary>Кидает навесной шип, который ведёт мага до удара.</summary>
        Lobbed = 1,
    }

    /// <summary>
    /// Боевые числа одного типа врага. Индекс в таблице совпадает с индексом типа толпы
    /// (<see cref="Crowd.CrowdAgent.Kind"/>). Блиттабельная структура: таблица уезжает в Burst-джоб атак.
    /// </summary>
    /// <remarks>
    /// Замысел типов — карточка <c>gdd/20-combat/combat.md</c>; базовые HP и золото — <c>gdd/40-progression/economy.md</c>.
    /// </remarks>
    public struct EnemyStats
    {
        /// <summary>HP на уровне с множителем 1.</summary>
        public float MaxHp;

        /// <summary>Урон одной атаки: удара телом или шипа.</summary>
        public float Damage;

        /// <summary>Секунд между атаками.</summary>
        public float AttackInterval;

        /// <summary>Дистанция от центра врага до центра мага, с которой враг атакует, в метрах.</summary>
        public float AttackRange;

        /// <summary>Как враг наносит урон.</summary>
        public EnemyAttackMode AttackMode;

        /// <summary>Сколько секунд шип летит до удара; только для <see cref="EnemyAttackMode.Lobbed"/>.</summary>
        public float ProjectileFlightTime;

        /// <summary>Золото за убийство на уровне с множителем 1.</summary>
        public float GoldReward;

        /// <summary>Бросает, если из чисел не собирается рабочий враг.</summary>
        public void Validate(int index)
        {
            if (!(MaxHp > 0f)) throw new ArgumentException($"Enemy {index}: {nameof(MaxHp)} must be positive, got {MaxHp}.");
            if (!(Damage >= 0f)) throw new ArgumentException($"Enemy {index}: {nameof(Damage)} must be non-negative, got {Damage}.");
            if (!(AttackInterval > 0f)) throw new ArgumentException($"Enemy {index}: {nameof(AttackInterval)} must be positive, got {AttackInterval}.");
            if (!(AttackRange > 0f)) throw new ArgumentException($"Enemy {index}: {nameof(AttackRange)} must be positive, got {AttackRange}.");
            if (AttackMode == EnemyAttackMode.Lobbed && !(ProjectileFlightTime > 0f))
                throw new ArgumentException($"Enemy {index}: a lobbing enemy needs a positive {nameof(ProjectileFlightTime)}.");
            if (!(GoldReward >= 0f)) throw new ArgumentException($"Enemy {index}: {nameof(GoldReward)} must be non-negative, got {GoldReward}.");
        }
    }

    /// <summary>Боевое состояние одного врага на арене; лежит по тем же индексам, что и толпа.</summary>
    public struct EnemyCombat
    {
        /// <summary>
        /// Стабильный id врага на попытку, с единицы: индекс толпы переставляется удалением, а пробивающему фаерболу
        /// нужно помнить, кого он уже задел.
        /// </summary>
        public uint Id;

        /// <summary>Сколько HP осталось; ноль и ниже — убит, уйдёт с арены в конце тика.</summary>
        public float Hp;

        /// <summary>Секунд до следующей атаки.</summary>
        public float AttackCooldown;
    }
}
