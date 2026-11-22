namespace ShapesBattler.Core.Timing
{
    /// <summary>
    /// Частота сима — архитектурная константа, а не настройка баланса.
    /// </summary>
    /// <remarks>
    /// 30 Гц выбраны кором «толпа — это данные» (тех-журнал, 2026-11-22): на 10 000 фигур тик дороже кадра
    /// отрисовки, а гладкость движения даёт интерполяция показа. Смена частоты меняет поведение толпы, поэтому
    /// число живёт в одном месте.
    /// </remarks>
    public static class SimTime
    {
        /// <summary>Тиков сима в секунду игрового времени.</summary>
        public const int TickRate = 30;

        /// <summary>Длина тика в секундах игрового времени.</summary>
        public const float TickDuration = 1f / TickRate;
    }
}
