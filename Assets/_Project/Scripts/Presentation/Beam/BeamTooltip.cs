using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Как читается строка цены тултипа.</summary>
    public enum TooltipPrice
    {
        /// <summary>Строки цены нет: корень, узел «скоро».</summary>
        Hidden = 0,

        /// <summary>Золота хватает: значение акцентом.</summary>
        Affordable = 1,

        /// <summary>Золота не хватает: значение приглушено (без красного, ГД-решение 2026-11-25/2).</summary>
        Short = 2,

        /// <summary>Узел заперт предком: значение приглушено.</summary>
        Locked = 3,

        /// <summary>Вкачан до конца: вместо цены «MAX».</summary>
        Max = 4,
    }

    /// <summary>
    /// Тултип Beam у курсора: медиа, название, строка уровня с делениями, строка статуса, описание «было → станет»,
    /// строка бонуса за максимальный уровень со звёздочкой и последней — строка цены с монетой.
    /// </summary>
    /// <remarks>
    /// Состав — тултип Макса на странице «3 Дерево» вайрфреймов (ГД-решения 2026-11-23/30–/32), читаемость уровня и
    /// цены — по рефам <c>gdd/70-gamefeel-art/refs/skill-trees/</c> (ГД-решение 2026-11-25/1): «Level 2/5» с
    /// делениями, цена отдельной строкой «есть / нужно»: янтарём, если хватает, серым — если нет (2026-11-25/2).
    /// Фон сплошной. Медиа показывается, только если
    /// экран попросил: блок под мини-сим держат узлы, у которых он запланирован; до мини-сима там картинка-алерт.
    /// Новое значение в «было → станет» красится акцентом через rich text: цвет берётся из USS-свойства
    /// <c>--tooltip-accent</c>, поэтому смена палитры перекрашивает и его. Тултип растёт от курсора вверх-вправо и
    /// прижимается к краю родителя, если не влезает.
    /// </remarks>
    [UxmlElement]
    public partial class BeamTooltip : VisualElement
    {
        private const float CursorGap = 14f;
        private const string StarOnClass = "beam-tooltip__star--on";

        private static readonly CustomStyleProperty<Color> AccentProperty = new CustomStyleProperty<Color>("--tooltip-accent");

        private static readonly string[] PriceClasses =
        {
            "beam-tooltip--price-hidden", "beam-tooltip--price-ok", "beam-tooltip--price-short", "beam-tooltip--price-locked",
            "beam-tooltip--price-max",
        };

        private readonly VisualElement _media;
        private readonly BeamImage _mediaImage;
        private readonly Label _name;
        private readonly VisualElement _level;
        private readonly Label _levelText;
        private readonly VisualElement _segments;
        private readonly Label _status;
        private readonly Label _description;
        private readonly VisualElement _price;
        private readonly Label _priceLabel;
        private readonly ShapeIcon _coin;
        private readonly Label _priceValue;
        private readonly VisualElement _bonus;
        private readonly ShapeIcon _star;
        private readonly Label _bonusText;
        private readonly StringBuilder _builder = new StringBuilder();
        private Vector2 _cursor;
        private Color _accent = Color.white;
        private string _before;
        private string _after;
        private string _delta;

        public BeamTooltip()
        {
            AddToClassList("beam-tooltip");
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;

            _media = Part<VisualElement>("media", "beam-tooltip__media", this);
            _mediaImage = new BeamImage { name = "media-image" };
            _mediaImage.AddToClassList("beam-tile__image");
            _media.Add(_mediaImage);

            _name = Part<Label>("name", "beam-tooltip__name", this);

            _level = Part<VisualElement>("level", "beam-tooltip__level", this);
            _levelText = Part<Label>("level-text", "beam-tooltip__level-text", _level);
            _segments = Part<VisualElement>("segments", "beam-tooltip__segments", _level);

            _status = Part<Label>("status", "beam-tooltip__status", this);
            _description = Part<Label>("description", "beam-tooltip__description", this);
            _description.enableRichText = true;

            _bonus = Part<VisualElement>("bonus", "beam-tooltip__bonus", this);
            _star = new ShapeIcon { name = "star", Shape = IconShape.Star, Filled = true };
            _star.AddToClassList("beam-tooltip__star");
            _bonus.Add(_star);
            _bonusText = Part<Label>("bonus-text", "beam-tooltip__bonus-text", _bonus);

            // Цена — всегда последней строкой, бонус за максимум над ней (ГД-решение 2026-11-25/2).
            _price = Part<VisualElement>("price", "beam-tooltip__price", this);
            _priceLabel = Part<Label>("price-label", "beam-tooltip__price-label", _price);
            _coin = new ShapeIcon { name = "coin", Shape = IconShape.Circle, Filled = true };
            _coin.AddToClassList("beam-tooltip__coin");
            _price.Add(_coin);
            _priceValue = Part<Label>("price-value", "beam-tooltip__price-value", _price);


            SetMedia(false, null);
            SetLevel(string.Empty, 0, 0);
            SetPrice(string.Empty, string.Empty, TooltipPrice.Hidden);
            SetBonus(string.Empty, false);
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
            // Размер известен только после раскладки: первый показ ставится заново, когда он посчитан.
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (Shown) Place(_cursor);
            });
            Hide();
        }

        /// <summary>Виден ли тултип.</summary>
        public bool Shown => style.display != DisplayStyle.None;

        /// <summary>
        /// Блок медиа: показывается, только если у узла запланирован мини-сим; <c>image</c> <c>null</c> — картинка-алерт
        /// до мини-сима (ГД-решения 2026-11-23/35, 2026-11-25/1).
        /// </summary>
        public void SetMedia(bool shown, Texture2D image)
        {
            _media.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            _mediaImage.SetImage(image);
        }

        /// <summary>Название и строка статуса («Сначала купите предыдущий узел»); пустой статус прячет строку.</summary>
        public void SetText(string title, string status)
        {
            _name.text = title;
            Show(_status, status);
        }

        /// <summary>Строка уровня «Level 2/5» и деления по числу уровней; <paramref name="max"/> 0 прячет строку.</summary>
        public void SetLevel(string text, int level, int max)
        {
            _level.style.display = max > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _levelText.text = text ?? string.Empty;

            while (_segments.childCount < max)
            {
                var segment = new VisualElement { pickingMode = PickingMode.Ignore };
                segment.AddToClassList("beam-tooltip__segment");
                _segments.Add(segment);
            }

            for (int i = 0; i < _segments.childCount; i++)
            {
                VisualElement segment = _segments[i];
                segment.style.display = i < max ? DisplayStyle.Flex : DisplayStyle.None;
                segment.EnableInClassList("beam-tooltip__segment--on", i < level);
            }
        }

        /// <summary>
        /// Описание «было → станет (+дельта)»: новое значение акцентом. Только <paramref name="after"/> — то, что даст
        /// первый уровень (акцентом); только <paramref name="before"/> — текущее, без перемены.
        /// </summary>
        public void SetChange(string before, string after, string delta)
        {
            _before = before;
            _after = after;
            _delta = delta;
            ComposeChange();
        }

        /// <summary>Строка цены: подпись, значение «есть / нужно» и как его читать.</summary>
        public void SetPrice(string label, string value, TooltipPrice state)
        {
            _price.style.display = state == TooltipPrice.Hidden ? DisplayStyle.None : DisplayStyle.Flex;
            _priceLabel.text = label ?? string.Empty;
            _priceValue.text = value ?? string.Empty;
            _coin.style.display = state == TooltipPrice.Max ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < PriceClasses.Length; i++) EnableInClassList(PriceClasses[i], i == (int)state);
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

        private void OnStyleResolved(CustomStyleResolvedEvent evt)
        {
            if (!evt.customStyle.TryGetValue(AccentProperty, out Color accent)) return;

            _accent = accent;
            ComposeChange();
        }

        private void ComposeChange()
        {
            bool hasBefore = !string.IsNullOrEmpty(_before);
            bool hasAfter = !string.IsNullOrEmpty(_after);
            _builder.Clear();
            if (hasBefore) _builder.Append(_before);
            if (hasBefore && hasAfter) _builder.Append(" → ");
            if (hasAfter) _builder.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(_accent)).Append('>').Append(_after).Append("</color>");
            if (hasAfter && !string.IsNullOrEmpty(_delta)) _builder.Append(" (").Append(_delta).Append(')');
            Show(_description, _builder.ToString());
        }

        private static void Show(Label label, string text)
        {
            label.text = text ?? string.Empty;
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void Place(Vector2 cursor)
        {
            _cursor = cursor;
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

        private static T Part<T>(string partName, string className, VisualElement host) where T : VisualElement, new()
        {
            var part = new T { name = partName, pickingMode = PickingMode.Ignore };
            part.AddToClassList(className);
            host.Add(part);
            return part;
        }
    }
}
