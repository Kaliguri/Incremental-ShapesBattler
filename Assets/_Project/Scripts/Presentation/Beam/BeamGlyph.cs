using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Пиктограмма интерфейса.</summary>
    public enum Glyph
    {
        Play = 0,
        Plus = 1,
        Gear = 2,
        Power = 3,
        ArrowUp = 4,
        Home = 5,
        Back = 6,
        Flag = 7,
        Tree = 8,
        News = 9,
        Heart = 10,
        Chat = 11,
        Profile = 12,
        YouTube = 13,
        X = 14,
        Discord = 15,
        Telegram = 16,
        External = 17,
    }

    /// <summary>
    /// Пиктограмма Beam: иконка плитки или кнопки и знаки соцсетей, нарисованные линиями и простыми фигурами.
    /// </summary>
    /// <remarks>
    /// Иконки плиток в духе Heat (ГД-решение 2026-11-23/35) рисуются кодом, а не лежат набором картинок: так они
    /// перекрашиваются вместе с палитрой и не тянут в проект пакет иконок. Знаки соцсетей — узнаваемые силуэты, не
    /// фирменные файлы логотипов. Цвет — USS-свойство <c>--glyph-color</c>.
    /// </remarks>
    [UxmlElement]
    public partial class BeamGlyph : VisualElement
    {
        private static readonly CustomStyleProperty<Color> GlyphColor = new CustomStyleProperty<Color>("--glyph-color");

        private Glyph _glyph;
        private Color _color = Color.white;

        public BeamGlyph()
        {
            AddToClassList("beam-glyph");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(evt =>
            {
                if (evt.customStyle.TryGetValue(GlyphColor, out Color color)) _color = color;
                MarkDirtyRepaint();
            });
        }

        /// <summary>Какая пиктограмма.</summary>
        [UxmlAttribute]
        public Glyph Glyph
        {
            get => _glyph;
            set
            {
                _glyph = value;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            float size = Mathf.Min(rect.width, rect.height);
            if (size <= 0f) return;

            var p = new Pen(context.painter2D, rect.center - new Vector2(size, size) * 0.5f, size, _color);
            switch (_glyph)
            {
                case Glyph.Play:
                    p.Circle(0.5f, 0.5f, 0.44f);
                    p.Fill(0.41f, 0.32f, 0.70f, 0.5f, 0.41f, 0.68f);
                    break;
                case Glyph.Plus:
                    p.Circle(0.5f, 0.5f, 0.44f);
                    p.Line(0.5f, 0.28f, 0.5f, 0.72f);
                    p.Line(0.28f, 0.5f, 0.72f, 0.5f);
                    break;
                case Glyph.Gear:
                    p.Circle(0.5f, 0.5f, 0.16f);
                    p.Circle(0.5f, 0.5f, 0.32f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        p.Line(0.5f + Mathf.Cos(a) * 0.32f, 0.5f + Mathf.Sin(a) * 0.32f, 0.5f + Mathf.Cos(a) * 0.46f, 0.5f + Mathf.Sin(a) * 0.46f);
                    }

                    break;
                case Glyph.Power:
                    p.Arc(0.5f, 0.55f, 0.36f, -60f, 240f);
                    p.Line(0.5f, 0.08f, 0.5f, 0.5f);
                    break;
                case Glyph.ArrowUp:
                    p.Circle(0.5f, 0.5f, 0.44f);
                    p.Line(0.5f, 0.72f, 0.5f, 0.3f);
                    p.Line(0.32f, 0.47f, 0.5f, 0.29f);
                    p.Line(0.68f, 0.47f, 0.5f, 0.29f);
                    break;
                case Glyph.Home:
                    p.Poly(0.15f, 0.48f, 0.5f, 0.14f, 0.85f, 0.48f);
                    p.Poly(0.25f, 0.4f, 0.25f, 0.86f, 0.75f, 0.86f, 0.75f, 0.4f);
                    break;
                case Glyph.Back:
                    p.Line(0.78f, 0.5f, 0.22f, 0.5f);
                    p.Line(0.44f, 0.28f, 0.22f, 0.5f);
                    p.Line(0.44f, 0.72f, 0.22f, 0.5f);
                    break;
                case Glyph.Flag:
                    p.Line(0.24f, 0.1f, 0.24f, 0.9f);
                    p.Fill(0.24f, 0.12f, 0.8f, 0.3f, 0.24f, 0.5f);
                    break;
                case Glyph.Tree:
                    p.Circle(0.5f, 0.2f, 0.1f);
                    p.Circle(0.22f, 0.78f, 0.1f);
                    p.Circle(0.78f, 0.78f, 0.1f);
                    p.Line(0.5f, 0.3f, 0.5f, 0.5f);
                    p.Line(0.22f, 0.68f, 0.22f, 0.5f);
                    p.Line(0.78f, 0.68f, 0.78f, 0.5f);
                    p.Line(0.22f, 0.5f, 0.78f, 0.5f);
                    break;
                case Glyph.News:
                    p.Poly(0.14f, 0.18f, 0.86f, 0.18f, 0.86f, 0.82f, 0.14f, 0.82f);
                    p.Line(0.26f, 0.34f, 0.74f, 0.34f);
                    p.Line(0.26f, 0.5f, 0.74f, 0.5f);
                    p.Line(0.26f, 0.66f, 0.56f, 0.66f);
                    break;
                case Glyph.Heart:
                    p.FillHeart();
                    break;
                case Glyph.Chat:
                    p.Poly(0.12f, 0.18f, 0.88f, 0.18f, 0.88f, 0.66f, 0.42f, 0.66f, 0.24f, 0.84f, 0.24f, 0.66f, 0.12f, 0.66f);
                    break;
                case Glyph.Profile:
                    p.Circle(0.5f, 0.36f, 0.18f);
                    p.Arc(0.5f, 0.98f, 0.36f, 180f, 360f);
                    break;
                case Glyph.YouTube:
                    p.FillRoundRect(0.06f, 0.2f, 0.88f, 0.6f, 0.16f);
                    p.Cut(0.42f, 0.36f, 0.66f, 0.5f, 0.42f, 0.64f);
                    break;
                case Glyph.X:
                    p.Line(0.18f, 0.16f, 0.82f, 0.84f, 0.11f);
                    p.Line(0.82f, 0.16f, 0.18f, 0.84f, 0.06f);
                    break;
                case Glyph.Discord:
                    p.FillRoundRect(0.08f, 0.22f, 0.84f, 0.56f, 0.26f);
                    p.CutCircle(0.36f, 0.5f, 0.08f);
                    p.CutCircle(0.64f, 0.5f, 0.08f);
                    break;
                case Glyph.Telegram:
                    p.Fill(0.08f, 0.46f, 0.92f, 0.14f, 0.74f, 0.86f);
                    p.Cut(0.4f, 0.6f, 0.74f, 0.3f, 0.46f, 0.66f);
                    break;
                case Glyph.External:
                    p.Poly(0.16f, 0.3f, 0.16f, 0.84f, 0.7f, 0.84f, 0.7f, 0.56f);
                    p.Line(0.44f, 0.56f, 0.86f, 0.14f);
                    p.Line(0.56f, 0.14f, 0.86f, 0.14f);
                    p.Line(0.86f, 0.14f, 0.86f, 0.44f);
                    break;
            }
        }

        /// <summary>Перо в нормированных координатах квадрата 0..1: линии толщиной в долю размера.</summary>
        private readonly struct Pen
        {
            private const float Stroke = 0.08f;

            private readonly Painter2D _painter;
            private readonly Vector2 _origin;
            private readonly float _size;
            private readonly Color _color;

            public Pen(Painter2D painter, Vector2 origin, float size, Color color)
            {
                _painter = painter;
                _origin = origin;
                _size = size;
                _color = color;
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;
            }

            private Vector2 P(float x, float y) => _origin + new Vector2(x, y) * _size;

            private void Begin(float width = Stroke)
            {
                _painter.strokeColor = _color;
                _painter.fillColor = _color;
                _painter.lineWidth = width * _size;
                _painter.BeginPath();
            }

            public void Line(float x1, float y1, float x2, float y2, float width = Stroke)
            {
                Begin(width);
                _painter.MoveTo(P(x1, y1));
                _painter.LineTo(P(x2, y2));
                _painter.Stroke();
            }

            public void Circle(float x, float y, float r)
            {
                Begin();
                _painter.Arc(P(x, y), r * _size, 0f, 360f);
                _painter.Stroke();
            }

            public void Arc(float x, float y, float r, float from, float to)
            {
                Begin();
                _painter.Arc(P(x, y), r * _size, from, to);
                _painter.Stroke();
            }

            public void Poly(params float[] xy)
            {
                Begin();
                Path(xy);
                _painter.ClosePath();
                _painter.Stroke();
            }

            public void Fill(params float[] xy)
            {
                Begin();
                Path(xy);
                _painter.ClosePath();
                _painter.Fill();
            }

            /// <summary>Вырез внутри залитой фигуры — цветом «прозрачно» поверх нельзя, поэтому фоном плашки.</summary>
            public void Cut(params float[] xy)
            {
                _painter.fillColor = new Color(0f, 0f, 0f, 0.55f);
                _painter.BeginPath();
                Path(xy);
                _painter.ClosePath();
                _painter.Fill();
            }

            public void CutCircle(float x, float y, float r)
            {
                _painter.fillColor = new Color(0f, 0f, 0f, 0.55f);
                _painter.BeginPath();
                _painter.Arc(P(x, y), r * _size, 0f, 360f);
                _painter.Fill();
            }

            public void FillRoundRect(float x, float y, float w, float h, float r)
            {
                Begin();
                _painter.MoveTo(P(x + r, y));
                _painter.LineTo(P(x + w - r, y));
                _painter.ArcTo(P(x + w, y), P(x + w, y + r), r * _size);
                _painter.LineTo(P(x + w, y + h - r));
                _painter.ArcTo(P(x + w, y + h), P(x + w - r, y + h), r * _size);
                _painter.LineTo(P(x + r, y + h));
                _painter.ArcTo(P(x, y + h), P(x, y + h - r), r * _size);
                _painter.LineTo(P(x, y + r));
                _painter.ArcTo(P(x, y), P(x + r, y), r * _size);
                _painter.ClosePath();
                _painter.Fill();
            }

            public void FillHeart()
            {
                Begin();
                _painter.MoveTo(P(0.5f, 0.86f));
                _painter.BezierCurveTo(P(0.1f, 0.6f), P(0.02f, 0.3f), P(0.28f, 0.18f));
                _painter.BezierCurveTo(P(0.4f, 0.13f), P(0.48f, 0.2f), P(0.5f, 0.3f));
                _painter.BezierCurveTo(P(0.52f, 0.2f), P(0.6f, 0.13f), P(0.72f, 0.18f));
                _painter.BezierCurveTo(P(0.98f, 0.3f), P(0.9f, 0.6f), P(0.5f, 0.86f));
                _painter.ClosePath();
                _painter.Fill();
            }

            private void Path(float[] xy)
            {
                _painter.MoveTo(P(xy[0], xy[1]));
                for (int i = 2; i + 1 < xy.Length; i += 2) _painter.LineTo(P(xy[i], xy[i + 1]));
            }
        }
    }
}
