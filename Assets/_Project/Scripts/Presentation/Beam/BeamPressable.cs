using System;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Основа нажимаемых компонентов Beam: клик мышью, подсветка «выбран» для навигации стрелками и выключенное
    /// состояние, которое остаётся видимым.
    /// </summary>
    /// <remarks>
    /// Выбор стрелками ведёт <see cref="BeamNavigation"/>, а не фокус UI Toolkit: Enter уже занят хоткей-баром, и
    /// фокусная навигация нажала бы элемент второй раз. Выключенный элемент не нажимается, но виден: недоступная
    /// «Продолжить» остаётся на месте в стиле disabled (ГД-решение 2026-11-23/27).
    /// </remarks>
    public abstract class BeamPressable : VisualElement
    {
        /// <summary>Класс выбранного стрелками или курсором элемента.</summary>
        public const string SelectedClass = "beam-pressable--selected";

        /// <summary>Класс выключенного элемента.</summary>
        public const string DisabledClass = "beam-pressable--disabled";

        private bool _available = true;

        protected BeamPressable()
        {
            AddToClassList("beam-pressable");
            // Клик гасится здесь: нажимаемый внутри нажимаемого («Delete» в карточке слота) не нажимает и внешний.
            RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                Press();
            });
            RegisterCallback<PointerEnterEvent>(_ => Hovered?.Invoke(this));
            // Отклик «зажато» до отпускания (ГД-решение 2026-11-25/1); выключенный элемент не утапливается.
            PressFeedback.Attach(this, () => _available);
        }

        /// <summary>Игрок нажал элемент.</summary>
        public event Action Clicked;

        /// <summary>Курсор вошёл на элемент: навигация переносит выбор сюда.</summary>
        public event Action<BeamPressable> Hovered;

        /// <summary>Можно ли нажать.</summary>
        public bool Available
        {
            get => _available;
            set
            {
                _available = value;
                EnableInClassList(DisabledClass, !value);
            }
        }

        /// <summary>Отмечает элемент выбранным.</summary>
        public void SetSelected(bool selected) => EnableInClassList(SelectedClass, selected);

        /// <summary>Нажатие кодом: то же, что клик. Выключенный и спрятанный элемент не нажимается.</summary>
        public void Press()
        {
            if (!_available || resolvedStyle.display == DisplayStyle.None) return;

            Clicked?.Invoke();
        }
    }
}
