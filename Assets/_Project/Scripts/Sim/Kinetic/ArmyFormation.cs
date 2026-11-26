using System;
using System.Collections.Generic;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Сколько врагов одного вида толпы встаёт в строй, в какой линии и какими отрядами.</summary>
    public struct ArmyRank
    {
        /// <summary>Индекс вида толпы (тип × ступень).</summary>
        public int Kind;

        /// <summary>Сколько врагов этого вида.</summary>
        public int Count;

        /// <summary>Встаёт в заднюю линию стрелков, а не в переднюю.</summary>
        public bool BackLine;

        /// <summary>Порядок внутри линии: меньший встаёт ближе к фронту.</summary>
        public int FrontOrder;

        /// <summary>Сколько бойцов в отряде; ноль — один отряд на весь вид.</summary>
        public int SquadSize;
    }

    /// <summary>Армия в строю: фигуры и отряды, которым они принадлежат.</summary>
    public sealed class ArmyLayout
    {
        /// <summary>Фигуры; фигуры одного отряда идут подряд в порядке мест строя.</summary>
        public CrowdAgent[] Agents;

        /// <summary>Отряды.</summary>
        public SquadPlan[] Squads;

        /// <summary>
        /// Каждая фигура — отряд из одного бойца, лицом к <paramref name="hero"/>: для сцен, где фигуры расставлены руками.
        /// </summary>
        public static ArmyLayout Singles(CrowdAgent[] agents, float2 hero, float spacing)
        {
            if (agents == null) throw new ArgumentNullException(nameof(agents));

            var squads = new SquadPlan[agents.Length];
            for (int i = 0; i < agents.Length; i++)
            {
                float2 facing = math.normalizesafe(hero - agents[i].Position, new float2(0f, -1f));
                squads[i] = new SquadPlan
                {
                    Kind = agents[i].Kind,
                    Start = i,
                    Count = 1,
                    Columns = 1,
                    Spacing = spacing,
                    Anchor = agents[i].Position,
                    Facing = facing,
                };
            }

            return new ArmyLayout { Agents = agents, Squads = squads };
        }
    }

    /// <summary>
    /// Раскладка армии строем из отрядов-блоков: передняя линия, за ней линия стрелков, лицом к герою.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-23/13 и 2026-11-26/2 (карточка <c>gdd/20-combat/combat.md</c>): перед боем картина
    /// «один против армии», как в рефе We March as One, а армия — из отрядов: каждый однородный по типу и рангу, стоит
    /// своим блоком. Отряды встают рядами с разрывами, каждый ряд центрирован; ряд не шире фронта армии, который
    /// считается из её площади и пропорции. Стрелки встают позади передней линии.
    ///
    /// Раскладка детерминирована и не зависит от сида: строй — это картина, а не случай.
    /// </remarks>
    public struct ArmyFormation
    {
        /// <summary>Во сколько раз блок отряда шире своей глубины.</summary>
        private const float SquadAspect = 2f;

        /// <summary>Шаг между фигурами в строю, м.</summary>
        public float Spacing;

        /// <summary>Расстояние от героя до первой шеренги, м.</summary>
        public float FrontDistance;

        /// <summary>Разрыв между отрядами, м.</summary>
        public float RegimentGap;

        /// <summary>Разрыв между передней линией и линией стрелков, м.</summary>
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

        /// <summary>Сколько мест в ряду у отряда из <paramref name="size"/> бойцов.</summary>
        public static int ColumnsFor(int size) => math.max(1, (int)math.ceil(math.sqrt(size * SquadAspect)));

        /// <summary>
        /// Ставит армию лицом к <paramref name="hero"/> с направления <paramref name="facing"/> (единичный вектор от
        /// героя к армии). Число фигур — сумма <see cref="ArmyRank.Count"/>.
        /// </summary>
        public ArmyLayout Deploy(ArmyRank[] ranks, float2 hero, float2 facing)
        {
            if (ranks == null) throw new ArgumentNullException(nameof(ranks));
            Validate();

            var front = new List<(int kind, int size, int order)>();
            var back = new List<(int kind, int size, int order)>();
            int total = 0;
            foreach (ArmyRank rank in ranks)
            {
                if (rank.Count < 0) throw new ArgumentException($"Kind {rank.Kind}: negative count {rank.Count}.", nameof(ranks));
                if (rank.SquadSize < 0) throw new ArgumentException($"Kind {rank.Kind}: negative squad size {rank.SquadSize}.", nameof(ranks));
                if (rank.Count == 0) continue;

                total += rank.Count;
                int squads = rank.SquadSize > 0 ? (rank.Count + rank.SquadSize - 1) / rank.SquadSize : 1;
                List<(int, int, int)> line = rank.BackLine ? back : front;
                for (int s = 0; s < squads; s++)
                {
                    // Поровну: первые отряды берут по лишнему бойцу из остатка.
                    int size = rank.Count / squads + (s < rank.Count % squads ? 1 : 0);
                    line.Add((rank.Kind, size, rank.FrontOrder));
                }
            }

            // Устойчивая сортировка по порядку линии: отряды одного вида остаются рядом.
            front.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.kind.CompareTo(b.kind));
            back.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.kind.CompareTo(b.kind));

            float armyWidth = math.max(1, (int)math.ceil(math.sqrt(total * Aspect))) * Spacing;
            var agents = new CrowdAgent[total];
            var plans = new List<SquadPlan>(front.Count + back.Count);
            float2 toHero = -facing;
            float2 right = new float2(toHero.y, -toHero.x);
            float heading = SquadPlan.HeadingOf(toHero);
            int placed = 0;

            float depth = PlaceLine(front, FrontDistance, armyWidth, hero, facing, right, toHero, heading, agents, plans, ref placed);
            if (back.Count > 0)
            {
                float start = front.Count > 0 ? FrontDistance + depth + BackLineGap : FrontDistance;
                PlaceLine(back, start, armyWidth, hero, facing, right, toHero, heading, agents, plans, ref placed);
            }

            return new ArmyLayout { Agents = agents, Squads = plans.ToArray() };
        }

        /// <summary>
        /// Раскладывает отряды линии рядами не шире фронта армии, начиная с <paramref name="start"/> метров от героя.
        /// Возвращает глубину линии, м.
        /// </summary>
        private float PlaceLine(List<(int kind, int size, int order)> squads, float start, float armyWidth, float2 hero, float2 facing,
            float2 right, float2 toHero, float heading, CrowdAgent[] agents, List<SquadPlan> plans, ref int placed)
        {
            float distance = start;
            int first = 0;
            while (first < squads.Count)
            {
                // Набираем ряд отрядов, пока он помещается во фронт; один отряд встаёт всегда.
                float rowWidth = Width(squads[first].size);
                int last = first;
                while (last + 1 < squads.Count && rowWidth + RegimentGap + Width(squads[last + 1].size) <= armyWidth)
                {
                    last++;
                    rowWidth += RegimentGap + Width(squads[last].size);
                }

                float cursor = -rowWidth * 0.5f;
                float rowDepth = 0f;
                for (int s = first; s <= last; s++)
                {
                    (int kind, int size, _) = squads[s];
                    int columns = ColumnsFor(size);
                    float width = Width(size);
                    float2 anchor = hero + facing * distance + right * -(cursor + width * 0.5f);
                    var plan = new SquadPlan
                    {
                        Kind = kind,
                        Start = placed,
                        Count = size,
                        Columns = columns,
                        Spacing = Spacing,
                        Anchor = anchor,
                        Facing = toHero,
                    };

                    for (int slot = 0; slot < size; slot++)
                    {
                        agents[placed++] = new CrowdAgent
                        {
                            Position = SquadPlan.SlotPosition(anchor, toHero, columns, Spacing, slot, size),
                            Heading = heading,
                            Kind = kind,
                        };
                    }

                    plans.Add(plan);
                    rowDepth = math.max(rowDepth, ((size + columns - 1) / columns) * Spacing);
                    cursor += width + RegimentGap;
                }

                distance += rowDepth + RegimentGap;
                first = last + 1;
            }

            return distance - start - RegimentGap;
        }

        private float Width(int size) => (math.min(size, ColumnsFor(size)) - 1) * Spacing;
    }
}
