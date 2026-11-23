using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Картинка-заглушка плиток: армия фигур строем, нарисованная в цветах палитры.
    /// </summary>
    /// <remarks>
    /// Заглушка одна на все плитки (ГД-решения 2026-11-23/27, /33 — «кадр армии строем»). Строй рисуется, а не
    /// лежит текстурой: так он перекрашивается вместе с режимом и акцентом. Цвета — USS-свойства
    /// <c>--formation-color</c> (ряды) и <c>--formation-hero</c> (герой перед строем).
    /// </remarks>
    [UxmlElement]
    public partial class ArmyFormation : VisualElement
    {
        private static readonly CustomStyleProperty<Color> RankColor = new CustomStyleProperty<Color>("--formation-color");
        private static readonly CustomStyleProperty<Color> HeroColor = new CustomStyleProperty<Color>("--formation-hero");

        private Color _rank = new Color(1f, 1f, 1f, 0.12f);
        private Color _hero = Color.white;

        public ArmyFormation()
        {
            AddToClassList("army-formation");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
        }

        private void OnStyleResolved(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(RankColor, out Color rank)) _rank = rank;
            if (evt.customStyle.TryGetValue(HeroColor, out Color hero)) _hero = hero;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width < 1f || rect.height < 1f) return;

            Painter2D painter = context.painter2D;
            // Строй уходит вдаль: ряды выше — мельче и плотнее, как армия под камерой сверху-сбоку.
            const int rows = 7;
            for (int row = 0; row < rows; row++)
            {
                float depth = row / (float)(rows - 1);
                float size = Mathf.Lerp(rect.height * 0.075f, rect.height * 0.03f, depth);
                float y = Mathf.Lerp(rect.height * 0.62f, rect.height * 0.12f, depth);
                float step = size * 2.1f;
                int count = Mathf.CeilToInt(rect.width / step) + 1;
                float shift = row % 2 == 0 ? 0f : step * 0.5f;
                painter.fillColor = new Color(_rank.r, _rank.g, _rank.b, _rank.a * Mathf.Lerp(1f, 0.45f, depth));
                for (int i = 0; i < count; i++)
                {
                    var center = new Vector2(i * step + shift, y);
                    if ((i + row) % 3 == 0) Square(painter, center, size * 0.5f);
                    else Triangle(painter, center, size * 0.6f);
                }
            }

            painter.fillColor = _hero;
            Diamond(painter, new Vector2(rect.width * 0.5f, rect.height * 0.84f), rect.height * 0.07f);
        }

        private static void Square(Painter2D painter, Vector2 c, float r)
        {
            painter.BeginPath();
            painter.MoveTo(c + new Vector2(-r, -r));
            painter.LineTo(c + new Vector2(r, -r));
            painter.LineTo(c + new Vector2(r, r));
            painter.LineTo(c + new Vector2(-r, r));
            painter.ClosePath();
            painter.Fill();
        }

        private static void Triangle(Painter2D painter, Vector2 c, float r)
        {
            painter.BeginPath();
            painter.MoveTo(c + new Vector2(0f, r));
            painter.LineTo(c + new Vector2(r * 0.87f, -r * 0.5f));
            painter.LineTo(c + new Vector2(-r * 0.87f, -r * 0.5f));
            painter.ClosePath();
            painter.Fill();
        }

        private static void Diamond(Painter2D painter, Vector2 c, float r)
        {
            painter.BeginPath();
            painter.MoveTo(c + new Vector2(0f, -r));
            painter.LineTo(c + new Vector2(r * 0.7f, 0f));
            painter.LineTo(c + new Vector2(0f, r));
            painter.LineTo(c + new Vector2(-r * 0.7f, 0f));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
