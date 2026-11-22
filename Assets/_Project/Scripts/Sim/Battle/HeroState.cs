using Unity.Mathematics;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Состояние мага на тике.</summary>
    public struct HeroState
    {
        /// <summary>Позиция на прошлом тике — для интерполяции показа.</summary>
        public float2 PreviousPosition;

        /// <summary>Позиция на арене.</summary>
        public float2 Position;

        /// <summary>Куда маг смотрит: единичный вектор на плоскости арены.</summary>
        public float2 Facing;

        /// <summary>Сколько HP осталось.</summary>
        public float Hp;

        /// <summary>Секунд до следующего фаербола.</summary>
        public float FireballCooldown;

        /// <summary>Секунд до следующего конуса.</summary>
        public float ConeCooldown;

        /// <summary>Секунд до следующего залпа града.</summary>
        public float HailCooldown;

        /// <summary>Куда ударил последний конус: единичный вектор на плоскости арены.</summary>
        public float2 ConeDirection;

        /// <summary>Сколько секунд прошло с последнего конуса — показ рисует по нему волну огня.</summary>
        public float ConeAge;

        /// <summary>Сколько секунд рывка уклонения ещё осталось; ноль — рывка нет.</summary>
        public float DashRemaining;

        /// <summary>Скорость рывка, метров в секунду по плоскости.</summary>
        public float2 DashVelocity;

        /// <summary>Жив ли маг.</summary>
        public bool Alive => Hp > 0f;

        /// <summary>Идёт ли рывок уклонения.</summary>
        public bool Dashing => DashRemaining > 0f;
    }

    /// <summary>Чем кончилась попытка.</summary>
    public enum BattleOutcome
    {
        /// <summary>Бой идёт.</summary>
        None = 0,

        /// <summary>Убиты все враги всех волн.</summary>
        Victory = 1,

        /// <summary>Маг погиб.</summary>
        Defeat = 2,
    }

    /// <summary>
    /// Счётчики попытки: убийства, золото, урон, броски и уклонения. Наружу уходят пачкой, а не поштучными
    /// событиями: на сотнях убийств в секунду поштучная рассылка топит показ (кор «толпа — данные»).
    /// </summary>
    public struct BattleReport
    {
        /// <summary>Сколько врагов убито.</summary>
        public int Kills;

        /// <summary>Сколько золота заработано.</summary>
        public double Gold;

        /// <summary>Сколько урона получил маг.</summary>
        public float DamageTaken;

        /// <summary>Сколько фаерболов выпущено, включая ответные.</summary>
        public int FireballsCast;

        /// <summary>Сколько шипов брошено в мага.</summary>
        public int SpikesThrown;

        /// <summary>Сколько раз маг ушёл рывком.</summary>
        public int Dodges;

        /// <summary>Сколько ответных выстрелов.</summary>
        public int CounterShots;

        /// <summary>Сколько волн вышло на арену.</summary>
        public int WavesSpawned;

        /// <summary>Сколько конусов выпущено.</summary>
        public int ConeCasts;

        /// <summary>Сколько залпов града выпущено.</summary>
        public int HailVolleys;

        /// <summary>Сколько урона нанесли взрывы фаерболов.</summary>
        public float ExplosionDamage;
    }
}
