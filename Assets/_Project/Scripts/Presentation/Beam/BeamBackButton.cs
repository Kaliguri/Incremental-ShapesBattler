using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Кнопка «Back» Beam: стрелка назад и подпись на стекле в рамке; выбранная — рамка и стрелка акцентом.</summary>
    /// <remarks>
    /// Один компонент на все экраны, где есть возврат кнопкой: выбор слота и дерево (ГД-решение 2026-11-23/36). Esc на
    /// хоткей-баре делает то же самое: кнопка — для мыши.
    /// </remarks>
    [UxmlElement]
    public partial class BeamBackButton : BeamPressable
    {
        private readonly Label _label;

        public BeamBackButton()
        {
            AddToClassList("beam-back");
            var glyph = new BeamGlyph { name = "glyph", Glyph = Glyph.Back };
            glyph.AddToClassList("beam-back__glyph");
            Add(glyph);
            _label = new Label { name = "label", pickingMode = PickingMode.Ignore };
            _label.AddToClassList("beam-back__label");
            Add(_label);
        }

        /// <summary>Подпись (уже в нужном регистре).</summary>
        public string Text
        {
            get => _label.text;
            set => _label.text = value;
        }
    }
}
