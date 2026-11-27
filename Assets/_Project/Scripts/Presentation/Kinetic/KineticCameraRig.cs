using System;
using ShapesBattler.Content;
using Unity.Cinemachine;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Сцена боя кинетика: камера, её якорь и пол — то, что показу нужно из мира.</summary>
    public readonly struct KineticScene
    {
        public KineticScene(Camera camera, CinemachineFollow follow, Transform anchor, Renderer floor)
        {
            Camera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            Follow = follow != null ? follow : throw new ArgumentNullException(nameof(follow));
            Anchor = anchor != null ? anchor : throw new ArgumentNullException(nameof(anchor));
            Floor = floor != null ? floor : throw new ArgumentNullException(nameof(floor));
        }

        public Camera Camera { get; }
        public CinemachineFollow Follow { get; }
        public Transform Anchor { get; }
        public Renderer Floor { get; }
    }

    /// <summary>
    /// Камера боя кинетика (ГД-решения 2026-11-23/14, 2026-11-24/2, 2026-11-25/4): смотрит почти сверху; WASD сдвигает
    /// её по земле относительно её же поворота, СКМ с протяжкой крутит вокруг точки кадра и меняет наклон, колесо — зум.
    /// ПКМ не трогает: им игрок водит героя. До боя держит в кадре героя и армию. Общая у стенда и игры.
    /// Тряска веса ударов (ГД-решение 2026-11-27/1) сдвигает якорь поверх всего этого, а постобработка боя — Bloom,
    /// вспышка краёв и выцветание — живёт здесь же, рядом с прочим видом мира.
    /// </summary>
    public sealed class KineticCameraRig : IDisposable
    {
        /// <summary>Градусов поворота на пиксель протяжки СКМ.</summary>
        private const float OrbitDegreesPerPixel = 0.25f;

        /// <summary>Скорость перемещения камеры на WASD в долях дистанции камеры в секунду.</summary>
        private const float PanShare = 0.6f;

        /// <summary>Цвет вспышки краёв экрана при ранении героя.</summary>
        private static readonly Color HurtEdge = new Color(0.55f, 0.06f, 0.05f);

        private const float MinPitch = 25f;
        private const float MaxPitch = 88f;

        private readonly KineticStandConfig _feel;
        private readonly KineticScene _scene;
        private readonly KineticJuice _juice;
        private KineticPost _post;
        private CinemachineCamera _virtualCamera;
        private float _yaw;
        private float _pitch;
        private float2 _pan;
        private float _zoom = 1f;

        public KineticCameraRig(KineticStandConfig feel, KineticScene scene, KineticJuice juice)
        {
            _feel = feel;
            _scene = scene;
            _juice = juice ?? throw new ArgumentNullException(nameof(juice));
        }

        /// <summary>Камера сцены: в неё смотрит курсор прицела.</summary>
        public Camera Camera => _scene.Camera;

        /// <summary>
        /// Ставит вид мира по теме: объектив как в рефе — почти сверху и узкий, фон, свет и пол арены радиуса
        /// <paramref name="arenaRadius"/>.
        /// </summary>
        public void ApplyWorld(float arenaRadius)
        {
            _virtualCamera = _scene.Follow.GetComponent<CinemachineCamera>();
            if (_virtualCamera == null) throw new InvalidOperationException("The battle camera has no CinemachineCamera next to its Follow.");
            _virtualCamera.transform.rotation = Quaternion.LookRotation(-_feel.CameraOffset, Vector3.up);
            LensSettings lens = _virtualCamera.Lens;
            lens.FieldOfView = _feel.CameraFov;
            lens.FarClipPlane = 2000f;
            _virtualCamera.Lens = lens;

            // Без затухания (ГД-решение 2026-11-24/3): камера кинетика — инструмент игрока, а не оператор; любая
            // плавность читается как задержка ввода.
            Unity.Cinemachine.TargetTracking.TrackerSettings tracker = _scene.Follow.TrackerSettings;
            tracker.PositionDamping = Vector3.zero;
            tracker.RotationDamping = Vector3.zero;
            tracker.QuaternionDamping = 0f;
            _scene.Follow.TrackerSettings = tracker;
            ResetView();

            KineticTheme theme = _feel.Theme;
            _scene.Camera.clearFlags = CameraClearFlags.SolidColor;
            _scene.Camera.backgroundColor = theme.Background;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = theme.Ambient;

            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", theme.Ground);
            block.SetColor("_ShadowTint", theme.ShadowTint);
            _scene.Floor.SetPropertyBlock(block);

            // Пол — плоскость Unity 10×10 м: масштаб в десятых долях диаметра арены.
            float scale = arenaRadius * 2.4f / 10f;
            _scene.Floor.transform.localScale = new Vector3(scale, 1f, scale);

            _post?.Dispose();
            _post = new KineticPost(_scene.Camera, _feel.Juice, HurtEdge);
        }

        public void Dispose() => _post?.Dispose();

        /// <summary>Возвращает камере исходный поворот и снимает сдвиг WASD.</summary>
        public void ResetView()
        {
            _yaw = 0f;
            _pitch = _feel.CameraPitch;
            _pan = float2.zero;
        }

        /// <summary>
        /// Кадрирует «один против армии»: в кадр целиком входят армия шириной <paramref name="width"/> и путь от
        /// героя до её тыла длиной <paramref name="depth"/>, с запасом по краям. <paramref name="panelShare"/> — доля
        /// ширины экрана, закрытая панелью справа.
        /// </summary>
        public void Frame(float width, float depth, float panelShare)
        {
            float halfFov = math.radians(_feel.CameraFov) * 0.5f;
            float aspect = math.max(1f, _scene.Camera.aspect);
            float pitch = math.asin(math.saturate(_feel.CameraOffset.y / _feel.CameraOffset.magnitude));
            float free = 1f - panelShare;
            float distanceForWidth = width * 1.2f / (2f * math.tan(halfFov) * aspect * math.max(0.4f, free));
            float distanceForDepth = depth * 1.25f * math.sin(pitch) / (2f * math.tan(halfFov));
            float zoom = math.max(distanceForWidth, distanceForDepth) / _feel.CameraOffset.magnitude;
            _zoom = math.clamp(zoom, _feel.ZoomRange.x, _feel.ZoomRange.y);
            ResetView();
        }

        /// <summary>
        /// Ведёт камеру к <paramref name="target"/> на земле. <paramref name="readMouse"/> ложно, когда мышь занята
        /// экраном поверх боя. <paramref name="panelShare"/> — кадр центрируется по свободной от панели части экрана.
        /// </summary>
        public void Tick(float realDt, float2 target, bool readMouse, float panelShare)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && readMouse)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (math.abs(scroll) > 0.01f) _zoom *= math.pow(0.9f, math.sign(scroll));

                Vector2 drag = mouse.delta.ReadValue();
                if (mouse.middleButton.isPressed)
                {
                    _yaw += drag.x * OrbitDegreesPerPixel;
                    _pitch = math.clamp(_pitch - drag.y * OrbitDegreesPerPixel, MinPitch, MaxPitch);
                }

                _zoom = math.clamp(_zoom, _feel.ZoomRange.x, _feel.ZoomRange.y);
            }

            Vector3 offset = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back * (_feel.CameraDistance * _zoom);
            float yaw = math.radians(_yaw);
            var forward = new float2(math.sin(yaw), math.cos(yaw));
            var right = new float2(forward.y, -forward.x);

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && readMouse)
            {
                float2 move = new float2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                if (math.lengthsq(move) > 0f)
                    _pan += (right * move.x + forward * move.y) * (PanShare * offset.magnitude * realDt / math.length(move));
            }

            target += _pan;
            Vector2 shake = _juice.ShakeOffset(offset.magnitude);
            target += right * shake.x + forward * shake.y;
            float visibleWidth = 2f * offset.magnitude * math.tan(math.radians(_feel.CameraFov) * 0.5f) * math.max(1f, _scene.Camera.aspect);
            target -= right * (visibleWidth * panelShare * 0.5f);

            _scene.Anchor.position = new Vector3(target.x, 0f, target.y);
            _scene.Follow.FollowOffset = offset;
            _virtualCamera.transform.rotation = Quaternion.LookRotation(-offset, Vector3.up);
            _post?.Show(_juice.Edge, _juice.Fade);
        }
    }
}
