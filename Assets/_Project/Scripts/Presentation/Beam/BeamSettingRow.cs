using System;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Строка настроек Beam: подпись слева, контрол справа; строка под курсором подсвечена рамкой.
    /// </summary>
    /// <remarks>
    /// Контрол кладётся в строку детьми UXML: <see cref="contentContainer"/> — правый слот. Описание строки для
    /// превью-панели живёт у экрана: строка сообщает только, что курсор на ней.
    /// </remarks>
    [UxmlElement]
    public partial class BeamSettingRow : VisualElement
    {
        private const string FocusClass = "beam-row--focus";

        private readonly Label _label;
        private readonly VisualElement _slot;

        public BeamSettingRow()
        {
            AddToClassList("beam-row");
            _label = new Label { name = "label" };
            _label.AddToClassList("beam-row__label");
            hierarchy.Add(_label);
            _slot = new VisualElement { name = "control" };
            _slot.AddToClassList("beam-row__control");
            hierarchy.Add(_slot);

            RegisterCallback<PointerEnterEvent>(_ => Hovered?.Invoke(this));
            RegisterCallback<PointerLeaveEvent>(_ => Left?.Invoke(this));
        }

        /// <summary>Курсор вошёл на строку.</summary>
        public event Action<BeamSettingRow> Hovered;

        /// <summary>Курсор ушёл со строки.</summary>
        public event Action<BeamSettingRow> Left;

        public override VisualElement contentContainer => _slot;

        /// <summary>Подпись (уже в нужном регистре).</summary>
        public string Label
        {
            get => _label.text;
            set => _label.text = value;
        }

        /// <summary>Подсвечивает строку как текущую.</summary>
        public void SetFocused(bool focused) => EnableInClassList(FocusClass, focused);
    }
}
