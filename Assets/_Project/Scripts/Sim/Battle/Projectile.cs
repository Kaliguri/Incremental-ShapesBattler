using Unity.Mathematics;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Чей снаряд и как он летит.</summary>
    public enum ProjectileKind
    {
        /// <summary>Фаербол мага: прямой полёт лёгкой дугой, бьёт первого врага на пути.</summary>
        Fireball = 0,

        /// <summary>Шип дальника: навесом в мага, точка падения ведёт его до удара.</summary>
        Spike = 1,

        /// <summary>Маг-стрела града: падает навесом в точку и бьёт всех в радиусе стрелы.</summary>
        Arrow = 2,
    }

    /// <summary>
    /// Один снаряд в полёте. Сим плоский и ведёт только проекцию на арену; высоту дуги показ строит сам из
    /// <see cref="Progress"/>: на исход она не влияет, шип бьёт в точку падения, а фаербол — по проекции.
    /// </summary>
    public struct Projectile
    {
        /// <summary>Чей снаряд.</summary>
        public ProjectileKind Kind;

        /// <summary>Откуда вылетел, на плоскости арены.</summary>
        public float2 Origin;

        /// <summary>Фаербол — единичное направление полёта; шип — точка падения.</summary>
        public float2 Target;

        /// <summary>Сколько секунд снаряд в полёте.</summary>
        public float Elapsed;

        /// <summary>Фаербол — время до конца дальности; шип — время до удара.</summary>
        public float Duration;

        /// <summary>Урон попадания.</summary>
        public float Damage;

        /// <summary>Шип: бросок уклонения удался, маг уйдёт рывком перед ударом.</summary>
        public bool WillBeDodged;

        /// <summary>Шип: точка падения замерла и больше не ведёт мага.</summary>
        public bool Locked;

        /// <summary>Фаербол: сколько ещё врагов он может пробить после текущего попадания.</summary>
        public int PierceLeft;

        /// <summary>Фаербол: сколько врагов он уже задел; их id лежат в <see cref="Hit0"/>..<see cref="Hit3"/>.</summary>
        public int HitCount;

        /// <summary>Id задетых врагов: пробивающий фаербол не бьёт одного врага дважды, пока пролетает сквозь него.</summary>
        public uint Hit0, Hit1, Hit2, Hit3;

        /// <summary>Задевал ли фаербол врага с этим id.</summary>
        public bool HasHit(uint id) => (HitCount > 0 && Hit0 == id) || (HitCount > 1 && Hit1 == id) || (HitCount > 2 && Hit2 == id) || (HitCount > 3 && Hit3 == id);

        /// <summary>Запоминает задетого врага.</summary>
        public void RememberHit(uint id)
        {
            switch (HitCount)
            {
                case 0: Hit0 = id; break;
                case 1: Hit1 = id; break;
                case 2: Hit2 = id; break;
                case 3: Hit3 = id; break;
            }

            HitCount++;
        }

        /// <summary>Проекция на арену на прошлом тике.</summary>
        public float2 PreviousGround;

        /// <summary>Проекция на арену на этом тике.</summary>
        public float2 Ground;

        /// <summary>Доля полёта на прошлом тике, 0..1.</summary>
        public float PreviousProgress;

        /// <summary>Доля полёта, 0..1: из неё показ строит дугу.</summary>
        public float Progress => Duration > 0f ? math.saturate(Elapsed / Duration) : 1f;
    }
}
