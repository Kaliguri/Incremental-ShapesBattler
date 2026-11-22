using System;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Как ходит один тип фигуры толпы: скорость, размер тела и полоса дистанции до цели. Блиттабельная структура:
    /// таблица типов целиком уезжает в Burst-джоб.
    /// </summary>
    /// <remarks>
    /// Полоса дистанции делает из одного шага и мили, и дальника: мили подходит вплотную
    /// (<see cref="StopDistance"/> — касание тел, <see cref="RetreatDistance"/> — ноль), дальник встаёт на
    /// <see cref="StopDistance"/> и пятится, если цель подошла ближе <see cref="RetreatDistance"/>.
    /// </remarks>
    public struct CrowdKind
    {
        /// <summary>Скорость ходьбы в метрах в секунду на свободном месте.</summary>
        public float MoveSpeed;

        /// <summary>Радиус тела: две фигуры не подходят ближе суммы своих радиусов.</summary>
        public float BodyRadius;

        /// <summary>Дальше этой дистанции до цели фигура идёт к ней, в метрах.</summary>
        public float StopDistance;

        /// <summary>Ближе этой дистанции до цели фигура пятится, в метрах; ноль — не пятится никогда.</summary>
        public float RetreatDistance;

        /// <summary>
        /// Бросает, если из чисел не собирается рабочий тип. Отказ здесь — ошибка конфига, а не повод для фолбэка.
        /// </summary>
        public void Validate(int index)
        {
            if (!(MoveSpeed >= 0f)) throw new ArgumentException($"Kind {index}: {nameof(MoveSpeed)} must be non-negative, got {MoveSpeed}.");
            if (!(BodyRadius > 0f)) throw new ArgumentException($"Kind {index}: {nameof(BodyRadius)} must be positive, got {BodyRadius}.");
            if (!(StopDistance >= 0f)) throw new ArgumentException($"Kind {index}: {nameof(StopDistance)} must be non-negative, got {StopDistance}.");
            if (!(RetreatDistance >= 0f && RetreatDistance <= StopDistance))
            {
                throw new ArgumentException(
                    $"Kind {index}: {nameof(RetreatDistance)} must be in [0, {nameof(StopDistance)}], got {RetreatDistance}.");
            }
        }
    }
}
