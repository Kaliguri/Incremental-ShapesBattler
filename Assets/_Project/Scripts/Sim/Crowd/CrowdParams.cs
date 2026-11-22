using System;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Числа, по которым шагает толпа. Блиттабельная структура: целиком уезжает в Burst-джоб.
    /// </summary>
    /// <remarks>
    /// Значения приходят из конфига (на стенде — <c>CrowdStandConfig</c>), а не из кода: здесь только смысл
    /// каждого числа и проверка, что из них собирается рабочий сим.
    /// </remarks>
    public struct CrowdParams
    {
        /// <summary>Длина тика в секундах игрового времени. Постоянна: скорость игры добавляет тики, а не удлиняет их.</summary>
        public float TickDuration;

        /// <summary>Точка, к которой идёт толпа.</summary>
        public float2 Goal;

        /// <summary>Скорость ходьбы в метрах в секунду на свободном месте.</summary>
        public float MoveSpeed;

        /// <summary>Радиус вокруг цели, внутри которого фигура перестаёт к ней тянуться.</summary>
        public float StopRadius;

        /// <summary>Сколько метров до <see cref="StopRadius"/> фигура плавно сбрасывает скорость.</summary>
        public float SlowDistance;

        /// <summary>Радиус тела: две фигуры не должны подходить ближе двух радиусов.</summary>
        public float BodyRadius;

        /// <summary>Какую долю перекрытия пары фигур расталкивание снимает за один тик, 0..1.</summary>
        public float SeparationStiffness;

        /// <summary>Потолок сдвига от расталкивания за тик, в метрах: не даёт плотной толпе «выстреливать» фигурами.</summary>
        public float MaxPushPerTick;

        /// <summary>Сколько соседей учитывается при расталкивании: ограничивает цену тика в самой плотной точке.</summary>
        public int MaxNeighbors;

        /// <summary>Скорость доворота в радианах в секунду.</summary>
        public float TurnRate;

        /// <summary>Дистанция, на которой две фигуры начинают расталкиваться: два радиуса тела.</summary>
        public float InteractionDistance => BodyRadius * 2f;

        /// <summary>
        /// Бросает, если из чисел нельзя собрать рабочий сим. Отказ здесь — ошибка конфига, а не повод для фолбэка.
        /// </summary>
        public void Validate()
        {
            if (!(TickDuration > 0f)) throw new ArgumentException($"{nameof(TickDuration)} must be positive, got {TickDuration}.");
            if (!(MoveSpeed >= 0f)) throw new ArgumentException($"{nameof(MoveSpeed)} must be non-negative, got {MoveSpeed}.");
            if (!(StopRadius >= 0f)) throw new ArgumentException($"{nameof(StopRadius)} must be non-negative, got {StopRadius}.");
            if (!(SlowDistance > 0f)) throw new ArgumentException($"{nameof(SlowDistance)} must be positive, got {SlowDistance}.");
            if (!(BodyRadius > 0f)) throw new ArgumentException($"{nameof(BodyRadius)} must be positive, got {BodyRadius}.");
            if (!(SeparationStiffness > 0f && SeparationStiffness <= 1f))
                throw new ArgumentException($"{nameof(SeparationStiffness)} must be in (0, 1], got {SeparationStiffness}.");
            if (!(MaxPushPerTick > 0f)) throw new ArgumentException($"{nameof(MaxPushPerTick)} must be positive, got {MaxPushPerTick}.");
            if (MaxNeighbors <= 0) throw new ArgumentException($"{nameof(MaxNeighbors)} must be positive, got {MaxNeighbors}.");
            if (!(TurnRate > 0f)) throw new ArgumentException($"{nameof(TurnRate)} must be positive, got {TurnRate}.");
        }
    }
}
