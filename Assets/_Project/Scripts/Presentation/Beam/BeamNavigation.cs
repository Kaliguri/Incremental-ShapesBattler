using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Навигация стрелками по нажимаемым элементам экрана: выбор переходит к ближайшему соседу в сторону стрелки,
    /// Enter нажимает выбранный.
    /// </summary>
    /// <remarks>
    /// Соседи ищутся по раскладке на экране, а не по порядку в списке: плитки меню и хаба стоят сеткой разной высоты,
    /// и «вниз» должно вести к плитке под этой, а не к следующей по счёту. Курсор тоже переносит выбор, чтобы стрелки
    /// продолжали с того места, куда игрок смотрит.
    /// </remarks>
    public sealed class BeamNavigation
    {
        private readonly List<BeamPressable> _items = new List<BeamPressable>();
        private BeamPressable _selected;

        /// <summary>Выбор перешёл на другой элемент.</summary>
        public event System.Action<BeamPressable> SelectionChanged;

        /// <summary>Выбранный элемент; <c>null</c> — ничего не выбрано.</summary>
        public BeamPressable Selected => _selected;

        /// <summary>Добавляет элемент в обход.</summary>
        public BeamNavigation Add(BeamPressable item)
        {
            _items.Add(item);
            item.Hovered += Select;
            return this;
        }

        /// <summary>Ставит выбор на элемент.</summary>
        public void Select(BeamPressable item)
        {
            if (_selected == item) return;

            if (_selected != null) _selected.SetSelected(false);
            _selected = item;
            if (_selected != null) _selected.SetSelected(true);
            SelectionChanged?.Invoke(_selected);
        }

        /// <summary>Сдвигает выбор к ближайшему доступному соседу в сторону <paramref name="direction"/> (y вниз).</summary>
        public void Move(Vector2 direction)
        {
            if (_selected == null)
            {
                Select(FirstUsable());
                return;
            }

            Vector2 from = _selected.worldBound.center;
            BeamPressable best = null;
            float bestScore = float.MaxValue;
            foreach (BeamPressable item in _items)
            {
                if (item == _selected || !Usable(item)) continue;

                Vector2 delta = item.worldBound.center - from;
                float along = Vector2.Dot(delta, direction);
                if (along <= 1f) continue;

                // Отклонение вбок штрафуется вдвое: «вправо» ведёт в соседнюю колонку, а не по диагонали в дальний угол.
                float across = Mathf.Abs(direction.x * delta.y - direction.y * delta.x);
                float score = along + across * 2f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            if (best != null) Select(best);
        }

        /// <summary>Нажимает выбранный элемент.</summary>
        public void PressSelected()
        {
            if (_selected != null) _selected.Press();
        }

        private BeamPressable FirstUsable()
        {
            foreach (BeamPressable item in _items)
            {
                if (Usable(item)) return item;
            }

            return null;
        }

        private static bool Usable(BeamPressable item) => item.Available && item.resolvedStyle.display != DisplayStyle.None && item.panel != null;
    }
}
