using Unity.Mathematics;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Что случилось в бою — для показа, звука и цифр.</summary>
    public enum BattleEventKind
    {
        /// <summary>Враг убит. <see cref="BattleEvent.Value"/> — золото за него, <see cref="BattleEvent.EnemyKind"/> — тип.</summary>
        Kill = 0,

        /// <summary>Фаербол попал во врага.</summary>
        FireballHit = 1,

        /// <summary>Взрыв фаербола. <see cref="BattleEvent.Value"/> — радиус.</summary>
        Explosion = 2,

        /// <summary>Конус. <see cref="BattleEvent.Direction"/> — куда, <see cref="BattleEvent.Value"/> — дальность.</summary>
        Cone = 3,

        /// <summary>Стрела града упала. <see cref="BattleEvent.Value"/> — радиус удара.</summary>
        ArrowImpact = 4,

        /// <summary>Шип дальника упал. <see cref="BattleEvent.Value"/> — 1, если задел мага.</summary>
        SpikeImpact = 5,

        /// <summary>Маг ушёл рывком. <see cref="BattleEvent.Direction"/> — куда.</summary>
        Dodge = 6,

        /// <summary>Маг получил урон. <see cref="BattleEvent.Value"/> — сколько.</summary>
        HeroHit = 7,

        /// <summary>Маг выпустил залп фаерболов.</summary>
        FireballCast = 8,
    }

    /// <summary>
    /// Одно событие боя. Сим копит их за вызов <see cref="BattleSim.Step"/> и отдаёт пачкой: кор «толпа — данные»
    /// запрещает поштучную рассылку на сотнях убийств в секунду.
    /// </summary>
    public struct BattleEvent
    {
        public BattleEventKind Kind;

        /// <summary>Точка на плоскости арены.</summary>
        public float2 Position;

        /// <summary>Направление, где оно есть; иначе ноль.</summary>
        public float2 Direction;

        /// <summary>Число события; смысл — по <see cref="Kind"/>.</summary>
        public float Value;

        /// <summary>Тип врага для <see cref="BattleEventKind.Kill"/>; иначе −1.</summary>
        public int EnemyKind;
    }
}
