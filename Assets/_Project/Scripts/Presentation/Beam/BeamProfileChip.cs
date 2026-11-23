using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Чип профиля слева снизу по рефу Heat: квадрат акцентом с силуэтом и плашка с текущим слотом.</summary>
    /// <remarks>Вид — реф <c>heat-01-home</c>, «Profile Name»; у нас вместо профиля — слот сохранения (ГД-решение 2026-11-23/35).</remarks>
    [UxmlElement]
    public partial class BeamProfileChip : VisualElement
    {
        private readonly Label _label;

        public BeamProfileChip()
        {
            AddToClassList("beam-profile");
            pickingMode = PickingMode.Ignore;
            var badge = new VisualElement { name = "badge", pickingMode = PickingMode.Ignore };
            badge.AddToClassList("beam-profile__badge");
            var icon = new BeamGlyph { Glyph = Glyph.Profile };
            icon.AddToClassList("beam-profile__icon");
            badge.Add(icon);
            Add(badge);
            _label = new Label { name = "label", pickingMode = PickingMode.Ignore };
            _label.AddToClassList("beam-profile__label");
            Add(_label);
        }

        /// <summary>Текст чипа; пустой прячет чип.</summary>
        public void SetText(string text)
        {
            _label.text = text ?? string.Empty;
            style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
