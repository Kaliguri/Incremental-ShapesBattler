using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Плитка Beam в духе Heat: прямоугольник с картинкой-заглушкой или без, заголовок и строка подписи снизу.
    /// </summary>
    /// <remarks>
    /// Из плиток собраны главное меню, хаб и меню паузы (ГД-решения 2026-11-23/27, /29, /32). Высоту и место задаёт
    /// раскладка экрана: плитка только заполняет то, что ей дали. Выбранная плитка — рамка и заливка заголовка
    /// акцентом, выключенная — пунктир без картинки.
    /// </remarks>
    [UxmlElement]
    public partial class BeamTile : BeamPressable
    {
        private readonly ArmyFormation _image;
        private readonly Label _title;
        private readonly Label _caption;
        private bool _hasImage;

        public BeamTile()
        {
            AddToClassList("beam-tile");
            _image = new ArmyFormation { name = "image" };
            _image.AddToClassList("beam-tile__image");
            Add(_image);

            var text = new VisualElement { name = "text", pickingMode = PickingMode.Ignore };
            text.AddToClassList("beam-tile__text");
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("beam-tile__title");
            text.Add(_title);
            _caption = new Label { name = "caption", pickingMode = PickingMode.Ignore };
            _caption.AddToClassList("beam-tile__caption");
            text.Add(_caption);
            Add(text);

            HasImage = false;
            Caption = string.Empty;
        }

        /// <summary>Плитка с картинкой-заглушкой во весь фон.</summary>
        [UxmlAttribute("has-image")]
        public bool HasImage
        {
            get => _hasImage;
            set
            {
                _hasImage = value;
                _image.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                EnableInClassList("beam-tile--image", value);
            }
        }

        /// <summary>Заголовок (уже в нужном регистре).</summary>
        public string Title
        {
            get => _title.text;
            set => _title.text = value;
        }

        /// <summary>Строка под заголовком; пустая прячется.</summary>
        public string Caption
        {
            get => _caption.text;
            set
            {
                _caption.text = value ?? string.Empty;
                _caption.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }
}
