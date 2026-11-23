using System;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Четыре навыка кинетика; значение — номер слота на хоткеях.</summary>
    public enum KineticSkill
    {
        /// <summary>Кулак ветра: отталкивающая волна в сторону курсора, урон всем на пути.</summary>
        WindFist = 0,

        /// <summary>Вихрь: в точке курсора на несколько секунд тянет по спирали и подбрасывает.</summary>
        Vortex = 1,

        /// <summary>Поток ветра: несколько секунд зеркально отражает вражеские снаряды вокруг героя.</summary>
        WindFlow = 2,

        /// <summary>Телекинез: хватает все вражеские снаряды в полёте и шлёт каждый обратно отправителю.</summary>
        Telekinesis = 3,
    }

    /// <summary>
    /// Числа четырёх навыков кинетика. Маны нет, только откат (ГД-решение 2026-11-22/10).
    /// </summary>
    /// <remarks>
    /// Замысел — карточки <c>gdd/20-combat/combat.md</c> и <c>gdd/30-spells/spells.md</c> (ГД-решения 2026-11-23/2,
    /// /3, /6, /12): навыки прожимает игрок; навыки с целью бьют в точку под курсором. Урон Вихря — только
    /// кинетика падения: подбросил, тело упало (ГД-решение 2026-11-23/3).
    /// </remarks>
    public struct KineticSkillRules
    {
        public const int Count = 4;

        /// <summary>Кулак ветра: откат, с.</summary>
        public float FistCooldown;

        /// <summary>Кулак ветра: сколько метров проходит волна.</summary>
        public float FistRange;

        /// <summary>Кулак ветра: скорость волны, м/с.</summary>
        public float FistSpeed;

        /// <summary>Кулак ветра: радиус круга волны у героя и в конце пути, м.</summary>
        public float FistStartRadius, FistEndRadius;

        public float FistDamage;

        /// <summary>Кулак ветра: толчок вдоль волны и вверх, Н·с.</summary>
        public float FistImpulse, FistLift;

        /// <summary>Вихрь: откат, с.</summary>
        public float VortexCooldown;

        /// <summary>Вихрь: сколько секунд крутит.</summary>
        public float VortexDuration;

        /// <summary>Вихрь: как далеко от героя можно поставить, м; дальше — встаёт на краю.</summary>
        public float VortexMaxRange;

        /// <summary>Вихрь: радиус, в котором тянет, и радиус ядра, в котором подбрасывает, м.</summary>
        public float VortexRadius, VortexCoreRadius;

        /// <summary>Вихрь: скорость кружения и затягивания к центру, м/с.</summary>
        public float VortexSwirlSpeed, VortexPullSpeed;

        /// <summary>Вихрь: скорость подброса в ядре, м/с: от неё высота и урон падения.</summary>
        public float VortexLiftSpeed;

        /// <summary>Поток ветра: откат и длительность, с.</summary>
        public float FlowCooldown, FlowDuration;

        /// <summary>Поток ветра: радиус вокруг героя, на котором снаряды отражаются, м.</summary>
        public float FlowRadius;

        /// <summary>Отражённый и возвращённый снаряд: скорость, м/с, и сколько метров летит, если цель потеряна.</summary>
        public float ReturnSpeed, ReturnRange;

        /// <summary>Отражённый и возвращённый снаряд: множитель урона и толчок по врагу, Н·с.</summary>
        public float ReturnDamageMultiplier, ReturnImpulse;

        /// <summary>Телекинез: откат, с.</summary>
        public float TelekinesisCooldown;

        /// <summary>Откат навыка, с.</summary>
        public float CooldownOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.WindFist: return FistCooldown;
                case KineticSkill.Vortex: return VortexCooldown;
                case KineticSkill.WindFlow: return FlowCooldown;
                case KineticSkill.Telekinesis: return TelekinesisCooldown;
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        /// <summary>Бросает, если из чисел не собираются рабочие навыки.</summary>
        public void Validate()
        {
            Positive(FistCooldown, nameof(FistCooldown));
            Positive(FistRange, nameof(FistRange));
            Positive(FistSpeed, nameof(FistSpeed));
            Positive(FistStartRadius, nameof(FistStartRadius));
            if (!(FistEndRadius >= FistStartRadius)) throw new ArgumentException($"{nameof(FistEndRadius)} must be at least {nameof(FistStartRadius)}.");
            NonNegative(FistDamage, nameof(FistDamage));
            NonNegative(FistImpulse, nameof(FistImpulse));
            NonNegative(FistLift, nameof(FistLift));
            Positive(VortexCooldown, nameof(VortexCooldown));
            Positive(VortexDuration, nameof(VortexDuration));
            Positive(VortexMaxRange, nameof(VortexMaxRange));
            Positive(VortexRadius, nameof(VortexRadius));
            if (!(VortexCoreRadius > 0f && VortexCoreRadius <= VortexRadius))
                throw new ArgumentException($"{nameof(VortexCoreRadius)} must be in (0, {nameof(VortexRadius)}].");
            NonNegative(VortexSwirlSpeed, nameof(VortexSwirlSpeed));
            NonNegative(VortexPullSpeed, nameof(VortexPullSpeed));
            NonNegative(VortexLiftSpeed, nameof(VortexLiftSpeed));
            Positive(FlowCooldown, nameof(FlowCooldown));
            Positive(FlowDuration, nameof(FlowDuration));
            Positive(FlowRadius, nameof(FlowRadius));
            Positive(ReturnSpeed, nameof(ReturnSpeed));
            Positive(ReturnRange, nameof(ReturnRange));
            NonNegative(ReturnDamageMultiplier, nameof(ReturnDamageMultiplier));
            NonNegative(ReturnImpulse, nameof(ReturnImpulse));
            Positive(TelekinesisCooldown, nameof(TelekinesisCooldown));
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
