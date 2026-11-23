using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Тултип Beam у курсора: медиа, название, строка уровня и цены, описание «было → станет» и строка бонуса за
    /// максимальный уровень со звёздочкой.
    /// </summary>
    /// <remarks>
    /// Состав и порядок — тултип Макса на странице «3 Дерево» вайрфреймов (ГД-решения 2026-11-23/30, /31, /32).
    /// Тултип растёт от курсора вверх-вправо и прижимается к краю родителя, если не влезает. Медиа — живой мини-сим
    /// после фазы 8 (/26); до тех пор фигура или надпись «нет изображения». Строки бонуса нет, пока у узла нет таких
    /// данных: пустой текст бонуса прячет строку.
    /// </remarks>
    [UxmlElement]
    public partial class BeamTooltip : VisualElement
    {
        private const float CursorGap = 14f;
        private const string StarOnClass = "beam-tooltip__star--on";

        private readonly VisualElement _media;
        private readonly ShapeIcon _mediaIcon;
        private readonly Label _noImage;
        private readonly Label _name;
        private readonly Label _meta;
        private readonly Label _description;
        private readonly VisualElement _bonus;
        private readonly ShapeIcon _star;
        private readonly Label _bonusText;

        public BeamTooltip()
        {
            AddToClassList("beam-tooltip");
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;

            _media = Part<VisualElement>("media", "beam-tooltip__media");
            _mediaIcon = new ShapeIcon { name = "media-icon", Shape = IconShape.Diamond, Thickness = 5f };
            _mediaIcon.AddToClassList("beam-tooltip__media-icon");
            _media.Add(_mediaIcon);
            _noImage = new Label { name = "no-image", pickingMode = PickingMode.Ignore };
            _noImage.AddToClassList("beam-tooltip__no-image");
            _media.Add(_noImage);

            _name = Part<Label>("name", "beam-tooltip__name");
            _meta = Part<Label>("meta", "beam-tooltip__meta");
            _description = Part<Label>("description", "beam-tooltip__description");
            _bonus = Part<VisualElement>("bonus", "beam-tooltip__bonus");
            _star = new ShapeIcon { name = "star", Shape = IconShape.Star, Filled = true };
            _star.AddToClassList("beam-tooltip__star");
            _bonus.Add(_star);
            _bonusText = new Label { name = "bonus-text", pickingMode = PickingMode.Ignore };
            _bonusText.AddToClassList("beam-tooltip__bonus-text");
            _bonus.Add(_bonusText);

            SetMedia(IconShape.Diamond, string.Empty);
            SetBonus(string.Empty, false);
            Hide();
        }

        /// <summary>Виден ли тултип.</summary>
        public bool Shown => style.display != DisplayStyle.None;

        /// <summary>Медиа — фигура; пустая подпись <paramref name="noImageText"/> показывает фигуру.</summary>
        /// <param name="shape">Фигура-заглушка медиа.</param>
        /// <param name="noImageText">Текст «нет изображения»; непустой прячет фигуру.</param>
        public void SetMedia(IconShape shape, string noImageText)
        {
            _mediaIcon.Shape = shape;
            bool noImage = !string.IsNullOrEmpty(noImageText);
            _noImage.text = noImageText ?? string.Empty;
            _noImage.style.display = noImage ? DisplayStyle.Flex : DisplayStyle.None;
            _mediaIcon.style.display = noImage ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Название, строка «Ур. II / V · Цена 120» и описание (уже в нужном регистре).</summary>
        public void SetText(string title, string meta, string description)
        {
            _name.text = title;
            _meta.text = meta ?? string.Empty;
            _meta.style.display = string.IsNullOrEmpty(meta) ? DisplayStyle.None : DisplayStyle.Flex;
            _description.text = description ?? string.Empty;
            _description.style.display = string.IsNullOrEmpty(description) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Строка бонуса за максимальный уровень; пустой текст прячет строку.</summary>
        /// <param name="text">Бонус.</param>
        /// <param name="earned">Узел прокачан до конца: звёздочка горит.</param>
        public void SetBonus(string text, bool earned)
        {
            _bonusText.text = text ?? string.Empty;
            _bonus.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            _star.EnableInClassList(StarOnClass, earned);
            EnableInClassList("beam-tooltip--earned", earned);
        }

        /// <summary>Показывает тултип у точки курсора в координатах родителя: растёт вверх-вправо.</summary>
        public void ShowAt(Vector2 cursor)
        {
            style.display = DisplayStyle.Flex;
            Place(cursor);
        }

        /// <summary>Двигает показанный тултип за курсором.</summary>
        public void Follow(Vector2 cursor)
        {
            if (Shown) Place(cursor);
        }

        public void Hide() => style.display = DisplayStyle.None;

        private void Place(Vector2 cursor)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            Rect bounds = parent != null ? parent.contentRect : new Rect(0f, 0f, float.MaxValue, float.MaxValue);
            if (float.IsNaN(width)) width = 0f;
            if (float.IsNaN(height)) height = 0f;

            // Вверх-вправо от курсора; не влезает — зеркалится на другую сторону, и в конце прижимается к краю.
            float x = cursor.x + CursorGap;
            if (x + width > bounds.xMax) x = cursor.x - CursorGap - width;
            float y = cursor.y - CursorGap - height;
            if (y < bounds.yMin) y = cursor.y + CursorGap;
            style.left = Mathf.Clamp(x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - width));
            style.top = Mathf.Clamp(y, bounds.yMin, Mathf.Max(bounds.yMin, bounds.yMax - height));
        }

        private T Part<T>(string partName, string className) where T : VisualElement, new()
        {
            var part = new T { name = partName, pickingMode = PickingMode.Ignore };
            part.AddToClassList(className);
            Add(part);
            return part;
        }
    }
}
