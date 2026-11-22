using System;
using Unity.Collections;
using Unity.Jobs;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Толпа фигур как данные: массивы состояний в <c>NativeArray</c>, шагаемые Burst-джобами на фиксированном тике.
    /// </summary>
    /// <remarks>
    /// Кор проекта — «толпа это данные, а не GameObject'ы» (тех-журнал, 2026-11-22). Сим не знает о рендере:
    /// показ читает <see cref="Previous"/> и <see cref="Current"/> и сам интерполирует между ними, а этот же класс
    /// без единого изменения гоняется в тестах и в будущем headless-балансе.
    ///
    /// Состояния живут тройным буфером: тик читает текущее и пишет в свободный, после чего буферы сдвигаются
    /// по кругу (прошлое ← текущее ← новое). Копий нет, а показ всегда имеет пару «до и после последнего тика».
    /// </remarks>
    public sealed class CrowdSim : IDisposable
    {
        private const int StepBatchSize = 64;

        private readonly CrowdParams _params;
        private readonly SpatialGrid _grid;

        private NativeArray<CrowdAgent> _previous;
        private NativeArray<CrowdAgent> _current;
        private NativeArray<CrowdAgent> _next;

        /// <param name="capacity">Сколько фигур сим вмещает; память выделяется сразу на всех.</param>
        /// <param name="parameters">Числа шага толпы.</param>
        /// <param name="layout">Геометрия сетки; сторона ячейки не меньше дистанции взаимодействия.</param>
        public CrowdSim(int capacity, CrowdParams parameters, SpatialGridLayout layout)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
            parameters.Validate();
            if (layout.CellSize < parameters.InteractionDistance)
            {
                throw new ArgumentException(
                    $"Grid cell ({layout.CellSize}) is smaller than the interaction distance ({parameters.InteractionDistance}): " +
                    "a 3x3 neighbour lookup would miss contacts.", nameof(layout));
            }

            Capacity = capacity;
            _params = parameters;
            _grid = new SpatialGrid(layout, capacity);
            _previous = new NativeArray<CrowdAgent>(capacity, Allocator.Persistent);
            _current = new NativeArray<CrowdAgent>(capacity, Allocator.Persistent);
            _next = new NativeArray<CrowdAgent>(capacity, Allocator.Persistent);
        }

        /// <summary>Сколько фигур сим вмещает.</summary>
        public int Capacity { get; }

        /// <summary>Сколько фигур сейчас на арене: первые <see cref="Count"/> элементов буферов.</summary>
        public int Count { get; private set; }

        /// <summary>Сколько тиков прошло с последней расстановки.</summary>
        public long Tick { get; private set; }

        /// <summary>Числа, по которым шагает толпа.</summary>
        public CrowdParams Params => _params;

        /// <summary>Состояние до последнего тика.</summary>
        public NativeArray<CrowdAgent> Previous => _previous;

        /// <summary>Состояние после последнего тика.</summary>
        public NativeArray<CrowdAgent> Current => _current;

        /// <summary>Сетка, собранная последним тиком.</summary>
        public SpatialGrid Grid => _grid;

        /// <summary>Расставляет <paramref name="count"/> фигур по кольцу заново и обнуляет счёт тиков.</summary>
        public void Respawn(int count, CrowdSpawnRing ring, uint seed)
        {
            if (count < 0 || count > Capacity) throw new ArgumentOutOfRangeException(nameof(count), count, $"Capacity is {Capacity}.");

            ring.Fill(_current, count, seed);
            ResetHistory(count);
        }

        /// <summary>Ставит фигуры в заданные состояния — для проверок и сценариев, где раскладка известна заранее.</summary>
        public void SetAgents(CrowdAgent[] agents)
        {
            if (agents == null) throw new ArgumentNullException(nameof(agents));
            if (agents.Length > Capacity) throw new ArgumentOutOfRangeException(nameof(agents), agents.Length, $"Capacity is {Capacity}.");

            NativeArray<CrowdAgent>.Copy(agents, _current, agents.Length);
            ResetHistory(agents.Length);
        }

        /// <summary>
        /// Делает <paramref name="ticks"/> тиков подряд одной цепочкой джобов и ждёт её. Скорость игры приходит сюда
        /// числом тиков, а не длиной шага.
        /// </summary>
        public void Step(int ticks = 1)
        {
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, null);

            JobHandle handle = default;
            for (int i = 0; i < ticks; i++) handle = ScheduleTick(handle);
            handle.Complete();
        }

        public void Dispose()
        {
            _grid.Dispose();
            if (_previous.IsCreated) _previous.Dispose();
            if (_current.IsCreated) _current.Dispose();
            if (_next.IsCreated) _next.Dispose();
        }

        private JobHandle ScheduleTick(JobHandle dependency)
        {
            JobHandle grid = _grid.ScheduleBuild(_current, Count, dependency);

            JobHandle step = new CrowdStepJob
            {
                Params = _params,
                Layout = _grid.Layout,
                Current = _current,
                CellStart = _grid.CellStart,
                SortedAgents = _grid.SortedAgents,
                Next = _next,
            }.Schedule(Count, StepBatchSize, grid);

            // Джобы уже держат ссылки на свои буферы; сдвиг имён готовит следующий тик цепочки.
            NativeArray<CrowdAgent> freed = _previous;
            _previous = _current;
            _current = _next;
            _next = freed;
            Tick++;

            return step;
        }

        private void ResetHistory(int count)
        {
            Count = count;
            Tick = 0;
            NativeArray<CrowdAgent>.Copy(_current, _previous, count);
        }
    }
}
