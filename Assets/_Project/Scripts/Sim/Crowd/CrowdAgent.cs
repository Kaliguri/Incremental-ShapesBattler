using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Состояние одной фигуры толпы на тике: где стоит, куда смотрит и какого она типа. Плоскость сима — XZ мира,
    /// здесь (x, y).
    /// </summary>
    /// <remarks>
    /// Поля после <see cref="Kind"/> — физика толпы (<see cref="CrowdPhysics"/>). Без физики они остаются нулями:
    /// фигура стоит на земле и ходит только шагом к цели.
    /// </remarks>
    public struct CrowdAgent
    {
        /// <summary>Позиция на арене в метрах; <c>y</c> сима — это ось Z мира.</summary>
        public float2 Position;

        /// <summary>Поворот вокруг вертикали в радианах: 0 смотрит в +Z мира, π/2 — в +X.</summary>
        public float Heading;

        /// <summary>Индекс типа в таблице <see cref="CrowdKind"/> сима: от него скорость, тело и дистанция до цели.</summary>
        public int Kind;

        /// <summary>Скорость по плоскости арены от ударов, м/с: отброс, скольжение, полёт. Свой шаг к цели сюда не входит.</summary>
        public float2 Velocity;

        /// <summary>Высота над землёй в метрах; ноль — на земле.</summary>
        public float Height;

        /// <summary>Вертикальная скорость, м/с, вверх — плюс.</summary>
        public float VerticalSpeed;

        /// <summary>Стоит, летит или лежит.</summary>
        public CrowdPose Pose;

        /// <summary>Лежит: сколько секунд осталось до подъёма.</summary>
        public float PoseTimer;

        /// <summary>
        /// Сила кинетического удара на ЭТОМ тике, м/с: приземление или удар летящим соседом. Ноль — удара не было.
        /// Действительна только для последнего тика, поэтому читающий урон шагает толпу по одному тику.
        /// </summary>
        public float Impact;

        /// <summary>
        /// Кинетический удар в этом эпизоде уже был: следующий придёт только после того, как фигура поднимется
        /// с земли или, устояв на ногах, остановится. Так урон от падения и домино бьёт не чаще раза за полёт.
        /// </summary>
        public bool KineticSpent;

        /// <summary>Угол кувырка, рад: поворот вокруг горизонтальной оси, заданной <see cref="TumbleYaw"/>. Ноль — стоит прямо.</summary>
        public float Tumble;

        /// <summary>Скорость кувырка в полёте, рад/с.</summary>
        public float TumbleSpeed;

        /// <summary>Направление оси кувырка на плоскости, рад: куда тело опрокидывается — по ходу удара.</summary>
        public float TumbleYaw;

        /// <summary>Скорость вращения вокруг вертикали в полёте, рад/с.</summary>
        public float SpinSpeed;

        /// <summary>Курс исходной позы: к нему тело поворачивается на рекавери, и только из неё ходит и стреляет.</summary>
        public float HomeHeading;
    }

    /// <summary>Поза фигуры в физике толпы.</summary>
    public enum CrowdPose : byte
    {
        /// <summary>На ногах: ходит к цели, расталкивается.</summary>
        Standing = 0,

        /// <summary>В воздухе: летит по баллистике, своего хода нет.</summary>
        Airborne = 1,

        /// <summary>Лежит после жёсткого приземления: не ходит, пока не выйдет <see cref="CrowdAgent.PoseTimer"/>.</summary>
        Downed = 2,

        /// <summary>
        /// Встаёт: за <see cref="CrowdAgent.PoseTimer"/> поворачивается из кувырка обратно в исходную позу. Не ходит и
        /// не стреляет, пока не встанет.
        /// </summary>
        Recovering = 3,
    }
}
