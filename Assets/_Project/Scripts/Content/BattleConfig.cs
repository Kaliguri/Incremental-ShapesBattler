using System;
using System.Collections.Generic;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Всё, из чего собирается бой: враги, уровни, сила мага, числа арены и толпы, материалы показа.
    /// </summary>
    /// <remarks>
    /// Замысел боя — карточка <c>gdd/20-combat/combat.md</c>. Вид толпы — пара «тип × ступень» (ГД-решение
    /// 2026-11-22/19: форма — тип, цвет — ступень HP): индекс вида = индекс типа × число ступеней + ступень. Здесь живёт только сила голого мага: покупки дерева накладывает
    /// <c>ShapesBattler.Meta.LoadoutBuilder</c>, и бой получает готовый <see cref="HeroLoadout"/>.
    /// </remarks>
    [CreateAssetMenu(fileName = "BattleConfig", menuName = "ShapesBattler/Battle Config")]
    public sealed class BattleConfig : ScriptableObject
    {
        [Header("Content")]
        [Tooltip("Враги по порядку типов толпы.")]
        [SerializeField] private EnemyDefinition[] _enemies = Array.Empty<EnemyDefinition>();

        [Tooltip("Ступени HP врагов по возрастанию: ступень читается цветом, тип — формой.")]
        [SerializeField] private EnemyTier[] _tiers = Array.Empty<EnemyTier>();

        [Tooltip("Уровни игры по возрастанию номера.")]
        [SerializeField] private LevelDefinition[] _levels = Array.Empty<LevelDefinition>();

        [Tooltip("Dev-полигон со всеми типами врагов для ручной проверки механик.")]
        [SerializeField] private LevelDefinition _provingGround;

        [Header("Hero")]
        [Tooltip("Сила мага без прокачки — базовые числа экономики.")]
        [SerializeField] private HeroLoadoutData _baseLoadout = new HeroLoadoutData();

        [Header("Arena")]
        [Tooltip("Сколько врагов одновременно вмещает арена: под это выделяется память сима и рендера.")]
        [SerializeField] private int _capacity = 4096;

        [Tooltip("Радиус арены в метрах: маг не выходит за него, волны выходят из-за его края.")]
        [SerializeField] private float _arenaRadius = 18f;

        [Tooltip("За сколько метров до края арены маг начинает отворачивать от него.")]
        [SerializeField] private float _wallMargin = 4f;

        [Tooltip("Враги ближе этого давят на мага, и он кайтит, в метрах.")]
        [SerializeField] private float _threatRadius = 5f;

        [Tooltip("Давление толпы, на котором маг бежит в полную скорость; слабее — медленнее. Сумма весов врагов, вес = близость 0..1.")]
        [SerializeField] private float _fullKitePressure = 0.6f;

        [Tooltip("Сколько секунд длится рывок уклонения.")]
        [SerializeField] private float _dashDuration = 0.15f;

        [Tooltip("За сколько секунд до удара шипа маг уходит рывком; не меньше длительности рывка.")]
        [SerializeField] private float _dodgeLeadTime = 0.2f;

        [Tooltip("Радиус фаербола в метрах.")]
        [SerializeField] private float _fireballRadius = 0.3f;

        [Tooltip("Радиус удара шипа вокруг точки падения в метрах.")]
        [SerializeField] private float _spikeRadius = 0.4f;

        [Tooltip("Доля урона фаербола, которую взрыв наносит каждому врагу вокруг попадания, 0..1.")]
        [Range(0f, 1f)]
        [SerializeField] private float _explosionDamageShare = 0.5f;

        [Tooltip("Дальность выбора цели града стрел в метрах.")]
        [SerializeField] private float _hailRange = 14f;

        [Tooltip("Сколько секунд стрела града летит до удара.")]
        [SerializeField] private float _hailFlightTime = 0.8f;

        [Tooltip("Разброс точек падения стрел вокруг цели в метрах.")]
        [SerializeField] private float _hailScatter = 0.6f;

        [Tooltip("Радиус удара одной стрелы в метрах.")]
        [SerializeField] private float _arrowRadius = 0.5f;

        [Tooltip("Ширина дуги края арены, из которой выходит одна волна, в градусах.")]
        [SerializeField] private float _spawnArcDegrees = 100f;

        [Tooltip("Шаг между врагами в полосе спавна в метрах.")]
        [SerializeField] private float _spawnSpacing = 0.9f;

        [Tooltip("Пауза перед первой волной в секундах.")]
        [SerializeField] private float _firstWaveDelay = 1f;

        [Tooltip("Сид боя: одна попытка с тем же сидом и снимком играется одинаково.")]
        [SerializeField] private uint _seed = 20261122;

        [Header("Crowd")]
        [Tooltip("За сколько метров до своей дистанции враг плавно сбрасывает скорость.")]
        [SerializeField] private float _slowDistance = 1f;

        [Tooltip("Доля перекрытия пары, которую расталкивание снимает за тик, 0..1.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float _separationStiffness = 0.5f;

        [Tooltip("Потолок сдвига от расталкивания за тик в метрах.")]
        [SerializeField] private float _maxPushPerTick = 0.25f;

        [Tooltip("Сколько соседей учитывается при расталкивании.")]
        [SerializeField] private int _maxNeighbors = 24;

        [Tooltip("Скорость доворота врагов в градусах в секунду.")]
        [SerializeField] private float _turnRateDegrees = 540f;

        [Tooltip("Потолок тиков сима за кадр на скорости ×1; на ×N — в N раз выше.")]
        [SerializeField] private int _maxTicksPerFrameAtX1 = 4;

        [Header("Look")]
        [Tooltip("Материал фигур: шейдер ShapesBattler/FlatShape с GPU-инстансингом. Цвет орды — в нём; маг и снаряды берут его копию со своим цветом.")]
        [SerializeField] private Material _shapeMaterial;

        [Tooltip("Разброс яркости врагов вокруг цвета материала, доля.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _tintVariation = 0.06f;

        [Tooltip("Цвет мага.")]
        [SerializeField] private Color _heroColor = new Color(0.2f, 0.42f, 0.9f);

        [Tooltip("Цвет навершия посоха и фаербола.")]
        [SerializeField] private Color _fireballColor = new Color(1f, 0.55f, 0.15f);

        [Tooltip("Цвет шипа дальника.")]
        [SerializeField] private Color _spikeColor = new Color(0.45f, 0.08f, 0.1f);

        public IReadOnlyList<EnemyDefinition> Enemies => _enemies;
        public IReadOnlyList<EnemyTier> Tiers => _tiers;

        /// <summary>Сколько видов в толпе: типы × ступени.</summary>
        public int KindCount => _enemies.Length * _tiers.Length;

        /// <summary>Вид толпы для типа и ступени.</summary>
        public int KindOf(int enemy, int tier) => enemy * _tiers.Length + tier;

        /// <summary>Тип врага вида.</summary>
        public EnemyDefinition EnemyOfKind(int kind) => _enemies[kind / _tiers.Length];

        /// <summary>Ступень вида.</summary>
        public EnemyTier TierOfKind(int kind) => _tiers[kind % _tiers.Length];

        /// <summary>Уровень для боя: волны раскладываются по видам «тип × ступень».</summary>
        public LevelPlan Plan(LevelDefinition level) => level.ToPlan(_enemies, _tiers.Length);
        public IReadOnlyList<LevelDefinition> Levels => _levels;
        public LevelDefinition ProvingGround => _provingGround;
        public int Capacity => _capacity;
        public uint Seed => _seed;
        public int MaxTicksPerFrameAtX1 => _maxTicksPerFrameAtX1;
        public Material ShapeMaterial => _shapeMaterial;
        public float TintVariation => _tintVariation;
        public Color HeroColor => _heroColor;
        public Color FireballColor => _fireballColor;
        public Color SpikeColor => _spikeColor;
        public float ArenaRadius => _arenaRadius;

        /// <summary>Сила мага без прокачки; дерево накладывает покупки поверх неё.</summary>
        public HeroLoadout BaseLoadout => _baseLoadout.ToLoadout();

        /// <summary>Общие числа шага толпы.</summary>
        public CrowdParams ToCrowdParams(float tickDuration)
        {
            return new CrowdParams
            {
                TickDuration = tickDuration,
                Goal = float2.zero,
                SlowDistance = _slowDistance,
                SeparationStiffness = _separationStiffness,
                MaxPushPerTick = _maxPushPerTick,
                MaxNeighbors = _maxNeighbors,
                TurnRate = math.radians(_turnRateDegrees),
            };
        }

        /// <summary>Неизменяемые числа боя.</summary>
        public BattleRules ToRules()
        {
            return new BattleRules
            {
                ArenaRadius = _arenaRadius,
                WallMargin = _wallMargin,
                ThreatRadius = _threatRadius,
                FullKitePressure = _fullKitePressure,
                DashDuration = _dashDuration,
                DodgeLeadTime = _dodgeLeadTime,
                FireballRadius = _fireballRadius,
                SpikeRadius = _spikeRadius,
                ExplosionDamageShare = _explosionDamageShare,
                HailRange = _hailRange,
                HailFlightTime = _hailFlightTime,
                HailScatter = _hailScatter,
                ArrowRadius = _arrowRadius,
                SpawnArcDegrees = _spawnArcDegrees,
                SpawnSpacing = _spawnSpacing,
                FirstWaveDelay = _firstWaveDelay,
            };
        }

        /// <summary>Как ходит каждый вид толпы: ступень не меняет походку.</summary>
        public CrowdKind[] ToKinds()
        {
            var kinds = new CrowdKind[KindCount];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = EnemyOfKind(i).ToKind();
            return kinds;
        }

        /// <summary>Как бьёт каждый вид толпы: ступень умножает HP и золото типа.</summary>
        public EnemyStats[] ToEnemyStats()
        {
            var stats = new EnemyStats[KindCount];
            for (int i = 0; i < stats.Length; i++)
            {
                EnemyStats kind = EnemyOfKind(i).ToStats();
                EnemyTier tier = TierOfKind(i);
                kind.MaxHp *= tier.HpMultiplier;
                kind.GoldReward *= tier.GoldMultiplier;
                stats[i] = kind;
            }

            return stats;
        }

        /// <summary>
        /// Бросает, если конфиг собран неверно. Пустая ссылка или битое число — баг авторинга, фолбэка нет.
        /// </summary>
        public void Validate()
        {
            if (_enemies == null || _enemies.Length == 0) throw new InvalidOperationException($"{name}: no enemies.");
            for (int i = 0; i < _enemies.Length; i++)
            {
                if (_enemies[i] == null) throw new InvalidOperationException($"{name}: enemy slot {i} is empty.");
                _enemies[i].Validate(i);
            }

            if (_tiers == null || _tiers.Length == 0) throw new InvalidOperationException($"{name}: no enemy tiers.");
            for (int i = 0; i < _tiers.Length; i++)
            {
                if (_tiers[i] == null) throw new InvalidOperationException($"{name}: tier slot {i} is empty.");
                _tiers[i].Validate(name, i);
            }

            if (_levels == null || _levels.Length == 0) throw new InvalidOperationException($"{name}: no levels.");
            for (int i = 0; i < _levels.Length; i++)
            {
                if (_levels[i] == null) throw new InvalidOperationException($"{name}: level slot {i} is empty.");
                if (_levels[i].DevOnly) throw new InvalidOperationException($"{name}: dev-only level '{_levels[i].name}' is in the game list.");
                Plan(_levels[i]);
            }

            if (_provingGround == null) throw new InvalidOperationException($"{name}: proving ground is not assigned.");
            Plan(_provingGround);

            if (_shapeMaterial == null) throw new InvalidOperationException($"{name}: shape material is not assigned.");
            if (_capacity <= 0) throw new InvalidOperationException($"{name}: capacity must be positive.");
            if (_seed == 0) throw new InvalidOperationException($"{name}: seed must be non-zero.");
            ToRules().Validate();
            _baseLoadout.ToLoadout().Validate();
        }

        /// <summary>
        /// Ступень HP врага: множители HP и золота поверх типа и цвет фигуры. Ступень видна глазом — рост сложности
        /// читается цветом толпы, а не скрытым числом (ГД-решение 2026-11-22/19).
        /// </summary>
        [Serializable]
        public sealed class EnemyTier
        {
            [Tooltip("Во сколько раз HP выше, чем у типа.")]
            [SerializeField] private float _hpMultiplier = 1f;

            [Tooltip("Во сколько раз золото за убийство выше, чем у типа.")]
            [SerializeField] private float _goldMultiplier = 1f;

            [Tooltip("Цвет фигур этой ступени.")]
            [SerializeField] private Color _color = new Color(0.86f, 0.22f, 0.2f);

            public float HpMultiplier => _hpMultiplier;
            public float GoldMultiplier => _goldMultiplier;
            public Color Color => _color;

            public void Validate(string owner, int index)
            {
                if (!(_hpMultiplier > 0f)) throw new InvalidOperationException($"{owner}: tier {index} HP multiplier must be positive.");
                if (!(_goldMultiplier >= 0f)) throw new InvalidOperationException($"{owner}: tier {index} gold multiplier must be non-negative.");
            }
        }

        /// <summary>Сила мага в инспекторе; в бой уходит снимком <see cref="HeroLoadout"/>.</summary>
        [Serializable]
        public sealed class HeroLoadoutData
        {
            [Tooltip("Наибольшее HP.")]
            [SerializeField] private float _maxHp = 10f;

            [Tooltip("Скорость бега в метрах в секунду.")]
            [SerializeField] private float _moveSpeed = 4f;

            [Tooltip("Радиус тела мага в метрах.")]
            [SerializeField] private float _bodyRadius = 0.4f;

            [Tooltip("Урон фаербола.")]
            [SerializeField] private float _fireballDamage = 1f;

            [Tooltip("Секунд между фаерболами.")]
            [SerializeField] private float _fireballCooldown = 1f;

            [Tooltip("Скорость фаербола, метров в секунду.")]
            [SerializeField] private float _fireballSpeed = 14f;

            [Tooltip("Дальность каста и полёта фаербола, в метрах.")]
            [SerializeField] private float _fireballRange = 12f;

            [Tooltip("Шанс уклониться от снаряда дальнего боя, 0..1.")]
            [Range(0f, 1f)]
            [SerializeField] private float _dodgeChance;

            [Tooltip("Длина рывка уклонения в метрах; больше радиуса удара шипа плюс радиуса мага.")]
            [SerializeField] private float _dashDistance = 2f;

            [Tooltip("Ответный выстрел: бесплатный фаербол в бросившего после удачного уклонения.")]
            [SerializeField] private bool _counterShot;

            [Tooltip("Фаерболов в залпе.")]
            [SerializeField] private int _fireballCount = 1;

            [Tooltip("Урон конуса каждому задетому врагу, когда конус открыт деревом.")]
            [SerializeField] private float _coneDamage = 2f;

            [Tooltip("Дальность конуса в метрах.")]
            [SerializeField] private float _coneRange = 4f;

            [Tooltip("Полный угол конуса в градусах.")]
            [SerializeField] private float _coneAngle = 60f;

            [Tooltip("Секунд между конусами.")]
            [SerializeField] private float _coneCooldown = 3f;

            [Tooltip("Стрел в залпе града, когда град открыт деревом.")]
            [SerializeField] private int _hailArrows = 5;

            [Tooltip("Урон одной стрелы града.")]
            [SerializeField] private float _hailDamage = 2f;

            [Tooltip("Секунд между залпами града.")]
            [SerializeField] private float _hailCooldown = 4f;

            public HeroLoadout ToLoadout()
            {
                return new HeroLoadout
                {
                    MaxHp = _maxHp,
                    MoveSpeed = _moveSpeed,
                    BodyRadius = _bodyRadius,
                    FireballDamage = _fireballDamage,
                    FireballCooldown = _fireballCooldown,
                    FireballSpeed = _fireballSpeed,
                    FireballRange = _fireballRange,
                    DodgeChance = _dodgeChance,
                    DashDistance = _dashDistance,
                    CounterShot = _counterShot,
                    GoldMultiplier = 1f,
                    FireballCount = _fireballCount,
                    ConeDamage = _coneDamage,
                    ConeRange = _coneRange,
                    ConeAngle = _coneAngle,
                    ConeCooldown = _coneCooldown,
                    HailArrows = _hailArrows,
                    HailDamage = _hailDamage,
                    HailCooldown = _hailCooldown,
                };
            }
        }
    }
}
