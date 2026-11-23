using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Вид кнопки Beam.</summary>
    public enum ButtonVariant
    {
        /// <summary>Контур акцентом.</summary>
        Outline = 0,

        /// <summary>Заливка акцентом: главное действие экрана.</summary>
        Primary = 1,

        /// <summary>Контур цветом опасности: удаление, отказ.</summary>
        Danger = 2,
    }

    /// <summary>Кнопка Beam: подпись капсом в контуре или на заливке акцентом.</summary>
    [UxmlElement]
    public partial class BeamButton : BeamPressable
    {
        private readonly Label _label;
        private ButtonVariant _variant;

        public BeamButton()
        {
            AddToClassList("beam-button");
            _label = new Label { name = "label", pickingMode = PickingMode.Ignore };
            _label.AddToClassList("beam-button__label");
            Add(_label);
        }

        /// <summary>Вид кнопки.</summary>
        [UxmlAttribute]
        public ButtonVariant Variant
        {
            get => _variant;
            set
            {
                _variant = value;
                EnableInClassList("beam-button--primary", value == ButtonVariant.Primary);
                EnableInClassList("beam-button--danger", value == ButtonVariant.Danger);
            }
        }

        /// <summary>Подпись (уже в нужном регистре).</summary>
        public string Text
        {
            get => _label.text;
            set => _label.text = value;
        }
    }
}
