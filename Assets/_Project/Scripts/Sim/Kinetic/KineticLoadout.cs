using System;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Какие активки открыты: флаги по битам <see cref="KineticSkill"/>. Значения уходят в конфиг боя (стартовые активки):
    /// биты прежних навыков не переставляются.
    /// </summary>
    [Flags]
    public enum KineticSkillSet : ushort
    {
        None = 0,
        EnergyFist = 1 << (int)KineticSkill.EnergyFist,
        Tornado = 1 << (int)KineticSkill.Tornado,
        Destruction = 1 << (int)KineticSkill.Destruction,
        NegationWave = 1 << (int)KineticSkill.NegationWave,
        EnergyDash = 1 << (int)KineticSkill.EnergyDash,
        Impale = 1 << (int)KineticSkill.Impale,
        Collapse = 1 << (int)KineticSkill.Collapse,
        Shift = 1 << (int)KineticSkill.Shift,
        VengefulSlash = 1 << (int)KineticSkill.VengefulSlash,
        TelekineticBullet = 1 << (int)KineticSkill.TelekineticBullet,
        Stasis = 1 << (int)KineticSkill.Stasis,
        All = (1 << KineticSkillRules.Count) - 1,
    }

    /// <summary>
    /// Снимок силы кинетика на одну попытку: всё, что бой знает о прокачке. Бой читает этот снимок, а не дерево.
    /// </summary>
    /// <remarks>
    /// Кор «толпа — данные»: дерево собирает снимок перед боем (<c>Meta/LoadoutBuilder</c>). Числа героя и навыков
    /// живут в <see cref="KineticRules"/> целиком, вместе с неизменными числами арены: снимок несёт их копию, а сим
    /// проверяет, что арена совпала с той, под которую собрана его сетка. Отдельный тип «только прокачиваемое» стоил
    /// бы двойного набора полей ради одной проверки. Навыки открываются деревом (ГД-решение 2026-11-24/1).
    /// </remarks>
    public struct KineticLoadout
    {
        /// <summary>Числа героя, удара, навыков и арены.</summary>
        public KineticRules Rules;

        /// <summary>Открытые навыки: закрытый не кастуется.</summary>
        public KineticSkillSet Skills;

        /// <summary>
        /// Открыт ли приказ ПКМ (ГД-решение 2026-11-25/5): до открытия герой только сам идёт к ближайшим.
        /// </summary>
        public bool Orders;

        /// <summary>Множитель золота за убийство: 1 — без прокачки.</summary>
        public float GoldMultiplier;

        /// <summary>Снимок без прокачки: все навыки и приказ открыты — для стенда и тестов.</summary>
        public static KineticLoadout Open(KineticRules rules) =>
            new KineticLoadout { Rules = rules, Skills = KineticSkillSet.All, Orders = true, GoldMultiplier = 1f };

        /// <summary>Открыт ли навык.</summary>
        public bool Has(KineticSkill skill) => (Skills & (KineticSkillSet)(1 << (int)skill)) != 0;

        /// <summary>Бросает, если из чисел не собирается рабочий герой.</summary>
        public void Validate()
        {
            Rules.Validate();
            if ((Skills & ~KineticSkillSet.All) != 0) throw new ArgumentException($"Unknown skill flags {Skills}.");
            if (!(GoldMultiplier > 0f)) throw new ArgumentException($"{nameof(GoldMultiplier)} must be positive, got {GoldMultiplier}.");
        }
    }

    /// <summary>Множители уровня поверх видов толпы: HP врагов и золото за убийство.</summary>
    public struct KineticLevelScale
    {
        /// <summary>Во сколько раз HP врагов выше вида.</summary>
        public float Hp;

        /// <summary>Во сколько раз золото за убийство выше вида.</summary>
        public float Gold;

        /// <summary>Без множителей: стенд и тесты.</summary>
        public static KineticLevelScale One => new KineticLevelScale { Hp = 1f, Gold = 1f };

        /// <summary>Бросает, если множители не годятся.</summary>
        public void Validate()
        {
            if (!(Hp > 0f)) throw new ArgumentException($"{nameof(Hp)} must be positive, got {Hp}.");
            if (!(Gold >= 0f)) throw new ArgumentException($"{nameof(Gold)} must be non-negative, got {Gold}.");
        }
    }
}
