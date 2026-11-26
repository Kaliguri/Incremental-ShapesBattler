using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Геометрия равномерной сетки на плоскости арены: где начало, какой размер ячейки, сколько ячеек.
    /// </summary>
    public readonly struct SpatialGridLayout
    {
        /// <summary>Нижний левый угол сетки.</summary>
        public readonly float2 Origin;

        /// <summary>Сторона ячейки в метрах.</summary>
        public readonly float CellSize;

        /// <summary>Единица, делённая на <see cref="CellSize"/>: умножение дешевле деления в горячем цикле.</summary>
        public readonly float InverseCellSize;

        /// <summary>Число ячеек по каждой оси.</summary>
        public readonly int2 Dimensions;

        public SpatialGridLayout(float2 origin, float cellSize, int2 dimensions)
        {
            if (!(cellSize > 0f)) throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize, "Cell size must be positive.");
            if (dimensions.x <= 0 || dimensions.y <= 0)
                throw new ArgumentOutOfRangeException(nameof(dimensions), dimensions, "Grid must have at least one cell per axis.");

            Origin = origin;
            CellSize = cellSize;
            InverseCellSize = 1f / cellSize;
            Dimensions = dimensions;
        }

        /// <summary>Квадратная сетка с центром в <paramref name="center"/>, покрывающая круг радиуса <paramref name="halfExtent"/>.</summary>
        public static SpatialGridLayout Centered(float2 center, float halfExtent, float cellSize)
        {
            int side = (int)math.ceil(halfExtent * 2f / cellSize);
            return new SpatialGridLayout(center - side * cellSize * 0.5f, cellSize, new int2(side, side));
        }

        /// <summary>Сколько всего ячеек.</summary>
        public int CellCount => Dimensions.x * Dimensions.y;

        /// <summary>
        /// Координаты ячейки, в которой лежит точка. Точки за краем прижимаются к крайним ячейкам: сетка от этого
        /// не ломается, только крайние ячейки становятся гуще.
        /// </summary>
        public int2 CellCoord(float2 position)
        {
            int2 coord = (int2)math.floor((position - Origin) * InverseCellSize);
            return math.clamp(coord, int2.zero, Dimensions - 1);
        }

        /// <summary>Плоский индекс ячейки по её координатам.</summary>
        public int CellIndex(int2 coord) => coord.y * Dimensions.x + coord.x;
    }

    /// <summary>
    /// Пространственная сетка толпы: фигуры, разложенные по ячейкам, чтобы сосед искался в 3×3 ячейках, а не
    /// по всей толпе.
    /// </summary>
    /// <remarks>
    /// Сетка пересобирается целиком каждый тик сортировкой подсчётом: <see cref="CellStart"/>[c] — начало ячейки c
    /// в <see cref="SortedAgents"/>, <see cref="CellStart"/>[c + 1] — её конец. Внутри ячейки фигуры идут по
    /// возрастанию индекса, поэтому обход соседей детерминирован при любом раскладе потоков.
    ///
    /// Отвергнута хеш-таблица (<c>NativeParallelMultiHashMap</c>): её порядок обхода зависит от гонки записи
    /// потоков, а на арене фиксированного размера плоский массив ячеек и проще, и быстрее.
    ///
    /// Поиск в 3×3 ячейках верен, пока сторона ячейки не меньше дистанции взаимодействия — это проверяет
    /// конструктор <see cref="CrowdSim"/>.
    /// </remarks>
    public sealed class SpatialGrid : IDisposable
    {
        private NativeArray<int> _cellStart;
        private NativeArray<int> _sortedAgents;
        private NativeArray<int> _agentCell;

        public SpatialGrid(SpatialGridLayout layout, int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");

            Layout = layout;
            Capacity = capacity;
            _cellStart = new NativeArray<int>(layout.CellCount + 1, Allocator.Persistent);
            _sortedAgents = new NativeArray<int>(capacity, Allocator.Persistent);
            _agentCell = new NativeArray<int>(capacity, Allocator.Persistent);
        }

        /// <summary>Геометрия сетки.</summary>
        public SpatialGridLayout Layout { get; private set; }

        /// <summary>
        /// Меняет геометрию сетки: массив ячеек пересоздаётся под новое их число. Звать между шагами, не во время
        /// запланированной пересборки.
        /// </summary>
        public void Relayout(SpatialGridLayout layout)
        {
            if (layout.CellCount != Layout.CellCount)
            {
                _cellStart.Dispose();
                _cellStart = new NativeArray<int>(layout.CellCount + 1, Allocator.Persistent);
            }

            Layout = layout;
        }

        /// <summary>Сколько фигур сетка вмещает.</summary>
        public int Capacity { get; }

        /// <summary>Начала ячеек в <see cref="SortedAgents"/>; длина — число ячеек плюс один.</summary>
        public NativeArray<int> CellStart => _cellStart;

        /// <summary>Индексы фигур, разложенные по ячейкам.</summary>
        public NativeArray<int> SortedAgents => _sortedAgents;

        /// <summary>
        /// Ставит в очередь пересборку сетки по позициям первых <paramref name="count"/> фигур.
        /// </summary>
        public JobHandle ScheduleBuild(NativeArray<CrowdAgent> agents, int count, JobHandle dependency)
        {
            if (count < 0 || count > Capacity) throw new ArgumentOutOfRangeException(nameof(count), count, $"Grid capacity is {Capacity}.");

            var assign = new AssignCellsJob
            {
                Layout = Layout,
                Agents = agents,
                AgentCell = _agentCell,
            }.Schedule(count, 512, dependency);

            return new CountingSortJob
            {
                Count = count,
                AgentCell = _agentCell,
                CellStart = _cellStart,
                SortedAgents = _sortedAgents,
            }.Schedule(assign);
        }

        /// <summary>
        /// Собирает индексы фигур в радиусе от точки, обходя ячейки сетки. Медленный управляемый путь для
        /// проверок и инструментов; сим ищет соседей прямо в джобе.
        /// </summary>
        public void CollectNeighbors(NativeArray<CrowdAgent> agents, float2 position, float radius, List<int> result)
        {
            if (radius > Layout.CellSize)
                throw new ArgumentOutOfRangeException(nameof(radius), radius, $"A 3x3 lookup covers at most one cell ({Layout.CellSize}).");

            result.Clear();
            int2 center = Layout.CellCoord(position);
            float radiusSq = radius * radius;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int2 coord = center + new int2(dx, dy);
                    if (math.any(coord < 0) || math.any(coord >= Layout.Dimensions)) continue;

                    int cell = Layout.CellIndex(coord);
                    for (int k = _cellStart[cell]; k < _cellStart[cell + 1]; k++)
                    {
                        int agent = _sortedAgents[k];
                        if (math.distancesq(agents[agent].Position, position) < radiusSq) result.Add(agent);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_cellStart.IsCreated) _cellStart.Dispose();
            if (_sortedAgents.IsCreated) _sortedAgents.Dispose();
            if (_agentCell.IsCreated) _agentCell.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct AssignCellsJob : IJobParallelFor
        {
            public SpatialGridLayout Layout;
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            [WriteOnly] public NativeArray<int> AgentCell;

            public void Execute(int index)
            {
                AgentCell[index] = Layout.CellIndex(Layout.CellCoord(Agents[index].Position));
            }
        }

        /// <summary>
        /// Сортировка подсчётом без отдельного массива курсоров: считаем размеры ячеек, превращаем их в
        /// концы ячеек накопленной суммой и раскладываем фигуры с конца, уменьшая конец до начала.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        private struct CountingSortJob : IJob
        {
            public int Count;
            [ReadOnly] public NativeArray<int> AgentCell;
            public NativeArray<int> CellStart;
            [WriteOnly] public NativeArray<int> SortedAgents;

            public void Execute()
            {
                int cells = CellStart.Length - 1;
                for (int c = 0; c <= cells; c++) CellStart[c] = 0;

                for (int i = 0; i < Count; i++) CellStart[AgentCell[i]]++;

                for (int c = 1; c < cells; c++) CellStart[c] += CellStart[c - 1];

                for (int i = Count - 1; i >= 0; i--)
                {
                    int cell = AgentCell[i];
                    int slot = --CellStart[cell];
                    SortedAgents[slot] = i;
                }

                CellStart[cells] = Count;
            }
        }
    }
}
