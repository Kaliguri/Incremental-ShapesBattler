using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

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
    ///
    /// Фигуры плотно лежат в первых <see cref="Count"/> ячейках: удаление ставит на место ушедшей последнюю
    /// (<see cref="RemoveSwapBack"/>), поэтому индекс фигуры не стабилен между удалениями. Кто держит параллельные
    /// массивы по тем же индексам (бой — HP и откаты атак), обязан повторять ту же перестановку.
    /// </remarks>
    public sealed class CrowdSim : IDisposable
    {
        private const int StepBatchSize = 64;

        private readonly SpatialGrid _grid;

        private CrowdParams _params;
        private NativeArray<CrowdKind> _kinds;
        private NativeArray<CrowdAgent> _previous;
        private NativeArray<CrowdAgent> _current;
        private NativeArray<CrowdAgent> _next;

        /// <param name="capacity">Сколько фигур сим вмещает; память выделяется сразу на всех.</param>
        /// <param name="parameters">Общие числа шага толпы.</param>
        /// <param name="kinds">Таблица типов фигур: <see cref="CrowdAgent.Kind"/> — индекс в ней.</param>
        /// <param name="layout">Геометрия сетки; сторона ячейки не меньше наибольшей дистанции взаимодействия.</param>
        public CrowdSim(int capacity, CrowdParams parameters, CrowdKind[] kinds, SpatialGridLayout layout)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
            if (kinds == null || kinds.Length == 0) throw new ArgumentException("At least one crowd kind is required.", nameof(kinds));
            parameters.Validate();

            float maxRadius = 0f;
            for (int i = 0; i < kinds.Length; i++)
            {
                kinds[i].Validate(i);
                maxRadius = math.max(maxRadius, kinds[i].BodyRadius);
            }

            MaxInteractionDistance = maxRadius * 2f;
            if (layout.CellSize < MaxInteractionDistance)
            {
                throw new ArgumentException(
                    $"Grid cell ({layout.CellSize}) is smaller than the largest interaction distance ({MaxInteractionDistance}): " +
                    "a 3x3 neighbour lookup would miss contacts.", nameof(layout));
            }

            Capacity = capacity;
            _params = parameters;
            _grid = new SpatialGrid(layout, capacity);
            _kinds = new NativeArray<CrowdKind>(kinds, Allocator.Persistent);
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

        /// <summary>Удвоенный наибольший радиус тела: дальше этого фигуры не взаимодействуют ни при каком сочетании типов.</summary>
        public float MaxInteractionDistance { get; }

        /// <summary>Общие числа шага толпы.</summary>
        public CrowdParams Params => _params;

        /// <summary>Таблица типов фигур.</summary>
        public NativeArray<CrowdKind> Kinds => _kinds;

        /// <summary>Состояние до последнего тика.</summary>
        public NativeArray<CrowdAgent> Previous => _previous;

        /// <summary>Состояние после последнего тика.</summary>
        public NativeArray<CrowdAgent> Current => _current;

        /// <summary>Сетка, собранная последним тиком по состоянию ДО его шага.</summary>
        public SpatialGrid Grid => _grid;

        /// <summary>Переносит цель толпы; действует со следующего тика.</summary>
        public void SetGoal(float2 goal) => _params.Goal = goal;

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

        /// <summary>Убирает всех и обнуляет счёт тиков.</summary>
        public void Clear() => ResetHistory(0);

        /// <summary>
        /// Добавляет фигуру в конец и возвращает её индекс. Прошлое состояние равно текущему: показ не тянет новичка
        /// из чужой позиции.
        /// </summary>
        public int Add(CrowdAgent agent)
        {
            if (Count >= Capacity) throw new InvalidOperationException($"Crowd is full ({Capacity}).");
            if (agent.Kind < 0 || agent.Kind >= _kinds.Length)
                throw new ArgumentOutOfRangeException(nameof(agent), agent.Kind, $"Kind index out of the table of {_kinds.Length}.");

            int index = Count++;
            _current[index] = agent;
            _previous[index] = agent;
            return index;
        }

        /// <summary>
        /// Убирает фигуру, ставя на её место последнюю. Возвращает старый индекс переехавшей фигуры (или
        /// <paramref name="index"/>, если убрали последнюю) — параллельные массивы повторяют этот же переезд.
        /// </summary>
        public int RemoveSwapBack(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Count is {Count}.");

            int last = --Count;
            if (index != last)
            {
                _current[index] = _current[last];
                _previous[index] = _previous[last];
            }

            return last;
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
            if (_kinds.IsCreated) _kinds.Dispose();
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
                Kinds = _kinds,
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
