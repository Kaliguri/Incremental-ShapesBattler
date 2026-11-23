using System;
using System.Collections.Generic;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Применяет настройки к движку: язык, окно и разрешение, общая громкость; тему UI ставит подписчик
    /// <see cref="Applied"/>.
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

        /// <summary>Настройки применены: подписчики перечитывают то, что применяют сами (тема UI).</summary>
        public event Action Applied;

        /// <summary>Текущие настройки.</summary>
        public SettingsData Current => _store.Current;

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
            Applied?.Invoke();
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

    /// <summary>
    /// Экран настроек на языке Beam поверх меню или дерева: рейл, вкладки «общие / экран / звук» через слэш,
    /// строки с селектором, тумблером и ползунком, справа описание строки под курсором, хоткей-бар.
    /// </summary>
    /// <remarks>
    /// Состав — ГД-решения 2026-11-22/16 и 2026-11-23/7 (тема), вид — 2026-11-23/4; раскладка —
    /// <c>UI/Beam/Settings.uxml</c>. Каждое изменение сразу пишется и применяется: кнопки «применить» нет.
    /// </remarks>
    public sealed class SettingsScreen
    {
        private static readonly string[] TabKeys = { MetaText.SettingsTabGeneral, MetaText.SettingsTabScreen, MetaText.SettingsTabAudio };
        private static readonly string[] PageNames = { "settings-page-general", "settings-page-screen", "settings-page-audio" };

        private readonly MetaText _text;
        private readonly SettingsApplier _applier;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<string> _localeCodes = new List<string>();
        private readonly List<string> _localeNames = new List<string>();
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        private readonly List<Button> _tabs = new List<Button>();
        private readonly List<VisualElement> _pages = new List<VisualElement>();
        private readonly List<SettingsRow> _rows = new List<SettingsRow>();

        private VisualElement _root;
        private Label _title;
        private Label _sectionLanguage;
        private Label _sectionInterface;
        private Label _sectionWindow;
        private Label _sectionVolume;
        private BeamSelector _language;
        private BeamSelector _theme;
        private BeamSelector _accent;
        private BeamToggle _fullscreen;
        private BeamSelector _resolution;
        private VolumeSlider _master;
        private VolumeSlider _music;
        private VolumeSlider _effects;
        private Label _previewName;
        private Label _previewDescription;
        private HotkeyBar _bar;
        private int _tab;
        private SettingsRow _hovered;

        public SettingsScreen(MetaText text, SettingsApplier applier, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _applier = applier;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>Закрыть настройки и вернуться туда, откуда открыли.</summary>
        public event Action BackRequested;

        /// <summary>Игрок нажал пункт рейла.</summary>
        public event Action<RailDestination> Navigated;

        /// <summary>Открыты ли настройки.</summary>
        public bool Visible => _root != null && !_root.ClassListContains(Ui.Hidden);

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Settings, parent, "settings-screen");
            _root.AddToClassList(Ui.Hidden);

            var rail = new BeamRail(UiKit.Find<VisualElement>(_root, "settings-rail"), RailDestination.Settings);
            rail.Navigated += destination => Navigated?.Invoke(destination);

            _title = UiKit.Find<Label>(_root, "settings-title");
            BuildTabs(UiKit.Find<VisualElement>(_root, "settings-tabs"));
            foreach (string page in PageNames) _pages.Add(UiKit.Find<VisualElement>(_root, page));

            _sectionLanguage = UiKit.Find<Label>(_root, "section-language");
            _sectionInterface = UiKit.Find<Label>(_root, "section-interface");
            _sectionWindow = UiKit.Find<Label>(_root, "section-window");
            _sectionVolume = UiKit.Find<Label>(_root, "section-volume");

            foreach (Locale locale in LocalizationSettings.AvailableLocales.Locales)
            {
                _localeCodes.Add(locale.Identifier.Code);
                string nativeName = locale.Identifier.CultureInfo != null ? locale.Identifier.CultureInfo.NativeName : locale.Identifier.Code;
                _localeNames.Add(BeamStyle.Caps(nativeName));
            }

            _language = UiKit.Find<BeamSelector>(_root, "language");
            _language.IndexChanged += index => _applier.Change(s => s.Locale = _localeCodes[index]);
            _theme = UiKit.Find<BeamSelector>(_root, "theme");
            _theme.IndexChanged += index => _applier.Change(s => s.Theme = (UiTheme)index);
            _accent = UiKit.Find<BeamSelector>(_root, "accent");
            _accent.IndexChanged += index => _applier.Change(s => s.Accent = (UiAccent)index);
            _fullscreen = UiKit.Find<BeamToggle>(_root, "fullscreen");
            _fullscreen.ValueChanged += on => _applier.Change(s => s.WindowMode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);

            foreach (Resolution resolution in Screen.resolutions)
            {
                var size = new Vector2Int(resolution.width, resolution.height);
                if (!_resolutions.Contains(size)) _resolutions.Add(size);
            }

            _resolution = UiKit.Find<BeamSelector>(_root, "resolution");
            _resolution.IndexChanged += OnResolutionChanged;

            _master = new VolumeSlider(_root, "master", value => _applier.Change(s => s.MasterVolume = value));
            _music = new VolumeSlider(_root, "music", value => _applier.Change(s => s.MusicVolume = value));
            _effects = new VolumeSlider(_root, "effects", value => _applier.Change(s => s.EffectsVolume = value));

            BindRow("row-language", MetaText.SettingsLanguage, MetaText.SettingsLanguageDescription);
            BindRow("row-theme", MetaText.SettingsTheme, MetaText.SettingsThemeDescription);
            BindRow("row-accent", MetaText.SettingsAccent, MetaText.SettingsAccentDescription);
            BindRow("row-fullscreen", MetaText.SettingsFullscreen, MetaText.SettingsFullscreenDescription);
            BindRow("row-resolution", MetaText.SettingsResolution, MetaText.SettingsResolutionDescription);
            BindRow("row-master", MetaText.SettingsMaster, MetaText.SettingsMasterDescription);
            BindRow("row-music", MetaText.SettingsMusic, MetaText.SettingsMusicDescription);
            BindRow("row-effects", MetaText.SettingsEffects, MetaText.SettingsEffectsDescription);

            _previewName = UiKit.Find<Label>(_root, "settings-preview-name");
            _previewDescription = UiKit.Find<Label>(_root, "settings-preview-desc");

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "settings-hotkeys"))
                .Add(HotkeyKey.Escape, () => BackRequested?.Invoke())
                .AddPair(HotkeyKey.Q, () => SelectTab(_tab - 1), HotkeyKey.E, () => SelectTab(_tab + 1));

            SelectTab(0);
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (visible) Refresh();
        }

        /// <summary>Пересобирает текст и отметки по текущим настройкам.</summary>
        public void Refresh()
        {
            SettingsData settings = _applier.Current;
            _title.text = Caps(MetaText.SettingsTitle);
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].text = Caps(TabKeys[i]);

            _sectionLanguage.text = Caps(MetaText.SettingsLanguage);
            _sectionInterface.text = Caps(MetaText.SettingsSectionInterface);
            _sectionWindow.text = Caps(MetaText.SettingsWindow);
            _sectionVolume.text = Caps(MetaText.SettingsSectionVolume);
            foreach (SettingsRow row in _rows) row.Label.text = Caps(row.NameKey);

            _language.SetChoices(_localeNames);
            _language.SetIndexWithoutNotify(Math.Max(0, _localeCodes.IndexOf(settings.Locale)));
            _theme.SetChoices(new[] { Caps(MetaText.SettingsThemeDark), Caps(MetaText.SettingsThemeLight) });
            _theme.SetIndexWithoutNotify((int)settings.Theme);
            _accent.SetChoices(new[]
            {
                Caps(MetaText.SettingsAccentAzure), Caps(MetaText.SettingsAccentAmber),
                Caps(MetaText.SettingsAccentJade), Caps(MetaText.SettingsAccentAmethyst),
            });
            _accent.SetIndexWithoutNotify((int)settings.Accent);
            _fullscreen.SetLabels(Caps(MetaText.Off), Caps(MetaText.On));
            _fullscreen.SetValueWithoutNotify(settings.WindowMode != FullScreenMode.Windowed);
            RefreshResolution(settings);

            _master.Set(settings.MasterVolume);
            _music.Set(settings.MusicVolume);
            _effects.Set(settings.EffectsVolume);

            _bar.SetLabels(Caps(MetaText.Back), Caps(MetaText.HotkeyTabs));
            RefreshPreview();
        }

        private void BuildTabs(VisualElement container)
        {
            for (int i = 0; i < TabKeys.Length; i++)
            {
                if (i > 0)
                {
                    var slash = new Label("/");
                    slash.AddToClassList("beam-tab-slash");
                    container.Add(slash);
                }

                int index = i;
                _tabs.Add(Ui.Button(container, $"settings-tab-{i}", "beam-tab", _ => SelectTab(index)));
            }
        }

        private void SelectTab(int index)
        {
            _tab = (index + _tabs.Count) % _tabs.Count;
            for (int i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].EnableInClassList("beam-tab--active", i == _tab);
                _pages[i].style.display = i == _tab ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void BindRow(string rowName, string nameKey, string descriptionKey)
        {
            VisualElement element = UiKit.Find<VisualElement>(_root, rowName);
            var row = new SettingsRow(element, UiKit.Find<Label>(element, rowName + "-label"), nameKey, descriptionKey);
            element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _hovered = row;
                RefreshPreview();
            });
            element.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_hovered != row) return;

                _hovered = null;
                RefreshPreview();
            });
            _rows.Add(row);
        }

        /// <summary>Превью-панель: строка под курсором, иначе — что это за экран.</summary>
        private void RefreshPreview()
        {
            _previewName.text = Caps(_hovered != null ? _hovered.NameKey : MetaText.SettingsTitle);
            _previewDescription.text = _text.Get(_hovered != null ? _hovered.DescriptionKey : MetaText.SettingsDescription);
            foreach (SettingsRow row in _rows) row.Element.EnableInClassList("beam-row--focus", row == _hovered);
        }

        private void RefreshResolution(SettingsData settings)
        {
            int width = settings.Width > 0 ? settings.Width : Screen.width;
            int height = settings.Height > 0 ? settings.Height : Screen.height;
            var current = new Vector2Int(width, height);
            // Окно может стоять в размере, которого нет в списке монитора: оно всё равно показывается выбранным.
            if (!_resolutions.Contains(current)) _resolutions.Add(current);

            var choices = new List<string>();
            foreach (Vector2Int size in _resolutions) choices.Add($"{size.x} × {size.y}");
            _resolution.SetChoices(choices);
            _resolution.SetIndexWithoutNotify(_resolutions.IndexOf(current));
        }

        private void OnResolutionChanged(int index)
        {
            Vector2Int size = _resolutions[index];
            _applier.Change(s =>
            {
                s.Width = size.x;
                s.Height = size.y;
            });
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));

        /// <summary>Строка настроек: элемент, подпись и ключи имени и описания для превью-панели.</summary>
        private sealed class SettingsRow
        {
            public SettingsRow(VisualElement element, Label label, string nameKey, string descriptionKey)
            {
                Element = element;
                Label = label;
                NameKey = nameKey;
                DescriptionKey = descriptionKey;
            }

            public VisualElement Element { get; }
            public Label Label { get; }
            public string NameKey { get; }
            public string DescriptionKey { get; }
        }

        /// <summary>Ползунок громкости с числом в процентах справа.</summary>
        private sealed class VolumeSlider
        {
            private readonly Slider _slider;
            private readonly Label _value;

            public VolumeSlider(VisualElement root, string sliderName, Action<float> onChange)
            {
                _slider = UiKit.Find<Slider>(root, sliderName);
                _value = UiKit.Find<Label>(root, sliderName + "-value");
                _slider.RegisterValueChangedCallback(change =>
                {
                    _value.text = Percent(change.newValue);
                    onChange(change.newValue);
                });
            }

            public void Set(float value)
            {
                _slider.SetValueWithoutNotify(value);
                _value.text = Percent(value);
            }

            private static string Percent(float share) => Mathf.RoundToInt(share * 100f) + "%";
        }
    }
}
