using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>Мелкие фабрики элементов UI Toolkit, общие для экранов меты.</summary>
    internal static class Ui
    {
        /// <summary>Класс, прячущий элемент из раскладки.</summary>
        public const string Hidden = "battle-hidden";

        /// <summary>Полноэкранный корень экрана, скрытый до показа.</summary>
        public static VisualElement Screen(VisualElement parent, string name, string className)
        {
            var root = new VisualElement { name = name };
            root.AddToClassList("screen");
            root.AddToClassList(className);
            root.AddToClassList(Hidden);
            parent.Add(root);
            return root;
        }

        public static Label Label(VisualElement parent, string name, string className)
        {
            var label = new Label { name = name };
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        public static VisualElement Box(VisualElement parent, string className)
        {
            var box = new VisualElement();
            box.AddToClassList(className);
            parent.Add(box);
            return box;
        }

        /// <summary>Кнопка, слушающая <see cref="ClickEvent"/>: такое нажатие воспроизводится из редактора.</summary>
        public static Button Button(VisualElement parent, string name, string className, EventCallback<ClickEvent> onClick)
        {
            var button = new Button { name = name };
            button.AddToClassList(className);
            button.RegisterCallback(onClick);
            parent.Add(button);
            return button;
        }

        public static void SetVisible(VisualElement element, bool visible) => element.EnableInClassList(Hidden, !visible);
    }
}
