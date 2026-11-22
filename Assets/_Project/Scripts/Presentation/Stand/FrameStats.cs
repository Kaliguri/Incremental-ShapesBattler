namespace ShapesBattler.Presentation.Stand
{
    /// <summary>
    /// Скользящий замер стенда: средние за окно, а не мгновенные значения кадра, чтобы числа читались глазом.
    /// </summary>
    public sealed class FrameStats
    {
        private readonly double _window;

        private double _elapsed;
        private int _frames;
        private int _ticks;
        private double _simMilliseconds;
        private double _renderMilliseconds;

        /// <param name="windowSeconds">Длина окна усреднения в секундах реального времени.</param>
        public FrameStats(double windowSeconds)
        {
            _window = windowSeconds;
        }

        /// <summary>Кадров в секунду за последнее окно.</summary>
        public double Fps { get; private set; }

        /// <summary>Средняя длительность кадра за окно, мс.</summary>
        public double FrameMilliseconds { get; private set; }

        /// <summary>Среднее время одного тика сима (сетка + шаг) за окно, мс.</summary>
        public double SimMillisecondsPerTick { get; private set; }

        /// <summary>Тиков сима в секунду реального времени за окно.</summary>
        public double TicksPerSecond { get; private set; }

        /// <summary>Среднее время подготовки отрисовки толпы за кадр (матрицы + вызовы), мс.</summary>
        public double RenderMilliseconds { get; private set; }

        /// <summary>
        /// Добавляет кадр. Возвращает <c>true</c>, когда окно закрылось и средние обновились.
        /// </summary>
        public bool AddFrame(double deltaSeconds, int ticks, double simMilliseconds, double renderMilliseconds)
        {
            _elapsed += deltaSeconds;
            _frames++;
            _ticks += ticks;
            _simMilliseconds += simMilliseconds;
            _renderMilliseconds += renderMilliseconds;

            if (_elapsed < _window) return false;

            Fps = _frames / _elapsed;
            FrameMilliseconds = _elapsed * 1000.0 / _frames;
            SimMillisecondsPerTick = _ticks > 0 ? _simMilliseconds / _ticks : 0;
            TicksPerSecond = _ticks / _elapsed;
            RenderMilliseconds = _renderMilliseconds / _frames;

            _elapsed = 0;
            _frames = 0;
            _ticks = 0;
            _simMilliseconds = 0;
            _renderMilliseconds = 0;
            return true;
        }
    }
}
