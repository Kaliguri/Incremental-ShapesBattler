using System;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Показ героя и снарядов боя кинетика: герой-шашка с кольцом под собой, снаряды фигурками, тени навеса на земле.
    /// </summary>
    /// <remarks>
    /// Вид — ГД-решения 2026-11-23/10 и /11: герой пока простая фигура — куб-шашка цвета героя, эффекты собраны из
    /// фигур и не светятся. Читаемость героя в гуще держат цвет темы, силуэт выше толпы и кольцо на земле.
    /// Всё рисуется инстансингом пачками, без единого GameObject на снаряд.
    /// </remarks>
    public sealed class KineticView : IDisposable
    {
        private const float ShotSize = 0.45f;

        /// <summary>Сколько отрезков в следе снаряда.</summary>
        private const int TrailSegments = 4;

        /// <summary>Шаг сетки на земле, м: как разметка поля в рефе и мокапе.</summary>
        private const float GridStep = 4f;

        private readonly KineticTheme _theme;
        private readonly Vector2 _heroSize;
        private readonly Mesh _cube;
        private readonly Mesh _pyramid;
        private readonly Mesh _disc;
        private readonly Mesh _ring;
        private readonly InstanceBatch _solids;
        private readonly InstanceBatch _pyramids;
        private readonly InstanceBatch _discs;
        private readonly InstanceBatch _rings;
        private readonly InstanceBatch _lines;
        private readonly Matrix4x4[] _grid;
        private float _spin;

        public KineticView(KineticTheme theme, Material shapeMaterial, Material fxMaterial, Vector2 heroSize, float arenaRadius, Bounds bounds)
        {
            _theme = theme != null ? theme : throw new ArgumentNullException(nameof(theme));
            _heroSize = heroSize;
            _cube = ShapeMeshes.Prism(4, "KineticCube");
            _pyramid = ShapeMeshes.Pyramid(4, "KineticPyramid");
            _disc = ShapeMeshes.FlatRing(48, 0f, "KineticDisc");
            _ring = ShapeMeshes.FlatRing(64, 0.86f, "KineticRing");
            _solids = new InstanceBatch(_cube, shapeMaterial, true, bounds);
            _pyramids = new InstanceBatch(_pyramid, shapeMaterial, true, bounds);
            _discs = new InstanceBatch(_disc, fxMaterial, false, bounds);
            _rings = new InstanceBatch(_ring, fxMaterial, false, bounds);
            _lines = new InstanceBatch(_cube, fxMaterial, false, bounds);

            int lines = (int)(arenaRadius * 1.2f / GridStep);
            float length = lines * GridStep * 2f;
            _grid = new Matrix4x4[(lines * 2 + 1) * 2];
            for (int i = -lines, n = 0; i <= lines; i++)
            {
                float at = i * GridStep;
                _grid[n++] = Matrix4x4.TRS(new Vector3(at, 0.005f, 0f), Quaternion.identity, new Vector3(0.06f, 0.001f, length));
                _grid[n++] = Matrix4x4.TRS(new Vector3(0f, 0.005f, at), Quaternion.identity, new Vector3(length, 0.001f, 0.06f));
            }
        }

        /// <summary>Пачка полупрозрачных кругов: навыки добавляют сюда свои волны до <see cref="Draw"/>.</summary>
        internal InstanceBatch Discs => _discs;

        /// <summary>Пачка колец: навыки добавляют сюда свои контуры до <see cref="Draw"/>.</summary>
        internal InstanceBatch Rings => _rings;

        /// <summary>Пачка кубиков: эффекты из фигур добавляют сюда свои кубики до <see cref="Draw"/>.</summary>
        internal InstanceBatch Cubes => _solids;

        /// <summary>Пачка полупрозрачных брусков: следы снарядов, брусок Кулака ветра.</summary>
        internal InstanceBatch FxBoxes => _lines;

        /// <summary>Герой белеет на долю секунды после попадания, 0..1.</summary>
        public float HeroFlash { get; set; }

        /// <summary>Кладёт героя и снаряды в пачки на момент между тиками.</summary>
        public void Show(in KineticHero hero, float heroRadius, NativeArray<KineticShot> shots, float alpha, float realDeltaTime)
        {
            _spin += realDeltaTime * 9f;

            float2 position = math.lerp(hero.PreviousPosition, hero.Position, alpha);
            Vector3 heroGround = new Vector3(position.x, 0f, position.y);
            float yaw = math.degrees(math.atan2(hero.Facing.x, hero.Facing.y));
            Color heroColor = hero.Alive ? Color.Lerp(_theme.Hero, _theme.HeroAccent, math.saturate(HeroFlash) * 0.85f) : _theme.Corpse;
            _solids.Add(Matrix4x4.TRS(heroGround + Vector3.up * (_heroSize.y * 0.5f), Quaternion.Euler(0f, yaw, 0f),
                new Vector3(_heroSize.x, _heroSize.y, _heroSize.x)), heroColor);

            // Белое кольцо под ногами, как в мокапе: герой не тонет в гуще и без свечения.
            float ringRadius = _heroSize.x * 0.5f + 0.85f;
            _rings.Add(Matrix4x4.TRS(heroGround + Vector3.up * 0.02f, Quaternion.identity, new Vector3(ringRadius * 2f, 1f, ringRadius * 2f)),
                WithAlpha(_theme.HeroAccent, 0.55f));

            foreach (Matrix4x4 line in _grid) _lines.Add(line, new Color(1f, 1f, 1f, 0.02f));

            for (int i = 0; i < shots.Length; i++)
            {
                KineticShot shot = shots[i];
                float2 ground = math.lerp(shot.PreviousPosition, shot.Position, alpha);
                float height = math.lerp(shot.PreviousHeight, shot.Height, alpha);
                Vector3 at = new Vector3(ground.x, height, ground.y);
                Color color = shot.Hostile ? _theme.EnemyShot : Color.Lerp(_theme.Hero, _theme.HeroAccent, 0.35f);

                if (shot.Kind == ShotKind.Punch) color = _theme.Hero;

                // Тень каждого снаряда на земле: по ней видно, куда и как высоко он летит.
                float shadow = ShotSize * 0.5f / (1f + height * 0.25f);
                _discs.Add(Matrix4x4.TRS(new Vector3(ground.x + 0.1f + height * 0.12f, 0.012f, ground.y + 0.08f + height * 0.08f),
                    Quaternion.identity, new Vector3(shadow, 1f, shadow)), new Color(0f, 0f, 0f, 0.42f));

                // Куда снаряд летит в пространстве, с высотой: стрела смотрит носом по дуге.
                var motion = new Vector3(shot.Position.x - shot.PreviousPosition.x, shot.Height - shot.PreviousHeight,
                    shot.Position.y - shot.PreviousPosition.y);
                if (motion.sqrMagnitude < 1e-8f) motion = new Vector3(shot.Velocity.x, 0f, shot.Velocity.y);
                Quaternion facing = Quaternion.LookRotation(motion + Vector3.forward * 1e-5f);

                // Фигура снаряда — та, с которой он вылетел; сторона меняет только цвет (ГД-решение 2026-11-23/16). Пока
                // у всех одна — стрела: тонкая игла носом по полёту (ГД-решение 2026-11-23/17).
                _solids.Add(Matrix4x4.TRS(at, facing, new Vector3(0.07f, 0.07f, 0.55f)), color);

                // След: несколько полупрозрачных отрезков позади, по направлению полёта, гаснут к хвосту.
                Vector3 back = -(facing * Vector3.forward);
                for (int t = 1; t <= TrailSegments; t++)
                {
                    float fade = 1f - t / (TrailSegments + 1f);
                    _lines.Add(Matrix4x4.TRS(at + back * (0.45f * t), facing, new Vector3(0.05f * fade + 0.02f, 0.05f * fade + 0.02f, 0.45f)),
                        WithAlpha(color, 0.45f * fade));
                }
                if (shot.Hostile && shot.Kind == ShotKind.Lob)
                {
                    // Метка падения читает, куда воткнётся навесная стрела (карточка стиля, «Пространство»).
                    float landing = shot.Radius * 1.4f;
                    _discs.Add(Matrix4x4.TRS(new Vector3(shot.Target.x, 0.015f, shot.Target.y), Quaternion.identity,
                        new Vector3(landing, 1f, landing)), new Color(0f, 0f, 0f, 0.3f));
                }
            }
        }

        /// <summary>Рисует всё накопленное за кадр.</summary>
        public void Draw()
        {
            _lines.Draw();
            _discs.Draw();
            _rings.Draw();
            _solids.Draw();
            _pyramids.Draw();
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_cube);
            UnityEngine.Object.Destroy(_pyramid);
            UnityEngine.Object.Destroy(_disc);
            UnityEngine.Object.Destroy(_ring);
        }

        internal static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
