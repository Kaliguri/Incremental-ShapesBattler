using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Что маг «видит» на тике: ближайшего врага, давление толпы и насколько в неё влез.</summary>
    public struct HeroSense
    {
        /// <summary>Индекс ближайшего врага; −1, если арена пуста.</summary>
        public int NearestIndex;

        /// <summary>Расстояние до ближайшего врага между центрами.</summary>
        public float NearestDistance;

        /// <summary>Куда давит толпа: сумма направлений от врагов в радиусе угрозы, с весом по близости.</summary>
        public float2 Threat;

        /// <summary>Сдвиг, выталкивающий мага из тел врагов, в которые он влез.</summary>
        public float2 Overlap;
    }

    /// <summary>
    /// Обход всей толпы ради одного мага: ближайший враг для фаербола, давление для кайта и выталкивание из тел.
    /// </summary>
    /// <remarks>
    /// Один последовательный проход: на 10 000 фигур это десятки микросекунд под Burst, и порядок обхода
    /// фиксирован — при равных расстояниях выигрывает меньший индекс, бой воспроизводим.
    /// </remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct HeroSenseJob : IJob
    {
        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        [ReadOnly] public NativeArray<CrowdKind> Kinds;
        public int Count;
        public float2 HeroPosition;
        public float HeroRadius;
        public float ThreatRadius;

        [WriteOnly] public NativeArray<HeroSense> Result;

        public void Execute()
        {
            var sense = new HeroSense { NearestIndex = -1, NearestDistance = float.MaxValue };
            for (int i = 0; i < Count; i++)
            {
                CrowdAgent agent = Agents[i];
                float2 away = HeroPosition - agent.Position;
                float distance = math.length(away);
                if (distance < sense.NearestDistance)
                {
                    sense.NearestDistance = distance;
                    sense.NearestIndex = i;
                }

                if (distance >= ThreatRadius || distance < 1e-5f) continue;

                float2 direction = away / distance;
                sense.Threat += direction * ((ThreatRadius - distance) / ThreatRadius);

                float contact = HeroRadius + Kinds[agent.Kind].BodyRadius;
                if (distance < contact) sense.Overlap += direction * (contact - distance);
            }

            Result[0] = sense;
        }
    }

    /// <summary>
    /// Откаты и атаки всех врагов за тик: удары телом складываются в урон мага, броски шипов — в список бросивших.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct EnemyAttackJob : IJob
    {
        public NativeArray<CrowdAgent> Agents;
        [ReadOnly] public NativeArray<EnemyStats> Stats;
        public NativeArray<EnemyCombat> Combat;
        public int Count;
        public float2 HeroPosition;
        public float TickDuration;

        /// <summary>Урон от ударов телом за этот тик; один элемент.</summary>
        public NativeArray<float> ContactDamage;

        /// <summary>Индексы врагов, бросивших шип в этот тик.</summary>
        public NativeList<int> Throwers;

        public void Execute()
        {
            float contactDamage = 0f;
            for (int i = 0; i < Count; i++)
            {
                EnemyCombat combat = Combat[i];
                if (combat.Hp <= 0f) continue;

                CrowdAgent agent = Agents[i];
                EnemyStats stats = Stats[agent.Kind];
                combat.AttackCooldown = math.max(0f, combat.AttackCooldown - TickDuration);

                float2 toHero = HeroPosition - agent.Position;
                float distance = math.length(toHero);
                if (distance <= stats.AttackRange)
                {
                    if (stats.AttackMode == EnemyAttackMode.Lobbed && distance > 1e-5f)
                    {
                        // Дальник стоит на месте, и шаг толпы его не доворачивает: смотрит в мага сам.
                        agent.Heading = math.atan2(toHero.x, toHero.y);
                        Agents[i] = agent;
                    }

                    if (combat.AttackCooldown <= 0f)
                    {
                        combat.AttackCooldown = stats.AttackInterval;
                        if (stats.AttackMode == EnemyAttackMode.Contact) contactDamage += stats.Damage;
                        else Throwers.Add(i);
                    }
                }

                Combat[i] = combat;
            }

            ContactDamage[0] = contactDamage;
        }
    }
}
