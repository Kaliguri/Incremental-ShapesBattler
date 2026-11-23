using System;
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
        private const float ShotSize = 0.22f;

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
        private float _spin;

        public KineticView(KineticTheme theme, Material shapeMaterial, Material fxMaterial, Vector2 heroSize, Bounds bounds)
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
        }

        /// <summary>Пачка полупрозрачных кругов: навыки добавляют сюда свои волны до <see cref="Draw"/>.</summary>
        internal InstanceBatch Discs => _discs;

        /// <summary>Пачка колец: навыки добавляют сюда свои контуры до <see cref="Draw"/>.</summary>
        internal InstanceBatch Rings => _rings;

        /// <summary>Пачка кубиков: эффекты из фигур добавляют сюда свои кубики до <see cref="Draw"/>.</summary>
        internal InstanceBatch Cubes => _solids;

        /// <summary>Кладёт героя и снаряды в пачки на момент между тиками.</summary>
        public void Show(in KineticHero hero, float heroRadius, NativeArray<KineticShot> shots, float alpha, float realDeltaTime)
        {
            _spin += realDeltaTime * 9f;

            float2 position = math.lerp(hero.PreviousPosition, hero.Position, alpha);
            Vector3 heroGround = new Vector3(position.x, 0f, position.y);
            float yaw = math.degrees(math.atan2(hero.Facing.x, hero.Facing.y));
            Color heroColor = hero.Alive ? _theme.Hero : _theme.Corpse;
            _solids.Add(Matrix4x4.TRS(heroGround + Vector3.up * (_heroSize.y * 0.5f), Quaternion.Euler(0f, yaw, 0f),
                new Vector3(_heroSize.x, _heroSize.y, _heroSize.x)), heroColor);

            // Кольцо на земле: силуэт героя читается в гуще без свечения.
            float ringRadius = heroRadius + 0.35f;
            _rings.Add(Matrix4x4.TRS(heroGround + Vector3.up * 0.02f, Quaternion.identity, new Vector3(ringRadius * 2f, 1f, ringRadius * 2f)),
                WithAlpha(_theme.Hero, 0.75f));

            for (int i = 0; i < shots.Length; i++)
            {
                KineticShot shot = shots[i];
                float2 ground = math.lerp(shot.PreviousPosition, shot.Position, alpha);
                float height = math.lerp(shot.PreviousHeight, shot.Height, alpha);
                Vector3 at = new Vector3(ground.x, height, ground.y);
                Color color = shot.Hostile ? _theme.EnemyShot : _theme.HeroAccent;
                Quaternion spin = Quaternion.Euler(_spin * 40f, _spin * 57f, 0f);

                if (shot.Kind == ShotKind.Lob)
                {
                    _pyramids.Add(Matrix4x4.TRS(at, spin, Vector3.one * (ShotSize * 1.4f)), color);

                    // Тень навеса читает точку падения (карточка стиля, «Пространство»).
                    float landing = shot.Radius * 2f;
                    _discs.Add(Matrix4x4.TRS(new Vector3(shot.Target.x, 0.015f, shot.Target.y), Quaternion.identity,
                        new Vector3(landing, 1f, landing)), new Color(0f, 0f, 0f, 0.35f));
                }
                else
                {
                    float size = shot.Kind == ShotKind.Punch ? ShotSize * 1.3f : ShotSize;
                    if (shot.Kind == ShotKind.Punch) color = _theme.Hero;
                    _solids.Add(Matrix4x4.TRS(at, spin, Vector3.one * size), color);
                }
            }
        }

        /// <summary>Рисует всё накопленное за кадр.</summary>
        public void Draw()
        {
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
