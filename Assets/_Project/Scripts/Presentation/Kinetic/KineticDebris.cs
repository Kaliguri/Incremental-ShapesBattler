using System;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Числа разрушения тел: когда труп, когда осколки, сколько живут и сколько их влезает.</summary>
    [Serializable]
    public sealed class KineticDebrisSettings
    {
        [Tooltip("Перебор урона в долях HP, начиная с которого тело разлетается, а не падает трупом.")]
        [SerializeField] private float _shatterOverkill = 0.6f;

        [Tooltip("Скорость удара, м/с, начиная с которой тело разлетается, а не падает трупом.")]
        [SerializeField] private float _shatterSpeed = 8f;

        [Tooltip("Сколько секунд труп лежит целым, прежде чем начать таять.")]
        [SerializeField] private float _corpseLie = 1.2f;

        [Tooltip("За сколько секунд труп тает в землю.")]
        [SerializeField] private float _corpseMelt = 1.5f;

        [Tooltip("Сколько секунд живёт осколок.")]
        [SerializeField] private float _shardLife = 1.6f;

        [Tooltip("Гравитация осколков, м/с².")]
        [SerializeField] private float _gravity = 25f;

        [Tooltip("Потолок трупов на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxCorpses = 800;

        [Tooltip("Потолок осколков на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxShards = 6000;

        public float ShatterOverkill => _shatterOverkill;
        public float ShatterSpeed => _shatterSpeed;
        public float CorpseLie => _corpseLie;
        public float CorpseMelt => _corpseMelt;
        public float ShardLife => _shardLife;
        public float Gravity => _gravity;
        public int MaxCorpses => _maxCorpses;
        public int MaxShards => _maxShards;

        public void Validate()
        {
            if (!(_shatterOverkill >= 0f && _shatterSpeed > 0f)) throw new InvalidOperationException("Debris: broken shatter thresholds.");
            if (!(_corpseLie >= 0f && _corpseMelt > 0f && _shardLife > 0f && _gravity > 0f))
                throw new InvalidOperationException("Debris: broken lifetimes or gravity.");
            if (_maxCorpses <= 0 || _maxShards <= 0) throw new InvalidOperationException("Debris: pool caps must be positive.");
        }
    }

    /// <summary>
    /// Разрушение тел целиком в показе: слабое добивание — труп, который лежит и тает; сильный удар или удар по
    /// трупу — предрезанные осколки по типу удара. Осколки урона не наносят, оба пула с потолком.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-23/5: ветер режет (пластины), вихрь крошит (мелкие кубики), кулак разносит
    /// (крупные куски), разлёт по импульсу. Сим об этом не знает: он отдаёт событие убийства с импульсом, перебором
    /// урона и типом удара, а «удар по трупу» показ ловит сам — по волнам, вихрям и попаданиям снарядов этого кадра.
    /// Осколок — уменьшенная копия той же фигуры: язык фигур сохраняется и без отдельных ассетов раскроя.
    /// </remarks>
    public sealed class KineticDebris
    {
        /// <summary>Какая доля высоты остаётся у трупа: он лежит плоско.</summary>
        private const float CorpseFlat = 0.35f;

        /// <summary>Сколько цвета тела остаётся у трупа; остальное — цвет земли.</summary>
        private const float CorpseKeep = 0.45f;

        private readonly KineticDebrisSettings _settings;
        private readonly KineticStandConfig _config;
        private readonly KineticTheme _theme;
        private readonly InstanceBatch[] _batches;
        private readonly Corpse[] _corpses;
        private readonly Shard[] _shards;
        private int _nextCorpse;
        private int _nextShard;
        private Random _random = new Random(0x5EEDu);

        public KineticDebris(KineticStandConfig config, Mesh[] typeMeshes, Material material, Bounds bounds)
        {
            _config = config;
            _settings = config.Debris;
            _theme = config.Theme;
            _batches = new InstanceBatch[typeMeshes.Length];
            for (int i = 0; i < typeMeshes.Length; i++) _batches[i] = new InstanceBatch(typeMeshes[i], material, true, bounds);
            _corpses = new Corpse[_settings.MaxCorpses];
            _shards = new Shard[_settings.MaxShards];
        }

        /// <summary>Сколько трупов и осколков сейчас на арене.</summary>
        public (int corpses, int shards) Live
        {
            get
            {
                int corpses = 0, shards = 0;
                foreach (Corpse corpse in _corpses) corpses += corpse.Alive ? 1 : 0;
                foreach (Shard shard in _shards) shards += shard.Alive ? 1 : 0;
                return (corpses, shards);
            }
        }

        /// <summary>Убирает всё с арены.</summary>
        public void Clear()
        {
            Array.Clear(_corpses, 0, _corpses.Length);
            Array.Clear(_shards, 0, _shards.Length);
        }

        /// <summary>Разбирает события тика: убитые становятся трупами или осколками, попадания крошат трупы.</summary>
        public void Absorb(NativeArray<KineticEvent> events, NativeArray<WindWave> waves, NativeArray<Vortex> vortices, float vortexRadius)
        {
            foreach (KineticEvent e in events)
            {
                if (e.Kind == KineticEventKind.Kill) Kill(e);
                else if (e.Kind == KineticEventKind.ShotHit) HitCorpses(e.Position, 0.7f, KineticHit.Punch, e.Direction * 6f);
            }

            for (int i = 0; i < waves.Length; i++) HitCorpses(waves[i].Center, waves[i].Radius, KineticHit.WindFist, waves[i].Direction * 9f);
            for (int i = 0; i < vortices.Length; i++) HitCorpses(vortices[i].Center, vortexRadius, KineticHit.Vortex, float2.zero);
        }

        /// <summary>Двигает трупы и осколки на <paramref name="dt"/> игрового времени и кладёт их в пачки.</summary>
        public void Draw(float dt)
        {
            float gravity = _settings.Gravity;
            for (int i = 0; i < _corpses.Length; i++)
            {
                ref Corpse corpse = ref _corpses[i];
                if (!corpse.Alive) continue;

                corpse.Age += dt;
                corpse.Velocity.y -= gravity * dt;
                corpse.Position += corpse.Velocity * dt;
                float rest = corpse.Size.y * CorpseFlat * 0.5f;
                if (corpse.Position.y <= rest)
                {
                    corpse.Position.y = rest;
                    corpse.Velocity = Vector3.Lerp(corpse.Velocity, Vector3.zero, math.saturate(dt * 10f));
                }

                float melt = math.saturate((corpse.Age - _settings.CorpseLie) / _settings.CorpseMelt);
                if (melt >= 1f)
                {
                    corpse.Alive = false;
                    continue;
                }

                // Труп — плоская широкая фигура, как в мокапе: оседает, блёкнет к земле и тает.
                Color color = Color.Lerp(corpse.Color, _theme.Ground, (1f - CorpseKeep) * math.saturate(corpse.Age * 2f));
                var size = new Vector3(corpse.Size.x * 1.15f, corpse.Size.y * CorpseFlat * (1f - melt), corpse.Size.z * 1.15f);
                Vector3 at = corpse.Position;
                at.y = size.y * 0.5f + math.max(0f, corpse.Position.y - rest);
                _batches[corpse.Type].Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, corpse.Yaw, 0f), size), color);
            }

            for (int i = 0; i < _shards.Length; i++)
            {
                ref Shard shard = ref _shards[i];
                if (!shard.Alive) continue;

                shard.Age += dt;
                if (shard.Age >= _settings.ShardLife)
                {
                    shard.Alive = false;
                    continue;
                }

                shard.Velocity.y -= gravity * dt;
                shard.Position += shard.Velocity * dt;
                float floor = shard.Scale.y * 0.5f;
                if (shard.Position.y < floor)
                {
                    shard.Position.y = floor;
                    shard.Velocity = new Vector3(shard.Velocity.x * 0.6f, -shard.Velocity.y * 0.25f, shard.Velocity.z * 0.6f);
                    shard.Spin *= 0.6f;
                }

                shard.Rotation = Quaternion.Euler(shard.Spin * dt) * shard.Rotation;
                // Осколок вылетает белым и остывает в цвет тела, как в мокапе.
                float fade = 1f - math.saturate((shard.Age - _settings.ShardLife * 0.6f) / (_settings.ShardLife * 0.4f));
                Color hot = Color.Lerp(_theme.HeroAccent, shard.Color, math.saturate(shard.Age * 1.6f));
                _batches[shard.Type].Add(Matrix4x4.TRS(shard.Position, shard.Rotation, shard.Scale * fade), hot);
            }

            foreach (InstanceBatch batch in _batches) batch.Draw();
        }

        private void Kill(KineticEvent e)
        {
            int type = e.EnemyKind / _config.TierCount;
            KineticEnemyType enemy = _config.TypeOf(e.EnemyKind);
            Color color = _theme.Tier(_config.TierOf(e.EnemyKind));
            var size = new Vector3(enemy.Size.x, enemy.Size.y, enemy.Size.x);
            var center = new Vector3(e.Position.x, e.Height + size.y * 0.5f, e.Position.y);
            float speed = math.length(e.Direction);

            if (e.Value < _settings.ShatterOverkill && speed < _settings.ShatterSpeed)
            {
                ref Corpse corpse = ref _corpses[_nextCorpse];
                _nextCorpse = (_nextCorpse + 1) % _corpses.Length;
                corpse = new Corpse
                {
                    Alive = true,
                    Type = type,
                    Color = color,
                    Position = center,
                    Velocity = new Vector3(e.Direction.x, 0f, e.Direction.y) * 0.5f,
                    Yaw = math.degrees(math.atan2(e.Direction.x, e.Direction.y)),
                    Size = size,
                };
                return;
            }

            Shatter(type, color, center, size, e.Direction, e.Hit);
        }

        /// <summary>Трупы, которых накрыл удар, разлетаются осколками по его типу.</summary>
        private void HitCorpses(float2 point, float radius, KineticHit hit, float2 push)
        {
            float reach = radius * radius;
            for (int i = 0; i < _corpses.Length; i++)
            {
                ref Corpse corpse = ref _corpses[i];
                if (!corpse.Alive) continue;

                var ground = new float2(corpse.Position.x, corpse.Position.z);
                if (math.distancesq(ground, point) > reach) continue;

                corpse.Alive = false;
                float2 away = math.normalizesafe(ground - point) * 4f + push;
                Shatter(corpse.Type, Color.Lerp(corpse.Color, _theme.Corpse, 0.5f), corpse.Position, corpse.Size, away, hit);
            }
        }

        /// <summary>
        /// Предрезанный раскрой по типу удара: ветер — три пластины, вихрь — россыпь мелких кубиков, кулак и всё
        /// остальное — восемь крупных кусков. Разлёт — по импульсу удара плюс разброс от центра.
        /// </summary>
        private void Shatter(int type, Color color, Vector3 center, Vector3 size, float2 impulse, KineticHit hit)
        {
            var push = new Vector3(impulse.x, 0f, impulse.y);
            switch (hit)
            {
                case KineticHit.WindFist:
                    for (int i = 0; i < 3; i++)
                    {
                        var offset = new Vector3(0f, (i - 1) * size.y / 3f, 0f);
                        Spawn(type, color, center + offset, new Vector3(size.x, size.y / 3.2f, size.z), push * (1f + 0.2f * i), 3f);
                    }

                    break;

                case KineticHit.Vortex:
                    for (int i = 0; i < 16; i++)
                    {
                        Vector3 offset = Vector3.Scale(RandomInBox(), size) * 0.5f;
                        Vector3 swirl = new Vector3(-offset.z, 0f, offset.x).normalized * 6f + Vector3.up * 5f;
                        Spawn(type, color, center + offset, size * 0.28f, push + swirl, 7f);
                    }

                    break;

                default:
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f);
                        Vector3 offset = Vector3.Scale(corner, size) * 0.5f;
                        Spawn(type, color, center + offset, size * 0.48f, push + offset.normalized * 4f + Vector3.up * 3f, 5f);
                    }

                    break;
            }
        }

        private void Spawn(int type, Color color, Vector3 position, Vector3 scale, Vector3 velocity, float spread)
        {
            ref Shard shard = ref _shards[_nextShard];
            _nextShard = (_nextShard + 1) % _shards.Length;
            Vector3 jitter = RandomInBox() * spread;
            shard = new Shard
            {
                Alive = true,
                Type = type,
                Color = color,
                Position = position,
                Velocity = velocity + new Vector3(jitter.x, math.abs(jitter.y), jitter.z),
                Rotation = Quaternion.Euler(RandomInBox() * 180f),
                Spin = RandomInBox() * 720f,
                Scale = scale,
            };
        }

        private Vector3 RandomInBox() => _random.NextFloat3(-1f, 1f);

        private struct Corpse
        {
            public bool Alive;
            public int Type;
            public Color Color;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Yaw;
            public float Age;

            /// <summary>Габарит фигуры стоя; труп рисуется из него плоским.</summary>
            public Vector3 Size;
        }

        private struct Shard
        {
            public bool Alive;
            public int Type;
            public Color Color;
            public Vector3 Position;
            public Vector3 Velocity;
            public Quaternion Rotation;
            public Vector3 Spin;
            public Vector3 Scale;
            public float Age;
        }
    }
}
