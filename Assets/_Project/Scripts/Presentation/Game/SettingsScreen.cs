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
        /// <summary>
        /// Тестовая версия идёт только на английском (ГД-решение 2026-11-23/35): язык из файла настроек не
        /// применяется, строка выбора языка спрятана. Ключи EN и RU в таблицах остаются; вернуть выбор — пустая строка.
        /// </summary>
        public const string ForcedLocale = "en";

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
            string code = string.IsNullOrEmpty(ForcedLocale) ? settings.Locale : ForcedLocale;
            Locale locale = string.IsNullOrEmpty(code) ? null : LocalizationSettings.AvailableLocales.GetLocale(code);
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
    /// Экран настроек на языке Beam поверх меню, хаба или паузы: заголовок, вкладки «общие / управление / экран /
    /// звук» через слэш, строки с селектором, тумблером и ползунком, справа описание строки под курсором, хоткей-бар.
    /// </summary>
    /// <remarks>
    /// Состав — ГД-решения 2026-11-22/16, 2026-11-23/7 (тема), /19 и /29 (вкладка «Управление» с режимом каста), /34
    /// (акцент); вид — страница «4 Настройки» вайрфреймов: рейла нет, назад — Esc (/29). Раскладка —
    /// <c>UI/Beam/Settings.uxml</c>, экран собран из компонентов Beam. Каждое изменение сразу пишется и применяется:
    /// кнопки «применить» нет.
    /// </remarks>
    public sealed class SettingsScreen
    {
        private static readonly string[] TabKeys =
        {
            MetaText.SettingsTabGeneral, MetaText.SettingsTabControls, MetaText.SettingsTabScreen, MetaText.SettingsTabAudio,
        };

        /// <summary>Порядок акцентов в селекторе: янтарь основной, нефрит второй (ГД-решение 2026-11-23/37).</summary>
        private static readonly UiAccent[] AccentOrder = { UiAccent.Amber, UiAccent.Jade, UiAccent.Azure, UiAccent.Amethyst };

        private static readonly string[] PageNames =
        {
            "settings-page-general", "settings-page-controls", "settings-page-screen", "settings-page-audio",
        };

        private readonly MetaText _text;
        private readonly SettingsApplier _applier;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<string> _localeCodes = new List<string>();
        private readonly List<string> _localeNames = new List<string>();
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        private readonly List<VisualElement> _pages = new List<VisualElement>();
        private readonly List<RowKeys> _rows = new List<RowKeys>();
        private readonly List<string> _tabLabels = new List<string>();

        private VisualElement _root;
        private BeamTitle _title;
        private BeamTabs _tabs;
        private Label _sectionLanguage;
        private Label _sectionInterface;
        private Label _sectionSkills;
        private Label _sectionWindow;
        private Label _sectionVolume;
        private Label _sectionEffects;
        private BeamToggle _shake;
        private BeamToggle _hitStop;
        private BeamToggle _flashes;
        private BeamSelector _language;
        private BeamSelector _theme;
        private BeamSelector _accent;
        private BeamSelector _castMode;
        private BeamToggle _fullscreen;
        private BeamSelector _resolution;
        private BeamSlider _master;
        private BeamSlider _music;
        private BeamSlider _effects;
        private Label _previewName;
        private Label _previewDescription;
        private HotkeyBar _bar;
        private RowKeys _hovered;

        public SettingsScreen(MetaText text, SettingsApplier applier, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _applier = applier;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>Закрыть настройки и вернуться туда, откуда открыли.</summary>
        public event Action BackRequested;

        /// <summary>Открыты ли настройки.</summary>
        public bool Visible => _root != null && !_root.ClassListContains(Ui.Hidden);

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Settings, parent, "settings-screen");
            _root.AddToClassList(Ui.Hidden);

            _title = UiKit.Find<BeamTitle>(_root, "settings-title");
            _tabs = UiKit.Find<BeamTabs>(_root, "settings-tabs");
            foreach (string page in PageNames) _pages.Add(UiKit.Find<VisualElement>(_root, page));
            _tabs.TabChanged += ShowPage;

            _sectionLanguage = UiKit.Find<Label>(_root, "section-language");
            bool languageChoice = string.IsNullOrEmpty(SettingsApplier.ForcedLocale);
            Ui.SetVisible(_sectionLanguage, languageChoice);
            Ui.SetVisible(UiKit.Find<VisualElement>(_root, "row-language"), languageChoice);
            _sectionInterface = UiKit.Find<Label>(_root, "section-interface");
            _sectionInterface.EnableInClassList("beam-section--first", !languageChoice);
            _sectionSkills = UiKit.Find<Label>(_root, "section-skills");
            _sectionWindow = UiKit.Find<Label>(_root, "section-window");
            _sectionVolume = UiKit.Find<Label>(_root, "section-volume");
            _sectionEffects = UiKit.Find<Label>(_root, "section-effects");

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
            _accent.IndexChanged += index => _applier.Change(s => s.Accent = AccentOrder[index]);
            _castMode = UiKit.Find<BeamSelector>(_root, "cast-mode");
            _castMode.IndexChanged += index => _applier.Change(s => s.CastMode = (CastMode)index);
            _fullscreen = UiKit.Find<BeamToggle>(_root, "fullscreen");
            _fullscreen.ValueChanged += on => _applier.Change(s => s.WindowMode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);

            foreach (Resolution resolution in Screen.resolutions)
            {
                var size = new Vector2Int(resolution.width, resolution.height);
                if (!_resolutions.Contains(size)) _resolutions.Add(size);
            }

            _resolution = UiKit.Find<BeamSelector>(_root, "resolution");
            _resolution.IndexChanged += OnResolutionChanged;

            // Вес ударов выключается по отдельности (ГД-решение 2026-11-27/1): кого укачивает тряска, тому не мешают вспышки.
            _shake = UiKit.Find<BeamToggle>(_root, "shake");
            _shake.ValueChanged += on => _applier.Change(s => s.ScreenShake = on);
            _hitStop = UiKit.Find<BeamToggle>(_root, "hit-stop");
            _hitStop.ValueChanged += on => _applier.Change(s => s.HitStop = on);
            _flashes = UiKit.Find<BeamToggle>(_root, "flashes");
            _flashes.ValueChanged += on => _applier.Change(s => s.ScreenFlashes = on);

            _master = UiKit.Find<BeamSlider>(_root, "master");
            _master.ValueChanged += value => _applier.Change(s => s.MasterVolume = value);
            _music = UiKit.Find<BeamSlider>(_root, "music");
            _music.ValueChanged += value => _applier.Change(s => s.MusicVolume = value);
            _effects = UiKit.Find<BeamSlider>(_root, "effects");
            _effects.ValueChanged += value => _applier.Change(s => s.EffectsVolume = value);

            BindRow("row-language", MetaText.SettingsLanguage, MetaText.SettingsLanguageDescription);
            BindRow("row-theme", MetaText.SettingsTheme, MetaText.SettingsThemeDescription);
            BindRow("row-accent", MetaText.SettingsAccent, MetaText.SettingsAccentDescription);
            BindRow("row-cast-mode", MetaText.SettingsCastMode, MetaText.SettingsCastModeDescription);
            BindRow("row-fullscreen", MetaText.SettingsFullscreen, MetaText.SettingsFullscreenDescription);
            BindRow("row-resolution", MetaText.SettingsResolution, MetaText.SettingsResolutionDescription);
            BindRow("row-shake", MetaText.SettingsShake, MetaText.SettingsShakeDescription);
            BindRow("row-hit-stop", MetaText.SettingsHitStop, MetaText.SettingsHitStopDescription);
            BindRow("row-flashes", MetaText.SettingsFlashes, MetaText.SettingsFlashesDescription);
            BindRow("row-master", MetaText.SettingsMaster, MetaText.SettingsMasterDescription);
            BindRow("row-music", MetaText.SettingsMusic, MetaText.SettingsMusicDescription);
            BindRow("row-effects", MetaText.SettingsEffects, MetaText.SettingsEffectsDescription);

            _previewName = UiKit.Find<Label>(_root, "settings-preview-name");
            _previewDescription = UiKit.Find<Label>(_root, "settings-preview-desc");

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "settings-hotkeys"))
                .Add(HotkeyKey.Escape, () => BackRequested?.Invoke())
                .AddPair(HotkeyKey.Q, () => _tabs.Step(-1), HotkeyKey.E, () => _tabs.Step(1));

            Refresh();
            _tabs.Select(0);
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
            _tabLabels.Clear();
            foreach (string key in TabKeys) _tabLabels.Add(Caps(key));
            _tabs.SetLabels(_tabLabels);

            _sectionLanguage.text = Caps(MetaText.SettingsLanguage);
            _sectionInterface.text = Caps(MetaText.SettingsSectionInterface);
            _sectionSkills.text = Caps(MetaText.SettingsSectionSkills);
            _sectionWindow.text = Caps(MetaText.SettingsWindow);
            _sectionVolume.text = Caps(MetaText.SettingsSectionVolume);
            _sectionEffects.text = Caps(MetaText.SettingsSectionEffects);
            foreach (RowKeys row in _rows) row.Row.Label = Caps(row.NameKey);

            _language.SetChoices(_localeNames);
            _language.SetIndexWithoutNotify(Math.Max(0, _localeCodes.IndexOf(settings.Locale)));
            _theme.SetChoices(new[] { Caps(MetaText.SettingsThemeDark), Caps(MetaText.SettingsThemeLight) });
            _theme.SetIndexWithoutNotify((int)settings.Theme);
            _accent.SetChoices(new[]
            {
                Caps(MetaText.SettingsAccentAmber), Caps(MetaText.SettingsAccentJade),
                Caps(MetaText.SettingsAccentAzure), Caps(MetaText.SettingsAccentAmethyst),
            });
            _accent.SetIndexWithoutNotify(Array.IndexOf(AccentOrder, settings.Accent));
            _castMode.SetChoices(new[]
            {
                Caps(MetaText.SettingsCastOnRelease), Caps(MetaText.SettingsCastOnPress), Caps(MetaText.SettingsCastKeyThenClick),
            });
            _castMode.SetIndexWithoutNotify((int)settings.CastMode);
            _fullscreen.SetLabels(Caps(MetaText.Off), Caps(MetaText.On));
            _fullscreen.SetValueWithoutNotify(settings.WindowMode != FullScreenMode.Windowed);
            RefreshResolution(settings);
            foreach (BeamToggle toggle in new[] { _shake, _hitStop, _flashes }) toggle.SetLabels(Caps(MetaText.Off), Caps(MetaText.On));
            _shake.SetValueWithoutNotify(settings.ScreenShake);
            _hitStop.SetValueWithoutNotify(settings.HitStop);
            _flashes.SetValueWithoutNotify(settings.ScreenFlashes);

            _master.SetValueWithoutNotify(settings.MasterVolume);
            _music.SetValueWithoutNotify(settings.MusicVolume);
            _effects.SetValueWithoutNotify(settings.EffectsVolume);

            _bar.SetLabels(_text.Get(MetaText.Back), _text.Get(MetaText.HotkeyTabs));
            RefreshPreview();
        }

        private void ShowPage(int index)
        {
            for (int i = 0; i < _pages.Count; i++) _pages[i].style.display = i == index ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BindRow(string rowName, string nameKey, string descriptionKey)
        {
            var row = new RowKeys(UiKit.Find<BeamSettingRow>(_root, rowName), nameKey, descriptionKey);
            row.Row.Hovered += _ =>
            {
                _hovered = row;
                RefreshPreview();
            };
            row.Row.Left += _ =>
            {
                if (_hovered != row) return;

                _hovered = null;
                RefreshPreview();
            };
            _rows.Add(row);
        }

        /// <summary>Превью-панель: строка под курсором, иначе — что это за экран.</summary>
        private void RefreshPreview()
        {
            _previewName.text = Caps(_hovered != null ? _hovered.NameKey : MetaText.SettingsTitle);
            _previewDescription.text = _text.Get(_hovered != null ? _hovered.DescriptionKey : MetaText.SettingsDescription);
            foreach (RowKeys row in _rows) row.Row.SetFocused(row == _hovered);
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

        /// <summary>Строка настроек и ключи её имени и описания для превью-панели.</summary>
        private sealed class RowKeys
        {
            public RowKeys(BeamSettingRow row, string nameKey, string descriptionKey)
            {
                Row = row;
                NameKey = nameKey;
                DescriptionKey = descriptionKey;
            }

            public BeamSettingRow Row { get; }
            public string NameKey { get; }
            public string DescriptionKey { get; }
        }
    }
}
