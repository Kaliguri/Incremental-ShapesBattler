using System;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Общие для всей толпы числа шага. Блиттабельная структура: целиком уезжает в Burst-джоб. То, что разнится
    /// между типами фигур (скорость, тело, дистанция до цели), живёт в <see cref="CrowdKind"/>.
    /// </summary>
    /// <remarks>
    /// Значения приходят из конфига, а не из кода: здесь только смысл каждого числа и проверка, что из них
    /// собирается рабочий сим.
    /// </remarks>
    public struct CrowdParams
    {
        /// <summary>Длина тика в секундах игрового времени. Постоянна: скорость игры добавляет тики, а не удлиняет их.</summary>
        public float TickDuration;

        /// <summary>Точка, к которой идёт толпа. В бою — позиция мага, обновляется перед каждым тиком.</summary>
        public float2 Goal;

        /// <summary>За сколько метров до своей дистанции фигура плавно сбрасывает скорость.</summary>
        public float SlowDistance;

        /// <summary>Какую долю перекрытия пары фигур расталкивание снимает за один тик, 0..1.</summary>
        public float SeparationStiffness;

        /// <summary>Потолок сдвига от расталкивания за тик, в метрах: не даёт плотной толпе «выстреливать» фигурами.</summary>
        public float MaxPushPerTick;

        /// <summary>Сколько соседей учитывается при расталкивании: ограничивает цену тика в самой плотной точке.</summary>
        public int MaxNeighbors;

        /// <summary>Скорость доворота в радианах в секунду.</summary>
        public float TurnRate;

        /// <summary>
        /// Фигуры не поворачиваются: держат курс, с которым встали. Так строй читается чище, а плотная толпа не
        /// дрожит от доворотов по мелким сдвигам расталкивания (мокап <c>look-v1</c>, реф We March as One).
        /// </summary>
        public bool FixedHeading;

        /// <summary>
        /// Бросает, если из чисел нельзя собрать рабочий сим. Отказ здесь — ошибка конфига, а не повод для фолбэка.
        /// </summary>
        public void Validate()
        {
            if (!(TickDuration > 0f)) throw new ArgumentException($"{nameof(TickDuration)} must be positive, got {TickDuration}.");
            if (!(SlowDistance > 0f)) throw new ArgumentException($"{nameof(SlowDistance)} must be positive, got {SlowDistance}.");
            if (!(SeparationStiffness > 0f && SeparationStiffness <= 1f))
                throw new ArgumentException($"{nameof(SeparationStiffness)} must be in (0, 1], got {SeparationStiffness}.");
            if (!(MaxPushPerTick > 0f)) throw new ArgumentException($"{nameof(MaxPushPerTick)} must be positive, got {MaxPushPerTick}.");
            if (MaxNeighbors <= 0) throw new ArgumentException($"{nameof(MaxNeighbors)} must be positive, got {MaxNeighbors}.");
            if (!(TurnRate > 0f)) throw new ArgumentException($"{nameof(TurnRate)} must be positive, got {TurnRate}.");
        }
    }
}
