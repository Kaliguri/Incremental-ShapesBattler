using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Обход всех врагов за тик: кинетический урон от удара физики толпы и вспышка попадания. Залпы, сигнал атаки и
    /// мораль решает отряд (<see cref="KineticSquadJob"/>).
    /// </summary>
    /// <remarks>Один последовательный проход в фиксированном порядке индексов: бой воспроизводим при одном сиде.</remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct KineticEnemyJob : IJob
    {
        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        public NativeArray<KineticEnemy> Enemies;
        public int Count;
        public float TickDuration;
        public float KineticMinSpeed;
        public float KineticDamagePerSpeed;
        public float KineticDamageCap;
        public float KineticDamageSpread;

        /// <summary>Сколько секунд длится вспышка попадания.</summary>
        public const float HitFlashSeconds = 0.12f;

        public void Execute()
        {
            for (int i = 0; i < Count; i++)
            {
                KineticEnemy enemy = Enemies[i];
                if (enemy.Hp <= 0f) continue;

                CrowdAgent agent = Agents[i];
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

                enemy.HitFlash = math.max(0f, enemy.HitFlash - TickDuration);
                if (agent.Pose == CrowdPose.Standing) enemy.VortexEjected = false;
                Enemies[i] = enemy;
            }
        }
    }
}
