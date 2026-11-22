using System;
using MessagePipe;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Sim.Battle;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>Пачка событий боя за кадр: всё, что случилось за тики одного шага сима.</summary>
    /// <remarks>
    /// Действительна только на время рассылки: массив принадлежит симу и очищается следующим шагом. Подписчик,
    /// которому нужно больше, копирует нужное к себе.
    /// </remarks>
    public readonly struct BattleEventsBatch
    {
        public BattleEventsBatch(NativeArray<BattleEvent> events, float coneAngle)
        {
            Events = events;
            ConeAngle = coneAngle;
        }

        public NativeArray<BattleEvent> Events { get; }

        /// <summary>Угол конуса попытки в градусах — для волны конуса.</summary>
        public float ConeAngle { get; }
    }

    /// <summary>
    /// VFX боя: разлёт убитых на кубики, вспышки попаданий, кольца взрывов и ударов стрел, круги каста, волна конуса,
    /// след фаербола и метки падения шипов.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/70-gamefeel-art/style.md</c> («простой, но красивый, в языке фигур»; «разлёт на
    /// кубики»; «тени снарядов читают точку падения»). Кор «толпа — данные»: частицы — массив структур и
    /// инстансинг, ни одного GameObject. События приходят пачкой за кадр (<see cref="BattleEventsBatch"/>), а след и
    /// метки читаются из состояния сима каждый кадр. Время VFX — время боя: на паузе частицы замирают, на ×3 бегут
    /// втрое быстрее. Потолки из <see cref="VfxConfig"/> срезают лишнее, а не роняют кадр.
    ///
    /// Свечение непрозрачное и гаснет сжатием (шейдер <c>ShapesBattler/Glow</c>): сложение на светлой площадке
    /// выгорало в белые пятна.
    /// </remarks>
    public sealed class BattleVfx : IDisposable
    {
        private const float GroundLift = 0.03f;

        private readonly VfxConfig _config;
        private Particle[] _particles;
        private int _count;
        private Random _random = new Random(0x5EEDu);
        private InstanceBatch _shards;
        private InstanceBatch _glowBalls;
        private InstanceBatch _glowRings;
        private InstanceBatch _glowFans;
        private float[] _enemySizes;
        private Color[] _enemyColors;
        private float _fanAngle;
        private float _spikeDiameter;

        private readonly IDisposable _subscription;

        public BattleVfx(VfxConfig config, ISubscriber<BattleEventsBatch> events)
        {
            _config = config;
            _subscription = events.Subscribe(OnEvents);
        }

        public void Dispose() => _subscription.Dispose();

        private enum Look : byte
        {
            Shard,
            Ball,
            Ring,
            Fan,
        }

        /// <summary>
        /// Готовит пачки отрисовки. <paramref name="kindSizes"/> и <paramref name="kindColors"/> — габарит и цвет каждого
        /// вида толпы: кубики убитого летят цветом его ступени, поэтому <paramref name="shardMaterial"/> белый.
        /// </summary>
        public void Initialize(Material shardMaterial, float[] kindSizes, Color[] kindColors, float spikeRadius, Bounds bounds)
        {
            _config.Validate();
            _enemySizes = kindSizes ?? throw new ArgumentNullException(nameof(kindSizes));
            _enemyColors = kindColors ?? throw new ArgumentNullException(nameof(kindColors));
            _spikeDiameter = spikeRadius * 2f;
            _particles = new Particle[_config.MaxParticles];

            Material glow = _config.GlowMaterial;
            _shards = new InstanceBatch(ShapeMeshes.Prism(4, "Shard"), shardMaterial, true, bounds);
            _glowBalls = new InstanceBatch(ShapeMeshes.Icosahedron("GlowBall"), glow, false, bounds);
            _glowRings = new InstanceBatch(ShapeMeshes.FlatRing(40, 0.78f, "GlowRing"), glow, false, bounds);
            _glowFans = new InstanceBatch(ShapeMeshes.FlatFan(60f, 16, "GlowFan"), glow, false, bounds);
            _fanAngle = 60f;
        }

        /// <summary>Гасит всё: новая попытка начинается с чистой арены.</summary>
        public void Clear() => _count = 0;

        /// <summary>Порождает VFX по событиям кадра.</summary>
        private void OnEvents(BattleEventsBatch batch)
        {
            if (_particles == null) return;

            if (!Mathf.Approximately(batch.ConeAngle, _fanAngle) && batch.ConeAngle > 0f)
            {
                _glowFans.Mesh = ShapeMeshes.FlatFan(batch.ConeAngle, 16, "GlowFan");
                _fanAngle = batch.ConeAngle;
            }

            int killsShown = 0;
            NativeArray<BattleEvent> events = batch.Events;
            for (int i = 0; i < events.Length; i++)
            {
                BattleEvent e = events[i];
                switch (e.Kind)
                {
                    case BattleEventKind.Kill:
                        if (killsShown++ < _config.MaxKillsShownPerFrame) Shatter(e.Position, e.EnemyKind);
                        break;
                    case BattleEventKind.FireballHit:
                        Spawn(Look.Ball, Ground(e.Position, _config.FireballHeight), Vector3.zero, Quaternion.identity,
                            Vector3.one * (_config.FlashSize * 0.3f), Vector3.one * _config.FlashSize, _config.FireGlow, _config.FlashLife);
                        break;
                    case BattleEventKind.Explosion:
                        Ring(e.Position, e.Value * 2f, _config.FireGlow, _config.RingLife);
                        Spawn(Look.Ball, Ground(e.Position, _config.FireballHeight), Vector3.zero, Quaternion.identity,
                            Vector3.one * e.Value * 0.5f, Vector3.one * e.Value * 1.4f, _config.FireGlow * 0.6f, _config.FlashLife * 1.5f);
                        break;
                    case BattleEventKind.ArrowImpact:
                        Ring(e.Position, e.Value * 2.4f, _config.ArrowGlow, _config.RingLife * 0.7f);
                        break;
                    case BattleEventKind.Cone:
                        Quaternion facing = Quaternion.LookRotation(new Vector3(e.Direction.x, 0f, e.Direction.y));
                        Spawn(Look.Fan, Ground(e.Position, GroundLift * 2f), Vector3.zero, facing,
                            Vector3.one * (e.Value * 0.35f), Vector3.one * e.Value, _config.FireGlow * 0.8f, _config.ConeLife);
                        break;
                    case BattleEventKind.SpikeImpact:
                        Ring(e.Position, _spikeDiameter * (e.Value > 0f ? 2.2f : 1.4f), _config.SpikeMarker, _config.RingLife * 0.6f);
                        break;
                    case BattleEventKind.Dodge:
                        Ring(e.Position, 1.6f, _config.DodgeGlow, _config.RingLife);
                        break;
                    case BattleEventKind.HeroHit:
                        Spawn(Look.Ball, Ground(e.Position, 0.8f), Vector3.zero, Quaternion.identity,
                            Vector3.one * 0.6f, Vector3.one * 1.4f, _config.HeroHitGlow, _config.FlashLife * 1.5f);
                        break;
                    case BattleEventKind.FireballCast:
                        Spawn(Look.Ring, Ground(e.Position, GroundLift), Vector3.zero, Quaternion.Euler(0f, _random.NextFloat(360f), 0f),
                            Vector3.one * (_config.CastCircleSize * 0.4f), Vector3.one * _config.CastCircleSize, _config.FireGlow * 0.5f, _config.RingLife);
                        break;
                }
            }
        }

        /// <summary>
        /// Двигает частицы на <paramref name="dt"/> секунд боевого времени, добавляет след фаерболов и метки шипов из
        /// состояния сима и отправляет всё на отрисовку.
        /// </summary>
        public void Draw(NativeArray<Projectile> projectiles, ProjectileRenderer arcs, float alpha, float dt)
        {
            if (dt > 0f) Trail(projectiles, arcs, alpha);
            Step(dt);

            for (int i = 0; i < _count; i++)
            {
                ref Particle p = ref _particles[i];
                float t = p.Age / p.Life;
                Vector3 scale;
                Color color = p.Color;
                if (p.Look == Look.Shard)
                {
                    scale = p.StartScale * math.saturate((1f - t) / 0.3f);
                }
                else
                {
                    // Непрозрачная вспышка гаснет сжатием: быстро раскрывается и схлопывается в последней трети жизни.
                    float envelope = math.saturate((1f - t) / 0.35f);
                    scale = Vector3.Lerp(p.StartScale, p.EndScale, 1f - (1f - t) * (1f - t)) * envelope;
                }

                Matrix4x4 matrix = Matrix4x4.TRS(p.Position, p.Rotation, scale);
                Batch(p.Look).Add(matrix, color);
            }

            SpikeMarkers(projectiles, alpha);

            _shards.Draw();
            _glowBalls.Draw();
            _glowRings.Draw();
            _glowFans.Draw();
        }

        private InstanceBatch Batch(Look look)
        {
            switch (look)
            {
                case Look.Shard: return _shards;
                case Look.Ball: return _glowBalls;
                case Look.Ring: return _glowRings;
                default: return _glowFans;
            }
        }

        private void Shatter(float2 position, int enemyKind)
        {
            int kind = math.clamp(enemyKind, 0, _enemySizes.Length - 1);
            float size = _enemySizes[kind];
            Color color = _enemyColors[kind];
            Vector3 edge = Vector3.one * (size * _config.ShardShare);
            Vector3 center = Ground(position, size * 0.5f);
            for (int i = 0; i < _config.ShardsPerKill; i++)
            {
                float2 side = _random.NextFloat2Direction() * _config.ShardSpeed * _random.NextFloat(0.4f, 1f);
                var velocity = new Vector3(side.x, _config.ShardSpeed * _random.NextFloat(0.6f, 1.3f), side.y);
                Vector3 offset = new Vector3(_random.NextFloat(-0.5f, 0.5f), _random.NextFloat(-0.5f, 0.5f), _random.NextFloat(-0.5f, 0.5f)) * (size * 0.6f);
                ref Particle p = ref Spawn(Look.Shard, center + offset, velocity, _random.NextQuaternionRotation(), edge, edge, color,
                    _config.ShardLife * _random.NextFloat(0.8f, 1.2f));
                if (p.Life <= 0f) return;

                p.Gravity = true;
                p.Spin = Quaternion.AngleAxis(_random.NextFloat(180f, 540f), _random.NextFloat3Direction());
            }
        }

        private void Ring(float2 position, float diameter, Color color, float life)
        {
            Spawn(Look.Ring, Ground(position, GroundLift), Vector3.zero, Quaternion.identity,
                Vector3.one * (diameter * 0.2f), Vector3.one * diameter, color, life);
        }

        private void Trail(NativeArray<Projectile> projectiles, ProjectileRenderer arcs, float alpha)
        {
            Vector3 size = Vector3.one * _config.TrailSize;
            for (int i = 0; i < projectiles.Length; i++)
            {
                Projectile projectile = projectiles[i];
                if (projectile.Kind == ProjectileKind.Spike) continue;

                Color color = projectile.Kind == ProjectileKind.Fireball ? _config.FireGlow * 0.5f : _config.ArrowGlow * 0.35f;
                Spawn(Look.Ball, arcs.WorldAt(projectile, math.saturate(alpha)), Vector3.zero, Quaternion.identity, size, Vector3.zero, color, _config.TrailLife);
            }
        }

        /// <summary>Метка падения шипа: кольцо сжимается к точке удара — читается, куда и когда прилетит.</summary>
        private void SpikeMarkers(NativeArray<Projectile> projectiles, float alpha)
        {
            for (int i = 0; i < projectiles.Length; i++)
            {
                Projectile spike = projectiles[i];
                if (spike.Kind != ProjectileKind.Spike) continue;

                float progress = math.saturate(math.lerp(spike.PreviousProgress, spike.Progress, math.saturate(alpha)));
                float diameter = _spikeDiameter * math.lerp(2.4f, 1f, progress);
                Matrix4x4 matrix = Matrix4x4.TRS(Ground(spike.Target, GroundLift), Quaternion.identity, Vector3.one * diameter);
                _glowRings.Add(matrix, _config.SpikeMarker);
            }
        }

        private void Step(float dt)
        {
            if (dt <= 0f) return;

            for (int i = _count - 1; i >= 0; i--)
            {
                ref Particle p = ref _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _particles[i] = _particles[--_count];
                    continue;
                }

                if (!p.Gravity) continue;

                p.Velocity.y -= _config.Gravity * dt;
                p.Position += p.Velocity * dt;
                p.Rotation = Quaternion.SlerpUnclamped(Quaternion.identity, p.Spin, dt) * p.Rotation;
                float floor = p.StartScale.y * 0.5f;
                if (p.Position.y < floor)
                {
                    p.Position.y = floor;
                    p.Velocity = new Vector3(p.Velocity.x * 0.5f, -p.Velocity.y * 0.25f, p.Velocity.z * 0.5f);
                    p.Spin = Quaternion.SlerpUnclamped(Quaternion.identity, p.Spin, 0.5f);
                }
            }
        }

        /// <summary>Новая частица; при полном пуле возвращает пустышку с нулевой жизнью, которая не рисуется.</summary>
        private ref Particle Spawn(Look look, Vector3 position, Vector3 velocity, Quaternion rotation, Vector3 startScale, Vector3 endScale, Color color, float life)
        {
            if (_count == _particles.Length)
            {
                _overflow = default;
                return ref _overflow;
            }

            ref Particle p = ref _particles[_count++];
            p = new Particle
            {
                Look = look,
                Position = position,
                Velocity = velocity,
                Rotation = rotation,
                Spin = Quaternion.identity,
                StartScale = startScale,
                EndScale = endScale,
                Color = color,
                Life = life,
            };
            return ref p;
        }

        private Particle _overflow;

        private static Vector3 Ground(float2 position, float height) => new Vector3(position.x, height, position.y);

        private struct Particle
        {
            public Look Look;
            public Vector3 Position;
            public Vector3 Velocity;
            public Quaternion Rotation;
            public Quaternion Spin;
            public Vector3 StartScale;
            public Vector3 EndScale;
            public Color Color;
            public float Age;
            public float Life;
            public bool Gravity;
        }
    }
}
