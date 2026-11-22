using System;
using MessagePipe;
using ShapesBattler.Sim.Battle;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// Камера боя: отъезжает с ростом уровня и вздрагивает от удара по магу.
    /// </summary>
    /// <remarks>
    /// Карточка <c>gdd/70-gamefeel-art/style.md</c>: «камера на Cinemachine, отъезжает с ростом уровня». Виртуальная
    /// камера сцены смотрит в центр арены без слежения, поэтому отъезд — это растяжение её позиции от центра: точка
    /// взгляда не уходит. Тряска гаснет по времени боя: на паузе камера стоит.
    /// </remarks>
    public sealed class BattleCameraRig : IDisposable
    {
        private readonly VfxConfig _config;

        private readonly Transform _camera;
        private readonly Vector3 _basePosition;
        private float _zoom = 1f;
        private float _targetZoom = 1f;
        private float _shake;
        private Unity.Mathematics.Random _random = new Unity.Mathematics.Random(0xCA3u);

        private readonly IDisposable _subscription;

        /// <param name="camera">Виртуальная камера сцены: её позицию риг растягивает от центра арены.</param>
        public BattleCameraRig(VfxConfig config, ISubscriber<BattleEventsBatch> events, Transform camera)
        {
            _config = config;
            _camera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            _basePosition = camera.position;
            _subscription = events.Subscribe(batch => OnEvents(batch.Events));
        }

        public void Dispose() => _subscription.Dispose();

        /// <summary>Отъезд под уровень попытки.</summary>
        public void ShowLevel(int levelNumber)
        {
            _targetZoom = 1f + _config.ZoomPerLevel * math.max(0, levelNumber - 1);
            _shake = 0f;
        }

        /// <summary>Удар по магу трясёт камеру.</summary>
        private void OnEvents(NativeArray<BattleEvent> events)
        {
            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].Kind == BattleEventKind.HeroHit) _shake = 1f;
            }
        }

        /// <summary>Сглаживает отъезд по реальному времени и гасит тряску по времени боя.</summary>
        public void Tick(float realDt, float battleDt)
        {
            _zoom = math.lerp(_zoom, _targetZoom, 1f - math.exp(-realDt / _config.ZoomSmoothing));
            _shake = math.max(0f, _shake - battleDt / _config.ShakeDuration);

            Vector3 offset = Vector3.zero;
            if (_shake > 0f)
            {
                float2 jitter = _random.NextFloat2Direction() * (_config.ShakeAmplitude * _shake * _shake);
                offset = new Vector3(jitter.x, 0f, jitter.y);
            }

            _camera.position = _basePosition * _zoom + offset;
        }
    }
}
