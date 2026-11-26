using System;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Неизменяемые числа боя кинетика: герой, его удар, кинетический урон, навес. Значения приходят из конфига.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Кинетик и снаряды». Кинетический урон —
    /// отдельный стат с потолком (ГД-решение 2026-11-23/1): урон = (сила удара − порог) × множитель, но не больше
    /// потолка, и не чаще раза за полёт — последнее держит физика толпы.
    /// </remarks>
    public struct KineticRules
    {
        /// <summary>Радиус арены, м: герой за него не выходит.</summary>
        public float ArenaRadius;

        /// <summary>Радиус тела героя, м.</summary>
        public float HeroRadius;

        /// <summary>Скорость бега героя, м/с.</summary>
        public float HeroSpeed;

        /// <summary>
        /// Откат приказа ПКМ, с (ГД-решение 2026-11-25/5): 7 без прокачки, деревом до 4. Им уклоняются или выбирают цель,
        /// но не уворачиваются от каждого залпа.
        /// </summary>
        public float OrderCooldown;

        /// <summary>Запас вокруг тела врага, м, в котором ПКМ выбирает его целью, а не точку на земле.</summary>
        public float OrderPickRadius;

        /// <summary>HP героя — крайний ресурс под щитом, не восстанавливается.</summary>
        public float HeroMaxHp;

        /// <summary>
        /// Маг-щит героя — основное HP (ГД-решение 2026-11-23/19): около 80 % эффективного HP, то есть вчетверо больше
        /// <see cref="HeroMaxHp"/>. Ноль — щита нет.
        /// </summary>
        public float HeroMaxShield;

        /// <summary>Перезарядка щита в секунду — всегда, без паузы после удара.</summary>
        public float ShieldRegen;

        /// <summary>Запас маны героя.</summary>
        public float HeroMaxMana;

        /// <summary>Восстановление маны в секунду.</summary>
        public float ManaRegen;

        /// <summary>Шанс уклониться от любого снаряда, летящего в героя, 0..1 (ГД-решение 2026-11-23/3).</summary>
        public float DodgeChance;

        /// <summary>Секунд между ударами героя.</summary>
        public float PunchInterval;

        /// <summary>Дистанция между центрами героя и цели, с которой герой бьёт и перестаёт подходить, м.</summary>
        public float PunchReach;

        /// <summary>Скорость снаряда удара, м/с.</summary>
        public float PunchSpeed;

        /// <summary>Сколько метров летит снаряд удара.</summary>
        public float PunchRange;

        /// <summary>Радиус снаряда удара, м.</summary>
        public float PunchRadius;

        public float PunchDamage;

        /// <summary>Толчок удара по плоскости, Н·с: при массе 1 — столько же м/с.</summary>
        public float PunchImpulse;

        /// <summary>Толчок удара вверх, Н·с.</summary>
        public float PunchLift;

        /// <summary>Сила кинетического удара, м/с, ниже которой урона нет.</summary>
        public float KineticMinSpeed;

        /// <summary>Урон за каждый м/с сверх порога.</summary>
        public float KineticDamagePerSpeed;

        /// <summary>Потолок кинетического урона за один удар.</summary>
        public float KineticDamageCap;

        /// <summary>
        /// Разброс кинетического урона, доля, 0..1: 0.25 — от 75 до 125 % расчётного. Падение с той же высоты убивает
        /// не всех (ГД-решение 2026-11-23/16).
        /// </summary>
        public float KineticDamageSpread;

        /// <summary>Радиус короткого снаряда врага, м.</summary>
        public float ShotRadius;

        /// <summary>Высота прямых снарядов над землёй, м.</summary>
        public float ShotHeight;

        /// <summary>Радиус попадания навесного снаряда вокруг точки падения, м.</summary>
        public float LobRadius;

        /// <summary>
        /// Высота верхушки навеса в долях дистанции: 0.2 — на 30 м стрела поднимается на 6 м. Дуга одной крутизны на
        /// любой дистанции, поэтому стрела не взлетает свечой и не выглядит быстрее своей скорости.
        /// </summary>
        public float LobArc;

        /// <summary>Числа четырёх навыков.</summary>
        public KineticSkillRules Skills;

        /// <summary>Отряды, залпы, сигнал атаки и мораль врагов (ГД-решение 2026-11-26/2).</summary>
        public KineticSquadRules Squads;

        /// <summary>Бросает, если из чисел не собирается рабочий бой.</summary>
        public void Validate()
        {
            Positive(ArenaRadius, nameof(ArenaRadius));
            Positive(HeroRadius, nameof(HeroRadius));
            Positive(HeroSpeed, nameof(HeroSpeed));
            Positive(OrderCooldown, nameof(OrderCooldown));
            NonNegative(OrderPickRadius, nameof(OrderPickRadius));
            Positive(HeroMaxHp, nameof(HeroMaxHp));
            NonNegative(HeroMaxShield, nameof(HeroMaxShield));
            NonNegative(ShieldRegen, nameof(ShieldRegen));
            NonNegative(HeroMaxMana, nameof(HeroMaxMana));
            NonNegative(ManaRegen, nameof(ManaRegen));
            if (!(DodgeChance >= 0f && DodgeChance <= 1f)) throw new ArgumentException($"{nameof(DodgeChance)} must be in [0, 1], got {DodgeChance}.");
            Positive(PunchInterval, nameof(PunchInterval));
            Positive(PunchReach, nameof(PunchReach));
            Positive(PunchSpeed, nameof(PunchSpeed));
            if (!(PunchRange >= PunchReach)) throw new ArgumentException($"{nameof(PunchRange)} must reach at least {nameof(PunchReach)}, got {PunchRange}.");
            Positive(PunchRadius, nameof(PunchRadius));
            NonNegative(PunchDamage, nameof(PunchDamage));
            NonNegative(PunchImpulse, nameof(PunchImpulse));
            NonNegative(PunchLift, nameof(PunchLift));
            NonNegative(KineticMinSpeed, nameof(KineticMinSpeed));
            NonNegative(KineticDamagePerSpeed, nameof(KineticDamagePerSpeed));
            NonNegative(KineticDamageCap, nameof(KineticDamageCap));
            if (!(KineticDamageSpread >= 0f && KineticDamageSpread < 1f))
                throw new ArgumentException($"{nameof(KineticDamageSpread)} must be in [0, 1), got {KineticDamageSpread}.");
            Positive(ShotRadius, nameof(ShotRadius));
            NonNegative(ShotHeight, nameof(ShotHeight));
            Positive(LobRadius, nameof(LobRadius));
            Positive(LobArc, nameof(LobArc));
            Skills.Validate();
            Squads.Validate();
        }

        private static void Positive(float value, string name)
        {
            if (!(value > 0f)) throw new ArgumentException($"{name} must be positive, got {value}.");
        }

        private static void NonNegative(float value, string name)
        {
            if (!(value >= 0f)) throw new ArgumentException($"{name} must be non-negative, got {value}.");
        }
    }
}
