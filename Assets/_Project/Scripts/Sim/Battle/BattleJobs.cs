using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Что герой «видит» на тике: ближайшего врага, давление толпы и насколько в неё влез.</summary>
    public struct HeroSense
    {
        /// <summary>Индекс ближайшего врага; −1, если арена пуста.</summary>
        public int NearestIndex;

        /// <summary>Расстояние до ближайшего врага между центрами.</summary>
        public float NearestDistance;

        /// <summary>Куда давит толпа: сумма направлений от врагов в радиусе угрозы, с весом по близости.</summary>
        public float2 Threat;

        /// <summary>Сдвиг, выталкивающий героя из тел врагов, в которые он влез.</summary>
        public float2 Overlap;
    }

    /// <summary>
    /// Обход всей толпы ради одного героя: ближайший враг, давление толпы и выталкивание из тел.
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
}
