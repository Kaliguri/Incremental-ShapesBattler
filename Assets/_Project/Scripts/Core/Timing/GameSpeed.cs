namespace ShapesBattler.Core.Timing
{
    /// <summary>
    /// Ступень скорости игры, которую выбирает игрок.
    /// </summary>
    /// <remarks>
    /// Скорость — это число тиков сима за кадр, а не множитель шага: при большем <c>dt</c> расталкивание
    /// толпы разваливается (журнал «the crowd is data, not GameObjects»). Значения уходят в сейв настроек,
    /// поэтому новые ступени только дописываются в конец.
    /// </remarks>
    public enum GameSpeed
    {
        X1 = 0,
        X2 = 1,
        X3 = 2,
    }

    /// <summary>
    /// Числа за ступенями <see cref="GameSpeed"/>.
    /// </summary>
    public static class GameSpeedExtensions
    {
        /// <summary>
        /// Во сколько раз игровое время идёт быстрее реального: столько тиков сим делает на один тик часов.
        /// </summary>
        public static int TickMultiplier(this GameSpeed speed)
        {
            switch (speed)
            {
                case GameSpeed.X1: return 1;
                case GameSpeed.X2: return 2;
                case GameSpeed.X3: return 3;
                default: throw new System.ArgumentOutOfRangeException(nameof(speed), speed, null);
            }
        }
    }
}
