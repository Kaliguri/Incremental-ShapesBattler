using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Клетка навыка для HUD, 72 px: фигура или глиф навыка, заливка кулдауна снизу вверх и подпись клавиши.
    /// </summary>
    /// <remarks>
    /// Размер и состав — ГД-решение 2026-11-23/32, раскладка 1–4 над Q E R F — /19 и /30; HUD собирается в фазе 8
    /// (/33). Пустая клетка — слот под будущий навык: видна, но без фигуры.
    /// </remarks>
    [UxmlElement]
    public partial class SkillCell : VisualElement
    {
        private readonly ShapeIcon _icon;
        private readonly VisualElement _glyph;
        private readonly VisualElement _cooldown;
        private readonly Label _key;

        public SkillCell()
        {
            AddToClassList("skill-cell");
            _icon = new ShapeIcon { name = "icon", Shape = IconShape.Diamond, Thickness = 3f };
            _icon.AddToClassList("skill-cell__icon");
            Add(_icon);
            _glyph = new VisualElement { name = "glyph", pickingMode = PickingMode.Ignore };
            _glyph.AddToClassList("skill-cell__glyph");
            _glyph.style.display = DisplayStyle.None;
            Add(_glyph);
            _cooldown = new VisualElement { name = "cooldown", pickingMode = PickingMode.Ignore };
            _cooldown.AddToClassList("skill-cell__cooldown");
            Add(_cooldown);
            _key = new Label { name = "key", pickingMode = PickingMode.Ignore };
            _key.AddToClassList("skill-cell__key");
            Add(_key);
            SetCooldown(0f);
        }

        /// <summary>Подпись клавиши.</summary>
        [UxmlAttribute]
        public string Key
        {
            get => _key.text;
            set => _key.text = value;
        }

        /// <summary>Доля оставшегося кулдауна 0..1.</summary>
        public float Cooldown { get; private set; }

        /// <summary>Навык в клетке; <c>null</c> — пустой слот.</summary>
        public void SetSkill(IconShape? shape)
        {
            EnableInClassList("skill-cell--empty", shape == null);
            _glyph.style.display = DisplayStyle.None;
            _icon.style.display = shape == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (shape != null) _icon.Shape = shape.Value;
        }

        /// <summary>
        /// Навык в клетке глифом — той же иконкой, что у его узла в дереве; <c>null</c> — пустой слот.
        /// </summary>
        public void SetSkill(Texture2D glyph)
        {
            EnableInClassList("skill-cell--empty", glyph == null);
            _icon.style.display = DisplayStyle.None;
            _glyph.style.display = glyph == null ? DisplayStyle.None : DisplayStyle.Flex;
            _glyph.style.backgroundImage = glyph == null ? new StyleBackground(StyleKeyword.Null) : new StyleBackground(glyph);
        }

        /// <summary>Оставшаяся доля кулдауна: 1 — только что применён, 0 — готов.</summary>
        public void SetCooldown(float share)
        {
            Cooldown = Mathf.Clamp01(share);
            _cooldown.style.height = Length.Percent(Cooldown * 100f);
            EnableInClassList("skill-cell--ready", Cooldown <= 0f);
        }

        /// <summary>Не хватает ресурса на применение.</summary>
        public void SetStarved(bool starved) => EnableInClassList("skill-cell--starved", starved);
    }
}
