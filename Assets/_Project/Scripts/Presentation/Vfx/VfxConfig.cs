using System;
using UnityEngine;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// Числа вида боя: дуги снарядов, VFX событий, цифры золота, камера. Ничего отсюда не влияет на исход боя.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/70-gamefeel-art/style.md</c>: простые, но красивые фигуры, свечение под Bloom, разлёт
    /// убитого на кубики, агрегированные цифры. Цвета свечения — HDR: яркость выше единицы уходит в Bloom. Потолки
    /// (<see cref="MaxKillsShownPerFrame"/>, <see cref="MaxParticles"/>, <see cref="MaxNumbers"/>) держат кадр на
    /// сотнях убийств в секунду: лишнее не рисуется, а не тормозит.
    /// </remarks>
    [CreateAssetMenu(fileName = "VfxConfig", menuName = "ShapesBattler/Vfx Config")]
    public sealed class VfxConfig : ScriptableObject
    {
        [Header("Materials")]
        [Tooltip("Материал свечения: шейдер ShapesBattler/Glow с GPU-инстансингом.")]
        [SerializeField] private Material _glowMaterial;

        [Header("Projectile arcs")]
        [Tooltip("Высота полёта фаербола над полом, в метрах.")]
        [SerializeField] private float _fireballHeight = 0.9f;

        [Tooltip("Насколько фаербол поднимается в середине пути, в метрах.")]
        [SerializeField] private float _fireballArc = 0.35f;

        [Tooltip("Высота, с которой дальник выпускает шип, в метрах.")]
        [SerializeField] private float _spikeLaunchHeight = 0.75f;

        [Tooltip("Высота дуги шипа на нулевой дистанции, в метрах.")]
        [SerializeField] private float _spikeArcBase = 1.2f;

        [Tooltip("Прирост высоты дуги шипа на метр броска.")]
        [SerializeField] private float _spikeArcPerMeter = 0.2f;

        [Tooltip("Высота дуги стрелы града, в метрах: стрелы уходят в небо и падают отвесно.")]
        [SerializeField] private float _arrowApex = 4f;

        [Tooltip("Габарит стрелы града: ширина, длина, ширина.")]
        [SerializeField] private Vector3 _arrowSize = new Vector3(0.12f, 0.7f, 0.12f);

        [Header("Colors (HDR)")]
        [ColorUsage(false, true)] [SerializeField] private Color _fireGlow = new Color(2.2f, 0.95f, 0.25f);
        [ColorUsage(false, true)] [SerializeField] private Color _arrowGlow = new Color(0.45f, 1.1f, 2.4f);
        [ColorUsage(false, true)] [SerializeField] private Color _spikeMarker = new Color(1.3f, 0.12f, 0.12f);
        [ColorUsage(false, true)] [SerializeField] private Color _dodgeGlow = new Color(0.45f, 1f, 2.4f);
        [ColorUsage(false, true)] [SerializeField] private Color _heroHitGlow = new Color(2.2f, 0.25f, 0.2f);

        [Header("Death shards")]
        [Tooltip("Кубиков на одного убитого.")]
        [SerializeField] private int _shardsPerKill = 6;

        [Tooltip("Сколько убийств за кадр получают разлёт; остальные исчезают без него.")]
        [SerializeField] private int _maxKillsShownPerFrame = 120;

        [Tooltip("Сколько секунд живёт кубик.")]
        [SerializeField] private float _shardLife = 0.9f;

        [Tooltip("Ребро кубика, доля габарита врага.")]
        [SerializeField] private float _shardShare = 0.3f;

        [Tooltip("Скорость разлёта вбок и вверх, метров в секунду.")]
        [SerializeField] private float _shardSpeed = 3.5f;

        [Tooltip("Ускорение падения кубиков, метров в секунду за секунду.")]
        [SerializeField] private float _gravity = 18f;

        [Header("Flashes")]
        [Tooltip("Сколько секунд живёт вспышка попадания.")]
        [SerializeField] private float _flashLife = 0.14f;

        [Tooltip("Диаметр вспышки попадания в метрах.")]
        [SerializeField] private float _flashSize = 0.8f;

        [Tooltip("Сколько секунд живёт кольцо взрыва, удара стрелы или каста.")]
        [SerializeField] private float _ringLife = 0.35f;

        [Tooltip("Диаметр круга каста под магом в метрах.")]
        [SerializeField] private float _castCircleSize = 1.8f;

        [Tooltip("Сколько секунд видна волна конуса.")]
        [SerializeField] private float _coneLife = 0.3f;

        [Tooltip("Сколько секунд живёт клочок следа фаербола.")]
        [SerializeField] private float _trailLife = 0.25f;

        [Tooltip("Диаметр клочка следа фаербола в метрах.")]
        [SerializeField] private float _trailSize = 0.24f;

        [Tooltip("Наибольшее число частиц VFX разом.")]
        [SerializeField] private int _maxParticles = 8000;

        [Header("Numbers")]
        [Tooltip("За сколько секунд копится золото в одну цифру.")]
        [SerializeField] private float _numberWindow = 0.25f;

        [Tooltip("Сторона клетки арены, золото которой сливается в одну цифру, в метрах.")]
        [SerializeField] private float _numberCell = 3f;

        [Tooltip("Сколько секунд цифра всплывает и гаснет.")]
        [SerializeField] private float _numberLife = 0.9f;

        [Tooltip("На сколько метров цифра поднимается за жизнь.")]
        [SerializeField] private float _numberRise = 1.2f;

        [Tooltip("Наибольшее число цифр на экране разом.")]
        [SerializeField] private int _maxNumbers = 40;

        [Header("Camera")]
        [Tooltip("На какую долю камера отъезжает за каждый уровень после первого.")]
        [SerializeField] private float _zoomPerLevel = 0.02f;

        [Tooltip("За сколько секунд камера доходит до нового отъезда (постоянная сглаживания).")]
        [SerializeField] private float _zoomSmoothing = 0.6f;

        [Tooltip("Размах тряски от удара по магу, в метрах.")]
        [SerializeField] private float _shakeAmplitude = 0.25f;

        [Tooltip("Сколько секунд гаснет тряска.")]
        [SerializeField] private float _shakeDuration = 0.18f;

        public Material GlowMaterial => _glowMaterial;
        public float FireballHeight => _fireballHeight;
        public float FireballArc => _fireballArc;
        public float SpikeLaunchHeight => _spikeLaunchHeight;
        public float SpikeArcBase => _spikeArcBase;
        public float SpikeArcPerMeter => _spikeArcPerMeter;
        public float ArrowApex => _arrowApex;
        public Vector3 ArrowSize => _arrowSize;
        public Color FireGlow => _fireGlow;
        public Color ArrowGlow => _arrowGlow;
        public Color SpikeMarker => _spikeMarker;
        public Color DodgeGlow => _dodgeGlow;
        public Color HeroHitGlow => _heroHitGlow;
        public int ShardsPerKill => _shardsPerKill;
        public int MaxKillsShownPerFrame => _maxKillsShownPerFrame;
        public float ShardLife => _shardLife;
        public float ShardShare => _shardShare;
        public float ShardSpeed => _shardSpeed;
        public float Gravity => _gravity;
        public float FlashLife => _flashLife;
        public float FlashSize => _flashSize;
        public float RingLife => _ringLife;
        public float CastCircleSize => _castCircleSize;
        public float ConeLife => _coneLife;
        public float TrailLife => _trailLife;
        public float TrailSize => _trailSize;
        public int MaxParticles => _maxParticles;
        public float NumberWindow => _numberWindow;
        public float NumberCell => _numberCell;
        public float NumberLife => _numberLife;
        public float NumberRise => _numberRise;
        public int MaxNumbers => _maxNumbers;
        public float ZoomPerLevel => _zoomPerLevel;
        public float ZoomSmoothing => _zoomSmoothing;
        public float ShakeAmplitude => _shakeAmplitude;
        public float ShakeDuration => _shakeDuration;

        /// <summary>Бросает, если конфиг собран неверно: пустой материал или числа, из которых не собирается вид.</summary>
        public void Validate()
        {
            if (_glowMaterial == null) throw new InvalidOperationException($"{name}: glow material is not assigned.");
            if (_shardsPerKill < 0 || _maxKillsShownPerFrame < 0) throw new InvalidOperationException($"{name}: shard counts must be non-negative.");
            if (_maxParticles <= 0 || _maxNumbers <= 0) throw new InvalidOperationException($"{name}: particle and number caps must be positive.");
            if (!(_shardLife > 0f && _flashLife > 0f && _ringLife > 0f && _coneLife > 0f && _trailLife > 0f && _numberLife > 0f && _numberWindow > 0f))
                throw new InvalidOperationException($"{name}: every lifetime must be positive.");
            if (!(_numberCell > 0f && _zoomSmoothing > 0f && _shakeDuration > 0f)) throw new InvalidOperationException($"{name}: cell, smoothing and shake must be positive.");
        }
    }
}
