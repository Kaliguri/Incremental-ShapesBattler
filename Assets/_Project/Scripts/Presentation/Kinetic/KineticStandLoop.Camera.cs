using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShapesBattler.Presentation.Kinetic
{
    public sealed partial class KineticStandLoop
    {
        /// <summary>Градусов поворота на пиксель протяжки ПКМ.</summary>
        private const float OrbitDegreesPerPixel = 0.25f;

        /// <summary>Во сколько раз меняется зум на пиксель протяжки СКМ.</summary>
        private const float ZoomPerPixel = 1.006f;

        /// <summary>Скорость перемещения камеры на WASD в долях дистанции камеры в секунду.</summary>
        private const float PanShare = 0.6f;

        private const float MinPitch = 25f;
        private const float MaxPitch = 88f;

        private float _yaw;
        private float _pitch;
        private float2 _pan;

        /// <summary>
        /// Камера стенда (ГД-решения 2026-11-23/14, /19): идёт за героем почти сверху; WASD сдвигает её по земле
        /// относительно её же поворота, ПКМ с протяжкой крутит вокруг героя и меняет наклон, колесо и СКМ с
        /// протяжкой — зум. До боя держит в кадре героя и армию.
        /// </summary>
        private void MoveCamera(float realDt, float alpha)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (math.abs(scroll) > 0.01f) _zoom *= math.pow(0.9f, math.sign(scroll));

                Vector2 drag = mouse.delta.ReadValue();
                if (mouse.rightButton.isPressed)
                {
                    _yaw += drag.x * OrbitDegreesPerPixel;
                    _pitch = math.clamp(_pitch - drag.y * OrbitDegreesPerPixel, MinPitch, MaxPitch);
                }

                if (mouse.middleButton.isPressed) _zoom *= math.pow(ZoomPerPixel, -drag.y);
                _zoom = math.clamp(_zoom, _config.ZoomRange.x, _config.ZoomRange.y);
            }

            Vector3 offset = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back * (_config.CameraDistance * _zoom);
            float yaw = math.radians(_yaw);
            var forward = new float2(math.sin(yaw), math.cos(yaw));
            var right = new float2(forward.y, -forward.x);

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                float2 move = new float2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                if (math.lengthsq(move) > 0f)
                    _pan += (right * move.x + forward * move.y) * (PanShare * offset.magnitude * realDt / math.length(move));
            }

            KineticHero hero = _sim.Hero;
            float2 heroAt = math.lerp(hero.PreviousPosition, hero.Position, alpha);
            float2 target = (_fightStarted ? heroAt : math.lerp(heroAt, _armyCenter, 0.5f)) + _pan;

            // Кадр центрируется по свободной от панели части экрана: якорь уходит влево на половину закрытой полосы.
            float visibleWidth = 2f * offset.magnitude * math.tan(math.radians(_config.CameraFov) * 0.5f) * math.max(1f, _scene.Camera.aspect);
            target -= right * (visibleWidth * _hud.PanelShare * 0.5f);

            Vector3 current = _snapCamera ? new Vector3(target.x, 0f, target.y) : _scene.Anchor.position;
            _snapCamera = false;
            _scene.Anchor.position = Vector3.Lerp(current, new Vector3(target.x, 0f, target.y), 1f - math.exp(-CameraFollowRate * realDt));
            _scene.Follow.FollowOffset = offset;
            _virtualCamera.transform.rotation = Quaternion.LookRotation(-offset, Vector3.up);
        }

        /// <summary>Возвращает камере исходный поворот и снимает сдвиг WASD.</summary>
        private void ResetCamera()
        {
            _yaw = 0f;
            _pitch = _config.CameraPitch;
            _pan = float2.zero;
        }
    }
}
