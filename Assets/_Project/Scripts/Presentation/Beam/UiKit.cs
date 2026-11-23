using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Набор UI на языке Beam: стили (тема, компоненты, раскладки экранов) и UXML экранов меты.
    /// </summary>
    /// <remarks>
    /// Один ассет вместо россыпи полей в сцене: экраны получают его инъекцией и клонируют свою раскладку, а сцена
    /// держит одну ссылку. Пустой слот — ошибка авторинга: стили проверяются при старте
    /// (<see cref="ValidateStyles"/>), раскладка — когда экран её клонирует.
    /// </remarks>
    [CreateAssetMenu(menuName = "ShapesBattler/UI Kit", fileName = "UiKit")]
    public sealed class UiKit : ScriptableObject
    {
        [Tooltip("Палитры тёмной и светлой темы (UI/Beam/Theme.uss).")]
        [SerializeField] private StyleSheet _theme;

        [Tooltip("Компоненты языка Beam (UI/Beam/Beam.uss).")]
        [SerializeField] private StyleSheet _components;

        [Tooltip("Раскладки экранов меты (UI/Beam/Screens.uss).")]
        [SerializeField] private StyleSheet _screens;

        [Tooltip("Главное меню: раскладка Reach, список слева.")]
        [SerializeField] private VisualTreeAsset _menu;

        [Tooltip("Настройки: рейл, вкладки через слэш, строки, превью-панель.")]
        [SerializeField] private VisualTreeAsset _settings;

        [Tooltip("Дерево прокачки: рейл, холст, панель узла.")]
        [SerializeField] private VisualTreeAsset _tree;

        [Tooltip("Итоги попытки: карточка поверх замершей арены.")]
        [SerializeField] private VisualTreeAsset _results;

        [Tooltip("Диалог подтверждения.")]
        [SerializeField] private VisualTreeAsset _dialog;

        [Tooltip("Выбор сохранения: три слота-карточки.")]
        [SerializeField] private VisualTreeAsset _slots;

        public StyleSheet Theme => _theme;
        public StyleSheet Components => _components;
        public StyleSheet Screens => _screens;
        public VisualTreeAsset Menu => _menu;
        public VisualTreeAsset Settings => _settings;
        public VisualTreeAsset Tree => _tree;
        public VisualTreeAsset Results => _results;
        public VisualTreeAsset Dialog => _dialog;
        public VisualTreeAsset Slots => _slots;

        /// <summary>Падает на первом пустом слоте стилей; раскладку проверяет экран, который её клонирует.</summary>
        public void ValidateStyles()
        {
            Require(_theme, nameof(Theme));
            Require(_components, nameof(Components));
            Require(_screens, nameof(Screens));
        }

        /// <summary>Клонирует раскладку в <paramref name="parent"/> и возвращает её корень по имени.</summary>
        public static VisualElement Clone(VisualTreeAsset layout, VisualElement parent, string rootName)
        {
            if (layout == null) throw new InvalidOperationException($"UI kit has no layout for '{rootName}'.");

            layout.CloneTree(parent);
            return Find<VisualElement>(parent, rootName);
        }

        /// <summary>Элемент раскладки по имени; его нет — раскладка разошлась с кодом, это баг.</summary>
        public static T Find<T>(VisualElement scope, string elementName) where T : VisualElement
        {
            T element = scope.Q<T>(elementName);
            if (element == null) throw new InvalidOperationException($"UI layout has no {typeof(T).Name} named '{elementName}'.");
            return element;
        }

        private void Require(UnityEngine.Object slot, string slotName)
        {
            if (slot == null) throw new InvalidOperationException($"{name}: UI kit slot '{slotName}' is empty.");
        }
    }
}
