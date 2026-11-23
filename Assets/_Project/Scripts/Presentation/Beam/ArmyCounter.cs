using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Счётчик армии для HUD: крупное «1 ПРОТИВ 2 340» и строка под ним.</summary>
    /// <remarks>Место — центр сверху (ГД-решение 2026-11-23/29); HUD собирается в фазе 8 (/33).</remarks>
    [UxmlElement]
    public partial class ArmyCounter : VisualElement
    {
        private readonly Label _headline;
        private readonly Label _caption;

        public ArmyCounter()
        {
            AddToClassList("army-counter");
            pickingMode = PickingMode.Ignore;
            _headline = new Label { name = "headline", pickingMode = PickingMode.Ignore };
            _headline.AddToClassList("army-counter__headline");
            Add(_headline);
            _caption = new Label { name = "caption", pickingMode = PickingMode.Ignore };
            _caption.AddToClassList("army-counter__caption");
            Add(_caption);
            SetCaption(string.Empty);
        }

        /// <summary>Главная строка (уже собранная и в нужном регистре).</summary>
        public void SetHeadline(string text) => _headline.text = text;

        /// <summary>Строка под счётчиком; пустая прячется.</summary>
        public void SetCaption(string text)
        {
            _caption.text = text ?? string.Empty;
            _caption.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
