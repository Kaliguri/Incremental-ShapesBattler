using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using UnityEngine;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Плоско затенённые сетки простых фигур: призма, пирамида, икосаэдр. Габарит 1×1×1 с центром в начале координат,
    /// у каждой грани свои вершины — грань читается одним цветом, как в We March as One.
    /// </summary>
    /// <remarks>
    /// Фигуры собираются кодом, а не ассетами: их пять штук, они параметрические (число граней), и правка формы — это
    /// число в вызове, а не реимпорт модели. Стиль — карточка <c>gdd/70-gamefeel-art/style.md</c>.
    /// </remarks>
    public static class ShapeMeshes
    {
        /// <summary>Сетка фигуры врага.</summary>
        public static Mesh ForEnemy(EnemyShape shape)
        {
            switch (shape)
            {
                case EnemyShape.Cube: return Prism(4, "Cube");
                case EnemyShape.HexPrism: return Prism(6, "HexPrism");
                case EnemyShape.Pyramid: return Pyramid(4, "Pyramid");
                case EnemyShape.Wedge: return Prism(3, "Wedge");
                case EnemyShape.Diamond: return Bipyramid(4, "Diamond");
                case EnemyShape.Dart: return Dart(4, "Dart");
                default: throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
            }
        }

        /// <summary>Бипирамида — две пирамиды основаниями вместе, вписанная в куб 1×1×1: ромб в языке фигур.</summary>
        public static Mesh Bipyramid(int sides, string name)
        {
            if (sides < 3) throw new ArgumentOutOfRangeException(nameof(sides), sides, "A bipyramid needs at least 3 sides.");

            var builder = new Builder();
            Vector3[] ring = Ring(sides);
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = ring[i];
                Vector3 b = ring[(i + 1) % sides];
                builder.OutwardTriangle(Vector3.up * 0.5f, a, b);
                builder.OutwardTriangle(Vector3.down * 0.5f, a, b);
            }

            return builder.Build(name);
        }

        /// <summary>Пирамида остриём вниз, вписанная в куб 1×1×1: дротик, падающий на цель.</summary>
        public static Mesh Dart(int sides, string name)
        {
            if (sides < 3) throw new ArgumentOutOfRangeException(nameof(sides), sides, "A dart needs at least 3 sides.");

            var builder = new Builder();
            Vector3[] ring = Ring(sides);
            Vector3 tip = Vector3.down * 0.5f;
            Vector3 top = Vector3.up * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = ring[i] + top;
                Vector3 b = ring[(i + 1) % sides] + top;
                builder.OutwardTriangle(tip, a, b);
                builder.OutwardTriangle(top, a, b);
            }

            return builder.Build(name);
        }

        /// <summary>
        /// Правильная призма с <paramref name="sides"/> гранями, вписанная в куб 1×1×1. Четыре грани дают куб: квадрат
        /// повёрнут на 45°, чтобы стороны шли вдоль осей.
        /// </summary>
        public static Mesh Prism(int sides, string name)
        {
            if (sides < 3) throw new ArgumentOutOfRangeException(nameof(sides), sides, "A prism needs at least 3 sides.");

            var builder = new Builder();
            Vector3[] ring = Ring(sides);
            Vector3 up = Vector3.up * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = ring[i];
                Vector3 b = ring[(i + 1) % sides];
                builder.Quad(a - up, b - up, b + up, a + up);
                builder.Triangle(up, b + up, a + up);
                builder.Triangle(-up, a - up, b - up);
            }

            return builder.Build(name);
        }

        /// <summary>Правильная пирамида с <paramref name="sides"/>-угольным основанием, вписанная в куб 1×1×1.</summary>
        public static Mesh Pyramid(int sides, string name)
        {
            if (sides < 3) throw new ArgumentOutOfRangeException(nameof(sides), sides, "A pyramid needs at least 3 sides.");

            var builder = new Builder();
            Vector3[] ring = Ring(sides);
            Vector3 apex = Vector3.up * 0.5f;
            Vector3 down = Vector3.down * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = ring[i] + down;
                Vector3 b = ring[(i + 1) % sides] + down;
                builder.Triangle(apex, b, a);
                builder.Triangle(down, a, b);
            }

            return builder.Build(name);
        }

        /// <summary>Икосаэдр диаметром 1: двадцать плоских граней — шар в языке фигур.</summary>
        public static Mesh Icosahedron(string name)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };

            float scale = 0.5f / v[0].magnitude;
            for (int i = 0; i < v.Length; i++) v[i] *= scale;

            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };

            var builder = new Builder();
            for (int f = 0; f < faces.Length; f += 3) builder.OutwardTriangle(v[faces[f]], v[faces[f + 1]], v[faces[f + 2]]);
            return builder.Build(name);
        }

        /// <summary>
        /// Плоское кольцо на земле: внешний диаметр 1, внутренний — доля <paramref name="innerShare"/> от него. Для
        /// свечения: круги каста, волны взрыва, метки падения.
        /// </summary>
        public static Mesh FlatRing(int segments, float innerShare, string name)
        {
            if (segments < 3) throw new ArgumentOutOfRangeException(nameof(segments), segments, "A ring needs at least 3 segments.");
            if (!(innerShare >= 0f && innerShare < 1f)) throw new ArgumentOutOfRangeException(nameof(innerShare), innerShare, null);

            var builder = new Builder();
            float step = 2f * Mathf.PI / segments;
            for (int i = 0; i < segments; i++)
            {
                Vector3 a = Polar(step * i, 0.5f);
                Vector3 b = Polar(step * (i + 1), 0.5f);
                Vector3 c = Polar(step * (i + 1), 0.5f * innerShare);
                Vector3 d = Polar(step * i, 0.5f * innerShare);
                builder.Quad(a, b, c, d);
            }

            return builder.Build(name);
        }

        /// <summary>
        /// Плоский сектор на земле радиусом 1 с вершиной в начале координат, раскрытый на <paramref name="angleDegrees"/>
        /// вокруг +Z. Для волны конуса: масштаб — дальность.
        /// </summary>
        public static Mesh FlatFan(float angleDegrees, int segments, string name)
        {
            if (segments < 1) throw new ArgumentOutOfRangeException(nameof(segments), segments, null);

            var builder = new Builder();
            float half = angleDegrees * Mathf.Deg2Rad * 0.5f;
            float step = 2f * half / segments;
            for (int i = 0; i < segments; i++)
            {
                // Угол отсчитывается от +Z: в Polar ноль смотрит в +X, поэтому сдвиг на четверть оборота.
                Vector3 a = Polar(Mathf.PI * 0.5f - half + step * i, 1f);
                Vector3 b = Polar(Mathf.PI * 0.5f - half + step * (i + 1), 1f);
                builder.Triangle(Vector3.zero, a, b);
            }

            return builder.Build(name);
        }

        private static Vector3 Polar(float angle, float radius) => new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);

        /// <summary>Вершины основания: многоугольник, вписанный в квадрат 1×1, одна сторона смотрит в −Z.</summary>
        private static Vector3[] Ring(int sides)
        {
            var ring = new Vector3[sides];
            float step = 2f * Mathf.PI / sides;
            float start = -Mathf.PI * 0.5f - step * 0.5f;
            // Кратное четырём число граней ставит стороны вдоль осей: такой многоугольник вписан в квадрат по сторонам.
            float radius = sides % 4 == 0 ? 0.5f / Mathf.Cos(step * 0.5f) : 0.5f;

            for (int i = 0; i < sides; i++)
            {
                float angle = start + step * i;
                ring[i] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            }

            return ring;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<int> _triangles = new List<int>();

            /// <summary>Треугольник с обходом по часовой стрелке, если смотреть снаружи (так Unity считает лицевую сторону).</summary>
            public void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                int start = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                _vertices.Add(c);
                _normals.Add(normal);
                _normals.Add(normal);
                _normals.Add(normal);
                _triangles.Add(start);
                _triangles.Add(start + 1);
                _triangles.Add(start + 2);
            }

            /// <summary>Треугольник выпуклого тела с центром в начале координат: обход разворачивается наружу сам.</summary>
            public void OutwardTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) Triangle(a, c, b);
                else Triangle(a, b, c);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Triangle(a, d, c);
                Triangle(a, c, b);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
