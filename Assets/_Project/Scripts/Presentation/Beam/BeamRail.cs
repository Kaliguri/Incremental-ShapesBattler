using System;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Куда ведёт пункт рейла.</summary>
    public enum RailDestination
    {
        Home = 0,
        Tree = 1,
        Settings = 2,
        Quit = 3,
    }

    /// <summary>
    /// Левый рейл Beam: фигуры-иконки разделов, текущий отмечен акцентом и полоской справа; выход — внизу.
    /// </summary>
    /// <remarks>
    /// Разделы — то, что есть в игре: главная, дерево, настройки, выход. Мультиплеер, магазин и соцблоки рефа
    /// выкинуты (ГД-решение 2026-11-23/4). Фигура раздела — <see cref="Icon"/>.
    /// </remarks>
    public sealed class BeamRail
    {
        private static readonly RailDestination[] Sections = { RailDestination.Home, RailDestination.Tree, RailDestination.Settings };

        /// <param name="container">Элемент с классом <c>beam-rail</c>.</param>
        /// <param name="current">Раздел, на котором стоит экран.</param>
        public BeamRail(VisualElement container, RailDestination current)
        {
            if (container == null) throw new ArgumentNullException(nameof(container));

            var group = new VisualElement();
            group.AddToClassList("beam-rail__group");
            container.Add(group);
            foreach (RailDestination section in Sections) AddItem(group, section, section == current);
            AddItem(container, RailDestination.Quit, false);
        }

        /// <summary>Игрок нажал пункт рейла.</summary>
        public event Action<RailDestination> Navigated;

        /// <summary>Фигура раздела: настройки — шестиугольник, как у рефа; выход — крест.</summary>
        public static IconShape Icon(RailDestination destination)
        {
            switch (destination)
            {
                case RailDestination.Home: return IconShape.Square;
                case RailDestination.Tree: return IconShape.Diamond;
                case RailDestination.Settings: return IconShape.Hexagon;
                case RailDestination.Quit: return IconShape.Cross;
                default: throw new ArgumentOutOfRangeException(nameof(destination), destination, "No icon for this rail item.");
            }
        }

        private void AddItem(VisualElement parent, RailDestination destination, bool active)
        {
            var item = new Button { name = $"rail-{destination.ToString().ToLowerInvariant()}" };
            item.AddToClassList("beam-rail__item");
            item.EnableInClassList("beam-rail__item--active", active);
            var icon = new ShapeIcon { Shape = Icon(destination), Filled = active };
            icon.AddToClassList("beam-rail__icon");
            item.Add(icon);
            item.RegisterCallback<ClickEvent>(_ => Navigated?.Invoke(destination));
            parent.Add(item);
        }
    }
}
