using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Один тик толпы для одной фигуры: шаг к своей дистанции от цели плюс расталкивание с соседями по сетке.
    /// </summary>
    /// <remarks>
    /// Читает только состояние прошлого тика и пишет в отдельный буфер, поэтому результат не зависит от того,
    /// в каком порядке потоки обойдут фигуры: каждая видит соседей такими, какими они были до тика.
    ///
    /// Расталкивание — позиционное, а не силовое: каждая пара снимает долю своего перекрытия, по половине на
    /// фигуру. Силы с интегрированием скорости дают на плотной толпе дрожь и разлёт; сдвиг позиций с потолком
    /// <see cref="CrowdParams.MaxPushPerTick"/> устойчив при любой плотности. Дистанция контакта пары — сумма
    /// радиусов тел её типов.
    /// </remarks>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Default, FloatPrecision = FloatPrecision.Standard)]
    public struct CrowdStepJob : IJobParallelFor
    {
        public CrowdParams Params;
        public SpatialGridLayout Layout;

        [ReadOnly] public NativeArray<CrowdKind> Kinds;
        [ReadOnly] public NativeArray<CrowdAgent> Current;
        [ReadOnly] public NativeArray<int> CellStart;
        [ReadOnly] public NativeArray<int> SortedAgents;

        [WriteOnly] public NativeArray<CrowdAgent> Next;

        /// <summary>Косинус половины угла конуса, в котором сосед считается стоящим впереди.</summary>
        private const float FrontConeCos = 0.5f;

        /// <summary>
        /// Доля дистанции контакта, на которой напор к цели гаснет полностью: от контакта до неё ход плавно
        /// сходит на нет, так что фигуры встают плотно, но не вдавливаются друг в друга.
        /// </summary>
        private const float BlockedAtContactShare = 0.8f;

        public void Execute(int index)
        {
            CrowdAgent self = Current[index];
            CrowdKind kind = Kinds[self.Kind];
            float2 position = self.Position;

            float2 moveDirection = MoveDirection(position, kind, out float speedFactor);
            float2 push = SeparationPush(index, position, kind.BodyRadius, moveDirection, out float freeAhead);
            float2 drive = moveDirection * (kind.MoveSpeed * speedFactor * freeAhead * Params.TickDuration);
            float2 displacement = drive + push;

            Next[index] = new CrowdAgent
            {
                Position = position + displacement,
                Heading = TurnTowards(self.Heading, displacement, kind.MoveSpeed),
                Kind = self.Kind,
            };
        }

        /// <summary>
        /// Единичное направление хода — к цели, если фигура дальше своей дистанции, и от неё, если ближе дистанции
        /// отступа, — и доля полной скорости с плавным торможением у края полосы.
        /// </summary>
        private float2 MoveDirection(float2 position, CrowdKind kind, out float speedFactor)
        {
            float2 toGoal = Params.Goal - position;
            float distance = math.length(toGoal);
            speedFactor = 0f;
            if (distance < 1e-5f) return float2.zero;

            float2 direction = toGoal / distance;
            if (distance > kind.StopDistance)
            {
                speedFactor = math.saturate((distance - kind.StopDistance) / Params.SlowDistance);
                return direction;
            }

            if (distance < kind.RetreatDistance)
            {
                speedFactor = math.saturate((kind.RetreatDistance - distance) / Params.SlowDistance);
                return -direction;
            }

            return float2.zero;
        }

        /// <summary>
        /// Сдвиг от расталкивания и доля свободного хода вперёд, 0..1.
        /// </summary>
        /// <remarks>
        /// Свободный ход гасит напор, когда прямо по курсу вплотную стоит сосед. Без него каждый слой толпы давит
        /// на следующий, сжатие копится к ядру, и позиционное расталкивание его не разжимает: 2 000 фигур под
        /// постоянным напором складывались в тысячи вложенных пар (тест «толпа не схлопывается»).
        /// </remarks>
        private float2 SeparationPush(int index, float2 position, float bodyRadius, float2 moveDirection, out float freeAhead)
        {
            int2 center = Layout.CellCoord(position);
            float2 push = float2.zero;
            int neighbors = 0;
            freeAhead = 1f;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int2 coord = center + new int2(dx, dy);
                    if (math.any(coord < 0) || math.any(coord >= Layout.Dimensions)) continue;

                    int cell = Layout.CellIndex(coord);
                    int end = CellStart[cell + 1];
                    for (int k = CellStart[cell]; k < end; k++)
                    {
                        int other = SortedAgents[k];
                        if (other == index) continue;

                        CrowdAgent neighbour = Current[other];
                        float reach = bodyRadius + Kinds[neighbour.Kind].BodyRadius;
                        float2 away = position - neighbour.Position;
                        float distanceSq = math.lengthsq(away);
                        if (distanceSq >= reach * reach) continue;

                        float distance = math.sqrt(distanceSq);
                        float2 direction = distance > 1e-5f ? away / distance : CoincidentDirection(index, other);
                        push += direction * ((reach - distance) * 0.5f);

                        // Сосед впереди, если он в конусе ±60° от курса.
                        if (math.dot(-direction, moveDirection) > FrontConeCos)
                        {
                            float blockStart = reach * BlockedAtContactShare;
                            freeAhead = math.min(freeAhead, math.saturate((distance - blockStart) / (reach - blockStart)));
                        }

                        if (++neighbors >= Params.MaxNeighbors) return Clamp(push * Params.SeparationStiffness);
                    }
                }
            }

            return Clamp(push * Params.SeparationStiffness);
        }

        private float2 Clamp(float2 push)
        {
            float lengthSq = math.lengthsq(push);
            float max = Params.MaxPushPerTick;
            return lengthSq > max * max ? push * (max / math.sqrt(lengthSq)) : push;
        }

        /// <summary>
        /// Направление развода двух фигур, стоящих в одной точке. Зависит только от пары и противоположно для двух
        /// её сторон, поэтому фигуры расходятся, а не уезжают вместе.
        /// </summary>
        private static float2 CoincidentDirection(int self, int other)
        {
            uint low = (uint)math.min(self, other);
            uint high = (uint)math.max(self, other);
            float angle = (math.hash(new uint2(low, high)) & 0xFFFF) / 65536f * (2f * math.PI);
            math.sincos(angle, out float sin, out float cos);
            float side = self < other ? 1f : -1f;
            return new float2(cos, sin) * side;
        }

        private float TurnTowards(float heading, float2 displacement, float moveSpeed)
        {
            // Доворот только на заметном шаге: в сжатой толпе сдвиги от расталкивания мелкие и
            // разнонаправленные, и следование за ними крутит фигуру на месте.
            float minStep = moveSpeed * Params.TickDuration * 0.25f;
            if (math.lengthsq(displacement) < minStep * minStep) return heading;

            float target = math.atan2(displacement.x, displacement.y);
            float delta = target - heading;
            delta = math.atan2(math.sin(delta), math.cos(delta));
            float maxTurn = Params.TurnRate * Params.TickDuration;
            return heading + math.clamp(delta, -maxTurn, maxTurn);
        }
    }
}
