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
    ///
    /// Физика (<see cref="CrowdPhysics"/>) живёт в самих состояниях фигур, поэтому едет через тройной буфер и
    /// перестановки бесплатно. Толчки снаружи копятся в ящике <see cref="AddVelocity"/> и забираются первым тиком
    /// следующего <see cref="Step"/>: бой пишет в ящик между тиками и не трогает буферы шага.
    /// </remarks>
    public sealed class CrowdSim : IDisposable
    {
        private const int StepBatchSize = 64;

        private readonly SpatialGrid _grid;

        private readonly CrowdPhysics _physics;

        private CrowdParams _params;
        private NativeArray<CrowdKind> _kinds;
        private NativeArray<float> _kindMass;
        private NativeArray<float3> _impulses;
        private bool _hasImpulses;
        private NativeArray<CrowdControl> _controls;
        private bool _hasControls;
        private NativeArray<CrowdSteer> _steering;
        private NativeArray<CrowdAgent> _previous;
        private NativeArray<CrowdAgent> _current;
        private NativeArray<CrowdAgent> _next;

        /// <param name="capacity">Сколько фигур сим вмещает; память выделяется сразу на всех.</param>
        /// <param name="parameters">Общие числа шага толпы.</param>
        /// <param name="kinds">Таблица типов фигур: <see cref="CrowdAgent.Kind"/> — индекс в ней.</param>
        /// <param name="layout">Геометрия сетки; сторона ячейки не меньше наибольшей дистанции взаимодействия.</param>
        public CrowdSim(int capacity, CrowdParams parameters, CrowdKind[] kinds, SpatialGridLayout layout)
            : this(capacity, parameters, kinds, layout, CrowdPhysics.None, null)
        {
        }

        /// <param name="capacity">Сколько фигур сим вмещает; память выделяется сразу на всех.</param>
        /// <param name="parameters">Общие числа шага толпы.</param>
        /// <param name="kinds">Таблица типов фигур: <see cref="CrowdAgent.Kind"/> — индекс в ней.</param>
        /// <param name="layout">Геометрия сетки; сторона ячейки не меньше наибольшей дистанции взаимодействия.</param>
        /// <param name="physics">Числа физики толпы; <see cref="CrowdPhysics.None"/> — без физики.</param>
        /// <param name="kindMasses">Масса каждого типа; обязательна при включённой физике, длина — как у <paramref name="kinds"/>.</param>
        public CrowdSim(int capacity, CrowdParams parameters, CrowdKind[] kinds, SpatialGridLayout layout, CrowdPhysics physics,
            float[] kindMasses)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
            if (kinds == null || kinds.Length == 0) throw new ArgumentException("At least one crowd kind is required.", nameof(kinds));
            parameters.Validate();
            physics.Validate();
            if (physics.Enabled)
            {
                if (kindMasses == null || kindMasses.Length != kinds.Length)
                    throw new ArgumentException("Crowd physics needs a mass for every kind.", nameof(kindMasses));
                for (int i = 0; i < kindMasses.Length; i++)
                {
                    if (!(kindMasses[i] > 0f))
                        throw new ArgumentException($"Kind {i}: mass must be positive, got {kindMasses[i]}.", nameof(kindMasses));
                }
            }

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
            _physics = physics;
            _grid = new SpatialGrid(layout, capacity);
            _kinds = new NativeArray<CrowdKind>(kinds, Allocator.Persistent);
            _kindMass = new NativeArray<float>(kinds.Length, Allocator.Persistent);
            for (int i = 0; i < kinds.Length; i++) _kindMass[i] = physics.Enabled ? kindMasses[i] : 1f;
            _impulses = new NativeArray<float3>(capacity, Allocator.Persistent);
            _controls = new NativeArray<CrowdControl>(capacity, Allocator.Persistent);
            _steering = new NativeArray<CrowdSteer>(capacity, Allocator.Persistent);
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

        /// <summary>Числа физики толпы; выключенная — <see cref="CrowdPhysics.Enabled"/> ложно.</summary>
        public CrowdPhysics Physics => _physics;

        /// <summary>Масса типа фигуры для физики.</summary>
        public float MassOf(int kind) => _kindMass[kind];

        /// <summary>Таблица типов фигур.</summary>
        public NativeArray<CrowdKind> Kinds => _kinds;

        /// <summary>Состояние до последнего тика.</summary>
        public NativeArray<CrowdAgent> Previous => _previous;

        /// <summary>Состояние после последнего тика.</summary>
        public NativeArray<CrowdAgent> Current => _current;

        /// <summary>Сетка, собранная последним тиком по состоянию ДО его шага.</summary>
        public SpatialGrid Grid => _grid;

        /// <summary>
        /// Меняет геометрию сетки — например, под размах армии новой попытки. Сторона ячейки, как и в конструкторе, не
        /// меньше наибольшей дистанции взаимодействия. Фигуры за краем сетки прижимаются к крайним ячейкам: поиск верен,
        /// только медленнее.
        /// </summary>
        public void Relayout(SpatialGridLayout layout)
        {
            if (layout.CellSize < MaxInteractionDistance)
                throw new ArgumentException($"Grid cell ({layout.CellSize}) is smaller than the largest interaction distance ({MaxInteractionDistance}).", nameof(layout));

            _grid.Relayout(layout);
        }

        /// <summary>
        /// Свои цели фигур по тем же индексам (<see cref="CrowdSteer"/>): владелец пишет их между тиками, шаг толпы читает.
        /// Действительны первые <see cref="Count"/>; переезжают вместе с фигурами при удалении.
        /// </summary>
        public NativeArray<CrowdSteer> Steering => _steering;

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

        /// <summary>
        /// Добавляет фигуре скорость: (x, y) — по плоскости арены, <paramref name="vertical"/> — вверх, м/с.
        /// Толчки копятся до первого тика следующего <see cref="Step"/>. Положительный вертикальный толчок
        /// отрывает фигуру от земли.
        /// </summary>
        public void AddVelocity(int index, float2 horizontal, float vertical)
        {
            if (!_physics.Enabled) throw new InvalidOperationException("Crowd physics is off: nothing would read the impulse.");
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Count is {Count}.");

            _impulses[index] += new float3(horizontal, vertical);
            _hasImpulses = true;
        }

        /// <summary>
        /// Толкает фигуру импульсом, Н·с: скорость — импульс, делённый на массу её типа. Тяжёлый тип летит ближе.
        /// </summary>
        public void Push(int index, float2 horizontal, float vertical)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Count is {Count}.");

            float inverseMass = 1f / _kindMass[_current[index].Kind];
            AddVelocity(index, horizontal * inverseMass, vertical * inverseMass);
        }

        /// <summary>
        /// Замораживает фигуру на ближайший <see cref="Step"/>: она не движется и не падает, толчки копятся в её скорости.
        /// Держать дольше — звать каждый тик.
        /// </summary>
        public void Hold(int index)
        {
            CrowdControl control = ControlAt(index);
            control.Held = true;
            _controls[index] = control;
        }

        /// <summary>
        /// Тормозит ход и полёт фигуры по плоскости на ближайший <see cref="Step"/>: <paramref name="brake"/> 0..1 — доля
        /// пути, которую она теряет. Из двух тормозов действует сильнейший.
        /// </summary>
        public void Brake(int index, float brake)
        {
            if (!(brake >= 0f && brake <= 1f)) throw new ArgumentOutOfRangeException(nameof(brake), brake, "Brake must be in [0, 1].");

            CrowdControl control = ControlAt(index);
            control.Brake = math.max(control.Brake, brake);
            _controls[index] = control;
        }

        /// <summary>Несёт фигуру течением, м/с, на ближайшем <see cref="Step"/>; течения складываются.</summary>
        public void Drift(int index, float2 velocity)
        {
            CrowdControl control = ControlAt(index);
            control.Drift += velocity;
            _controls[index] = control;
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
            _impulses[index] = float3.zero;
            _steering[index] = default;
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
                _impulses[index] = _impulses[last];
            }

            if (index != last)
            {
                _controls[index] = _controls[last];
                _steering[index] = _steering[last];
            }

            _impulses[last] = float3.zero;
            _controls[last] = default;
            _steering[last] = default;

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
            for (int i = 0; i < ticks; i++) handle = ScheduleTick(handle, applyImpulses: i == 0 && _hasImpulses, applyControls: i == 0 && _hasControls);
            handle.Complete();

            if (ticks > 0 && _hasImpulses)
            {
                ClearImpulses();
            }

            if (ticks > 0 && _hasControls) ClearControls();
        }

        public void Dispose()
        {
            _grid.Dispose();
            if (_kinds.IsCreated) _kinds.Dispose();
            if (_kindMass.IsCreated) _kindMass.Dispose();
            if (_impulses.IsCreated) _impulses.Dispose();
            if (_controls.IsCreated) _controls.Dispose();
            if (_steering.IsCreated) _steering.Dispose();
            if (_previous.IsCreated) _previous.Dispose();
            if (_current.IsCreated) _current.Dispose();
            if (_next.IsCreated) _next.Dispose();
        }

        private JobHandle ScheduleTick(JobHandle dependency, bool applyImpulses, bool applyControls)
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
                Physics = _physics,
                KindMass = _kindMass,
                Impulses = _impulses,
                ApplyImpulses = applyImpulses,
                Controls = _controls,
                ApplyControls = applyControls,
                Steering = _steering,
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
            ClearImpulses();
            ClearControls();
            for (int i = 0; i < _steering.Length; i++) _steering[i] = default;
        }

        private CrowdControl ControlAt(int index)
        {
            if (!_physics.Enabled) throw new InvalidOperationException("Crowd physics is off: nothing would read the control.");
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Count is {Count}.");

            _hasControls = true;
            return _controls[index];
        }

        private void ClearControls()
        {
            for (int i = 0; i < _controls.Length; i++) _controls[i] = default;
            _hasControls = false;
        }

        private void ClearImpulses()
        {
            for (int i = 0; i < _impulses.Length; i++) _impulses[i] = float3.zero;
            _hasImpulses = false;
        }
    }
}
