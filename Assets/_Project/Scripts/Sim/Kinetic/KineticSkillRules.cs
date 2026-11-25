using System;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Активки кинетика (ГД-решение 2026-11-26/1). Значение — номер бита в <see cref="KineticSkillSet"/>, а не слот:
    /// раскладку по клавишам держит показ.
    /// </summary>
    public enum KineticSkill
    {
        /// <summary>Энергетический кулак (бывший Кулак ветра): брусок вперёд к курсору; зарядка — дальше и сильнее.</summary>
        EnergyFist = 0,

        /// <summary>Торнадо (бывший Вихрь): воронка в точке курсора затягивает тела и снаряды вверх и выкидывает.</summary>
        Tornado = 1,

        /// <summary>Идеальное разрушение: ненадолго гасит обычные вражеские снаряды вокруг героя.</summary>
        Destruction = 2,

        /// <summary>Волна отрицания: удержание тянет врагов и снаряды к герою, рекаст толкает кругом.</summary>
        NegationWave = 3,

        /// <summary>Энергетический рывок: рывок к курсору, на пути урон и отброс вбок; зарядка — дальше.</summary>
        EnergyDash = 4,

        /// <summary>Пронзание: каст, затем конус к курсору ранит и подвешивает тех, кто в воздухе.</summary>
        Impale = 5,

        /// <summary>Обрушить: квадрат у курсора, две стадии — замедление, затем почти стоп и бросок вниз.</summary>
        Collapse = 6,

        /// <summary>Сдвиг: круглая зона несёт тела по вектору, заданному мышью.</summary>
        Shift = 7,

        /// <summary>Разрез мщения: держишь — блок и герой стоит; отпуск — волна полумесяцем от полученного урона.</summary>
        VengefulSlash = 8,

        /// <summary>Телекинетическая пуля: первое нажатие хватает кучку у курсора, второе метает её к курсору.</summary>
        TelekineticBullet = 9,

        /// <summary>Стазис: сфера замораживает тела и снаряды, копит удары ×2 и выпускает разом.</summary>
        Stasis = 10,
    }

    /// <summary>Как активка ловит клавишу (ГД-решение 2026-11-26/1).</summary>
    public enum KineticSkillForm
    {
        /// <summary>Каст по режиму выпуска; повторное нажатие двухступенчатых — вторая ступень.</summary>
        Instant = 0,

        /// <summary>Зарядка: держишь — копишь, отпустил — сработало; тап — сразу.</summary>
        Charge = 1,

        /// <summary>Удержание: держишь — действует, отпустил — кончилось.</summary>
        Hold = 2,

        /// <summary>Вектор: нажал — точка, повёл мышь, отпустил — направление.</summary>
        Vector = 3,
    }

    /// <summary>
    /// Числа активок кинетика. Активка тратит ману и встаёт на откат (ГД-решение 2026-11-23/19); вторые ступени и
    /// рекасты бесплатны.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/30-spells/spells.md</c> и таблица ГД-решения 2026-11-26/1: формы ввода, базовые
    /// версии без возвышений. Числа стартовые, их правит Макс в play. Урон Торнадо — только кинетика падения
    /// (ГД-решение 2026-11-23/3). Длительности эффектов — в секундах сима; окна, где ждут игрока (зарядка, рекаст), —
    /// в реальных секундах: на x2/x3 иначе нечестно.
    /// </remarks>
    public struct KineticSkillRules
    {
        public const int Count = 11;

        /// <summary>За сколько реальных секунд зарядка доходит до полной: кулак и рывок.</summary>
        public float ChargeSeconds;

        /// <summary>Кулак: откат, с.</summary>
        public float FistCooldown;

        /// <summary>Кулак: сколько метров проходит брусок без зарядки.</summary>
        public float FistRange;

        /// <summary>Кулак: скорость бруска, м/с.</summary>
        public float FistSpeed;

        /// <summary>Кулак — брусок, который едет вперёд (ГД-решение 2026-11-23/18): ширина, длина по ходу и высота, м.</summary>
        public float FistWidth, FistLength, FistHeight;

        public float FistDamage;

        /// <summary>Кулак: толчок от героя и вверх, Н·с — враг отлетает, а не сдвигается.</summary>
        public float FistImpulse, FistLift;

        /// <summary>Кулак: во сколько раз полная зарядка поднимает дальность, урон и отброс.</summary>
        public float FistChargeBoost;

        /// <summary>Торнадо: откат, с.</summary>
        public float VortexCooldown;

        /// <summary>Торнадо: сколько секунд крутит.</summary>
        public float VortexDuration;

        /// <summary>Торнадо: как далеко от героя можно поставить, м; дальше — встаёт на краю.</summary>
        public float VortexMaxRange;

        /// <summary>Торнадо: радиус на земле, из которого затягивает тела и снаряды, м.</summary>
        public float VortexRadius;

        /// <summary>Торнадо: радиус воронки у земли и на верхушке, м — расширяется кверху.</summary>
        public float VortexCoreRadius, VortexTopRadius;

        /// <summary>Торнадо: высота воронки, м.</summary>
        public float VortexHeight;

        /// <summary>Торнадо: скорость кружения по воронке и затягивания к её стенке, м/с.</summary>
        public float VortexSwirlSpeed, VortexPullSpeed;

        /// <summary>Торнадо: скорость подъёма вдоль воронки, м/с.</summary>
        public float VortexRiseSpeed;

        /// <summary>Торнадо: скорость выброса наружу, м/с.</summary>
        public float VortexEjectSpeed;

        /// <summary>Торнадо: с какой доли высоты начинаются выбросы, 0..1 — одних выкидывает раньше, других с верхушки.</summary>
        public float VortexEjectMinShare;

        /// <summary>Разрушение: откат и длительность, с.</summary>
        public float DestructionCooldown, DestructionDuration;

        /// <summary>Разрушение: радиус вокруг героя, в котором гаснут снаряды, м.</summary>
        public float DestructionRadius;

        /// <summary>Волна: откат, с.</summary>
        public float NegationCooldown;

        /// <summary>Волна: радиус притяжения и толчка вокруг героя, м.</summary>
        public float NegationRadius;

        /// <summary>Волна: скорость притяжения в начале удержания и после разгона, м/с.</summary>
        public float NegationPullMin, NegationPullMax;

        /// <summary>Волна: за сколько секунд удержания притяжение разгоняется до наибольшего.</summary>
        public float NegationPullRamp;

        /// <summary>Волна: сколько секунд можно держать; дольше — отпускается сама.</summary>
        public float NegationMaxHold;

        /// <summary>Волна: сколько реальных секунд после отпуска ждёт второе нажатие.</summary>
        public float NegationWindow;

        /// <summary>Волна: каст толчка, с.</summary>
        public float NegationCastTime;

        /// <summary>Волна: скорость фронта толчка, м/с.</summary>
        public float NegationPushSpeed;

        /// <summary>Волна: урон и толчок по врагу, через которого прошёл фронт, Н·с — от героя и вверх.</summary>
        public float NegationDamage, NegationImpulse, NegationLift;

        /// <summary>Волна: на каком расстоянии от героя копятся притянутые снаряды, м.</summary>
        public float NegationHoverRadius;

        /// <summary>Рывок: откат, с.</summary>
        public float DashCooldown;

        /// <summary>Рывок: длина без зарядки и с полной, м.</summary>
        public float DashMinDistance, DashMaxDistance;

        /// <summary>Рывок: скорость героя в рывке, м/с.</summary>
        public float DashSpeed;

        /// <summary>Рывок: ширина полосы, в которой задевает врагов, м.</summary>
        public float DashWidth;

        /// <summary>Рывок: урон и толчок вбок и вверх, Н·с.</summary>
        public float DashDamage, DashImpulse, DashLift;

        /// <summary>Пронзание: откат и каст, с.</summary>
        public float ImpaleCooldown, ImpaleCastTime;

        /// <summary>Пронзание: угол конуса, градусы, и его дальность, м.</summary>
        public float ImpaleAngle, ImpaleRange;

        /// <summary>Пронзание: с какой высоты тело считается «в воздухе», м.</summary>
        public float ImpaleMinHeight;

        /// <summary>Пронзание: урон и сколько секунд пронзённый висит.</summary>
        public float ImpaleDamage, ImpaleHang;

        /// <summary>Обрушить: откат, с.</summary>
        public float CollapseCooldown;

        /// <summary>Обрушить: сторона квадрата и как далеко от героя его можно поставить, м.</summary>
        public float CollapseSize, CollapseMaxRange;

        /// <summary>Обрушить, первая стадия: длительность, с; тормоз 0..1; минимальный урон в начале.</summary>
        public float CollapseSlowSeconds, CollapseSlow, CollapseSlowDamage;

        /// <summary>Обрушить, вторая стадия: длительность, с; тормоз 0..1; небольшой урон; скорость броска вниз, м/с.</summary>
        public float CollapseCrushSeconds, CollapseCrush, CollapseCrushDamage, CollapseSlamSpeed;

        /// <summary>Сдвиг: откат и длительность, с.</summary>
        public float ShiftCooldown, ShiftDuration;

        /// <summary>Сдвиг: радиус зоны и как далеко от героя её можно поставить, м.</summary>
        public float ShiftRadius, ShiftMaxRange;

        /// <summary>Сдвиг: скорость течения, м/с.</summary>
        public float ShiftSpeed;

        /// <summary>Разрез: откат, с.</summary>
        public float SlashCooldown;

        /// <summary>Разрез: доля урона, которую гасит блок, 0..1.</summary>
        public float SlashBlock;

        /// <summary>Разрез: сколько секунд можно держать; дальше волна выходит сама.</summary>
        public float SlashHold;

        /// <summary>Разрез: угол полумесяца, градусы; дальность и скорость волны.</summary>
        public float SlashAngle, SlashRange, SlashSpeed;

        /// <summary>Разрез: урон и толчок без полученного урона — минимальный порог.</summary>
        public float SlashDamage, SlashImpulse;

        /// <summary>Разрез: прибавка урона и толчка за каждую единицу урона, полученного в блоке (до блока).</summary>
        public float SlashDamagePerTaken, SlashImpulsePerTaken;

        /// <summary>Разрез: потолок толчка, Н·с, и толчок вверх.</summary>
        public float SlashMaxImpulse, SlashLift;

        /// <summary>Пуля: откат, с.</summary>
        public float BulletCooldown;

        /// <summary>Пуля: радиус хватки у курсора и как далеко от героя можно хватать, м.</summary>
        public float BulletGrabRadius, BulletMaxRange;

        /// <summary>Пуля: сколько секунд кучка висит в ожидании броска; дальше летит сама.</summary>
        public float BulletHover;

        /// <summary>Пуля: скорость, дальность полёта и полуширина прямого попадания, м.</summary>
        public float BulletSpeed, BulletRange, BulletHalfWidth;

        /// <summary>Пуля: урон прямого попадания и прибавка за каждое тело в кучке — масса суммируется.</summary>
        public float BulletDamage, BulletDamagePerBody;

        /// <summary>Пуля: толчок прямо попавшим вперёд и задетым краем — вбок, Н·с.</summary>
        public float BulletImpulse, BulletSideImpulse;

        /// <summary>Стазис: откат и длительность, с.</summary>
        public float StasisCooldown, StasisDuration;

        /// <summary>Стазис: радиус сферы и как далеко от героя её можно поставить, м.</summary>
        public float StasisRadius, StasisMaxRange;

        /// <summary>Стазис: во сколько раз копятся удары по замороженным.</summary>
        public float StasisMultiplier;

        /// <summary>Отбитый снаряд: скорость, м/с, и сколько метров летит, если цель потеряна.</summary>
        public float ReturnSpeed, ReturnRange;

        /// <summary>Отбитый снаряд: множитель урона и толчок по врагу, Н·с.</summary>
        public float ReturnDamageMultiplier, ReturnImpulse;

        /// <summary>Стоимость активок в мане по <see cref="KineticSkill"/>.</summary>
        public float FistMana, VortexMana, DestructionMana, NegationMana, DashMana, ImpaleMana, CollapseMana, ShiftMana, SlashMana,
            BulletMana, StasisMana;

        /// <summary>Как активка ловит клавишу.</summary>
        public static KineticSkillForm FormOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist:
                case KineticSkill.EnergyDash:
                    return KineticSkillForm.Charge;
                case KineticSkill.NegationWave:
                case KineticSkill.VengefulSlash:
                    return KineticSkillForm.Hold;
                case KineticSkill.Shift:
                    return KineticSkillForm.Vector;
                case KineticSkill.Tornado:
                case KineticSkill.Destruction:
                case KineticSkill.Impale:
                case KineticSkill.Collapse:
                case KineticSkill.TelekineticBullet:
                case KineticSkill.Stasis:
                    return KineticSkillForm.Instant;
                default:
                    throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        /// <summary>Стоимость активки в мане.</summary>
        public float ManaOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist: return FistMana;
                case KineticSkill.Tornado: return VortexMana;
                case KineticSkill.Destruction: return DestructionMana;
                case KineticSkill.NegationWave: return NegationMana;
                case KineticSkill.EnergyDash: return DashMana;
                case KineticSkill.Impale: return ImpaleMana;
                case KineticSkill.Collapse: return CollapseMana;
                case KineticSkill.Shift: return ShiftMana;
                case KineticSkill.VengefulSlash: return SlashMana;
                case KineticSkill.TelekineticBullet: return BulletMana;
                case KineticSkill.Stasis: return StasisMana;
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        /// <summary>Откат активки, с.</summary>
        public float CooldownOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist: return FistCooldown;
                case KineticSkill.Tornado: return VortexCooldown;
                case KineticSkill.Destruction: return DestructionCooldown;
                case KineticSkill.NegationWave: return NegationCooldown;
                case KineticSkill.EnergyDash: return DashCooldown;
                case KineticSkill.Impale: return ImpaleCooldown;
                case KineticSkill.Collapse: return CollapseCooldown;
                case KineticSkill.Shift: return ShiftCooldown;
                case KineticSkill.VengefulSlash: return SlashCooldown;
                case KineticSkill.TelekineticBullet: return BulletCooldown;
                case KineticSkill.Stasis: return StasisCooldown;
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        /// <summary>Бросает, если из чисел не собираются рабочие активки.</summary>
        public void Validate()
        {
            Positive(ChargeSeconds, nameof(ChargeSeconds));
            for (int i = 0; i < Count; i++)
            {
                var skill = (KineticSkill)i;
                Positive(CooldownOf(skill), $"{skill} cooldown");
                NonNegative(ManaOf(skill), $"{skill} mana");
            }

            Positive(FistRange, nameof(FistRange));
            Positive(FistSpeed, nameof(FistSpeed));
            Positive(FistWidth, nameof(FistWidth));
            Positive(FistLength, nameof(FistLength));
            Positive(FistHeight, nameof(FistHeight));
            NonNegative(FistDamage, nameof(FistDamage));
            NonNegative(FistImpulse, nameof(FistImpulse));
            NonNegative(FistLift, nameof(FistLift));
            if (!(FistChargeBoost >= 1f)) throw new ArgumentException($"{nameof(FistChargeBoost)} must be at least 1, got {FistChargeBoost}.");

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
            Share(VortexEjectMinShare, nameof(VortexEjectMinShare));

            Positive(DestructionDuration, nameof(DestructionDuration));
            Positive(DestructionRadius, nameof(DestructionRadius));

            Positive(NegationRadius, nameof(NegationRadius));
            NonNegative(NegationPullMin, nameof(NegationPullMin));
            if (!(NegationPullMax >= NegationPullMin)) throw new ArgumentException($"{nameof(NegationPullMax)} must be at least {nameof(NegationPullMin)}.");
            Positive(NegationPullRamp, nameof(NegationPullRamp));
            Positive(NegationMaxHold, nameof(NegationMaxHold));
            Positive(NegationWindow, nameof(NegationWindow));
            NonNegative(NegationCastTime, nameof(NegationCastTime));
            Positive(NegationPushSpeed, nameof(NegationPushSpeed));
            NonNegative(NegationDamage, nameof(NegationDamage));
            NonNegative(NegationImpulse, nameof(NegationImpulse));
            NonNegative(NegationLift, nameof(NegationLift));
            if (!(NegationHoverRadius > 0f && NegationHoverRadius < NegationRadius))
                throw new ArgumentException($"{nameof(NegationHoverRadius)} must be in (0, {nameof(NegationRadius)}).");

            Positive(DashMinDistance, nameof(DashMinDistance));
            if (!(DashMaxDistance >= DashMinDistance)) throw new ArgumentException($"{nameof(DashMaxDistance)} must be at least {nameof(DashMinDistance)}.");
            Positive(DashSpeed, nameof(DashSpeed));
            Positive(DashWidth, nameof(DashWidth));
            NonNegative(DashDamage, nameof(DashDamage));
            NonNegative(DashImpulse, nameof(DashImpulse));
            NonNegative(DashLift, nameof(DashLift));

            NonNegative(ImpaleCastTime, nameof(ImpaleCastTime));
            if (!(ImpaleAngle > 0f && ImpaleAngle <= 360f)) throw new ArgumentException($"{nameof(ImpaleAngle)} must be in (0, 360].");
            Positive(ImpaleRange, nameof(ImpaleRange));
            NonNegative(ImpaleMinHeight, nameof(ImpaleMinHeight));
            NonNegative(ImpaleDamage, nameof(ImpaleDamage));
            Positive(ImpaleHang, nameof(ImpaleHang));

            Positive(CollapseSize, nameof(CollapseSize));
            Positive(CollapseMaxRange, nameof(CollapseMaxRange));
            Positive(CollapseSlowSeconds, nameof(CollapseSlowSeconds));
            Share(CollapseSlow, nameof(CollapseSlow));
            NonNegative(CollapseSlowDamage, nameof(CollapseSlowDamage));
            Positive(CollapseCrushSeconds, nameof(CollapseCrushSeconds));
            Share(CollapseCrush, nameof(CollapseCrush));
            NonNegative(CollapseCrushDamage, nameof(CollapseCrushDamage));
            NonNegative(CollapseSlamSpeed, nameof(CollapseSlamSpeed));

            Positive(ShiftDuration, nameof(ShiftDuration));
            Positive(ShiftRadius, nameof(ShiftRadius));
            Positive(ShiftMaxRange, nameof(ShiftMaxRange));
            NonNegative(ShiftSpeed, nameof(ShiftSpeed));

            Share(SlashBlock, nameof(SlashBlock));
            Positive(SlashHold, nameof(SlashHold));
            if (!(SlashAngle > 0f && SlashAngle <= 360f)) throw new ArgumentException($"{nameof(SlashAngle)} must be in (0, 360].");
            Positive(SlashRange, nameof(SlashRange));
            Positive(SlashSpeed, nameof(SlashSpeed));
            NonNegative(SlashDamage, nameof(SlashDamage));
            NonNegative(SlashImpulse, nameof(SlashImpulse));
            NonNegative(SlashDamagePerTaken, nameof(SlashDamagePerTaken));
            NonNegative(SlashImpulsePerTaken, nameof(SlashImpulsePerTaken));
            if (!(SlashMaxImpulse >= SlashImpulse)) throw new ArgumentException($"{nameof(SlashMaxImpulse)} must be at least {nameof(SlashImpulse)}.");
            NonNegative(SlashLift, nameof(SlashLift));

            Positive(BulletGrabRadius, nameof(BulletGrabRadius));
            Positive(BulletMaxRange, nameof(BulletMaxRange));
            Positive(BulletHover, nameof(BulletHover));
            Positive(BulletSpeed, nameof(BulletSpeed));
            Positive(BulletRange, nameof(BulletRange));
            Positive(BulletHalfWidth, nameof(BulletHalfWidth));
            NonNegative(BulletDamage, nameof(BulletDamage));
            NonNegative(BulletDamagePerBody, nameof(BulletDamagePerBody));
            NonNegative(BulletImpulse, nameof(BulletImpulse));
            NonNegative(BulletSideImpulse, nameof(BulletSideImpulse));

            Positive(StasisDuration, nameof(StasisDuration));
            Positive(StasisRadius, nameof(StasisRadius));
            Positive(StasisMaxRange, nameof(StasisMaxRange));
            if (!(StasisMultiplier >= 1f)) throw new ArgumentException($"{nameof(StasisMultiplier)} must be at least 1, got {StasisMultiplier}.");

            Positive(ReturnSpeed, nameof(ReturnSpeed));
            Positive(ReturnRange, nameof(ReturnRange));
            NonNegative(ReturnDamageMultiplier, nameof(ReturnDamageMultiplier));
            NonNegative(ReturnImpulse, nameof(ReturnImpulse));
        }

        private static void Positive(float value, string name)
        {
            if (!(value > 0f)) throw new ArgumentException($"{name} must be positive, got {value}.");
        }

        private static void NonNegative(float value, string name)
        {
            if (!(value >= 0f)) throw new ArgumentException($"{name} must be non-negative, got {value}.");
        }

        private static void Share(float value, string name)
        {
            if (!(value >= 0f && value <= 1f)) throw new ArgumentException($"{name} must be in [0, 1], got {value}.");
        }
    }
}
