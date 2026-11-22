using System;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>
    /// Снимок силы мага на одну попытку: всё, что бой знает о прокачке. Бой читает этот снимок, а не дерево.
    /// </summary>
    /// <remarks>
    /// Кор «толпа — данные»: бой не ходит в дерево прокачки, дерево (фаза 3) собирает этот снимок перед боем.
    /// Базовые числа — карточка <c>gdd/40-progression/economy.md</c>; уклонение и ответный выстрел —
    /// <c>gdd/20-combat/combat.md</c>.
    /// </remarks>
    public struct HeroLoadout
    {
        /// <summary>Наибольшее HP; попытка начинается с полным.</summary>
        public float MaxHp;

        /// <summary>Скорость бега в метрах в секунду.</summary>
        public float MoveSpeed;

        /// <summary>Радиус тела мага: враги не проходят сквозь него, шип бьёт в этот круг.</summary>
        public float BodyRadius;

        /// <summary>Урон фаербола.</summary>
        public float FireballDamage;

        /// <summary>Секунд между фаерболами.</summary>
        public float FireballCooldown;

        /// <summary>Скорость полёта фаербола, метров в секунду.</summary>
        public float FireballSpeed;

        /// <summary>Дальность каста: ближайший враг дальше этого не обстреливается; столько же летит фаербол.</summary>
        public float FireballRange;

        /// <summary>Шанс уклониться от снаряда дальнего боя, 0..1; бросается один раз на снаряд.</summary>
        public float DodgeChance;

        /// <summary>Длина рывка уклонения, в метрах.</summary>
        public float DashDistance;

        /// <summary>После удачного уклонения в бросившего летит бесплатный фаербол.</summary>
        public bool CounterShot;

        /// <summary>Множитель золота за убийство: 1 — без прокачки, ветка «Золото» поднимает его.</summary>
        public float GoldMultiplier;

        /// <summary>Бросает, если из чисел не собирается рабочий маг.</summary>
        public void Validate()
        {
            if (!(MaxHp > 0f)) throw new ArgumentException($"{nameof(MaxHp)} must be positive, got {MaxHp}.");
            if (!(MoveSpeed >= 0f)) throw new ArgumentException($"{nameof(MoveSpeed)} must be non-negative, got {MoveSpeed}.");
            if (!(BodyRadius > 0f)) throw new ArgumentException($"{nameof(BodyRadius)} must be positive, got {BodyRadius}.");
            if (!(FireballDamage >= 0f)) throw new ArgumentException($"{nameof(FireballDamage)} must be non-negative, got {FireballDamage}.");
            if (!(FireballCooldown > 0f)) throw new ArgumentException($"{nameof(FireballCooldown)} must be positive, got {FireballCooldown}.");
            if (!(FireballSpeed > 0f)) throw new ArgumentException($"{nameof(FireballSpeed)} must be positive, got {FireballSpeed}.");
            if (!(FireballRange > 0f)) throw new ArgumentException($"{nameof(FireballRange)} must be positive, got {FireballRange}.");
            if (!(DodgeChance >= 0f && DodgeChance <= 1f)) throw new ArgumentException($"{nameof(DodgeChance)} must be in [0, 1], got {DodgeChance}.");
            if (!(DashDistance >= 0f)) throw new ArgumentException($"{nameof(DashDistance)} must be non-negative, got {DashDistance}.");
            if (!(GoldMultiplier > 0f)) throw new ArgumentException($"{nameof(GoldMultiplier)} must be positive, got {GoldMultiplier}.");
        }
    }

    /// <summary>
    /// Числа боя, которые не прокачиваются: арена, поведение мага, геометрия снарядов и волн.
    /// </summary>
    public struct BattleRules
    {
        /// <summary>Радиус арены в метрах: маг не выходит за него, волны появляются у его края.</summary>
        public float ArenaRadius;

        /// <summary>На каком расстоянии от края маг начинает отворачивать от него, в метрах.</summary>
        public float WallMargin;

        /// <summary>Враги ближе этого давят на мага, и он кайтит, в метрах.</summary>
        public float ThreatRadius;

        /// <summary>
        /// Давление толпы, на котором маг бежит в полную скорость; слабее — бежит медленнее. Гасит дёрганье мага,
        /// когда одинокий враг только заходит в радиус угрозы.
        /// </summary>
        public float FullKitePressure;

        /// <summary>Сколько секунд длится рывок уклонения.</summary>
        public float DashDuration;

        /// <summary>За сколько секунд до удара шипа маг уходит рывком; в этот миг точка падения замирает.</summary>
        public float DodgeLeadTime;

        /// <summary>Радиус фаербола: попадание, если тело врага ближе суммы радиусов.</summary>
        public float FireballRadius;

        /// <summary>Радиус удара шипа вокруг точки падения; маг задет, если его тело в этом круге.</summary>
        public float SpikeRadius;

        /// <summary>Ширина дуги края арены, из которой выходит одна волна, в градусах.</summary>
        public float SpawnArcDegrees;

        /// <summary>Глубина полосы спавна за краем арены на одного врага: на врага приходится квадрат с этой стороной.</summary>
        public float SpawnSpacing;

        /// <summary>Пауза перед первой волной, в секундах.</summary>
        public float FirstWaveDelay;

        /// <summary>Бросает, если из чисел не собирается рабочий бой.</summary>
        public void Validate()
        {
            if (!(ArenaRadius > 0f)) throw new ArgumentException($"{nameof(ArenaRadius)} must be positive, got {ArenaRadius}.");
            if (!(WallMargin > 0f && WallMargin < ArenaRadius)) throw new ArgumentException($"{nameof(WallMargin)} must be in (0, arena radius), got {WallMargin}.");
            if (!(ThreatRadius > 0f)) throw new ArgumentException($"{nameof(ThreatRadius)} must be positive, got {ThreatRadius}.");
            if (!(DashDuration > 0f)) throw new ArgumentException($"{nameof(DashDuration)} must be positive, got {DashDuration}.");
            if (!(FullKitePressure > 0f)) throw new ArgumentException($"{nameof(FullKitePressure)} must be positive, got {FullKitePressure}.");
            if (!(DodgeLeadTime >= DashDuration))
            {
                throw new ArgumentException(
                    $"{nameof(DodgeLeadTime)} ({DodgeLeadTime}) must cover {nameof(DashDuration)} ({DashDuration}): the dash has to end before the spike lands.");
            }
            if (!(FireballRadius > 0f)) throw new ArgumentException($"{nameof(FireballRadius)} must be positive, got {FireballRadius}.");
            if (!(SpikeRadius > 0f)) throw new ArgumentException($"{nameof(SpikeRadius)} must be positive, got {SpikeRadius}.");
            if (!(SpawnArcDegrees > 0f && SpawnArcDegrees <= 360f)) throw new ArgumentException($"{nameof(SpawnArcDegrees)} must be in (0, 360], got {SpawnArcDegrees}.");
            if (!(SpawnSpacing > 0f)) throw new ArgumentException($"{nameof(SpawnSpacing)} must be positive, got {SpawnSpacing}.");
            if (!(FirstWaveDelay >= 0f)) throw new ArgumentException($"{nameof(FirstWaveDelay)} must be non-negative, got {FirstWaveDelay}.");
        }
    }
}
