using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Фигура иконки: тот же набор простых фигур, из которых собран мир игры.</summary>
    public enum IconShape
    {
        Circle = 0,
        Square = 1,
        Diamond = 2,
        Triangle = 3,
        Hexagon = 4,
        Cross = 5,
        Star = 6,

        /// <summary>Галочка: купленный узел дерева.</summary>
        Check = 7,
    }

    /// <summary>
    /// Иконка-фигура языка Beam: контур или заливка простой фигуры, цвет — из USS-свойства <c>--icon-color</c>.
    /// </summary>
    /// <remarks>
    /// Иконки рейла и превью — наши фигуры, а не набор линейных пиктограмм: UI говорит тем же языком, что и
    /// арена (ГД-решение 2026-11-23/10, «эффекты из простых фигур»), и проекту не нужен импортный набор иконок.
    /// Цвет читается из своего свойства, а не из <c>color</c>: смена класса на родителе гарантированно приходит
    /// сюда через <see cref="CustomStyleResolvedEvent"/> и перерисовывает фигуру.
    /// </remarks>
    [UxmlElement]
    public partial class ShapeIcon : VisualElement
    {
        /// <summary>Класс иконки: на нём USS задаёт <c>--icon-color</c>.</summary>
        public const string ClassName = "shape-icon";

        private static readonly CustomStyleProperty<Color> IconColor = new CustomStyleProperty<Color>("--icon-color");

        private IconShape _shape = IconShape.Circle;
        private bool _filled;
        private float _thickness = 2f;
        private Color _color = Color.white;

        public ShapeIcon()
        {
            AddToClassList(ClassName);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
        }

        /// <summary>Фигура.</summary>
        [UxmlAttribute]
        public IconShape Shape
        {
            get => _shape;
            set
            {
                _shape = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>Залитая фигура вместо контура.</summary>
        [UxmlAttribute]
        public bool Filled
        {
            get => _filled;
            set
            {
                _filled = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>Толщина контура в пикселях.</summary>
        [UxmlAttribute]
        public float Thickness
        {
            get => _thickness;
            set
            {
                _thickness = Mathf.Max(0.5f, value);
                MarkDirtyRepaint();
            }
        }

        private void OnStyleResolved(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(IconColor, out Color color)) _color = color;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            Painter2D painter = context.painter2D;
            float inset = _filled ? 0f : _thickness * 0.5f;
            var center = rect.center;
            float r = Mathf.Min(rect.width, rect.height) * 0.5f - inset;
            painter.lineWidth = _thickness;
            painter.lineJoin = LineJoin.Miter;
            painter.strokeColor = _color;
            painter.fillColor = _color;

            if (_shape == IconShape.Check)
            {
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;
                painter.BeginPath();
                painter.MoveTo(center + new Vector2(-r * 0.62f, r * 0.02f));
                painter.LineTo(center + new Vector2(-r * 0.18f, r * 0.46f));
                painter.LineTo(center + new Vector2(r * 0.64f, -r * 0.42f));
                painter.Stroke();
                return;
            }

            if (_shape == IconShape.Cross)
            {
                float a = r * 0.72f;
                painter.lineCap = LineCap.Butt;
                painter.BeginPath();
                painter.MoveTo(center + new Vector2(-a, -a));
                painter.LineTo(center + new Vector2(a, a));
                painter.MoveTo(center + new Vector2(a, -a));
                painter.LineTo(center + new Vector2(-a, a));
                painter.Stroke();
                return;
            }

            painter.BeginPath();
            switch (_shape)
            {
                case IconShape.Circle:
                    painter.Arc(center, r, 0f, 360f);
                    break;
                case IconShape.Square:
                    Polygon(painter, center, r * 1.12f, 4, 45f);
                    break;
                case IconShape.Diamond:
                    Polygon(painter, center, r, 4, 0f);
                    break;
                case IconShape.Triangle:
                    Polygon(painter, center + new Vector2(0f, r * 0.15f), r, 3, 0f);
                    break;
                case IconShape.Hexagon:
                    Polygon(painter, center, r, 6, 0f);
                    break;
                case IconShape.Star:
                    Star(painter, center, r);
                    break;
            }

            painter.ClosePath();
            if (_filled) painter.Fill();
            else painter.Stroke();
        }

        /// <summary>Пятиконечная звезда: вершины чередуются с впадинами на 0.42 радиуса.</summary>
        private static void Star(Painter2D painter, Vector2 center, float radius)
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = (36f * i - 90f) * Mathf.Deg2Rad;
                float length = i % 2 == 0 ? radius : radius * 0.42f;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length;
                if (i == 0) painter.MoveTo(point);
                else painter.LineTo(point);
            }
        }

        /// <summary>Правильный многоугольник; угол 0 — вершина смотрит вверх.</summary>
        private static void Polygon(Painter2D painter, Vector2 center, float radius, int sides, float startDegrees)
        {
            for (int i = 0; i < sides; i++)
            {
                float angle = (startDegrees + 360f * i / sides - 90f) * Mathf.Deg2Rad;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (i == 0) painter.MoveTo(point);
                else painter.LineTo(point);
            }
        }
    }
}
