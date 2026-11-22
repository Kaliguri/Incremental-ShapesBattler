using System;
using System.Collections.Generic;
using ShapesBattler.Meta.Save;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Применяет настройки к движку: язык, окно и разрешение, общая громкость.
    /// </summary>
    /// <remarks>
    /// Состав — ГД-решение 2026-11-22/16. Громкость музыки и эффектов пока только хранится: звука нет до фазы 5,
    /// общая громкость уже идёт в <see cref="AudioListener.volume"/>. Неизвестный код локали в файле настроек
    /// пришёл с диска, а не из нашего авторинга: язык остаётся системным, а файл перезаписывается верным кодом.
    /// </remarks>
    public sealed class SettingsApplier
    {
        private readonly SettingsStore _store;
        private (FullScreenMode Mode, int Width, int Height) _appliedScreen;
        private bool _screenApplied;

        public SettingsApplier(SettingsStore store)
        {
            _store = store;
        }

        /// <summary>Применяет текущие настройки; пустой язык заполняет выбранным системой.</summary>
        public void ApplyCurrent()
        {
            SettingsData settings = _store.Current;
            Locale locale = string.IsNullOrEmpty(settings.Locale) ? null : LocalizationSettings.AvailableLocales.GetLocale(settings.Locale);
            if (locale != null && locale != LocalizationSettings.SelectedLocale) LocalizationSettings.SelectedLocale = locale;

            string actual = LocalizationSettings.SelectedLocale.Identifier.Code;
            if (settings.Locale != actual)
            {
                SettingsData fixedUp = settings.Clone();
                fixedUp.Locale = actual;
                _store.Save(fixedUp);
            }

            // Экран трогается, только когда его настройка поменялась: ползунок громкости не должен дёргать окно.
            var screen = (settings.WindowMode, settings.Width, settings.Height);
            if (!_screenApplied || screen != _appliedScreen)
            {
                if (settings.Width > 0 && settings.Height > 0) Screen.SetResolution(settings.Width, settings.Height, settings.WindowMode);
                else Screen.fullScreenMode = settings.WindowMode;
                _appliedScreen = screen;
                _screenApplied = true;
            }

            AudioListener.volume = Mathf.Clamp01(settings.MasterVolume);
        }

        /// <summary>Сохраняет и применяет изменённые настройки.</summary>
        public void Change(Action<SettingsData> edit)
        {
            SettingsData settings = _store.Current.Clone();
            edit(settings);
            _store.Save(settings);
            ApplyCurrent();
        }
    }

    /// <summary>Экран настроек поверх меню.</summary>
    public sealed class SettingsScreen
    {
        private const string ActiveClass = "stand-button--active";

        private readonly MetaText _text;
        private readonly SettingsStore _store;
        private readonly SettingsApplier _applier;
        private readonly List<(Button Button, string Code)> _languageButtons = new List<(Button, string)>();
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();

        private VisualElement _root;
        private Label _title;
        private Label _languageCaption;
        private Label _windowCaption;
        private Button _fullscreen;
        private Button _windowed;
        private DropdownField _resolution;
        private Slider _master;
        private Slider _music;
        private Slider _effects;
        private Button _back;

        public SettingsScreen(MetaText text, SettingsStore store, SettingsApplier applier)
        {
            _text = text;
            _store = store;
            _applier = applier;
        }

        public event Action BackRequested;

        public void Build(VisualElement parent)
        {
            _root = Ui.Screen(parent, "settings-screen", "meta-overlay");
            VisualElement card = Ui.Box(_root, "meta-card");
            _title = Ui.Label(card, "settings-title", "meta-title");

            _languageCaption = Ui.Label(card, "settings-language", "meta-caption");
            VisualElement languageRow = Ui.Box(card, "stand-row");
            foreach (Locale locale in LocalizationSettings.AvailableLocales.Locales)
            {
                string code = locale.Identifier.Code;
                Button button = Ui.Button(languageRow, $"language-{code}", "stand-button", _ => _applier.Change(s => s.Locale = code));
                button.text = locale.Identifier.CultureInfo != null ? Capitalize(locale.Identifier.CultureInfo.NativeName) : code;
                _languageButtons.Add((button, code));
            }

            _windowCaption = Ui.Label(card, "settings-window", "meta-caption");
            VisualElement windowRow = Ui.Box(card, "stand-row");
            _fullscreen = Ui.Button(windowRow, "window-fullscreen", "stand-button", _ => _applier.Change(s => s.WindowMode = FullScreenMode.FullScreenWindow));
            _windowed = Ui.Button(windowRow, "window-windowed", "stand-button", _ => _applier.Change(s => s.WindowMode = FullScreenMode.Windowed));

            _resolution = new DropdownField { name = "settings-resolution" };
            _resolution.AddToClassList("meta-field");
            foreach (Resolution resolution in Screen.resolutions)
            {
                var size = new Vector2Int(resolution.width, resolution.height);
                if (!_resolutions.Contains(size)) _resolutions.Add(size);
            }

            var choices = new List<string>();
            foreach (Vector2Int size in _resolutions) choices.Add($"{size.x} × {size.y}");
            _resolution.choices = choices;
            _resolution.RegisterValueChangedCallback(OnResolutionChanged);
            card.Add(_resolution);

            _master = MakeSlider(card, "settings-master", value => _applier.Change(s => s.MasterVolume = value));
            _music = MakeSlider(card, "settings-music", value => _applier.Change(s => s.MusicVolume = value));
            _effects = MakeSlider(card, "settings-effects", value => _applier.Change(s => s.EffectsVolume = value));

            _back = Ui.Button(card, "settings-back", "meta-button", _ => BackRequested?.Invoke());
            _back.AddToClassList("meta-button--primary");
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            if (visible) Refresh();
        }

        /// <summary>Пересобирает текст и отметки по текущим настройкам.</summary>
        public void Refresh()
        {
            SettingsData settings = _store.Current;
            _title.text = _text.Get(MetaText.SettingsTitle);
            _languageCaption.text = _text.Get(MetaText.SettingsLanguage);
            _windowCaption.text = _text.Get(MetaText.SettingsWindow);
            _fullscreen.text = _text.Get(MetaText.SettingsFullscreen);
            _windowed.text = _text.Get(MetaText.SettingsWindowed);
            _resolution.label = _text.Get(MetaText.SettingsResolution);
            _master.label = _text.Get(MetaText.SettingsMaster);
            _music.label = _text.Get(MetaText.SettingsMusic);
            _effects.label = _text.Get(MetaText.SettingsEffects);
            _back.text = _text.Get(MetaText.Back);

            foreach ((Button button, string code) in _languageButtons) button.EnableInClassList(ActiveClass, code == settings.Locale);
            _fullscreen.EnableInClassList(ActiveClass, settings.WindowMode != FullScreenMode.Windowed);
            _windowed.EnableInClassList(ActiveClass, settings.WindowMode == FullScreenMode.Windowed);

            int width = settings.Width > 0 ? settings.Width : Screen.width;
            int height = settings.Height > 0 ? settings.Height : Screen.height;
            int index = _resolutions.IndexOf(new Vector2Int(width, height));
            _resolution.SetValueWithoutNotify(index >= 0 ? _resolution.choices[index] : $"{width} × {height}");

            _master.SetValueWithoutNotify(settings.MasterVolume);
            _music.SetValueWithoutNotify(settings.MusicVolume);
            _effects.SetValueWithoutNotify(settings.EffectsVolume);
        }

        private void OnResolutionChanged(ChangeEvent<string> change)
        {
            int index = _resolution.choices.IndexOf(change.newValue);
            if (index < 0) return;

            Vector2Int size = _resolutions[index];
            _applier.Change(s =>
            {
                s.Width = size.x;
                s.Height = size.y;
            });
        }

        private static Slider MakeSlider(VisualElement parent, string name, Action<float> onChange)
        {
            var slider = new Slider(0f, 1f) { name = name };
            slider.AddToClassList("meta-field");
            slider.RegisterValueChangedCallback(change => onChange(change.newValue));
            parent.Add(slider);
            return slider;
        }

        private static string Capitalize(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
