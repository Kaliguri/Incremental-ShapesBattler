using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Своя цель фигуры вместо общей цели толпы: место в строю отряда или точка бегства. Ноль во всех полях — фигура
    /// идёт к общей цели <see cref="CrowdParams.Goal"/> своей полосой дистанции, как прежде.
    /// </summary>
    /// <remarks>
    /// В отличие от <see cref="CrowdControl"/> это не приказ на один шаг, а постоянное поле: владелец толпы переписывает его
    /// сам, когда решает, а шаг толпы только читает. Лежит параллельно фигурам и переезжает с ними при
    /// <see cref="CrowdSim.RemoveSwapBack"/>. Читается только веткой с физикой: бой кинетика — единственный, кто водит
    /// фигуры строем.
    /// </remarks>
    public struct CrowdSteer
    {
        /// <summary>Фигура идёт к <see cref="Goal"/>, а не к общей цели толпы.</summary>
        public bool Active;

        /// <summary>Куда идти, м: фигура подходит и встаёт в точке, плавно сбрасывая ход.</summary>
        public float2 Goal;

        /// <summary>Курс, который фигура держит на месте и к которому возвращается после кувырка, рад.</summary>
        public float Heading;

        /// <summary>Множитель скорости хода типа: больше единицы — догоняет строй или бежит.</summary>
        public float SpeedScale;
    }
}
