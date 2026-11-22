using System;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Presentation.Stand
{
    /// <summary>
    /// Числа и ссылки стенда массовки: сколько фигур, как они идут и расталкиваются, чем рисуются.
    /// </summary>
    /// <remarks>
    /// Стенд — техническая проверка фазы 1 роадмапа, а не игровой уровень: замысел числа врагов живёт в карточке
    /// ГДД <c>gdd/50-levels/levels.md</c> (стенд проверяется на 10 000 одновременно, с запасом к пику волн).
    /// </remarks>
    [CreateAssetMenu(fileName = "CrowdStandConfig", menuName = "ShapesBattler/Dev/Crowd Stand Config")]
    public sealed class CrowdStandConfig : ScriptableObject
    {
        [Header("Render")]
        [Tooltip("Сетка фигуры толпы.")]
        [SerializeField] private Mesh _shapeMesh;

        [Tooltip("Материал толпы: шейдер ShapesBattler/FlatShape с включённым GPU-инстансингом. Цвет орды — в нём.")]
        [SerializeField] private Material _shapeMaterial;

        [Tooltip("Сторона фигуры в метрах. Чуть меньше двух радиусов тела, чтобы в плотной толпе между фигурами читался зазор.")]
        [SerializeField] private float _shapeSize = 0.55f;

        [Tooltip("Разброс яркости фигур вокруг цвета материала, доля: 0.06 — плюс-минус шесть процентов.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _tintVariation = 0.06f;

        [Header("Population")]
        [Tooltip("Ступени числа фигур, которые переключает стенд.")]
        [SerializeField] private int[] _countSteps = { 1000, 3000, 5000, 10000 };

        [Tooltip("Индекс ступени, с которой стенд стартует.")]
        [SerializeField] private int _startCountStep = 3;

        [Tooltip("Сид раскладки и оттенков. Ненулевой: один сид — одна и та же толпа.")]
        [SerializeField] private uint _seed = 20261122;

        [Tooltip("Внутренний радиус кольца спавна в метрах: на таком расстоянии от центра встаёт первый ряд.")]
        [SerializeField] private float _spawnRadius = 45f;

        [Tooltip("Шаг между фигурами при спавне в метрах: на фигуру приходится квадрат с этой стороной.")]
        [SerializeField] private float _spawnSpacing = 0.9f;

        [Header("Movement")]
        [Tooltip("Скорость ходьбы в метрах в секунду.")]
        [SerializeField] private float _moveSpeed = 4f;

        [Tooltip("Радиус вокруг центра, внутри которого фигура перестаёт тянуться к нему, в метрах.")]
        [SerializeField] private float _stopRadius = 1.5f;

        [Tooltip("За сколько метров до радиуса остановки фигура начинает сбрасывать скорость.")]
        [SerializeField] private float _slowDistance = 2f;

        [Tooltip("Скорость доворота в градусах в секунду.")]
        [SerializeField] private float _turnRateDegrees = 540f;

        [Header("Separation")]
        [Tooltip("Радиус тела в метрах: две фигуры не подходят ближе двух радиусов.")]
        [SerializeField] private float _bodyRadius = 0.32f;

        [Tooltip("Доля перекрытия пары, которую расталкивание снимает за тик, 0..1.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float _separationStiffness = 0.5f;

        [Tooltip("Потолок сдвига от расталкивания за тик в метрах.")]
        [SerializeField] private float _maxPushPerTick = 0.25f;

        [Tooltip("Сколько соседей учитывается при расталкивании: потолок цены тика в самой плотной точке.")]
        [SerializeField] private int _maxNeighbors = 24;

        [Header("Clock")]
        [Tooltip("Потолок тиков сима за кадр на скорости ×1; на ×N — в N раз выше. Лишнее время выбрасывается и видно на стенде.")]
        [SerializeField] private int _maxTicksPerFrameAtX1 = 4;

        public Mesh ShapeMesh => _shapeMesh;
        public Material ShapeMaterial => _shapeMaterial;
        public float ShapeSize => _shapeSize;
        public float TintVariation => _tintVariation;
        public uint Seed => _seed;
        public int MaxTicksPerFrameAtX1 => _maxTicksPerFrameAtX1;

        /// <summary>Ступени числа фигур; копия, чтобы стенд не правил ассет.</summary>
        public int[] CountSteps => (int[])_countSteps.Clone();

        /// <summary>Индекс стартовой ступени.</summary>
        public int StartCountStep => _startCountStep;

        /// <summary>Наибольшая ступень — под неё выделяется память сима и рендера.</summary>
        public int MaxCount
        {
            get
            {
                int max = 0;
                foreach (int step in _countSteps) max = math.max(max, step);
                return max;
            }
        }

        /// <summary>Кольцо спавна вокруг центра арены.</summary>
        public CrowdSpawnRing SpawnRing => new CrowdSpawnRing(float2.zero, _spawnRadius, _spawnSpacing);

        /// <summary>Общие числа шага толпы для сима.</summary>
        public CrowdParams ToParams(float tickDuration)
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

        /// <summary>Единственный тип фигуры стенда: идёт к центру и встаёт на радиусе остановки.</summary>
        public CrowdKind ToKind()
        {
            return new CrowdKind
            {
                MoveSpeed = _moveSpeed,
                BodyRadius = _bodyRadius,
                StopDistance = _stopRadius,
                RetreatDistance = 0f,
            };
        }

        /// <summary>
        /// Бросает, если в конфиге нет ссылки или ступени невалидны. Пустая ссылка в конфиге — баг авторинга, фолбэка нет.
        /// </summary>
        public void Validate()
        {
            if (_shapeMesh == null) throw new InvalidOperationException($"{name}: shape mesh is not assigned.");
            if (_shapeMaterial == null) throw new InvalidOperationException($"{name}: shape material is not assigned.");
            if (_countSteps == null || _countSteps.Length == 0) throw new InvalidOperationException($"{name}: no count steps.");
            foreach (int step in _countSteps)
            {
                if (step <= 0) throw new InvalidOperationException($"{name}: count step {step} is not positive.");
            }

            if (_startCountStep < 0 || _startCountStep >= _countSteps.Length)
                throw new InvalidOperationException($"{name}: start count step {_startCountStep} is out of range.");
            if (_seed == 0) throw new InvalidOperationException($"{name}: seed must be non-zero.");
        }
    }
}
