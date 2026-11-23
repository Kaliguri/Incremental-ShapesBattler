using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Обход всех врагов за тик: кинетический урон от удара физики толпы, затем откат, телеграф и выстрел.
    /// </summary>
    /// <remarks>
    /// Один последовательный проход в фиксированном порядке индексов: бой воспроизводим при одном сиде.
    ///
    /// Сбитый, летящий или лежащий враг не стреляет и теряет начатый замах: «отбросить стрелка до выстрела» — одна
    /// из защит героя (карточка <c>gdd/20-combat/combat.md</c>). Телеграф — секунды сплющивания перед выстрелом;
    /// снаряд вылетает в тот тик, когда телеграф кончается.
    /// </remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct KineticEnemyJob : IJob
    {
        public NativeArray<CrowdAgent> Agents;
        [ReadOnly] public NativeArray<KineticEnemyStats> Stats;
        public NativeArray<KineticEnemy> Enemies;
        public int Count;
        public float2 HeroPosition;
        public bool HeroAlive;
        public float TickDuration;
        public float KineticMinSpeed;
        public float KineticDamagePerSpeed;
        public float KineticDamageCap;

        /// <summary>Индексы врагов, выстреливших на этом тике.</summary>
        public NativeList<int> Shooters;

        public void Execute()
        {
            for (int i = 0; i < Count; i++)
            {
                KineticEnemy enemy = Enemies[i];
                if (enemy.Hp <= 0f) continue;

                CrowdAgent agent = Agents[i];
                KineticEnemyStats stats = Stats[agent.Kind];

                if (agent.Impact > KineticMinSpeed)
                {
                    enemy.Hp -= math.min(KineticDamageCap, (agent.Impact - KineticMinSpeed) * KineticDamagePerSpeed);
                    if (enemy.LastHit != KineticHit.Vortex) enemy.LastHit = KineticHit.Kinetic;
                    enemy.LastImpulse = agent.Velocity;
                }

                enemy.AttackCooldown = math.max(0f, enemy.AttackCooldown - TickDuration);
                if (enemy.Hp <= 0f || agent.Pose != CrowdPose.Standing || !HeroAlive)
                {
                    enemy.Telegraph = 0f;
                    Enemies[i] = enemy;
                    continue;
                }

                float2 toHero = HeroPosition - agent.Position;
                float distance = math.length(toHero);
                if (enemy.Telegraph > 0f)
                {
                    enemy.Telegraph -= TickDuration;
                    if (enemy.Telegraph <= 0f)
                    {
                        enemy.Telegraph = 0f;
                        enemy.AttackCooldown = stats.AttackInterval;
                        Shooters.Add(i);
                    }
                }
                else if (enemy.AttackCooldown <= 0f && distance <= stats.AttackRange)
                {
                    // Половина тика вместо нуля: замах без телеграфа всё равно доходит до выстрела на следующем тике.
                    enemy.Telegraph = math.max(stats.TelegraphSeconds, TickDuration * 0.5f);
                }

                if (distance > 1e-5f && distance <= stats.AttackRange)
                {
                    // Стоящий на дистанции стрелок шагом толпы не доворачивается: смотрит в героя сам.
                    agent.Heading = math.atan2(toHero.x, toHero.y);
                    Agents[i] = agent;
                }

                Enemies[i] = enemy;
            }
        }
    }
}
