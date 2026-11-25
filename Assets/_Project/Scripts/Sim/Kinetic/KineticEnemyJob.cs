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
    ///
    /// Поворот стрелка джоб не трогает: разворот лицом к герою каждый тик спорил с доворотом шага толпы, и пояс
    /// стрелков вокруг боя дрожал (первый прогон стенда, ГД-решение 2026-11-23/14).
    /// </remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct KineticEnemyJob : IJob
    {
        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        [ReadOnly] public NativeArray<KineticEnemyStats> Stats;
        public NativeArray<KineticEnemy> Enemies;
        public int Count;
        public float2 HeroPosition;
        public bool HeroAlive;
        public float TickDuration;
        public float KineticMinSpeed;
        public float KineticDamagePerSpeed;
        public float KineticDamageCap;
        public float KineticDamageSpread;

        /// <summary>Сколько секунд длится вспышка попадания.</summary>
        public const float HitFlashSeconds = 0.12f;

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
                    // Урон растёт с силой удара — с высотой падения, — с разбросом, который зависит только от тела и
                    // силы удара: падение с той же высоты убивает не всех, а сим остаётся детерминированным.
                    uint hash = math.hash(new uint2(enemy.Id, math.asuint(agent.Impact)));
                    float spread = 1f + KineticDamageSpread * ((hash & 0xFFFF) / 65535f * 2f - 1f);
                    enemy.Hp -= math.min(KineticDamageCap, (agent.Impact - KineticMinSpeed) * KineticDamagePerSpeed * spread);
                    if (enemy.LastHit != KineticHit.Vortex) enemy.LastHit = KineticHit.Kinetic;
                    enemy.HitFlash = HitFlashSeconds;
                    enemy.LastImpulse = agent.Velocity;
                }

                enemy.AttackCooldown = math.max(0f, enemy.AttackCooldown - TickDuration);
                enemy.HitFlash = math.max(0f, enemy.HitFlash - TickDuration);
                if (agent.Pose == CrowdPose.Standing) enemy.VortexEjected = false;
                // Удержанный навыком (заморозка, подвес, хватка) не замахивается, как и сбитый.
                if (enemy.Hp <= 0f || enemy.Held || agent.Pose != CrowdPose.Standing || !HeroAlive)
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

                Enemies[i] = enemy;
            }
        }
    }
}
