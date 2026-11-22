using System;

namespace ShapesBattler.Core.Timing
{
    /// <summary>
    /// Переводит реальное время кадра в целое число тиков сима и долю до следующего тика для интерполяции показа.
    /// </summary>
    /// <remarks>
    /// Скорость игры умножает накопленное время, а не длину тика: на ×3 сим делает втрое больше тиков той же
    /// длины. Длина тика постоянна, поэтому расталкивание и любая другая физика толпы ведут себя одинаково на
    /// любой скорости.
    ///
    /// Если кадр затянулся и тиков набралось больше потолка, лишнее время выбрасывается, а не догоняется:
    /// догон добавил бы следующему кадру ещё работы, и сим ушёл бы в спираль. Выброшенные тики считаются в
    /// <see cref="DroppedTicks"/> и показываются на стенде — замедление игры обязано быть видно.
    /// </remarks>
    public sealed class FixedTickClock
    {
        private readonly double _tickDuration;
        private readonly int _maxTicksPerFrameAtX1;
        private double _accumulated;

        /// <param name="tickRate">Тиков в секунду игрового времени.</param>
        /// <param name="maxTicksPerFrameAtX1">Потолок тиков за кадр на скорости ×1; на ×N потолок в N раз выше.</param>
        public FixedTickClock(int tickRate, int maxTicksPerFrameAtX1)
        {
            if (tickRate <= 0) throw new ArgumentOutOfRangeException(nameof(tickRate), tickRate, "Tick rate must be positive.");
            if (maxTicksPerFrameAtX1 <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxTicksPerFrameAtX1), maxTicksPerFrameAtX1, "Tick cap must be positive.");

            _tickDuration = 1.0 / tickRate;
            _maxTicksPerFrameAtX1 = maxTicksPerFrameAtX1;
        }

        /// <summary>Длина одного тика в секундах игрового времени.</summary>
        public double TickDuration => _tickDuration;

        /// <summary>Доля пути от предыдущего тика к текущему, 0..1: где показ находится между двумя состояниями сима.</summary>
        public float Alpha => (float)(_accumulated / _tickDuration);

        /// <summary>Сколько тиков выброшено из-за потолка за всё время жизни часов.</summary>
        public long DroppedTicks { get; private set; }

        /// <summary>
        /// Продвигает часы на кадр и возвращает, сколько тиков сим должен сделать в этом кадре.
        /// </summary>
        /// <param name="realDeltaSeconds">Реальная длительность кадра.</param>
        /// <param name="speed">Ступень скорости игры.</param>
        public int Advance(double realDeltaSeconds, GameSpeed speed)
        {
            if (realDeltaSeconds < 0) throw new ArgumentOutOfRangeException(nameof(realDeltaSeconds), realDeltaSeconds, null);

            int multiplier = speed.TickMultiplier();
            _accumulated += realDeltaSeconds * multiplier;

            int ticks = (int)Math.Floor(_accumulated / _tickDuration);
            _accumulated -= ticks * _tickDuration;

            int cap = _maxTicksPerFrameAtX1 * multiplier;
            if (ticks > cap)
            {
                DroppedTicks += ticks - cap;
                ticks = cap;
            }

            return ticks;
        }

        /// <summary>Сбрасывает накопленное время, например при перезапуске стенда.</summary>
        public void Reset()
        {
            _accumulated = 0;
        }
    }
}
