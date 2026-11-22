using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Состояние одной фигуры толпы на тике: где стоит и куда смотрит. Плоскость сима — XZ мира, здесь (x, y).
    /// </summary>
    public struct CrowdAgent
    {
        /// <summary>Позиция на арене в метрах; <c>y</c> сима — это ось Z мира.</summary>
        public float2 Position;

        /// <summary>Поворот вокруг вертикали в радианах: 0 смотрит в +Z мира, π/2 — в +X.</summary>
        public float Heading;
    }
}
