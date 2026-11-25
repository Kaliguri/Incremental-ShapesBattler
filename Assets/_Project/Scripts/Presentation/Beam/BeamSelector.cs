using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Селектор Beam «‹ значение ›» с полоской точек под значением: листает закрытый список вариантов по кругу.
    /// </summary>
    /// <remarks>
    /// Строка настроек с селектором — часть языка Beam (ГД-решение 2026-11-23/4). Кнопки слушают
    /// <see cref="ClickEvent"/>, как остальной UI меты: такое нажатие воспроизводится из редактора.
    /// </remarks>
    [UxmlElement]
    public partial class BeamSelector : VisualElement
    {
        private const string DotClass = "beam-selector__dot";
        private const string DotOnClass = "beam-selector__dot--on";

        private readonly Label _value;
        private readonly VisualElement _dots;
        private readonly List<string> _choices = new List<string>();
        private int _index;

        public BeamSelector()
        {
            AddToClassList("beam-selector");

            var previous = new Button { name = "previous", text = "‹" };
            previous.AddToClassList("beam-selector__arrow");
            previous.RegisterCallback<ClickEvent>(_ => Step(-1));
            PressFeedback.Attach(previous);
            Add(previous);

            var middle = new VisualElement();
            middle.AddToClassList("beam-selector__middle");
            _value = new Label();
            _value.AddToClassList("beam-selector__value");
            middle.Add(_value);
            _dots = new VisualElement();
            _dots.AddToClassList("beam-selector__dots");
            middle.Add(_dots);
            Add(middle);

            var next = new Button { name = "next", text = "›" };
            next.AddToClassList("beam-selector__arrow");
            next.RegisterCallback<ClickEvent>(_ => Step(1));
            PressFeedback.Attach(next);
            Add(next);
        }

        /// <summary>Игрок перелистнул значение; аргумент — новый индекс.</summary>
        public event Action<int> IndexChanged;

        /// <summary>Индекс выбранного варианта; −1 — список пуст.</summary>
        public int Index => _choices.Count == 0 ? -1 : _index;

        /// <summary>Подменяет варианты (уже в нужном регистре), сохраняя индекс, если он в пределах.</summary>
        public void SetChoices(IReadOnlyList<string> choices)
        {
            _choices.Clear();
            for (int i = 0; i < choices.Count; i++) _choices.Add(choices[i]);

            _dots.Clear();
            // Точки — подсказка «сколько ещё вариантов»; на длинном списке (разрешения) они только шумят.
            if (_choices.Count > 1 && _choices.Count <= 8)
            {
                for (int i = 0; i < _choices.Count; i++)
                {
                    var dot = new VisualElement();
                    dot.AddToClassList(DotClass);
                    _dots.Add(dot);
                }
            }

            SetIndexWithoutNotify(Math.Min(_index, Math.Max(0, _choices.Count - 1)));
        }

        /// <summary>Ставит индекс без события: экран отражает сохранённое значение.</summary>
        public void SetIndexWithoutNotify(int index)
        {
            _index = _choices.Count == 0 ? 0 : Math.Max(0, Math.Min(index, _choices.Count - 1));
            _value.text = _choices.Count == 0 ? string.Empty : _choices[_index];
            for (int i = 0; i < _dots.childCount; i++) _dots[i].EnableInClassList(DotOnClass, i == _index);
        }

        private void Step(int direction)
        {
            if (_choices.Count < 2) return;

            SetIndexWithoutNotify((_index + direction + _choices.Count) % _choices.Count);
            IndexChanged?.Invoke(_index);
        }
    }
}
