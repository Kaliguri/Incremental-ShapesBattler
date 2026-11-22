using System;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>
    /// Одна попытка боя как данные: маг, толпа врагов, снаряды, волны и исход. Шагается тиками; показ только читает.
    /// </summary>
    /// <remarks>
    /// Замысел — карточки <c>gdd/20-combat/combat.md</c> и <c>gdd/30-spells/spells.md</c>. Кор «толпа — данные»:
    /// враги живут в <see cref="CrowdSim"/>, их HP и откаты — в параллельном массиве по тем же индексам, а всё,
    /// что обходит толпу целиком (ближайший враг, атаки), идёт Burst-джобами. Сим не знает о рендере, поэтому
    /// тот же класс гоняется в тестах и в будущем headless-балансе.
    ///
    /// Порядок тика фиксирован: волны → чувство мага → ход мага → шаг толпы к нему → атаки врагов → каст →
    /// снаряды → уборка убитых → исход. Убитые уходят из массивов только в конце тика: до этого индексы стабильны,
    /// и сетка толпы, собранная в начале шага, остаётся верной для поиска попаданий.
    ///
    /// Шип дальника ведёт мага до удара (ГД-решение 2026-11-22/13): кайтом от него не уйти. Уклонение бросается
    /// один раз при броске; удача замораживает точку падения за <see cref="BattleRules.DodgeLeadTime"/> до удара, и
    /// маг уходит рывком — шип честно бьёт в пустую землю.
    /// </remarks>
    public sealed class BattleSim : IDisposable
    {
        private readonly CrowdSim _crowd;
        private readonly BattleRules _rules;
        private readonly HeroState[] _heroes = new HeroState[1];

        private NativeArray<EnemyStats> _stats;
        private NativeArray<EnemyCombat> _combat;
        private NativeArray<HeroSense> _sense;
        private NativeArray<float> _contactDamage;
        private NativeList<int> _throwers;
        private NativeList<Projectile> _projectiles;
        private NativeList<int> _query;
        private NativeList<BattleEvent> _events;
        private readonly int[] _targets = new int[HeroLoadout.MaxFireballs];
        private readonly float[] _targetDistances = new float[HeroLoadout.MaxFireballs];
        private uint _nextEnemyId;

        private HeroLoadout _loadout;
        private LevelPlan _level;
        private Random _random;
        private int _nextWave;
        private float _sinceWave;
        private BattleReport _total;

        /// <param name="capacity">Сколько врагов одновременно вмещает арена.</param>
        /// <param name="crowdParams">Общие числа шага толпы.</param>
        /// <param name="kinds">Как ходит каждый тип врага.</param>
        /// <param name="enemies">Боевые числа каждого типа; длина совпадает с <paramref name="kinds"/>.</param>
        /// <param name="rules">Неизменяемые числа боя.</param>
        public BattleSim(int capacity, CrowdParams crowdParams, CrowdKind[] kinds, EnemyStats[] enemies, BattleRules rules)
        {
            if (kinds == null) throw new ArgumentNullException(nameof(kinds));
            if (enemies == null || enemies.Length != kinds.Length)
                throw new ArgumentException("Enemy stats must be given for every crowd kind.", nameof(enemies));
            for (int i = 0; i < enemies.Length; i++) enemies[i].Validate(i);
            rules.Validate();

            float maxRadius = 0f;
            foreach (CrowdKind kind in kinds) maxRadius = math.max(maxRadius, kind.BodyRadius);

            // Волна встаёт полосой за краем арены; фигуры за краем сетки прижимаются к крайним ячейкам, так что
            // запас нужен не для верности, а для того, чтобы крайние ячейки не густели.
            var layout = SpatialGridLayout.Centered(float2.zero, rules.ArenaRadius * 1.5f, maxRadius * 2f);

            _rules = rules;
            _crowd = new CrowdSim(capacity, crowdParams, kinds, layout);
            _stats = new NativeArray<EnemyStats>(enemies, Allocator.Persistent);
            _combat = new NativeArray<EnemyCombat>(capacity, Allocator.Persistent);
            _sense = new NativeArray<HeroSense>(1, Allocator.Persistent);
            _contactDamage = new NativeArray<float>(1, Allocator.Persistent);
            _throwers = new NativeList<int>(64, Allocator.Persistent);
            _projectiles = new NativeList<Projectile>(256, Allocator.Persistent);
            _query = new NativeList<int>(256, Allocator.Persistent);
            _events = new NativeList<BattleEvent>(256, Allocator.Persistent);
        }

        /// <summary>Толпа врагов: позиции для показа и для проверок.</summary>
        public CrowdSim Crowd => _crowd;

        /// <summary>Боевое состояние врагов по индексам толпы; действительны первые <see cref="CrowdSim.Count"/>.</summary>
        public NativeArray<EnemyCombat> Combat => _combat;

        /// <summary>Таблица боевых чисел по типам.</summary>
        public NativeArray<EnemyStats> Stats => _stats;

        /// <summary>Снаряды в полёте.</summary>
        public NativeArray<Projectile> Projectiles => _projectiles.AsArray();

        /// <summary>Маги попытки; сейчас массив длиной 1 — шов под будущую группу.</summary>
        public ReadOnlySpan<HeroState> Heroes => _heroes;

        /// <summary>Снимок силы мага на эту попытку.</summary>
        public HeroLoadout Loadout => _loadout;

        /// <summary>Неизменяемые числа боя.</summary>
        public BattleRules Rules => _rules;

        /// <summary>Уровень попытки; <c>null</c> до <see cref="Begin"/>.</summary>
        public LevelPlan Level => _level;

        /// <summary>Сколько волн уже вышло.</summary>
        public int WavesSpawned => _nextWave;

        /// <summary>Чем кончилась попытка; <see cref="BattleOutcome.None"/>, пока бой идёт.</summary>
        public BattleOutcome Outcome { get; private set; }

        /// <summary>Сколько секунд игрового времени длится попытка.</summary>
        public float Elapsed { get; private set; }

        /// <summary>
        /// События последнего вызова <see cref="Step"/>: всё, что случилось за его тики. Действительны до следующего
        /// вызова <see cref="Step"/> или <see cref="Begin"/>.
        /// </summary>
        public NativeArray<BattleEvent> Events => _events.AsArray();

        /// <summary>Итог попытки с начала: убийства, золото, урон.</summary>
        public BattleReport Total => _total;

        /// <summary>
        /// Начинает попытку: маг в центре с полным HP, арена пуста, первая волна выйдет через
        /// <see cref="BattleRules.FirstWaveDelay"/>.
        /// </summary>
        public void Begin(LevelPlan level, HeroLoadout loadout, uint seed)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (seed == 0) throw new ArgumentOutOfRangeException(nameof(seed), seed, "Seed must be non-zero.");
            loadout.Validate();
            if (loadout.DodgeChance > 0f && loadout.DashDistance <= _rules.SpikeRadius + loadout.BodyRadius)
            {
                throw new ArgumentException(
                    $"Dash ({loadout.DashDistance} m) must clear the spike's reach ({_rules.SpikeRadius + loadout.BodyRadius} m), " +
                    "or a successful dodge still takes the hit.", nameof(loadout));
            }

            foreach (WavePlan wave in level.Waves)
            {
                if (wave.Counts.Length != _stats.Length)
                    throw new ArgumentException($"Level {level.Number}: a wave lists {wave.Counts.Length} kinds, the battle has {_stats.Length}.", nameof(level));
            }

            if (level.TotalEnemies > _crowd.Capacity)
                throw new ArgumentException($"Level {level.Number} has {level.TotalEnemies} enemies, the arena holds {_crowd.Capacity}.", nameof(level));

            _level = level;
            _loadout = loadout;
            _random = new Random(seed);
            _crowd.Clear();
            _projectiles.Clear();
            _events.Clear();
            _nextWave = 0;
            _nextEnemyId = 0;
            _sinceWave = -_rules.FirstWaveDelay;
            _total = default;
            Elapsed = 0f;
            Outcome = BattleOutcome.None;
            _heroes[0] = new HeroState
            {
                Position = float2.zero,
                PreviousPosition = float2.zero,
                Facing = new float2(0f, -1f),
                Hp = loadout.MaxHp,
                ConeDirection = new float2(0f, -1f),
                ConeAge = float.MaxValue,
            };
        }

        /// <summary>Делает <paramref name="ticks"/> тиков; после исхода тики не идут.</summary>
        public void Step(int ticks = 1)
        {
            if (_level == null) throw new InvalidOperationException("Call Begin before stepping the battle.");
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, null);

            _events.Clear();
            for (int i = 0; i < ticks && Outcome == BattleOutcome.None; i++) TickOnce();
        }

        public void Dispose()
        {
            _crowd.Dispose();
            if (_stats.IsCreated) _stats.Dispose();
            if (_combat.IsCreated) _combat.Dispose();
            if (_sense.IsCreated) _sense.Dispose();
            if (_contactDamage.IsCreated) _contactDamage.Dispose();
            if (_throwers.IsCreated) _throwers.Dispose();
            if (_projectiles.IsCreated) _projectiles.Dispose();
            if (_query.IsCreated) _query.Dispose();
            if (_events.IsCreated) _events.Dispose();
        }

        private float TickDuration => _crowd.Params.TickDuration;

        private void TickOnce()
        {
            float dt = TickDuration;
            Elapsed += dt;
            ref HeroState hero = ref _heroes[0];
            hero.PreviousPosition = hero.Position;
            for (int i = 0; i < _projectiles.Length; i++)
            {
                Projectile projectile = _projectiles[i];
                projectile.PreviousGround = projectile.Ground;
                projectile.PreviousProgress = projectile.Progress;
                _projectiles[i] = projectile;
            }

            SpawnDueWave(dt);

            new HeroSenseJob
            {
                Agents = _crowd.Current,
                Kinds = _crowd.Kinds,
                Count = _crowd.Count,
                HeroPosition = hero.Position,
                HeroRadius = _loadout.BodyRadius,
                ThreatRadius = _rules.ThreatRadius,
                Result = _sense,
            }.Run();
            HeroSense sense = _sense[0];

            MoveHero(ref hero, sense, dt);
            _crowd.SetGoal(hero.Position);
            _crowd.Step();

            _throwers.Clear();
            new EnemyAttackJob
            {
                Agents = _crowd.Current,
                Stats = _stats,
                Combat = _combat,
                Count = _crowd.Count,
                HeroPosition = hero.Position,
                TickDuration = dt,
                ContactDamage = _contactDamage,
                Throwers = _throwers,
            }.Run();

            DamageHero(ref hero, _contactDamage[0]);
            for (int i = 0; i < _throwers.Length; i++) ThrowSpike(hero, _throwers[i]);

            CastFireball(ref hero, sense, dt);
            CastCone(ref hero, dt);
            CastHail(ref hero, dt);
            UpdateProjectiles(ref hero, dt);
            if (hero.Alive) hero.Hp = math.min(_loadout.MaxHp, hero.Hp + _loadout.HpRegen * dt);

            if (!hero.Alive)
            {
                Finish(BattleOutcome.Defeat);
                return;
            }

            RemoveDead();
            if (_nextWave == _level.Waves.Length && _crowd.Count == 0) Finish(BattleOutcome.Victory);
        }

        private void SpawnDueWave(float dt)
        {
            if (_nextWave >= _level.Waves.Length) return;

            _sinceWave += dt;
            WavePlan wave = _level.Waves[_nextWave];
            bool due = _nextWave == 0
                ? _sinceWave >= 0f
                : _sinceWave >= wave.MaxDelay || _crowd.Count == 0;
            if (!due) return;

            SpawnWave(wave);
            _nextWave++;
            _sinceWave = 0f;
            _total.WavesSpawned++;
        }

        /// <summary>
        /// Волна выходит полосой за дугой края арены: равномерно по площади полосы, глубина растёт с числом врагов.
        /// </summary>
        private void SpawnWave(WavePlan wave)
        {
            float arc = math.radians(_rules.SpawnArcDegrees);
            float centerAngle = _random.NextFloat(0f, 2f * math.PI);
            float inner = _rules.ArenaRadius;
            float area = wave.Total * _rules.SpawnSpacing * _rules.SpawnSpacing;
            float outerSq = inner * inner + 2f * area / arc;

            for (int kind = 0; kind < wave.Counts.Length; kind++)
            {
                EnemyStats stats = _stats[kind];
                for (int n = 0; n < wave.Counts[kind]; n++)
                {
                    float angle = centerAngle + (_random.NextFloat() - 0.5f) * arc;
                    float radius = math.sqrt(math.lerp(inner * inner, outerSq, _random.NextFloat()));
                    math.sincos(angle, out float sin, out float cos);
                    float2 offset = new float2(cos, sin) * radius;

                    int index = _crowd.Add(new CrowdAgent
                    {
                        Position = offset,
                        Heading = math.atan2(-offset.x, -offset.y),
                        Kind = kind,
                    });

                    // Разброс первого отката: волна не бьёт и не кидает шипы залпом в один тик.
                    _combat[index] = new EnemyCombat
                    {
                        Id = ++_nextEnemyId,
                        Hp = stats.MaxHp * _level.HpMultiplier,
                        AttackCooldown = stats.AttackInterval * _random.NextFloat(0.3f, 1f),
                    };
                }
            }
        }

        /// <summary>
        /// Кайт: маг уходит от давления толпы, отворачивая от края арены, и не влезает в тела врагов. Во время рывка
        /// уклонения ход мага — только рывок.
        /// </summary>
        private void MoveHero(ref HeroState hero, HeroSense sense, float dt)
        {
            if (hero.Dashing)
            {
                float dashTime = math.min(dt, hero.DashRemaining);
                hero.Position += hero.DashVelocity * dashTime;
                hero.DashRemaining -= dashTime;
            }
            else
            {
                float pressure = math.length(sense.Threat);
                float2 desired = pressure > 1e-5f ? sense.Threat / pressure : float2.zero;
                float speedFactor = math.saturate(pressure / _rules.FullKitePressure);

                float2 inward = InwardPull(hero.Position);
                if (math.lengthsq(desired) > 0f && math.lengthsq(inward) > 0f)
                {
                    // У края побег от толпы скользит вдоль стены: наружная доля хода гасится, внутренняя тянет назад.
                    desired = math.normalizesafe(desired + inward * 2f);
                }

                hero.Position += desired * (_loadout.MoveSpeed * speedFactor * dt);
            }

            hero.Position += sense.Overlap;
            float distance = math.length(hero.Position);
            if (distance > _rules.ArenaRadius) hero.Position *= _rules.ArenaRadius / distance;

            if (sense.NearestIndex >= 0)
            {
                float2 toNearest = _crowd.Current[sense.NearestIndex].Position - hero.Position;
                if (math.lengthsq(toNearest) > 1e-6f) hero.Facing = math.normalize(toNearest);
            }
        }

        /// <summary>Внутрь арены, с весом от нуля на границе запаса до единицы на краю.</summary>
        private float2 InwardPull(float2 position)
        {
            float distance = math.length(position);
            float edge = _rules.ArenaRadius - _rules.WallMargin;
            if (distance <= edge || distance < 1e-5f) return float2.zero;

            return -position / distance * math.saturate((distance - edge) / _rules.WallMargin);
        }

        private void DamageHero(ref HeroState hero, float damage)
        {
            if (damage <= 0f) return;

            hero.Hp -= damage;
            _total.DamageTaken += damage;
            Emit(BattleEventKind.HeroHit, hero.Position, float2.zero, damage);
        }

        private void ThrowSpike(HeroState hero, int thrower)
        {
            EnemyStats stats = _stats[_crowd.Current[thrower].Kind];
            float2 origin = _crowd.Current[thrower].Position;

            // Шанс бросается один раз, в миг броска: исход известен заранее, рывок случится перед ударом.
            bool dodged = _loadout.DodgeChance > 0f && _random.NextFloat() < _loadout.DodgeChance;
            _projectiles.Add(new Projectile
            {
                Kind = ProjectileKind.Spike,
                Origin = origin,
                Target = hero.Position,
                Duration = stats.ProjectileFlightTime,
                Damage = stats.Damage,
                WillBeDodged = dodged,
                Ground = origin,
                PreviousGround = origin,
            });
            _total.SpikesThrown++;
        }

        /// <summary>
        /// Залп по кулдауну: первый фаербол — в ближайшего, остальные — в следующих по дальности (ГД-решение
        /// 2026-11-22/18). Целей меньше, чем фаерболов, — лишние идут по кругу тех же целей.
        /// </summary>
        private void CastFireball(ref HeroState hero, HeroSense sense, float dt)
        {
            hero.FireballCooldown = math.max(0f, hero.FireballCooldown - dt);
            if (hero.FireballCooldown > 0f || sense.NearestIndex < 0) return;

            float2 target = _crowd.Current[sense.NearestIndex].Position;
            if (math.distance(target, hero.Position) > _loadout.FireballRange) return;

            int found = 1;
            _targets[0] = sense.NearestIndex;
            if (_loadout.FireballCount > 1) found = FindNearest(hero.Position, _loadout.FireballRange, _loadout.FireballCount);

            Emit(BattleEventKind.FireballCast, hero.Position, hero.Facing, _loadout.FireballCount);
            for (int shot = 0; shot < _loadout.FireballCount; shot++)
            {
                int enemy = _targets[shot % found];
                LaunchFireball(hero.Position, LeadAim(hero.Position, enemy, dt));
            }

            hero.FireballCooldown = _loadout.FireballCooldown;
        }

        /// <summary>
        /// Кладёт в начало <see cref="_targets"/> до <paramref name="count"/> ближайших живых врагов в радиусе, по
        /// возрастанию дистанции; возвращает, сколько нашлось. Перебор всей толпы раз в каст: касты редки.
        /// </summary>
        private int FindNearest(float2 from, float range, int count)
        {
            int found = 0;
            float rangeSq = range * range;
            for (int i = 0; i < _crowd.Count; i++)
            {
                if (_combat[i].Hp <= 0f) continue;

                float distanceSq = math.distancesq(_crowd.Current[i].Position, from);
                if (distanceSq > rangeSq) continue;
                if (found == count && distanceSq >= _targetDistances[found - 1]) continue;

                int slot = found < count ? found++ : found - 1;
                while (slot > 0 && _targetDistances[slot - 1] > distanceSq)
                {
                    _targets[slot] = _targets[slot - 1];
                    _targetDistances[slot] = _targetDistances[slot - 1];
                    slot--;
                }

                _targets[slot] = i;
                _targetDistances[slot] = distanceSq;
            }

            return found;
        }

        /// <summary>
        /// Конус по кулдауну: волна огня в сторону самой плотной группы в дальности — направление есть сумма единичных
        /// векторов на врагов в радиусе конуса. Бьёт всех, чьё тело в секторе.
        /// </summary>
        private void CastCone(ref HeroState hero, float dt)
        {
            if (hero.ConeAge < float.MaxValue) hero.ConeAge += dt;
            if (!_loadout.ConeEnabled) return;

            hero.ConeCooldown = math.max(0f, hero.ConeCooldown - dt);
            if (hero.ConeCooldown > 0f) return;

            QueryRadius(hero.Position, _loadout.ConeRange);
            if (_query.Length == 0) return;

            float2 sum = float2.zero;
            for (int k = 0; k < _query.Length; k++)
                sum += math.normalizesafe(_crowd.Current[_query[k]].Position - hero.Position, hero.Facing);
            float2 direction = math.normalizesafe(sum, hero.Facing);

            float halfAngleCos = math.cos(math.radians(_loadout.ConeAngle * 0.5f));
            for (int k = 0; k < _query.Length; k++)
            {
                int enemy = _query[k];
                float2 to = _crowd.Current[enemy].Position - hero.Position;
                float distance = math.length(to);
                if (distance > 1e-4f && math.dot(to / distance, direction) < halfAngleCos) continue;

                EnemyCombat combat = _combat[enemy];
                combat.Hp -= _loadout.ConeDamage;
                _combat[enemy] = combat;
            }

            hero.ConeCooldown = _loadout.ConeCooldown;
            hero.ConeDirection = direction;
            hero.ConeAge = 0f;
            _total.ConeCasts++;
            Emit(BattleEventKind.Cone, hero.Position, direction, _loadout.ConeRange);
        }

        /// <summary>
        /// Град по кулдауну: залп маг-стрел навесом в самого крепкого врага в дальности; стрелы ложатся с разбросом
        /// вокруг точки, где цель окажется к удару при нынешней скорости.
        /// </summary>
        private void CastHail(ref HeroState hero, float dt)
        {
            if (!_loadout.HailEnabled) return;

            hero.HailCooldown = math.max(0f, hero.HailCooldown - dt);
            if (hero.HailCooldown > 0f) return;

            int target = -1;
            float bestHp = 0f;
            float rangeSq = _rules.HailRange * _rules.HailRange;
            for (int i = 0; i < _crowd.Count; i++)
            {
                float hp = _combat[i].Hp;
                if (hp <= bestHp || math.distancesq(_crowd.Current[i].Position, hero.Position) > rangeSq) continue;

                target = i;
                bestHp = hp;
            }

            if (target < 0) return;

            // Упреждение по скорости цели за прошлый тик: стрелы летят навесом почти секунду, и в точку «где была»
            // идущий враг уже не попадает.
            float2 position = _crowd.Current[target].Position;
            float2 velocity = (position - _crowd.Previous[target].Position) / dt;
            float2 center = position + velocity * _rules.HailFlightTime;
            for (int arrow = 0; arrow < _loadout.HailArrows; arrow++)
            {
                float2 scatter = _random.NextFloat2Direction() * (_rules.HailScatter * math.sqrt(_random.NextFloat()));
                _projectiles.Add(new Projectile
                {
                    Kind = ProjectileKind.Arrow,
                    Origin = hero.Position,
                    Target = center + scatter,
                    Duration = _rules.HailFlightTime,
                    Damage = _loadout.HailDamage,
                    Ground = hero.Position,
                    PreviousGround = hero.Position,
                });
            }

            hero.HailCooldown = _loadout.HailCooldown;
            _total.HailVolleys++;
        }

        /// <summary>Точка упреждения: где окажется враг, когда до него долетит фаербол, при его нынешней скорости.</summary>
        private float2 LeadAim(float2 from, int enemy, float dt)
        {
            float2 position = _crowd.Current[enemy].Position;
            float2 velocity = (position - _crowd.Previous[enemy].Position) / dt;
            float2 aim = position;
            for (int i = 0; i < 2; i++)
            {
                float flight = math.distance(from, aim) / _loadout.FireballSpeed;
                aim = position + velocity * flight;
            }

            return aim;
        }

        private void LaunchFireball(float2 from, float2 aim)
        {
            float2 direction = math.normalizesafe(aim - from, new float2(0f, 1f));
            _projectiles.Add(new Projectile
            {
                Kind = ProjectileKind.Fireball,
                Origin = from,
                Target = direction,
                Duration = _loadout.FireballRange / _loadout.FireballSpeed,
                Damage = _loadout.FireballDamage,
                PierceLeft = _loadout.FireballPierce,
                Ground = from,
                PreviousGround = from,
            });
            _total.FireballsCast++;
        }

        private void UpdateProjectiles(ref HeroState hero, float dt)
        {
            for (int i = _projectiles.Length - 1; i >= 0; i--)
            {
                Projectile projectile = _projectiles[i];
                projectile.Elapsed += dt;

                bool done;
                switch (projectile.Kind)
                {
                    case ProjectileKind.Fireball:
                        done = UpdateFireball(ref projectile);
                        break;
                    case ProjectileKind.Spike:
                        done = UpdateSpike(ref projectile, ref hero);
                        break;
                    default:
                        done = UpdateArrow(ref projectile);
                        break;
                }

                if (done) _projectiles.RemoveAtSwapBack(i);
                else _projectiles[i] = projectile;
            }
        }

        /// <summary>
        /// Летит прямо; бьёт первого живого врага, которого ещё не задевал. Взрыв (если прокачан) задевает всех вокруг
        /// попадания, пробитие (если прокачано) несёт фаербол дальше. Возвращает, кончился ли полёт.
        /// </summary>
        private bool UpdateFireball(ref Projectile fireball)
        {
            fireball.Ground = fireball.Origin + fireball.Target * (_loadout.FireballSpeed * math.min(fireball.Elapsed, fireball.Duration));

            int hit = FindEnemyAt(fireball.Ground, _rules.FireballRadius, fireball);
            if (hit >= 0)
            {
                EnemyCombat combat = _combat[hit];
                combat.Hp -= fireball.Damage;
                _combat[hit] = combat;
                fireball.RememberHit(combat.Id);
                Emit(BattleEventKind.FireballHit, fireball.Ground, fireball.Target, fireball.Damage);

                if (_loadout.ExplosionRadius > 0f) Emit(BattleEventKind.Explosion, fireball.Ground, float2.zero, _loadout.ExplosionRadius);
                if (_loadout.ExplosionRadius > 0f) Explode(fireball.Ground, _loadout.ExplosionRadius, fireball.Damage * _rules.ExplosionDamageShare, hit);
                if (fireball.PierceLeft <= 0) return true;

                fireball.PierceLeft--;
            }

            return fireball.Elapsed >= fireball.Duration;
        }

        /// <summary>Урон всем живым в радиусе вокруг точки, кроме <paramref name="except"/>.</summary>
        private void Explode(float2 center, float radius, float damage, int except)
        {
            QueryRadius(center, radius);
            for (int k = 0; k < _query.Length; k++)
            {
                int enemy = _query[k];
                if (enemy == except) continue;

                EnemyCombat combat = _combat[enemy];
                combat.Hp -= damage;
                _combat[enemy] = combat;
                if (except >= 0) _total.ExplosionDamage += damage;
            }
        }

        /// <summary>Стрела града: летит навесом в точку и бьёт всех в радиусе стрелы. Возвращает, упала ли.</summary>
        private bool UpdateArrow(ref Projectile arrow)
        {
            arrow.Ground = math.lerp(arrow.Origin, arrow.Target, arrow.Progress);
            if (arrow.Elapsed < arrow.Duration) return false;

            Explode(arrow.Target, _rules.ArrowRadius, arrow.Damage, -1);
            Emit(BattleEventKind.ArrowImpact, arrow.Target, float2.zero, _rules.ArrowRadius);
            return true;
        }

        /// <summary>
        /// Ведёт точку падения за магом до удара; если бросок уклонения удался — замораживает её перед ударом и
        /// отправляет мага в рывок. Возвращает, ударил ли шип.
        /// </summary>
        private bool UpdateSpike(ref Projectile spike, ref HeroState hero)
        {
            if (!spike.Locked)
            {
                if (spike.WillBeDodged && spike.Elapsed >= spike.Duration - _rules.DodgeLeadTime)
                {
                    spike.Locked = true;
                    Dodge(ref hero, spike.Origin);
                }
                else
                {
                    spike.Target = hero.Position;
                }
            }

            spike.Ground = math.lerp(spike.Origin, spike.Target, spike.Progress);
            if (spike.Elapsed < spike.Duration) return false;

            bool struck = math.distance(spike.Target, hero.Position) <= _rules.SpikeRadius + _loadout.BodyRadius;
            Emit(BattleEventKind.SpikeImpact, spike.Target, float2.zero, struck ? 1f : 0f);
            if (struck) DamageHero(ref hero, spike.Damage);
            return true;
        }

        /// <summary>
        /// Рывок поперёк линии броска, в ту сторону, где меньше толпы и дальше от края; плюс ответный выстрел в
        /// бросившего, если он прокачан.
        /// </summary>
        private void Dodge(ref HeroState hero, float2 thrower)
        {
            float2 line = math.normalizesafe(hero.Position - thrower, new float2(0f, 1f));
            float2 side = new float2(-line.y, line.x);
            float2 preferred = _sense[0].Threat + InwardPull(hero.Position) * 2f;
            float score = math.dot(side, preferred);
            if (math.abs(score) < 1e-5f) score = _random.NextFloat() - 0.5f;
            if (score < 0f) side = -side;

            hero.DashRemaining = _rules.DashDuration;
            hero.DashVelocity = side * (_loadout.DashDistance / _rules.DashDuration);
            _total.Dodges++;
            Emit(BattleEventKind.Dodge, hero.Position, side, _loadout.DashDistance);

            if (!_loadout.CounterShot) return;

            LaunchFireball(hero.Position, thrower);
            _total.CounterShots++;
        }

        /// <summary>
        /// Ближайший живой враг, чьё тело касается круга <paramref name="radius"/> вокруг точки; −1, если такого нет.
        /// Сетка собрана в начале шага толпы, поэтому окно поиска расширено на дистанцию взаимодействия: за тик
        /// фигура сдвигается меньше.
        /// </summary>
        private int FindEnemyAt(float2 point, float radius, in Projectile skip)
        {
            SpatialGrid grid = _crowd.Grid;
            SpatialGridLayout layout = grid.Layout;
            float window = radius + _crowd.MaxInteractionDistance * 1.5f;
            int2 min = layout.CellCoord(point - window);
            int2 max = layout.CellCoord(point + window);
            NativeArray<CrowdAgent> agents = _crowd.Current;
            NativeArray<CrowdKind> kinds = _crowd.Kinds;

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    int cell = layout.CellIndex(new int2(x, y));
                    int end = grid.CellStart[cell + 1];
                    for (int k = grid.CellStart[cell]; k < end; k++)
                    {
                        int index = grid.SortedAgents[k];
                        if (index >= _crowd.Count || _combat[index].Hp <= 0f || skip.HasHit(_combat[index].Id)) continue;

                        CrowdAgent agent = agents[index];
                        float distance = math.distance(agent.Position, point);
                        if (distance > radius + kinds[agent.Kind].BodyRadius || distance >= bestDistance) continue;

                        best = index;
                        bestDistance = distance;
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Кладёт в <see cref="_query"/> индексы живых врагов, чьё тело касается круга <paramref name="radius"/> вокруг
        /// точки. Окно сетки расширено так же, как в <see cref="FindEnemyAt"/>: сетка собрана в начале шага толпы.
        /// </summary>
        private void QueryRadius(float2 point, float radius)
        {
            _query.Clear();
            SpatialGrid grid = _crowd.Grid;
            SpatialGridLayout layout = grid.Layout;
            float window = radius + _crowd.MaxInteractionDistance * 1.5f;
            int2 min = layout.CellCoord(point - window);
            int2 max = layout.CellCoord(point + window);
            NativeArray<CrowdAgent> agents = _crowd.Current;
            NativeArray<CrowdKind> kinds = _crowd.Kinds;

            for (int y = min.y; y <= max.y; y++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    int cell = layout.CellIndex(new int2(x, y));
                    int end = grid.CellStart[cell + 1];
                    for (int k = grid.CellStart[cell]; k < end; k++)
                    {
                        int index = grid.SortedAgents[k];
                        if (index >= _crowd.Count || _combat[index].Hp <= 0f) continue;

                        CrowdAgent agent = agents[index];
                        if (math.distance(agent.Position, point) <= radius + kinds[agent.Kind].BodyRadius) _query.Add(index);
                    }
                }
            }
        }

        /// <summary>
        /// Убирает убитых с конца к началу: на место ушедшего встаёт последний, а он уже проверен и жив. Боевой
        /// массив повторяет перестановку толпы.
        /// </summary>
        private void RemoveDead()
        {
            for (int i = _crowd.Count - 1; i >= 0; i--)
            {
                if (_combat[i].Hp > 0f) continue;

                double gold = _stats[_crowd.Current[i].Kind].GoldReward * (double)_level.GoldMultiplier * _loadout.GoldMultiplier;
                _total.Kills++;
                _total.Gold += gold;
                _events.Add(new BattleEvent
                {
                    Kind = BattleEventKind.Kill,
                    Position = _crowd.Current[i].Position,
                    Value = (float)gold,
                    EnemyKind = _crowd.Current[i].Kind,
                });

                int moved = _crowd.RemoveSwapBack(i);
                _combat[i] = _combat[moved];
            }
        }

        private void Emit(BattleEventKind kind, float2 position, float2 direction, float value)
        {
            _events.Add(new BattleEvent { Kind = kind, Position = position, Direction = direction, Value = value, EnemyKind = -1 });
        }

        private void Finish(BattleOutcome outcome)
        {
            Outcome = outcome;
            _projectiles.Clear();
        }
    }
}
