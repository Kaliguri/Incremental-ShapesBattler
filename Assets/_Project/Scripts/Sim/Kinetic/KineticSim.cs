using System;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Бой кинетика как данные: герой, армия на физике толпы, снаряды у всех. Шагается тиками; показ только читает.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Кинетик и снаряды» (ГД-решения 2026-11-23/1–/3,
    /// /6, /12, /13). Попытка уровня: армия встаёт строем, исход — победа, когда она
    /// разбита, или поражение, когда пал герой (ГД-решение 2026-11-24/1).
    ///
    /// Порядок тика фиксирован: чувство героя → ход и удар героя → толчки навыков → шаг толпы (физика) →
    /// кинетический урон → решения отрядов (мораль, ход строя, залпы, сигнал) и выстрелы → снаряды → уборка убитых. Толпа шагается по одному тику:
    /// <see cref="CrowdAgent.Impact"/> действителен только для последнего. Убитые уходят из массивов в конце
    /// тика: до этого индексы стабильны, и сетка, собранная шагом толпы, верна для поиска попаданий.
    ///
    /// Героя водит игрок приказом ПКМ на откате (ГД-решения 2026-11-25/4–/6): в точку или к врагу. Без приказа — и пока
    /// приказ не открыт деревом — герой сам идёт к ближайшим и бьёт АА; так же его водит бот-баланс, приказов он не
    /// отдаёт. Откат — правило героя, а не ввода: ему подчинится и ИИ ленивого режима.
    ///
    /// Все атаки — снаряды: у героя короткий удар с отбросом, у мили — короткий снаряд, у дальника — навес. Враги
    /// ходят и бьют отрядами, редкими залпами с сигналом (ГД-решение 2026-11-26/2): решения принимает
    /// <see cref="KineticSquadJob"/>. Снаряд врага целится с упреждением — туда, куда герой идёт по сглаженной скорости
    /// шага, не дальше точки приказа, — и летит без доводки. Уклонение бросается на любой снаряд, летящий в героя, один
    /// раз; удача — промах, снаряд летит дальше.
    ///
    /// Бегущие отряды засчитываются убитыми с золотом в тот тик, когда побежали; победа — когда на арене остались только
    /// бегущие. Бегущий, ушедший за край арены, уходит из толпы без трупа.
    ///
    /// Рывковые (ГД-решение 2026-11-26/4) бьют телом: урон телом идёт мимо уклонения — уклонение против снарядов, — но
    /// через блок Разреза и щит. Броня и щит врага режут удар, пришедший в передний угол; кинетика (падение, домино) их
    /// обходит. Отряд в тенях невидим для поиска целей: его не находят ни удары, ни навыки, ни АА.
    /// </remarks>
    public sealed partial class KineticSim : IDisposable
    {
        private readonly CrowdSim _crowd;
        private readonly KineticRules _baseRules;
        private KineticRules _rules;
        private KineticSkillSet _skills = KineticSkillSet.All;
        private bool _orders = true;
        private float _goldMultiplier = 1f;
        private KineticLevelScale _scale = KineticLevelScale.One;
        private int _deployed;

        private NativeArray<KineticEnemyStats> _stats;
        private NativeArray<KineticEnemy> _enemies;
        private NativeArray<HeroSense> _sense;
        private NativeList<int> _shooters;
        private NativeList<KineticShot> _shots;
        private NativeList<int> _query;
        private NativeList<KineticEvent> _events;
        private NativeParallelHashMap<uint, int> _indexById;
        private NativeArray<KineticSquad> _squads;
        private NativeArray<SquadTally> _tally;
        private NativeArray<int> _slotOwner;
        private NativeList<int> _routedSquads;
        private NativeList<KineticRam> _rams;
        private NativeList<int> _revealedSquads;
        private int _squadCount;
        private int _routing;

        private KineticHero _hero;
        private Random _random;
        private uint _nextEnemyId;

        /// <param name="capacity">Сколько врагов вмещает арена.</param>
        /// <param name="crowdParams">Общие числа шага толпы.</param>
        /// <param name="kinds">Как ходит каждый вид толпы.</param>
        /// <param name="enemies">Боевые числа каждого вида; длина совпадает с <paramref name="kinds"/>.</param>
        /// <param name="physics">Физика толпы; должна быть включена — бой кинетика на ней стоит.</param>
        /// <param name="rules">Неизменяемые числа боя.</param>
        public KineticSim(int capacity, CrowdParams crowdParams, CrowdKind[] kinds, KineticEnemyStats[] enemies, CrowdPhysics physics,
            KineticRules rules)
        {
            if (kinds == null) throw new ArgumentNullException(nameof(kinds));
            if (enemies == null || enemies.Length != kinds.Length)
                throw new ArgumentException("Enemy stats must be given for every crowd kind.", nameof(enemies));
            if (!physics.Enabled) throw new ArgumentException("The kinetic battle needs crowd physics.", nameof(physics));
            rules.Validate();

            var masses = new float[enemies.Length];
            float maxRadius = 0f;
            for (int i = 0; i < enemies.Length; i++)
            {
                enemies[i].Validate(i);
                masses[i] = enemies[i].Mass;
                maxRadius = math.max(maxRadius, kinds[i].BodyRadius);
            }

            // Отброшенные тела вылетают за край арены; за краем сетки они прижимаются к крайним ячейкам, так что запас
            // нужен, чтобы крайние ячейки не густели.
            var layout = SpatialGridLayout.Centered(float2.zero, rules.ArenaRadius * 1.25f, maxRadius * 2f);

            _baseRules = rules;
            _rules = rules;
            _crowd = new CrowdSim(capacity, crowdParams, kinds, layout, physics, masses);
            _stats = new NativeArray<KineticEnemyStats>(enemies, Allocator.Persistent);
            _enemies = new NativeArray<KineticEnemy>(capacity, Allocator.Persistent);
            _sense = new NativeArray<HeroSense>(1, Allocator.Persistent);
            _shooters = new NativeList<int>(256, Allocator.Persistent);
            _shots = new NativeList<KineticShot>(1024, Allocator.Persistent);
            _query = new NativeList<int>(256, Allocator.Persistent);
            _events = new NativeList<KineticEvent>(1024, Allocator.Persistent);
            _indexById = new NativeParallelHashMap<uint, int>(capacity, Allocator.Persistent);
            _squads = new NativeArray<KineticSquad>(capacity, Allocator.Persistent);
            _tally = new NativeArray<SquadTally>(capacity, Allocator.Persistent);
            _slotOwner = new NativeArray<int>(capacity, Allocator.Persistent);
            _routedSquads = new NativeList<int>(16, Allocator.Persistent);
            _rams = new NativeList<KineticRam>(64, Allocator.Persistent);
            _revealedSquads = new NativeList<int>(16, Allocator.Persistent);
            InitSkills();
        }

        /// <summary>Толпа врагов: позиции и физика для показа и проверок.</summary>
        public CrowdSim Crowd => _crowd;

        /// <summary>Боевое состояние врагов по индексам толпы; действительны первые <see cref="CrowdSim.Count"/>.</summary>
        public NativeArray<KineticEnemy> Enemies => _enemies;

        /// <summary>Боевые числа видов толпы.</summary>
        public NativeArray<KineticEnemyStats> Stats => _stats;

        /// <summary>Отряды с расстановки; отряд без живых остаётся в массиве с <see cref="KineticSquad.Alive"/> = 0.</summary>
        public NativeArray<KineticSquad> Squads => _squads.GetSubArray(0, _squadCount);

        /// <summary>Сколько врагов на арене бегут.</summary>
        public int Routing => _routing;

        /// <summary>Снаряды в полёте.</summary>
        /// <summary>Множители уровня текущей попытки: HP врагов и золото.</summary>
        public KineticLevelScale Scale => _scale;

        public NativeArray<KineticShot> Shots => _shots.AsArray();

        /// <summary>Герой.</summary>
        public KineticHero Hero => _hero;

        /// <summary>Числа боя текущей попытки: арена — с конструктора, герой и навыки — из снимка.</summary>
        public KineticRules Rules => _rules;

        /// <summary>Открытые навыки текущей попытки.</summary>
        public KineticSkillSet Skills => _skills;

        /// <summary>Открыт ли приказ ПКМ в этой попытке.</summary>
        public bool Orders => _orders;

        /// <summary>Чем кончилась попытка; <see cref="BattleOutcome.None"/>, пока бой идёт. После исхода тики не идут.</summary>
        public BattleOutcome Outcome { get; private set; }

        /// <summary>Золото за убийства с расстановки: вид × уровень × прокачка.</summary>
        public double Gold { get; private set; }

        /// <summary>События последнего <see cref="Step"/>, пачкой.</summary>
        public NativeArray<KineticEvent> Events => _events.AsArray();

        /// <summary>Сколько секунд игрового времени идёт бой.</summary>
        public float Elapsed { get; private set; }

        /// <summary>Сколько врагов убито с расстановки.</summary>
        public int Kills { get; private set; }

        /// <summary>Бессмертный герой получает урон, но HP не опускается ниже единицы. Для стенда.</summary>
        public bool Immortal { get; set; }

        /// <summary>
        /// Ставит армию и героя заново: прежние враги, снаряды и откаты уходят.
        /// </summary>
        /// <param name="army">Враги в строю; число не больше вместимости.</param>
        /// <param name="heroPosition">Где встаёт герой.</param>
        /// <param name="heroFacing">Куда герой смотрит: на армию.</param>
        /// <param name="seed">Сид боя: один сид — один и тот же бой.</param>
        public void Deploy(CrowdAgent[] army, float2 heroPosition, float2 heroFacing, uint seed) =>
            Deploy(army, heroPosition, heroFacing, KineticLoadout.Open(_baseRules), KineticLevelScale.One, seed);

        /// <summary>
        /// Ставит армию, расставленную руками: каждая фигура — отряд из одного бойца. Прежние враги, снаряды и откаты уходят.
        /// </summary>
        public void Deploy(CrowdAgent[] army, float2 heroPosition, float2 heroFacing, KineticLoadout loadout, KineticLevelScale scale, uint seed) =>
            Deploy(ArmyLayout.Singles(army, heroPosition, SinglesSpacing), heroPosition, heroFacing, loadout, scale, seed);

        /// <summary>Ставит армию строем отрядов со стартовой силой героя.</summary>
        public void Deploy(ArmyLayout army, float2 heroPosition, float2 heroFacing, uint seed) =>
            Deploy(army, heroPosition, heroFacing, KineticLoadout.Open(_baseRules), KineticLevelScale.One, seed);

        /// <summary>Запас сетки за размахом строя, м: отброшенные тела и ход героя.</summary>
        private const float GridMargin = 20f;

        /// <summary>
        /// Сетка по армии этой попытки, а не по арене самой большой армии: сетка пересобирается подсчётом по всем
        /// ячейкам на каждом тике, и первый уровень не должен платить за армию тридцатого. Не шире арены; тело за краем
        /// сетки прижимается к крайней ячейке — поиск верен, только медленнее.
        /// </summary>
        private void FitGrid(CrowdAgent[] army, float2 heroPosition)
        {
            float extent = math.length(heroPosition);
            for (int i = 0; i < army.Length; i++) extent = math.max(extent, math.length(army[i].Position));

            float half = math.min(extent + GridMargin, _baseRules.ArenaRadius) * 1.25f;
            _crowd.Relayout(SpatialGridLayout.Centered(float2.zero, half, _crowd.Grid.Layout.CellSize));
        }

        /// <summary>Шаг строя у отряда из одной фигуры: место одно, число нужно только для проверки.</summary>
        private const float SinglesSpacing = 0.9f;

        /// <summary>
        /// Ставит армию уровня и героя со снимком силы: прежние враги, снаряды и откаты уходят.
        /// </summary>
        /// <param name="layout">Враги в строю отрядами; число не больше вместимости.</param>
        /// <param name="heroPosition">Где встаёт герой.</param>
        /// <param name="heroFacing">Куда герой смотрит: на армию.</param>
        /// <param name="loadout">Сила героя на попытку; арена обязана совпасть с той, под которую собран сим.</param>
        /// <param name="scale">Множители уровня: HP врагов и золото за убийство.</param>
        /// <param name="seed">Сид боя: один сид — один и тот же бой.</param>
        public void Deploy(ArmyLayout layout, float2 heroPosition, float2 heroFacing, KineticLoadout loadout, KineticLevelScale scale, uint seed)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            CrowdAgent[] army = layout.Agents ?? throw new ArgumentException("The layout has no agents.", nameof(layout));
            if (layout.Squads == null) throw new ArgumentException("The layout has no squads.", nameof(layout));
            if (seed == 0) throw new ArgumentOutOfRangeException(nameof(seed), "Seed must be non-zero.");
            if (army.Length > _crowd.Capacity) throw new ArgumentException($"The army has {army.Length} bodies, the arena holds {_crowd.Capacity}.", nameof(army));
            loadout.Validate();
            scale.Validate();
            if (loadout.Rules.ArenaRadius != _baseRules.ArenaRadius)
                throw new ArgumentException($"The loadout's arena ({loadout.Rules.ArenaRadius} m) differs from the sim's grid ({_baseRules.ArenaRadius} m).", nameof(loadout));

            _rules = loadout.Rules;
            _skills = loadout.Skills;
            _orders = loadout.Orders;
            _goldMultiplier = loadout.GoldMultiplier;
            _scale = scale;
            _deployed = army.Length;
            _random = new Random(seed);

            // Исходная поза — курс строя: к ней тело возвращается на рекавери после кувырка.
            for (int i = 0; i < army.Length; i++) army[i].HomeHeading = army[i].Heading;
            _crowd.SetAgents(army);
            FitGrid(army, heroPosition);
            _nextEnemyId = 0;
            DeploySquads(layout);

            _hero = new KineticHero
            {
                Position = heroPosition,
                PreviousPosition = heroPosition,
                Facing = math.normalizesafe(heroFacing, new float2(0f, 1f)),
                Hp = _rules.HeroMaxHp,
                Shield = _rules.HeroMaxShield,
                Mana = _rules.HeroMaxMana,
                OrderTarget = -1,
            };

            _shots.Clear();
            _events.Clear();
            _routedSquads.Clear();
            _routing = 0;
            ResetSkills();
            Elapsed = 0f;
            Kills = 0;
            Gold = 0d;
            Outcome = BattleOutcome.None;
        }

        /// <summary>
        /// Отряды из плана: бойцы получают номер отряда и место, у сброда знаменосец — середина второго ряда (первого, если
        /// ряд один). Разброс первого залпа: армия не стреляет разом в первый тик.
        /// </summary>
        private void DeploySquads(ArmyLayout layout)
        {
            CrowdAgent[] army = layout.Agents;
            SquadPlan[] plans = layout.Squads;
            if (plans.Length > _squads.Length) throw new ArgumentException($"The layout has {plans.Length} squads, the arena holds {_squads.Length}.", nameof(layout));

            var covered = new bool[army.Length];
            int slotStart = 0;
            for (int s = 0; s < plans.Length; s++)
            {
                SquadPlan plan = plans[s];
                if (plan.Count <= 0 || plan.Columns <= 0 || plan.Start < 0 || plan.Start + plan.Count > army.Length)
                    throw new ArgumentException($"Squad {s} covers a broken range of the army.", nameof(layout));

                KineticEnemyStats stats = _stats[plan.Kind];

                // Знамя — у сброда, но не у летунов (ГД-решение 2026-11-26/4).
                int bearerSlot = stats.Estate == SquadEstate.Rabble && stats.Altitude <= 0f
                    ? math.min(plan.Count - 1, (plan.Count > plan.Columns ? plan.Columns : 0) + math.min(plan.Columns, plan.Count) / 2)
                    : -1;
                uint bearer = 0;
                for (int k = 0; k < plan.Count; k++)
                {
                    int index = plan.Start + k;
                    if (covered[index]) throw new ArgumentException($"Soldier {index} stands in two squads.", nameof(layout));
                    if (army[index].Kind != plan.Kind) throw new ArgumentException($"Squad {s} mixes kinds: a squad is one type and one rank.", nameof(layout));

                    covered[index] = true;
                    float hp = stats.MaxHp * _scale.Hp;
                    _enemies[index] = new KineticEnemy
                    {
                        Id = ++_nextEnemyId,
                        Hp = hp,
                        LastHp = hp,
                        Squad = s,
                        Slot = k,
                        Signal = -1f,
                        Shield = stats.ShieldHp * _scale.Hp,
                        LastPosition = army[index].Position,
                        Hidden = stats.ShadowRange > 0f,
                    };
                    if (k == bearerSlot) bearer = _nextEnemyId;
                }

                _squads[s] = new KineticSquad
                {
                    Kind = plan.Kind,
                    Anchor = plan.Anchor,
                    Facing = math.normalizesafe(plan.Facing, new float2(0f, -1f)),
                    Columns = plan.Columns,
                    Spacing = plan.Spacing,
                    Size = plan.Count,
                    SlotStart = slotStart,
                    Alive = plan.Count,
                    Centroid = plan.Anchor,
                    Morale = _rules.Squads.MoraleOf(stats.Estate),
                    VolleyCooldown = stats.AttackInterval * _random.NextFloat(0.2f, 1f),
                    VolleyClock = -1f,
                    BearerId = bearer,
                };
                slotStart += plan.Count;
            }

            for (int i = 0; i < covered.Length; i++)
            {
                if (!covered[i]) throw new ArgumentException($"Soldier {i} is in no squad.", nameof(layout));
            }

            _squadCount = plans.Length;
        }

        /// <summary>
        /// Приказ ПКМ в точку арены (ГД-решения 2026-11-25/4–/6): стоит в ней враг (с запасом
        /// <see cref="KineticRules.OrderPickRadius"/> вокруг тела) — идти к нему и бить, иначе идти в точку. Точка за
        /// краем арены прижимается к краю. Возвращает, принят ли приказ: на откате, закрытый деревом, у мёртвого героя и
        /// после исхода — нет, и клик пропадает, а не ждёт отката.
        /// </summary>
        public bool TryOrder(float2 point)
        {
            if (!_orders || !_hero.Alive || Outcome != BattleOutcome.None || _hero.OrderCooldown > 0f) return false;

            int target = FindOrderTarget(point);
            if (target >= 0)
            {
                _hero.Order = HeroOrder.Attack;
                _hero.OrderTarget = target;
            }
            else
            {
                float limit = _rules.ArenaRadius - _rules.HeroRadius;
                float radius = math.length(point);
                _hero.Order = HeroOrder.Move;
                _hero.OrderPoint = radius > limit ? point * (limit / radius) : point;
                _hero.OrderTarget = -1;
            }

            _hero.OrderCooldown = _rules.OrderCooldown;
            return true;
        }

        /// <summary>Делает <paramref name="ticks"/> тиков; события копятся за все.</summary>
        public void Step(int ticks = 1)
        {
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, null);

            _events.Clear();
            for (int i = 0; i < ticks && Outcome == BattleOutcome.None; i++) TickOnce();
        }

        public void Dispose()
        {
            _crowd.Dispose();
            if (_stats.IsCreated) _stats.Dispose();
            if (_enemies.IsCreated) _enemies.Dispose();
            if (_sense.IsCreated) _sense.Dispose();
            if (_shooters.IsCreated) _shooters.Dispose();
            if (_shots.IsCreated) _shots.Dispose();
            if (_query.IsCreated) _query.Dispose();
            if (_events.IsCreated) _events.Dispose();
            if (_indexById.IsCreated) _indexById.Dispose();
            if (_squads.IsCreated) _squads.Dispose();
            if (_tally.IsCreated) _tally.Dispose();
            if (_slotOwner.IsCreated) _slotOwner.Dispose();
            if (_routedSquads.IsCreated) _routedSquads.Dispose();
            if (_rams.IsCreated) _rams.Dispose();
            if (_revealedSquads.IsCreated) _revealedSquads.Dispose();
            DisposeSkills();
        }

        private float TickDuration => _crowd.Params.TickDuration;

        private void TickOnce()
        {
            float dt = TickDuration;
            Elapsed += dt;
            _hero.PreviousPosition = _hero.Position;
            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                shot.PreviousPosition = shot.Position;
                shot.PreviousHeight = shot.Height;
                _shots[i] = shot;
            }

            new HeroSenseJob
            {
                Agents = _crowd.Current,
                Kinds = _crowd.Kinds,
                Enemies = _enemies,
                HitHeight = _crowd.Physics.HitHeight * 2f,
                Count = _crowd.Count,
                HeroPosition = _hero.Position,
                HeroRadius = _rules.HeroRadius,
                ThreatRadius = _rules.HeroRadius,
                Result = _sense,
            }.Run();
            HeroSense sense = _sense[0];

            if (_hero.Alive)
            {
                _hero.OrderCooldown = math.max(0f, _hero.OrderCooldown - dt);
                MoveHero(sense, dt);
                TrackWalk(dt);
                Punch(sense, dt);

                // Щит перезаряжается всегда и быстро, HP — нет: оно крайний резерв (ГД-решение 2026-11-23/19).
                _hero.Shield = math.min(_rules.HeroMaxShield, _hero.Shield + _rules.ShieldRegen * dt);
                _hero.Mana = math.min(_rules.HeroMaxMana, _hero.Mana + _rules.ManaRegen * dt);
            }

            ApplySkillForces(dt);
            _crowd.SetGoal(_hero.Position);
            _crowd.Step();

            _shooters.Clear();
            new KineticEnemyJob
            {
                Agents = _crowd.Current,
                Enemies = _enemies,
                Count = _crowd.Count,
                TickDuration = dt,
                KineticMinSpeed = _rules.KineticMinSpeed,
                KineticDamagePerSpeed = _rules.KineticDamagePerSpeed,
                KineticDamageCap = _rules.KineticDamageCap,
                KineticDamageSpread = _rules.KineticDamageSpread,
            }.Run();

            _routedSquads.Clear();
            _rams.Clear();
            _revealedSquads.Clear();
            new KineticSquadJob
            {
                Agents = _crowd.Current,
                Kinds = _crowd.Kinds,
                Stats = _stats,
                Enemies = _enemies,
                Squads = _squads,
                Steering = _crowd.Steering,
                Tally = _tally,
                SlotOwner = _slotOwner,
                Count = _crowd.Count,
                SquadCount = _squadCount,
                HeroPosition = _hero.Position,
                HeroAlive = _hero.Alive,
                TickDuration = dt,
                ArenaRadius = _rules.ArenaRadius,
                HpScale = _scale.Hp,
                Rules = _rules.Squads,
                HeroRadius = _rules.HeroRadius,
                HeroWalk = _hero.WalkVelocity,
                HeroOrderPoint = _hero.OrderPoint,
                HeroMoveOrder = _hero.Order == HeroOrder.Move,
                Shooters = _shooters,
                Routed = _routedSquads,
                Rams = _rams,
                Revealed = _revealedSquads,
            }.Run();

            for (int i = 0; i < _routedSquads.Length; i++) PayRouted(_routedSquads[i]);
            for (int i = 0; i < _revealedSquads.Length; i++) Reveal(_revealedSquads[i]);
            for (int i = 0; i < _shooters.Length; i++) Shoot(_shooters[i]);
            for (int i = 0; i < _rams.Length; i++) Ram(_rams[i]);

            TickSkills(dt);
            UpdateShots(dt);
            RemoveDead();

            if (!_hero.Alive) Outcome = BattleOutcome.Defeat;
            else if (_deployed > 0 && _crowd.Count == _routing) Outcome = BattleOutcome.Victory;
        }

        /// <summary>
        /// Сглаженная скорость шага героя — по ней враги берут упреждение. Рывок её не трогает: снаряды не должны
        /// улетать вслед за рывком (ГД-решение 2026-11-26/2).
        /// </summary>
        private void TrackWalk(float dt)
        {
            if (_dash.Active) return;

            float2 step = (_hero.Position - _hero.PreviousPosition) / dt;
            float share = 1f - math.exp(-dt / _rules.Squads.LeadSmoothing);
            _hero.WalkVelocity += (step - _hero.WalkVelocity) * share;
        }

        /// <summary>
        /// Точка упреждения для снаряда со скоростью <paramref name="speed"/> из <paramref name="from"/>: герой плюс его
        /// сглаженный шаг на время полёта, но не дальше точки приказа в точку. Две итерации: время полёта зависит от точки.
        /// </summary>
        private float2 LeadPoint(float2 from, float speed, float minFlight)
        {
            float2 hero = _hero.Position;
            float2 velocity = _hero.WalkVelocity;
            float2 aim = hero;
            for (int k = 0; k < 2; k++)
            {
                float flight = math.max(minFlight, math.distance(from, aim) / speed);
                aim = hero + velocity * flight;
            }

            if (_hero.Order == HeroOrder.Move && math.distancesq(aim, hero) > math.distancesq(_hero.OrderPoint, hero))
                aim = _hero.OrderPoint;
            return aim;
        }

        /// <summary>Удар телом рывкового: мимо уклонения — оно против снарядов, — но через блок Разреза и щит героя.</summary>
        private void Ram(KineticRam ram)
        {
            if (!_hero.Alive) return;

            DamageHero(ram.Damage);
            Emit(KineticEventKind.Rammed, _hero.Position, ram.Direction, ram.Damage);
        }

        /// <summary>Отряд вышел из теней: показ проявляет его вспышкой.</summary>
        private void Reveal(int squad)
        {
            KineticSquad revealed = _squads[squad];
            _events.Add(new KineticEvent
            {
                Kind = KineticEventKind.Revealed,
                Position = revealed.Centroid,
                Value = revealed.Alive,
                EnemyKind = revealed.Kind,
            });
        }

        /// <summary>Побежавший отряд засчитывается убитым: каждый живой боец — убийство с золотом, один раз.</summary>
        private void PayRouted(int squad)
        {
            int members = 0;
            for (int i = 0; i < _crowd.Count; i++)
            {
                KineticEnemy enemy = _enemies[i];
                if (enemy.Squad != squad || enemy.Hp <= 0f || enemy.Routed) continue;

                enemy.Routed = true;
                _enemies[i] = enemy;
                _routing++;
                members++;
                Kills++;
                Gold += _stats[_crowd.Current[i].Kind].Gold * _scale.Gold * _goldMultiplier;
            }

            KineticSquad routed = _squads[squad];
            _events.Add(new KineticEvent
            {
                Kind = KineticEventKind.SquadRouted,
                Position = routed.Centroid,
                Value = members,
                EnemyKind = routed.Kind,
            });
        }

        /// <summary>
        /// Герой идёт по приказу — в точку или к цели до дистанции удара, — а без приказа к ближайшему врагу; в тела не
        /// влезает. Приказ в точку кончается, когда герой в неё пришёл.
        /// </summary>
        private void MoveHero(HeroSense sense, float dt)
        {
            // Рывок несёт героя сквозь тела; блок Разреза держит на месте (ГД-решение 2026-11-26/1).
            if (_dash.Active)
            {
                MoveDash(dt);
                return;
            }

            if (_slashGuard) return;

            float2 step = float2.zero;
            switch (_hero.Order)
            {
                case HeroOrder.Move:
                {
                    float2 toPoint = _hero.OrderPoint - _hero.Position;
                    float distance = math.length(toPoint);
                    float reach = _rules.HeroSpeed * dt;
                    if (distance > 1e-5f)
                    {
                        _hero.Facing = toPoint / distance;
                        step = _hero.Facing * math.min(reach, distance);
                    }

                    if (distance <= reach) _hero.Order = HeroOrder.None;
                    break;
                }

                case HeroOrder.Attack:
                    step = Approach(_crowd.Current[_hero.OrderTarget].Position, dt);
                    break;

                default:
                    if (sense.NearestIndex >= 0) step = Approach(_crowd.Current[sense.NearestIndex].Position, dt);
                    break;
            }

            float2 position = _hero.Position + step + sense.Overlap;
            float radius = math.length(position);
            float limit = _rules.ArenaRadius - _rules.HeroRadius;
            if (radius > limit) position *= limit / radius;
            _hero.Position = position;
        }

        /// <summary>Поворачивает героя к <paramref name="target"/> и даёт шаг к нему, пока тот дальше дистанции удара.</summary>
        private float2 Approach(float2 target, float dt)
        {
            float2 toTarget = target - _hero.Position;
            float distance = math.length(toTarget);
            if (distance > 1e-5f) _hero.Facing = toTarget / distance;
            return distance > _rules.PunchReach ? _hero.Facing * math.min(_rules.HeroSpeed * dt, distance - _rules.PunchReach) : float2.zero;
        }

        /// <summary>
        /// Удар: короткий быстрый снаряд, как только готов и цель на дистанции удара. Цель — враг приказа, если он на
        /// дистанции, иначе ближайший: на ходу в точку герой тоже бьёт (ГД-решение 2026-11-25/6).
        /// </summary>
        private void Punch(HeroSense sense, float dt)
        {
            _hero.PunchCooldown = math.max(0f, _hero.PunchCooldown - dt);
            if (_hero.PunchCooldown > 0f || _dash.Active || _slashGuard) return;

            int target = sense.NearestIndex;
            float distance = sense.NearestDistance;
            if (_hero.Order == HeroOrder.Attack)
            {
                float toOrdered = math.distance(_crowd.Current[_hero.OrderTarget].Position, _hero.Position);
                if (toOrdered <= _rules.PunchReach + 0.5f)
                {
                    target = _hero.OrderTarget;
                    distance = toOrdered;
                }
            }

            if (target < 0 || distance > _rules.PunchReach + 0.5f) return;

            _hero.PunchCooldown = _rules.PunchInterval;

            // Без приказа герой уже смотрит на ближайшего; по приказу он смотрит, куда идёт, а бьёт в цель.
            float2 direction = _hero.Order == HeroOrder.None
                ? _hero.Facing
                : math.normalizesafe(_crowd.Current[target].Position - _hero.Position, _hero.Facing);
            _shots.Add(new KineticShot
            {
                Kind = ShotKind.Punch,
                Shape = ShotShape.Arrow,
                Position = _hero.Position + direction * _rules.HeroRadius,
                PreviousPosition = _hero.Position,
                Height = _rules.ShotHeight,
                PreviousHeight = _rules.ShotHeight,
                Velocity = direction * _rules.PunchSpeed,
                RangeLeft = _rules.PunchRange,
                Radius = _rules.PunchRadius,
                Damage = _rules.PunchDamage,
                Impulse = _rules.PunchImpulse,
                Lift = _rules.PunchLift,
            });
            Emit(KineticEventKind.Punch, _hero.Position, direction, 0f);
        }

        private void Shoot(int index)
        {
            CrowdAgent agent = _crowd.Current[index];
            KineticEnemyStats stats = _stats[agent.Kind];
            KineticEnemy enemy = _enemies[index];
            float2 aim = LeadPoint(agent.Position, stats.ShotSpeed, stats.Attack == KineticAttack.Lob ? MinLobSeconds : 0f);
            float2 direction = math.normalizesafe(aim - agent.Position, new float2(0f, -1f));
            float bodyRadius = _crowd.Kinds[agent.Kind].BodyRadius;

            var shot = new KineticShot
            {
                Hostile = true,
                Position = agent.Position + direction * bodyRadius,
                PreviousPosition = agent.Position,
                Damage = stats.ShotDamage,
                SenderId = enemy.Id,
                SenderOrigin = agent.Position,
            };

            if (stats.Attack == KineticAttack.ShortShot)
            {
                shot.Kind = ShotKind.Short;
                shot.Shape = ShotShape.Arrow;
                shot.Height = shot.PreviousHeight = _rules.ShotHeight;
                shot.Velocity = direction * stats.ShotSpeed;
                shot.RangeLeft = stats.ShotRange;
                shot.Radius = _rules.ShotRadius;
            }
            else
            {
                shot.Kind = ShotKind.Lob;
                shot.Shape = ShotShape.Arrow;
                shot.Origin = shot.Position;
                shot.Target = aim;
                float distance = math.distance(shot.Origin, shot.Target);
                shot.Duration = math.max(MinLobSeconds, distance / stats.ShotSpeed);
                shot.Apex = distance * _rules.LobArc;
                shot.Radius = _rules.LobRadius;
                shot.Velocity = (shot.Target - shot.Origin) / shot.Duration;
            }

            _shots.Add(shot);
            Emit(KineticEventKind.EnemyShot, agent.Position, direction, (float)stats.Attack);
        }

        /// <summary>Навес короче этого не летит, с: иначе в упор он бил бы мгновенно.</summary>
        private const float MinLobSeconds = 0.3f;

        /// <summary>Двигает снаряды и разбирает попадания; отработавшие уходят из списка.</summary>
        private void UpdateShots(float dt)
        {
            bool needsIds = false;
            for (int i = 0; i < _shots.Length; i++)
            {
                if (_shots[i].TargetId != 0)
                {
                    needsIds = true;
                    break;
                }
            }

            if (needsIds) RebuildIndexById();

            for (int i = _shots.Length - 1; i >= 0; i--)
            {
                KineticShot shot = _shots[i];
                if (shot.StasisId != 0) continue;

                bool done = shot.TornadoId != 0 ? UpdateInTornado(ref shot, dt)
                    : shot.Kind == ShotKind.Gathered ? UpdateGathered(ref shot, dt)
                    : shot.Kind == ShotKind.Lob || shot.Kind == ShotKind.Flung ? UpdateLob(ref shot, dt)
                    : UpdateStraight(ref shot, dt);
                if (done) _shots.RemoveAtSwapBack(i);
                else _shots[i] = shot;
            }
        }

        /// <summary>Прямой снаряд. Возвращает, отработал ли.</summary>
        private bool UpdateStraight(ref KineticShot shot, float dt)
        {
            if (shot.TargetId != 0 && _indexById.TryGetValue(shot.TargetId, out int target))
            {
                // Возвращённый снаряд ведёт отправителя: тот мог сдвинуться, пока снаряд летел.
                float speed = math.length(shot.Velocity);
                shot.Velocity = math.normalizesafe(_crowd.Current[target].Position - shot.Position, shot.Velocity / speed) * speed;
            }

            float2 from = shot.Position;
            float2 move = shot.Velocity * dt;
            shot.Position += move;
            shot.RangeLeft -= math.length(move);

            if (shot.Hostile)
            {
                if (_hero.Alive && SegmentHitsCircle(from, shot.Position, _hero.Position, _rules.HeroRadius + shot.Radius))
                {
                    if (!RollDodge(ref shot, from))
                    {
                        DamageHero(shot.Damage);
                        return true;
                    }
                }

                return shot.RangeLeft <= 0f;
            }

            int hit = shot.TargetId != 0 ? TargetHit(shot) : FindEnemyAt(shot.Position, shot.Radius);
            if (hit >= 0)
            {
                float2 direction = math.normalizesafe(shot.Velocity);
                Strike(hit, shot.Damage, direction * shot.Impulse, shot.Lift,
                    shot.Kind == ShotKind.Punch ? KineticHit.Punch : KineticHit.Shot);
                Emit(KineticEventKind.ShotHit, shot.Position, direction, shot.Damage);
                return true;
            }

            if (shot.TargetId != 0 && !_indexById.ContainsKey(shot.TargetId)) shot.TargetId = 0;
            return shot.RangeLeft <= 0f;
        }

        /// <summary>
        /// Навесной снаряд: летит баллистикой в точку, выбранную при выстреле, без доводки (ГД-решение 2026-11-26/2).
        /// Возвращает, упал ли.
        /// </summary>
        private bool UpdateLob(ref KineticShot shot, float dt)
        {
            shot.Elapsed += dt;
            float progress = math.saturate(shot.Elapsed / shot.Duration);
            float2 previous = shot.Position;
            shot.Position = math.lerp(shot.Origin, shot.Target, progress);
            shot.Velocity = (shot.Position - previous) / dt;
            shot.Height = math.lerp(shot.StartHeight, 0f, progress) + 4f * shot.Apex * progress * (1f - progress);
            if (progress < 1f) return false;

            Emit(KineticEventKind.LobImpact, shot.Position, float2.zero, shot.Radius);
            if (!shot.Hostile)
            {
                // Снаряд героя, упавший дугой, бьёт всех в радиусе точки падения и толкает их от неё.
                QueryRadius(shot.Position, shot.Radius, includeAirborne: false);
                for (int q = 0; q < _query.Length; q++)
                {
                    int index = _query[q];
                    float2 away = math.normalizesafe(_crowd.Current[index].Position - shot.Position, shot.Velocity);
                    Strike(index, shot.Damage, away * shot.Impulse, shot.Impulse * 0.3f, KineticHit.Shot);
                }

                return true;
            }

            if (_hero.Alive && math.distance(shot.Position, _hero.Position) <= _rules.HeroRadius + shot.Radius && !RollDodge(ref shot, shot.Origin))
                DamageHero(shot.Damage);

            return true;
        }

        /// <summary>
        /// Бросок уклонения по снаряду, один раз на снаряд. Возвращает, ушёл ли герой: снаряд при этом летит мимо.
        /// </summary>
        private bool RollDodge(ref KineticShot shot, float2 from)
        {
            if (shot.DodgeRolled) return true;

            shot.DodgeRolled = true;
            if (_random.NextFloat() >= _rules.DodgeChance)
            {
                // Неудача запоминается так же, как удача: снаряд, пролетающий сквозь героя, не бьёт дважды.
                return false;
            }

            Emit(KineticEventKind.Dodge, _hero.Position, math.normalizesafe(_hero.Position - from), 0f);
            return true;
        }

        /// <summary>Урон герою: блок Разреза гасит долю, затем урон идёт по щиту, остаток — по HP.</summary>
        private void DamageHero(float damage)
        {
            damage = GuardDamage(damage);
            float absorbed = math.min(_hero.Shield, damage);
            _hero.Shield -= absorbed;
            _hero.Hp -= damage - absorbed;
            if (Immortal) _hero.Hp = math.max(1f, _hero.Hp);
            Emit(KineticEventKind.HeroHit, _hero.Position, float2.zero, damage);
        }

        /// <summary>
        /// Урон и толчок врагу; запоминает тип удара для разрушения тела. Замороженный Стазисом копит удар с множителем:
        /// урон ляжет при разрядке, толчок — в скорость, которая сработает тогда же.
        /// </summary>
        private void Strike(int index, float damage, float2 impulse, float lift, KineticHit hit)
        {
            KineticEnemy enemy = _enemies[index];
            if (enemy.Hp <= 0f || enemy.Hidden) return;

            damage = FrontGuard(index, ref enemy, damage, impulse);
            if (enemy.StasisId != 0)
            {
                float multiplier = _rules.Skills.StasisMultiplier;
                enemy.StoredDamage += damage * multiplier;
                impulse *= multiplier;
                lift *= multiplier;
            }
            else
            {
                enemy.Hp -= damage;
            }

            enemy.LastHit = hit;
            enemy.HitFlash = KineticEnemyJob.HitFlashSeconds;
            float inverseMass = 1f / _crowd.MassOf(_crowd.Current[index].Kind);
            enemy.LastImpulse = impulse * inverseMass;
            _enemies[index] = enemy;
            if (math.lengthsq(impulse) > 0f || lift > 0f) _crowd.Push(index, impulse, lift);
        }

        /// <summary>
        /// Удар в передний угол тела (ГД-решение 2026-11-26/4): сначала его принимает щит, пока цел, остаток режет броня.
        /// Откуда пришёл удар — против толчка; удар без толчка пришёл от героя. Возвращает урон, дошедший до тела.
        /// </summary>
        private float FrontGuard(int index, ref KineticEnemy enemy, float damage, float2 impulse)
        {
            CrowdAgent agent = _crowd.Current[index];
            KineticEnemyStats stats = _stats[agent.Kind];
            if (damage <= 0f || (stats.FrontCut <= 0f && enemy.Shield <= 0f)) return damage;

            float2 source = math.lengthsq(impulse) > 1e-8f ? -math.normalize(impulse) : math.normalizesafe(_hero.Position - agent.Position);
            math.sincos(agent.Heading, out float sin, out float cos);
            if (math.dot(new float2(sin, cos), source) < math.cos(math.radians(stats.FrontArc * 0.5f))) return damage;

            if (enemy.Shield > 0f)
            {
                float absorbed = math.min(enemy.Shield, damage);
                enemy.Shield -= absorbed;
                damage -= absorbed;
                if (enemy.Shield <= 0f)
                {
                    enemy.Shield = 0f;
                    Emit(KineticEventKind.ShieldBroken, agent.Position, -source, 0f);
                }
            }

            return damage * (1f - stats.FrontCut);
        }

        private int TargetHit(in KineticShot shot)
        {
            if (!_indexById.TryGetValue(shot.TargetId, out int index)) return -1;

            CrowdAgent agent = _crowd.Current[index];
            float reach = shot.Radius + _crowd.Kinds[agent.Kind].BodyRadius;
            return math.distancesq(agent.Position, shot.Position) <= reach * reach ? index : -1;
        }

        private void RebuildIndexById()
        {
            _indexById.Clear();
            for (int i = 0; i < _crowd.Count; i++)
            {
                if (_enemies[i].Hp > 0f) _indexById.TryAdd(_enemies[i].Id, i);
            }
        }

        private static bool SegmentHitsCircle(float2 a, float2 b, float2 center, float radius)
        {
            float2 ab = b - a;
            float lengthSq = math.lengthsq(ab);
            float t = lengthSq > 1e-8f ? math.saturate(math.dot(center - a, ab) / lengthSq) : 0f;
            return math.distancesq(a + ab * t, center) <= radius * radius;
        }

        /// <summary>
        /// Ближайший живой враг, чьё тело касается круга вокруг точки; −1, если нет. Сетка собрана в начале шага толпы,
        /// поэтому окно расширено на дистанцию взаимодействия: за тик фигура сдвигается меньше. Летящие выше
        /// головы не задеваются.
        /// </summary>
        private int FindEnemyAt(float2 point, float radius)
        {
            QueryRadius(point, radius, includeAirborne: false);
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _query.Length; i++)
            {
                int index = _query[i];
                float distance = math.distance(_crowd.Current[index].Position, point);
                if (distance < bestDistance)
                {
                    best = index;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Кладёт в <see cref="_query"/> живых врагов, чьё тело касается круга вокруг точки. Без
        /// <paramref name="includeAirborne"/> летящие выше головы пропускаются: удар по земле их не достаёт.
        /// </summary>
        private void QueryRadius(float2 point, float radius, bool includeAirborne)
        {
            _query.Clear();
            SpatialGrid grid = _crowd.Grid;
            SpatialGridLayout layout = grid.Layout;
            float window = radius + _crowd.MaxInteractionDistance * 1.5f;
            int2 min = math.clamp(layout.CellCoord(point - window), 0, layout.Dimensions - 1);
            int2 max = math.clamp(layout.CellCoord(point + window), 0, layout.Dimensions - 1);
            NativeArray<CrowdAgent> agents = _crowd.Current;
            NativeArray<CrowdKind> kinds = _crowd.Kinds;
            float hitHeight = _crowd.Physics.HitHeight * 2f;

            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    int cell = layout.CellIndex(new int2(x, y));
                    int end = grid.CellStart[cell + 1];
                    for (int k = grid.CellStart[cell]; k < end; k++)
                    {
                        int index = grid.SortedAgents[k];
                        if (index >= _crowd.Count || _enemies[index].Hp <= 0f || _enemies[index].Hidden) continue;

                        // Летун на ногах — цель на любой высоте: дальность у нас — радиус (ГД-решение 2026-11-26/4).
                        CrowdAgent agent = agents[index];
                        if (!includeAirborne && agent.Height > hitHeight && agent.Pose != CrowdPose.Standing) continue;
                        if (math.distance(agent.Position, point) <= radius + kinds[agent.Kind].BodyRadius) _query.Add(index);
                    }
                }
            }
        }

        /// <summary>
        /// Убирает убитых с конца к началу и отдаёт по событию на каждого: импульс, перебор урона и тип удара — из
        /// них показ решает, упасть ли телу трупом или разлететься осколками (ГД-решение 2026-11-23/5).
        /// </summary>
        private void RemoveDead()
        {
            float fledRadius = _rules.ArenaRadius - 0.5f;
            for (int i = _crowd.Count - 1; i >= 0; i--)
            {
                KineticEnemy enemy = _enemies[i];
                CrowdAgent agent = _crowd.Current[i];
                bool fled = enemy.Routed && math.lengthsq(agent.Position) >= fledRadius * fledRadius;
                if (enemy.Hp > 0f && !fled) continue;

                if (enemy.Routed) _routing--;
                if (enemy.Hp > 0f)
                {
                    // Бегущий ушёл за край: убийство уже засчитано, трупа нет.
                    RemoveAt(i);
                    continue;
                }

                KineticEnemyStats stats = _stats[agent.Kind];
                float maxHp = stats.MaxHp * _scale.Hp;
                float gold = 0f;
                if (!enemy.Routed)
                {
                    Kills++;
                    gold = stats.Gold * _scale.Gold * _goldMultiplier;
                    Gold += gold;
                }

                _events.Add(new KineticEvent
                {
                    Kind = KineticEventKind.Kill,
                    Position = agent.Position,
                    Height = agent.Height,
                    Direction = math.lengthsq(enemy.LastImpulse) > 0f ? enemy.LastImpulse : agent.Velocity,
                    Value = -enemy.Hp / maxHp,
                    EnemyKind = agent.Kind,
                    Hit = enemy.LastHit,
                    Gold = gold,
                });

                RemoveAt(i);
            }
        }

        private void RemoveAt(int i)
        {
            int moved = _crowd.RemoveSwapBack(i);
            _enemies[i] = _enemies[moved];

            // Цель приказа ходит за своим индексом: убита — приказ кончился, переехала на место убитого — следом.
            if (_hero.OrderTarget == i)
            {
                _hero.Order = HeroOrder.None;
                _hero.OrderTarget = -1;
            }
            else if (_hero.OrderTarget == moved)
            {
                _hero.OrderTarget = i;
            }
        }

        /// <summary>Ближайший к <paramref name="point"/> враг, чьё тело с запасом накрывает точку; −1 — такого нет.</summary>
        private int FindOrderTarget(float2 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            NativeArray<CrowdAgent> agents = _crowd.Current;
            for (int i = 0; i < _crowd.Count; i++)
            {
                if (_enemies[i].Hidden) continue;

                float distance = math.distance(agents[i].Position, point);
                if (distance > _crowd.Kinds[agents[i].Kind].BodyRadius + _rules.OrderPickRadius || distance >= bestDistance) continue;

                best = i;
                bestDistance = distance;
            }

            return best;
        }

        private void Emit(KineticEventKind kind, float2 position, float2 direction, float value)
        {
            _events.Add(new KineticEvent { Kind = kind, Position = position, Direction = direction, Value = value, EnemyKind = -1 });
        }
    }
}
