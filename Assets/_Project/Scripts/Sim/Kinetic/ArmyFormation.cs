using System;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Сколько врагов одного вида толпы встаёт в строй и в какой линии.</summary>
    public struct ArmyRank
    {
        /// <summary>Индекс вида толпы (тип × ступень).</summary>
        public int Kind;

        /// <summary>Сколько врагов этого вида.</summary>
        public int Count;

        /// <summary>Встаёт в заднюю шеренгу стрелков, а не в полки передней линии.</summary>
        public bool BackLine;

        /// <summary>Порядок внутри полка: меньший встаёт ближе к фронту. Толстые — стеной впереди.</summary>
        public int FrontOrder;
    }

    /// <summary>
    /// Раскладка армии строем: полки-прямоугольники передней линии и шеренга стрелков за ними, лицом к герою.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-23/13 (карточка <c>gdd/20-combat/combat.md</c>): перед боем картина «один
    /// против армии», как в рефе We March as One, а не кольцо со всех сторон. Армия стоит за линией
    /// <see cref="FrontDistance"/> от героя, лицом к нему; передняя линия делится на полки с разрывами — крайние
    /// уже центральных, — стрелки встают сплошной шеренгой позади.
    ///
    /// Раскладка детерминирована и не зависит от сида: строй — это картина, а не случай. Цвета ступеней
    /// перемешиваются внутри полка по хэшу места, чтобы полк не выглядел полосатым.
    /// </remarks>
    public struct ArmyFormation
    {
        /// <summary>Шаг между фигурами в строю, м.</summary>
        public float Spacing;

        /// <summary>Расстояние от героя до первой шеренги, м.</summary>
        public float FrontDistance;

        /// <summary>Разрыв между полками передней линии, м.</summary>
        public float RegimentGap;

        /// <summary>Разрыв между передней линией и шеренгой стрелков, м.</summary>
        public float BackLineGap;

        /// <summary>Во сколько раз фронт армии шире её глубины.</summary>
        public float Aspect;

        /// <summary>Бросает, если из чисел не собирается строй.</summary>
        public void Validate()
        {
            if (!(Spacing > 0f)) throw new ArgumentException($"{nameof(Spacing)} must be positive, got {Spacing}.");
            if (!(FrontDistance > 0f)) throw new ArgumentException($"{nameof(FrontDistance)} must be positive, got {FrontDistance}.");
            if (!(RegimentGap >= 0f)) throw new ArgumentException($"{nameof(RegimentGap)} must be non-negative, got {RegimentGap}.");
            if (!(BackLineGap >= 0f)) throw new ArgumentException($"{nameof(BackLineGap)} must be non-negative, got {BackLineGap}.");
            if (!(Aspect >= 1f)) throw new ArgumentException($"{nameof(Aspect)} must be at least 1, got {Aspect}.");
        }

        /// <summary>
        /// Ставит армию лицом к <paramref name="hero"/> с направления <paramref name="facing"/> (единичный вектор от
        /// героя к армии) и возвращает фигуры в порядке полков. Число фигур — сумма <see cref="ArmyRank.Count"/>.
        /// </summary>
        public CrowdAgent[] Deploy(ArmyRank[] ranks, float2 hero, float2 facing)
        {
            if (ranks == null) throw new ArgumentNullException(nameof(ranks));
            Validate();

            int front = 0, back = 0;
            foreach (ArmyRank rank in ranks)
            {
                if (rank.Count < 0) throw new ArgumentException($"Kind {rank.Kind}: negative count {rank.Count}.", nameof(ranks));
                if (rank.BackLine) back += rank.Count;
                else front += rank.Count;
            }

            int[] frontKinds = Ordered(ranks, backLine: false, front);
            int[] backKinds = Ordered(ranks, backLine: true, back);
            var agents = new CrowdAgent[front + back];

            // Ширина армии — из её площади и пропорции; полки делят фронт с весами: крайние уже центральных.
            int total = front + back;
            int columns = math.max(1, (int)math.ceil(math.sqrt(total * Aspect)));
            float[] weights = RegimentWeights(front);
            float weightSum = 0f;
            foreach (float w in weights) weightSum += w;

            float2 right = new float2(facing.y, -facing.x);
            float heading = math.atan2(-facing.x, -facing.y);
            int placed = 0;
            float depthFront = 0f;

            float frontWidth = (columns - 1) * Spacing + (weights.Length - 1) * RegimentGap;
            float cursor = -frontWidth * 0.5f;
            int taken = 0;
            for (int r = 0; r < weights.Length; r++)
            {
                int count = r == weights.Length - 1 ? front - taken : (int)math.round(front * weights[r] / weightSum);
                count = math.min(count, front - taken);
                int regimentColumns = math.max(1, (int)math.round(columns * weights[r] / weightSum));
                int rows = (count + regimentColumns - 1) / regimentColumns;
                depthFront = math.max(depthFront, rows * Spacing);

                for (int i = 0; i < count; i++)
                {
                    int row = i / regimentColumns;
                    int column = i % regimentColumns;
                    float2 local = new float2(cursor + column * Spacing, FrontDistance + row * Spacing);
                    agents[placed++] = Agent(frontKinds[taken + i], hero, facing, right, local, heading);
                }

                taken += count;
                cursor += regimentColumns * Spacing + RegimentGap;
            }

            if (back > 0)
            {
                int backColumns = math.max(1, (int)math.floor(frontWidth / Spacing) + 1);
                float backWidth = (math.min(backColumns, back) - 1) * Spacing;
                float backStart = FrontDistance + depthFront + BackLineGap;
                for (int i = 0; i < back; i++)
                {
                    int row = i / backColumns;
                    int column = i % backColumns;
                    float2 local = new float2(-backWidth * 0.5f + column * Spacing, backStart + row * Spacing);
                    agents[placed++] = Agent(backKinds[i], hero, facing, right, local, heading);
                }
            }

            return agents;
        }

        /// <summary>Веса полков передней линии: один полк на малую армию, три — на среднюю, пять — на большую.</summary>
        private static float[] RegimentWeights(int front)
        {
            if (front >= 200) return new[] { 0.6f, 1f, 1f, 1f, 0.6f };
            if (front >= 30) return new[] { 0.7f, 1f, 0.7f };
            return new[] { 1f };
        }

        /// <summary>
        /// Виды фигур одной линии по местам: сначала полосы по <see cref="ArmyRank.FrontOrder"/> (толстые впереди),
        /// а внутри одной полосы ступени перемешаны детерминированно.
        /// </summary>
        private static int[] Ordered(ArmyRank[] ranks, bool backLine, int count)
        {
            var kinds = new int[count];
            var order = new int[count];
            var shuffle = new uint[count];
            int n = 0;
            foreach (ArmyRank rank in ranks)
            {
                if (rank.BackLine != backLine) continue;
                for (int i = 0; i < rank.Count; i++)
                {
                    kinds[n] = rank.Kind;
                    order[n] = rank.FrontOrder;
                    shuffle[n] = math.hash(new uint2((uint)rank.Kind, (uint)i));
                    n++;
                }
            }

            var indices = new int[count];
            for (int i = 0; i < count; i++) indices[i] = i;
            Array.Sort(indices, (a, b) =>
            {
                int byOrder = order[a].CompareTo(order[b]);
                if (byOrder != 0) return byOrder;
                int byHash = shuffle[a].CompareTo(shuffle[b]);
                return byHash != 0 ? byHash : a.CompareTo(b);
            });

            var result = new int[count];
            for (int i = 0; i < count; i++) result[i] = kinds[indices[i]];
            return result;
        }

        private static CrowdAgent Agent(int kind, float2 hero, float2 facing, float2 right, float2 local, float heading) =>
            new CrowdAgent
            {
                Position = hero + right * local.x + facing * local.y,
                Heading = heading,
                Kind = kind,
            };
    }
}
