using LitMotion;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Плитка Beam по рефу Heat: картинка во весь размер, рамка, затенение снизу, иконка и крупный заголовок слева
    /// снизу, строка подписи под ним.
    /// </summary>
    /// <remarks>
    /// Из плиток собраны главное меню, хаб и меню паузы (ГД-решения 2026-11-23/27, /29, /32), вид — реф
    /// <c>heat-01-home</c> (/35). Картинка без назначенной текстуры — картинка-алерт (<see cref="BeamImage"/>). Высоту и
    /// место задаёт раскладка экрана. Выбранная плитка — толстая рамка акцентом; выключенная — блеклая, но видна (/27).
    /// Плитка без картинки (кнопки паузы) ставит заголовок по центру. Под курсором по плитке пробегает косой блик
    /// (ГД-решение 2026-11-27/1); у выключенной — нет.
    /// </remarks>
    [UxmlElement]
    public partial class BeamTile : BeamPressable
    {
        private readonly BeamImage _image;
        private readonly VisualElement _shade;
        private readonly BeamGlyph _glyph;
        private readonly Label _title;
        private readonly Label _caption;
        private readonly VisualElement _shine;
        private MotionHandle _shineMotion;
        private bool _hasImage;
        private bool _hasGlyph;

        public BeamTile()
        {
            AddToClassList("beam-tile");
            _image = new BeamImage { name = "image" };
            _image.AddToClassList("beam-tile__image");
            Add(_image);
            _shade = new VisualElement { name = "shade", pickingMode = PickingMode.Ignore };
            _shade.AddToClassList("beam-tile__shade");
            Add(_shade);

            var content = new VisualElement { name = "content", pickingMode = PickingMode.Ignore };
            content.AddToClassList("beam-tile__content");
            _glyph = new BeamGlyph { name = "glyph" };
            _glyph.AddToClassList("beam-tile__glyph");
            content.Add(_glyph);
            var text = new VisualElement { name = "text", pickingMode = PickingMode.Ignore };
            text.AddToClassList("beam-tile__text");
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("beam-tile__title");
            text.Add(_title);
            _caption = new Label { name = "caption", pickingMode = PickingMode.Ignore };
            _caption.AddToClassList("beam-tile__caption");
            text.Add(_caption);
            content.Add(text);
            Add(content);

            _shine = new VisualElement { name = "shine", pickingMode = PickingMode.Ignore };
            _shine.AddToClassList("beam-tile__shine");
            Add(_shine);
            RegisterCallback<PointerEnterEvent>(_ => Shine());

            HasImage = true;
            HasGlyph = false;
            Caption = string.Empty;
        }

        /// <summary>Косой блик пробегает по плитке слева направо.</summary>
        private void Shine()
        {
            if (!Available) return;

            if (_shineMotion.IsActive()) _shineMotion.Cancel();
            _shineMotion = LMotion.Create(-0.4f, 1.3f, 0.45f)
                .WithEase(Ease.OutQuad)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .Bind(x => _shine.style.left = Length.Percent(x * 100f));
        }

        /// <summary>Плитка с картинкой во весь фон (по умолчанию — да: пустой слот показывает картинку-алерт).</summary>
        [UxmlAttribute("has-image")]
        public bool HasImage
        {
            get => _hasImage;
            set
            {
                _hasImage = value;
                _image.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                _shade.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                EnableInClassList("beam-tile--image", value);
                EnableInClassList("beam-tile--plain", !value);
            }
        }

        /// <summary>Иконка слева от заголовка.</summary>
        [UxmlAttribute]
        public Glyph Glyph
        {
            get => _glyph.Glyph;
            set
            {
                _glyph.Glyph = value;
                HasGlyph = true;
            }
        }

        /// <summary>Показывать ли иконку.</summary>
        [UxmlAttribute("has-glyph")]
        public bool HasGlyph
        {
            get => _hasGlyph;
            set
            {
                _hasGlyph = value;
                _glyph.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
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

        /// <summary>Своя картинка плитки; <c>null</c> — картинка-алерт.</summary>
        public void SetImage(Texture2D texture) => _image.SetImage(texture);
    }
}
