using System;
using ShapesBattler.Content;
using ShapesBattler.Core.Timing;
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
    /// фигур. Читаемость героя в гуще держат цвет темы, силуэт выше толпы, кольцо на земле и нимб ромбиков; герой и его
    /// ки — святое золото, светятся ли они под Bloom, решает яркость темы (ГД-решение 2026-11-27/1).
    /// Всё рисуется инстансингом пачками, без единого GameObject на снаряд.
    /// </remarks>
    public sealed class KineticView : IDisposable
    {
        private const float ShotSize = 0.45f;

        /// <summary>Сколько отрезков в ленте следа снаряда героя и врага.</summary>
        private const int HeroTrailSegments = 6;
        private const int EnemyTrailSegments = 3;

        /// <summary>Длина следа прямого снаряда, м: у героя длинный, у врагов короткий и тусклый (ГД-решение 2026-11-27/1).</summary>
        private const float HeroTrailLength = 2.4f;
        private const float EnemyTrailLength = 1.1f;

        /// <summary>Ромбиков в нимбе героя.</summary>
        private const int HaloRhombs = 7;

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

        /// <summary>Павший герой не рисуется телом: он рассыпался кубиками финала (ГД-решение 2026-11-27/1).</summary>
        public bool HideFallenHero { get; set; }

        /// <summary>Кладёт героя и снаряды в пачки на момент между тиками.</summary>
        public void Show(in KineticHero hero, float heroRadius, NativeArray<KineticShot> shots, float alpha, float realDeltaTime)
        {
            _spin += realDeltaTime * 9f;

            float2 position = math.lerp(hero.PreviousPosition, hero.Position, alpha);
            Vector3 heroGround = new Vector3(position.x, 0f, position.y);
            float yaw = math.degrees(math.atan2(hero.Facing.x, hero.Facing.y));
            Color heroColor = hero.Alive ? Color.Lerp(_theme.HeroBody, _theme.HeroAccent, math.saturate(HeroFlash) * 0.85f) : _theme.Corpse;
            if (hero.Alive || !HideFallenHero)
                _solids.Add(Matrix4x4.TRS(heroGround + Vector3.up * (_heroSize.y * 0.5f), Quaternion.Euler(0f, yaw, 0f),
                    new Vector3(_heroSize.x, _heroSize.y, _heroSize.x)), heroColor);

            // Белое кольцо под ногами, как в мокапе: герой не тонет в гуще.
            float ringRadius = _heroSize.x * 0.5f + 0.85f;
            if (hero.Alive)
            {
                _rings.Add(Matrix4x4.TRS(heroGround + Vector3.up * 0.02f, Quaternion.identity, new Vector3(ringRadius * 2f, 1f, ringRadius * 2f)),
                    WithAlpha(_theme.HeroAccent, 0.55f));
                DrawHalo(heroGround);
            }

            foreach (Matrix4x4 line in _grid) _lines.Add(line, new Color(1f, 1f, 1f, 0.02f));

            for (int i = 0; i < shots.Length; i++)
            {
                KineticShot shot = shots[i];
                float2 ground = math.lerp(shot.PreviousPosition, shot.Position, alpha);
                float height = math.lerp(shot.PreviousHeight, shot.Height, alpha);
                Vector3 at = new Vector3(ground.x, height, ground.y);

                // Снаряд героя — золотое ядро ки с белым следом; враг — цвет вражеских снарядов (ГД-решение 2026-11-27/1).
                Color color = shot.Hostile ? _theme.EnemyShot : _theme.HeroLight;
                Color trail = shot.Hostile ? _theme.EnemyShot : _theme.HeroAccentLight;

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
                if (!shot.Hostile)
                    _lines.Add(Matrix4x4.TRS(at, facing, new Vector3(0.18f, 0.18f, 0.32f)), WithAlpha(color, 0.35f));

                DrawTrail(shot, at, ground, position, trail, alpha);
                if (shot.Hostile && shot.Kind == ShotKind.Lob)
                {
                    // Метка падения читает, куда воткнётся навесная стрела (карточка стиля, «Пространство»).
                    float landing = shot.Radius * 1.4f;
                    _discs.Add(Matrix4x4.TRS(new Vector3(shot.Target.x, 0.015f, shot.Target.y), Quaternion.identity,
                        new Vector3(landing, 1f, landing)), new Color(0f, 0f, 0f, 0.3f));
                }
            }
        }

        /// <summary>
        /// Нимб героя — кольцо ромбиков над головой, медленно идущее по кругу: «святое» золото ки (ГД-решение 2026-11-27/1).
        /// </summary>
        private void DrawHalo(Vector3 heroGround)
        {
            float top = _heroSize.y + 0.45f + 0.05f * math.sin(_spin * 0.35f);
            float radius = _heroSize.x * 0.55f + 0.1f;
            float turn = _spin * 0.08f;
            for (int k = 0; k < HaloRhombs; k++)
            {
                float angle = turn + k * (math.PI * 2f / HaloRhombs);
                Vector3 at = heroGround + new Vector3(math.cos(angle) * radius, top, math.sin(angle) * radius);
                _solids.Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, -math.degrees(angle), 45f), new Vector3(0.11f, 0.11f, 0.04f)),
                    _theme.HeroAccentLight);
            }
        }

        /// <summary>
        /// След снаряда — лента из отрезков по его прошлому пути: у навеса — по той же дуге, у прямого — назад по полёту, не
        /// дальше точки выстрела. Ширина и прозрачность сходят к хвосту. Путь считается из полёта, а не из истории кадров:
        /// снаряды живут массивом без постоянных индексов, и хранить им историю было бы негде.
        /// </summary>
        private void DrawTrail(in KineticShot shot, Vector3 head, float2 ground, float2 heroAt, Color color, float alpha)
        {
            int segments = shot.Hostile ? EnemyTrailSegments : HeroTrailSegments;
            float width = shot.Hostile ? 0.06f : 0.1f;
            float opacity = shot.Hostile ? 0.4f : 0.75f;
            Vector3 previous = head;
            if (shot.Kind == ShotKind.Lob)
            {
                float elapsed = math.max(0f, shot.Elapsed - SimTime.TickDuration * (1f - alpha));
                float span = math.min(elapsed, shot.Duration * (shot.Hostile ? 0.12f : 0.2f));
                for (int k = 1; k <= segments; k++)
                {
                    float progress = math.saturate((elapsed - span * k / segments) / math.max(1e-3f, shot.Duration));
                    float2 back = math.lerp(shot.Origin, shot.Target, progress);
                    float h = math.lerp(shot.StartHeight, 0f, progress) + 4f * shot.Apex * progress * (1f - progress);
                    var point = new Vector3(back.x, h, back.y);
                    Segment(previous, point, width, opacity, color, k, segments);
                    previous = point;
                }

                return;
            }

            float2 velocity = shot.Velocity;
            float speed = math.length(velocity);
            if (speed < 1e-3f) return;

            // Хвост не тянется за точку выстрела: у врага это его место в строю, у героя — сам герой.
            float2 origin = shot.Hostile ? shot.SenderOrigin : heroAt;
            float length = math.min(shot.Hostile ? EnemyTrailLength : HeroTrailLength, math.distance(ground, origin));
            var direction = new Vector3(velocity.x / speed, 0f, velocity.y / speed);
            for (int k = 1; k <= segments; k++)
            {
                Vector3 point = head - direction * (length * k / segments);
                Segment(previous, point, width, opacity, color, k, segments);
                previous = point;
            }
        }

        private void Segment(Vector3 from, Vector3 to, float width, float opacity, Color color, int index, int count)
        {
            Vector3 span = to - from;
            float length = span.magnitude;
            if (length < 1e-3f) return;

            float fade = 1f - (index - 0.5f) / count;
            float w = width * (0.25f + 0.75f * fade);
            _lines.Add(Matrix4x4.TRS((from + to) * 0.5f, Quaternion.LookRotation(span), new Vector3(w, w, length)),
                WithAlpha(color, opacity * fade));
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
