using System;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Четыре навыка кинетика; значение — номер слота на хоткеях.</summary>
    public enum KineticSkill
    {
        /// <summary>Кулак ветра: отталкивающая волна в сторону курсора, урон всем на пути.</summary>
        WindFist = 0,

        /// <summary>Вихрь: торнадо в точке курсора — затягивает тела и снаряды вверх вдоль воронки и выкидывает.</summary>
        Vortex = 1,

        /// <summary>Поток ветра: несколько секунд зеркально отражает вражеские снаряды вокруг героя.</summary>
        WindFlow = 2,

        /// <summary>Телекинез: сфера расходится от героя и отталкивает от него все вражеские снаряды на своём пути.</summary>
        Telekinesis = 3,
    }

    /// <summary>
    /// Числа четырёх навыков кинетика. Навык тратит ману и встаёт на откат (ГД-решение 2026-11-23/19).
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

        /// <summary>
        /// Кулак ветра — брусок, который едет вперёд (ГД-решение 2026-11-23/18): ширина поперёк пути, длина по ходу и
        /// высота, м.
        /// </summary>
        public float FistWidth, FistLength, FistHeight;

        public float FistDamage;

        /// <summary>Кулак ветра: толчок от героя и вверх, Н·с — враг отлетает, а не сдвигается.</summary>
        public float FistImpulse, FistLift;

        /// <summary>Вихрь: откат, с.</summary>
        public float VortexCooldown;

        /// <summary>Вихрь: сколько секунд крутит.</summary>
        public float VortexDuration;

        /// <summary>Вихрь: как далеко от героя можно поставить, м; дальше — встаёт на краю.</summary>
        public float VortexMaxRange;

        /// <summary>Вихрь: радиус на земле, из которого торнадо затягивает тела и снаряды, м.</summary>
        public float VortexRadius;

        /// <summary>Вихрь: радиус воронки у земли и на верхушке, м — торнадо расширяется кверху.</summary>
        public float VortexCoreRadius, VortexTopRadius;

        /// <summary>Вихрь: высота воронки, м.</summary>
        public float VortexHeight;

        /// <summary>Вихрь: скорость кружения по воронке и затягивания к её стенке, м/с.</summary>
        public float VortexSwirlSpeed, VortexPullSpeed;

        /// <summary>Вихрь: скорость подъёма вдоль воронки, м/с.</summary>
        public float VortexRiseSpeed;

        /// <summary>Вихрь: скорость выброса наружу, м/с: с ней тело улетает из воронки и падает.</summary>
        public float VortexEjectSpeed;

        /// <summary>
        /// Вихрь: доля высоты, с которой начинаются выбросы, 0..1. Высота выброса у каждого своя — от этой доли до
        /// верхушки: одних выкидывает раньше, других с самого верха.
        /// </summary>
        public float VortexEjectMinShare;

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

        /// <summary>Телекинез: до какого радиуса расходится сфера, м.</summary>
        public float TelekinesisRadius;

        /// <summary>Телекинез: скорость, с которой расходится сфера, м/с.</summary>
        public float TelekinesisSpeed;

        /// <summary>Стоимость каждого навыка в мане (ГД-решение 2026-11-23/19): кулак, вихрь, поток, телекинез.</summary>
        public float FistMana, VortexMana, FlowMana, TelekinesisMana;

        /// <summary>Стоимость навыка в мане.</summary>
        public float ManaOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.WindFist: return FistMana;
                case KineticSkill.Vortex: return VortexMana;
                case KineticSkill.WindFlow: return FlowMana;
                case KineticSkill.Telekinesis: return TelekinesisMana;
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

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
            Positive(FistWidth, nameof(FistWidth));
            Positive(FistLength, nameof(FistLength));
            Positive(FistHeight, nameof(FistHeight));
            NonNegative(FistDamage, nameof(FistDamage));
            NonNegative(FistImpulse, nameof(FistImpulse));
            NonNegative(FistLift, nameof(FistLift));
            Positive(VortexCooldown, nameof(VortexCooldown));
            Positive(VortexDuration, nameof(VortexDuration));
            Positive(VortexMaxRange, nameof(VortexMaxRange));
            Positive(VortexRadius, nameof(VortexRadius));
            if (!(VortexCoreRadius > 0f && VortexCoreRadius <= VortexRadius))
                throw new ArgumentException($"{nameof(VortexCoreRadius)} must be in (0, {nameof(VortexRadius)}].");
            if (!(VortexTopRadius >= VortexCoreRadius)) throw new ArgumentException($"{nameof(VortexTopRadius)} must be at least {nameof(VortexCoreRadius)}.");
            Positive(VortexHeight, nameof(VortexHeight));
            NonNegative(VortexSwirlSpeed, nameof(VortexSwirlSpeed));
            NonNegative(VortexPullSpeed, nameof(VortexPullSpeed));
            Positive(VortexRiseSpeed, nameof(VortexRiseSpeed));
            NonNegative(VortexEjectSpeed, nameof(VortexEjectSpeed));
            if (!(VortexEjectMinShare >= 0f && VortexEjectMinShare <= 1f))
                throw new ArgumentException($"{nameof(VortexEjectMinShare)} must be in [0, 1].");
            Positive(FlowCooldown, nameof(FlowCooldown));
            Positive(FlowDuration, nameof(FlowDuration));
            Positive(FlowRadius, nameof(FlowRadius));
            Positive(ReturnSpeed, nameof(ReturnSpeed));
            Positive(ReturnRange, nameof(ReturnRange));
            NonNegative(ReturnDamageMultiplier, nameof(ReturnDamageMultiplier));
            NonNegative(ReturnImpulse, nameof(ReturnImpulse));
            Positive(TelekinesisCooldown, nameof(TelekinesisCooldown));
            NonNegative(FistMana, nameof(FistMana));
            NonNegative(VortexMana, nameof(VortexMana));
            NonNegative(FlowMana, nameof(FlowMana));
            NonNegative(TelekinesisMana, nameof(TelekinesisMana));
            Positive(TelekinesisRadius, nameof(TelekinesisRadius));
            Positive(TelekinesisSpeed, nameof(TelekinesisSpeed));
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
