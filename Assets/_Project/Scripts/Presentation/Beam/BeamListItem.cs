using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Строка списка Beam: номер слева, название и состояние справа; текущая строка залита акцентом.</summary>
    /// <remarks>Из таких строк собран список уровней хаба (ГД-решение 2026-11-23/27).</remarks>
    [UxmlElement]
    public partial class BeamListItem : BeamPressable
    {
        private readonly Label _number;
        private readonly Label _title;
        private readonly Label _state;

        public BeamListItem()
        {
            AddToClassList("beam-list-item");
            _number = Part("number", "beam-list-item__number");
            _title = Part("title", "beam-list-item__title");
            _state = Part("state", "beam-list-item__state");
        }

        /// <summary>Номер, название и состояние (уже в нужном регистре).</summary>
        public void SetText(string number, string title, string state)
        {
            _number.text = number;
            _title.text = title;
            _state.text = state ?? string.Empty;
        }

        /// <summary>Отмечает строку текущей.</summary>
        public void SetCurrent(bool current) => EnableInClassList("beam-list-item--current", current);

        /// <summary>Отмечает строку пройденной.</summary>
        public void SetDone(bool done) => EnableInClassList("beam-list-item--done", done);

        private Label Part(string partName, string className)
        {
            var label = new Label { name = partName, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            Add(label);
            return label;
        }
    }
}
