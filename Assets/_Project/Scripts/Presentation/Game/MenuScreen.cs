using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Главное меню: играть, сетка открытых уровней, настройки, выход и строка о беде с сейвом.
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/10-vision/vision.md</c> §«Три режима». Сбой чтения сейва пришёл извне игры (диск), поэтому
    /// он обязан быть виден игроку, а не только в логе: строка под кнопками.
    /// </remarks>
    public sealed class MenuScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly List<Button> _levelButtons = new List<Button>();

        private VisualElement _root;
        private Label _title;
        private Button _play;
        private Label _levelsCaption;
        private Button _settings;
        private Button _quit;
        private Label _notice;
        private SaveLoadStatus _profileStatus;
        private SaveLoadStatus _settingsStatus;

        public MenuScreen(MetaText text, Progression progression)
        {
            _text = text;
            _progression = progression;
        }

        /// <summary>«Играть»: в дерево с выбранным уровнем.</summary>
        public event Action PlayRequested;

        /// <summary>Игрок выбрал уровень в сетке; аргумент — номер уровня.</summary>
        public event Action<int> LevelChosen;

        public event Action SettingsRequested;
        public event Action QuitRequested;

        public void Build(VisualElement parent)
        {
            _root = Ui.Screen(parent, "menu-screen", "meta-screen");
            VisualElement column = Ui.Box(_root, "menu-column");

            _title = Ui.Label(column, "menu-title", "menu-title");
            _play = Ui.Button(column, "menu-play", "meta-button", _ => PlayRequested?.Invoke());
            _play.AddToClassList("meta-button--primary");

            _levelsCaption = Ui.Label(column, "menu-levels-caption", "meta-caption");
            VisualElement grid = Ui.Box(column, "menu-levels");
            foreach (LevelDefinition level in _progression.Levels)
            {
                int number = level.Number;
                Button button = Ui.Button(grid, $"menu-level-{number}", "menu-level", _ => LevelChosen?.Invoke(number));
                button.text = number.ToString();
                _levelButtons.Add(button);
            }

            _settings = Ui.Button(column, "menu-settings", "meta-button", _ => SettingsRequested?.Invoke());
            _quit = Ui.Button(column, "menu-quit", "meta-button", _ => QuitRequested?.Invoke());
            _notice = Ui.Label(column, "menu-notice", "menu-notice");

            _progression.Profile.Changed += RefreshLevels;
            Refresh();
        }

        /// <summary>Запоминает, чем кончилось чтение сейвов, чтобы показать беду игроку.</summary>
        public void ShowSaveStatus(SaveLoadStatus profile, SaveLoadStatus settings)
        {
            _profileStatus = profile;
            _settingsStatus = settings;
            RefreshNotice();
        }

        public void SetVisible(bool visible) => Ui.SetVisible(_root, visible);

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _title.text = _text.Get(MetaText.MenuTitle);
            _play.text = _text.Get(MetaText.MenuPlay);
            _levelsCaption.text = _text.Get(MetaText.MenuLevels);
            _settings.text = _text.Get(MetaText.MenuSettings);
            _quit.text = _text.Get(MetaText.MenuQuit);
            RefreshLevels();
            RefreshNotice();
        }

        private void RefreshLevels()
        {
            for (int i = 0; i < _levelButtons.Count; i++)
            {
                int number = _progression.Levels[i].Number;
                bool unlocked = _progression.IsUnlocked(number);
                _levelButtons[i].SetEnabled(unlocked);
                _levelButtons[i].EnableInClassList("menu-level--selected", number == _progression.Profile.SelectedLevel);
                _levelButtons[i].EnableInClassList("menu-level--cleared", _progression.Profile.IsCleared(number));
            }
        }

        private void RefreshNotice()
        {
            string notice = NoticeKey(_profileStatus) ?? NoticeKey(_settingsStatus);
            _notice.text = notice == null ? string.Empty : _text.Get(notice);
            Ui.SetVisible(_notice, notice != null);
        }

        private static string NoticeKey(SaveLoadStatus status)
        {
            switch (status)
            {
                case SaveLoadStatus.RestoredFromBackup: return MetaText.SaveRestored;
                case SaveLoadStatus.Corrupted: return MetaText.SaveCorrupted;
                case SaveLoadStatus.TooNew: return MetaText.SaveTooNew;
                default: return null;
            }
        }
    }
}
