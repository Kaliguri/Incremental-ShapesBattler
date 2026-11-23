using System;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Числа разрушения тел: когда тело распадается, когда откалывается, сколько всё живёт и сколько влезает.</summary>
    [Serializable]
    public sealed class KineticDebrisSettings
    {
        [Tooltip("Перебор урона в долях HP, начиная с которого тело распадается на куски, а не отлетает трупом.")]
        [SerializeField] private float _shatterOverkill = 2f;

        [Tooltip("Скорость удара, м/с, начиная с которой тело распадается на куски, а не отлетает трупом.")]
        [SerializeField] private float _shatterSpeed = 20f;

        [Tooltip("Скорость удара, м/с, начиная с которой от отлетающего трупа откалываются небольшие куски.")]
        [SerializeField] private float _chipSpeed = 4f;

        [Tooltip("Сколько секунд труп лежит целым, прежде чем начать таять.")]
        [SerializeField] private float _corpseLie = 6f;

        [Tooltip("За сколько секунд труп тает в землю.")]
        [SerializeField] private float _corpseMelt = 3f;

        [Tooltip("Сколько секунд живёт осколок.")]
        [SerializeField] private float _shardLife = 3f;

        [Tooltip("Гравитация трупов и осколков, м/с².")]
        [SerializeField] private float _gravity = 25f;

        [Tooltip("Потолок трупов на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxCorpses = 1500;

        [Tooltip("Потолок осколков на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxShards = 4000;

        public float ShatterOverkill => _shatterOverkill;
        public float ShatterSpeed => _shatterSpeed;
        public float ChipSpeed => _chipSpeed;
        public float CorpseLie => _corpseLie;
        public float CorpseMelt => _corpseMelt;
        public float ShardLife => _shardLife;
        public float Gravity => _gravity;
        public int MaxCorpses => _maxCorpses;
        public int MaxShards => _maxShards;

        public void Validate()
        {
            if (!(_shatterOverkill >= 0f && _shatterSpeed > 0f && _chipSpeed >= 0f))
                throw new InvalidOperationException("Debris: broken shatter or chip thresholds.");
            if (!(_corpseLie >= 0f && _corpseMelt > 0f && _shardLife > 0f && _gravity > 0f))
                throw new InvalidOperationException("Debris: broken lifetimes or gravity.");
            if (_maxCorpses <= 0 || _maxShards <= 0) throw new InvalidOperationException("Debris: pool caps must be positive.");
        }
    }

    /// <summary>
    /// Разрушение тел целиком в показе. Обычно убитое тело отлетает по импульсу удара целым трупом, кувыркается, а
    /// от сильного удара от него откалываются небольшие куски; ложится тёмным плоским трупом и долго лежит. Только
    /// очень сильный удар или большой перебор урона разносит тело на несколько крупных кусков по типу удара.
    /// Осколки урона не наносят, оба пула с потолком.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-23/5 и /16: распад не всегда и не в крошку — «иногда просто отлетать,
    /// откалываться небольшие куски»; трупы темнее живых и лежат дольше. Сим об этом не знает: он отдаёт убийство с
    /// импульсом, перебором урона и типом удара, а «удар по трупу» показ ловит сам — по волнам, вихрям и попаданиям
    /// кадра. Кусок — уменьшенная копия той же фигуры: язык фигур сохраняется без отдельных ассетов раскроя.
    /// </remarks>
    public sealed class KineticDebris
    {
        /// <summary>Какая доля высоты остаётся у лежащего трупа.</summary>
        private const float CorpseFlat = 0.35f;

        /// <summary>Какая доля цвета тела остаётся у трупа; остальное — цвет земли. Труп заметно темнее живых.</summary>
        private const float CorpseKeep = 0.4f;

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

        /// <summary>Разбирает события тика: убитые становятся трупами или кусками, удары по трупам их колют и разносят.</summary>
        public void Absorb(NativeArray<KineticEvent> events, NativeArray<WindWave> waves, NativeArray<Vortex> vortices, float vortexRadius)
        {
            foreach (KineticEvent e in events)
            {
                if (e.Kind == KineticEventKind.Kill) Kill(e);
                else if (e.Kind == KineticEventKind.ShotHit) HitCorpses(e.Position, 0.7f, false, e.Direction * 4f);
            }

            for (int i = 0; i < waves.Length; i++) HitCorpses(waves[i].Center, waves[i].HalfWidth, true, waves[i].Direction * 10f);
            for (int i = 0; i < vortices.Length; i++) HitCorpses(vortices[i].Center, vortexRadius, true, float2.zero);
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
                float melt = math.saturate((corpse.Age - _settings.CorpseLie) / _settings.CorpseMelt);
                if (melt >= 1f)
                {
                    corpse.Alive = false;
                    continue;
                }

                Color dark = Color.Lerp(corpse.Color, _theme.Ground, 1f - CorpseKeep);
                if (!corpse.Landed)
                {
                    // Отлетает целым телом и кувыркается, пока не упадёт.
                    corpse.Velocity.y -= gravity * dt;
                    corpse.Position += corpse.Velocity * dt;
                    corpse.Rotation = Normalized(Quaternion.Euler(corpse.Spin * dt) * corpse.Rotation);
                    if (corpse.Position.y <= corpse.Size.y * 0.5f)
                    {
                        corpse.Landed = true;
                        corpse.Position.y = 0f;
                    }

                    _batches[corpse.Type].Add(Matrix4x4.TRS(corpse.Position, corpse.Rotation, corpse.Size),
                        Color.Lerp(corpse.Color, dark, math.saturate(corpse.Age * 3f)));
                    continue;
                }

                // Лежит тёмным плоским трупом, как в мокапе, и в конце тает в землю.
                var size = new Vector3(corpse.Size.x * 1.15f, corpse.Size.y * CorpseFlat * (1f - melt), corpse.Size.z * 1.15f);
                var at = new Vector3(corpse.Position.x, size.y * 0.5f, corpse.Position.z);
                _batches[corpse.Type].Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, corpse.Yaw, 0f), size), dark);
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
                    shard.Velocity = new Vector3(shard.Velocity.x * 0.5f, -shard.Velocity.y * 0.2f, shard.Velocity.z * 0.5f);
                    shard.Spin *= 0.5f;
                }

                // Поворот копится умножением и без нормализации разъезжается: Unity отказывается строить из него матрицу.
                shard.Rotation = Normalized(Quaternion.Euler(shard.Spin * dt) * shard.Rotation);
                float fade = 1f - math.saturate((shard.Age - _settings.ShardLife * 0.75f) / (_settings.ShardLife * 0.25f));
                Color color = Color.Lerp(shard.Color, Color.Lerp(shard.Color, _theme.Ground, 1f - CorpseKeep), math.saturate(shard.Age));
                _batches[shard.Type].Add(Matrix4x4.TRS(shard.Position, shard.Rotation, shard.Scale * fade), color);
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
            var push = new Vector3(e.Direction.x, 0f, e.Direction.y);

            if (e.Value >= _settings.ShatterOverkill || speed >= _settings.ShatterSpeed)
            {
                Shatter(type, color, center, size, push, e.Hit);
                return;
            }

            ref Corpse corpse = ref _corpses[_nextCorpse];
            _nextCorpse = (_nextCorpse + 1) % _corpses.Length;
            corpse = new Corpse
            {
                Alive = true,
                Type = type,
                Color = color,
                Position = center,
                Velocity = push + Vector3.up * (speed * 0.35f + (e.Height > 0.1f ? 0f : 1.5f)),
                Rotation = Quaternion.Euler(0f, math.degrees(math.atan2(e.Direction.x, e.Direction.y)), 0f),
                Spin = RandomInBox() * (90f + speed * 40f),
                Yaw = _random.NextFloat(0f, 360f),
                Size = size,
            };

            if (speed >= _settings.ChipSpeed) Chip(type, color, center, size, push, speed >= _settings.ChipSpeed * 2.5f ? 3 : 1);
        }

        /// <summary>
        /// Трупы, которых накрыл удар: снаряд откалывает кусок, навык разносит на крупные куски (ГД-решение
        /// 2026-11-23/5: удар по трупу — осколки).
        /// </summary>
        private void HitCorpses(float2 point, float radius, bool skill, float2 push)
        {
            float reach = radius * radius;
            for (int i = 0; i < _corpses.Length; i++)
            {
                ref Corpse corpse = ref _corpses[i];
                if (!corpse.Alive || !corpse.Landed) continue;

                var ground = new float2(corpse.Position.x, corpse.Position.z);
                if (math.distancesq(ground, point) > reach) continue;

                float2 away = math.normalizesafe(ground - point) * 3f + push;
                var velocity = new Vector3(away.x, 0f, away.y);
                Vector3 center = corpse.Position + Vector3.up * (corpse.Size.y * 0.5f);
                Color color = Color.Lerp(corpse.Color, _theme.Ground, 1f - CorpseKeep);
                if (skill)
                {
                    corpse.Alive = false;
                    Shatter(corpse.Type, color, center, corpse.Size, velocity, KineticHit.WindFist);
                }
                else
                {
                    Chip(corpse.Type, color, center, corpse.Size, velocity, 1);
                }
            }
        }

        /// <summary>
        /// Крупный раскрой по типу удара: ветер режет пополам, остальное — на четыре крупных куска. Разлёт — по импульсу
        /// удара плюс разброс от центра.
        /// </summary>
        private void Shatter(int type, Color color, Vector3 center, Vector3 size, Vector3 push, KineticHit hit)
        {
            if (hit == KineticHit.WindFist)
            {
                for (int i = 0; i < 2; i++)
                {
                    var offset = new Vector3(0f, (i - 0.5f) * size.y * 0.5f, 0f);
                    Spawn(type, color, center + offset, new Vector3(size.x, size.y * 0.48f, size.z), push * (1f + 0.25f * i) + Vector3.up * 3f, 2f);
                }

                return;
            }

            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3((i & 1) - 0.5f, 0f, ((i >> 1) & 1) - 0.5f);
                Vector3 offset = Vector3.Scale(corner, size) * 0.5f;
                Spawn(type, color, center + offset, size * 0.55f, push + offset.normalized * 3f + Vector3.up * 3.5f, 2.5f);
            }
        }

        /// <summary>Откалывает от тела <paramref name="count"/> небольших кусков; само тело остаётся целым.</summary>
        private void Chip(int type, Color color, Vector3 center, Vector3 size, Vector3 push, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = Vector3.Scale(RandomInBox(), size) * 0.5f;
                Spawn(type, color, center + offset, size * 0.25f, push * 0.6f + offset.normalized * 2f + Vector3.up * 3f, 2f);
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
                Spin = RandomInBox() * 360f,
                Scale = scale,
            };
        }

        private Vector3 RandomInBox() => _random.NextFloat3(-1f, 1f);

        private static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return length > 1e-6f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }

        private struct Corpse
        {
            public bool Alive;
            public bool Landed;
            public int Type;
            public Color Color;
            public Vector3 Position;
            public Vector3 Velocity;
            public Quaternion Rotation;
            public Vector3 Spin;
            public float Yaw;
            public float Age;

            /// <summary>Габарит фигуры стоя; лежащий труп рисуется из него плоским.</summary>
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
