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

        [Tooltip("Главное меню: плитки Heat в три колонки.")]
        [SerializeField] private VisualTreeAsset _menu;

        [Tooltip("Настройки: вкладки через слэш, строки, превью-панель; без рейла.")]
        [SerializeField] private VisualTreeAsset _settings;

        [Tooltip("Дерево прокачки: полоса статистики, холст, тултип узла.")]
        [SerializeField] private VisualTreeAsset _tree;

        [Tooltip("Итоги попытки: карточка поверх замершей арены.")]
        [SerializeField] private VisualTreeAsset _results;

        [Tooltip("Диалог подтверждения.")]
        [SerializeField] private VisualTreeAsset _dialog;

        [Tooltip("Выбор сохранения: три слота-карточки.")]
        [SerializeField] private VisualTreeAsset _slots;

        [Tooltip("Хаб слота: начать уровень, прокачка, список уровней.")]
        [SerializeField] private VisualTreeAsset _hub;

        [Tooltip("Меню паузы по Esc в бою.")]
        [SerializeField] private VisualTreeAsset _pause;

        [Tooltip("Ссылки плиток главного меню; пустая ссылка прячет плитку.")]
        [SerializeField] private MetaLinks _links = new MetaLinks();

        public StyleSheet Theme => _theme;
        public StyleSheet Components => _components;
        public StyleSheet Screens => _screens;
        public VisualTreeAsset Menu => _menu;
        public VisualTreeAsset Settings => _settings;
        public VisualTreeAsset Tree => _tree;
        public VisualTreeAsset Results => _results;
        public VisualTreeAsset Dialog => _dialog;
        public VisualTreeAsset Slots => _slots;
        public VisualTreeAsset Hub => _hub;
        public VisualTreeAsset Pause => _pause;
        public MetaLinks Links => _links;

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

    /// <summary>
    /// Ссылки главного меню: обратная связь, новости, вишлист и соцсети (ГД-решения 2026-11-23/33 — ссылки в конфиге,
    /// пустая прячет плитку; /35 — пока все ведут на профиль Макса).
    /// </summary>
    [Serializable]
    public sealed class MetaLinks
    {
        [Tooltip("Обратная связь: Discord или форма багов.")]
        [SerializeField] private string _feedback = string.Empty;

        [Tooltip("«More details» на карточке новостей.")]
        [SerializeField] private string _news = string.Empty;

        [Tooltip("Страница игры в Steam для «Add to wishlist».")]
        [SerializeField] private string _wishlist = string.Empty;

        [Tooltip("Канал YouTube.")]
        [SerializeField] private string _youTube = string.Empty;

        [Tooltip("Профиль X (Twitter).")]
        [SerializeField] private string _x = string.Empty;

        [Tooltip("Сервер Discord.")]
        [SerializeField] private string _discord = string.Empty;

        [Tooltip("Канал Telegram.")]
        [SerializeField] private string _telegram = string.Empty;

        public string Feedback => _feedback;
        public string News => _news;
        public string Wishlist => _wishlist;

        /// <summary>Ссылка соцсети по её знаку.</summary>
        public string For(Glyph network)
        {
            switch (network)
            {
                case Glyph.YouTube: return _youTube;
                case Glyph.X: return _x;
                case Glyph.Discord: return _discord;
                case Glyph.Telegram: return _telegram;
                default: throw new ArgumentOutOfRangeException(nameof(network), network, "Not a social network glyph.");
            }
        }
    }
}
