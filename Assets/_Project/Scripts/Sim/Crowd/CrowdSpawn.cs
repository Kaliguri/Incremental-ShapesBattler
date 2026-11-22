using System;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Раскладка толпы по кольцу вокруг цели: фигуры стоят в полосе снаружи круга и смотрят в центр.
    /// </summary>
    public readonly struct CrowdSpawnRing
    {
        /// <summary>Центр кольца.</summary>
        public readonly float2 Center;

        /// <summary>Внутренний радиус полосы, в метрах.</summary>
        public readonly float InnerRadius;

        /// <summary>Шаг между фигурами в полосе: на одну фигуру приходится квадрат с этой стороной.</summary>
        public readonly float Spacing;

        public CrowdSpawnRing(float2 center, float innerRadius, float spacing)
        {
            if (!(innerRadius > 0f)) throw new ArgumentOutOfRangeException(nameof(innerRadius), innerRadius, "Inner radius must be positive.");
            if (!(spacing > 0f)) throw new ArgumentOutOfRangeException(nameof(spacing), spacing, "Spacing must be positive.");

            Center = center;
            InnerRadius = innerRadius;
            Spacing = spacing;
        }

        /// <summary>Внешний радиус полосы, в которую влезает <paramref name="count"/> фигур.</summary>
        public float OuterRadius(int count)
        {
            float area = count * Spacing * Spacing;
            return math.sqrt(InnerRadius * InnerRadius + area / math.PI);
        }

        /// <summary>
        /// Заполняет первые <paramref name="count"/> фигур равномерно по площади полосы. Один сид — одна раскладка.
        /// </summary>
        public void Fill(NativeArray<CrowdAgent> agents, int count, uint seed)
        {
            if (seed == 0) throw new ArgumentOutOfRangeException(nameof(seed), seed, "Seed must be non-zero.");
            if (count < 0 || count > agents.Length) throw new ArgumentOutOfRangeException(nameof(count), count, null);

            var random = new Unity.Mathematics.Random(seed);
            float innerSq = InnerRadius * InnerRadius;
            float outer = OuterRadius(count);
            float outerSq = outer * outer;

            for (int i = 0; i < count; i++)
            {
                float angle = random.NextFloat(0f, 2f * math.PI);
                float radius = math.sqrt(math.lerp(innerSq, outerSq, random.NextFloat()));
                math.sincos(angle, out float sin, out float cos);
                float2 offset = new float2(cos, sin) * radius;

                agents[i] = new CrowdAgent
                {
                    Position = Center + offset,
                    Heading = math.atan2(-offset.x, -offset.y),
                };
            }
        }
    }
}
