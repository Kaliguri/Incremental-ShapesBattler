using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Главное меню на языке Beam: список «играть, настройки, выход» слева, карточка открытых уровней и золота
    /// справа, строка о беде с сейвом и хоткей-бар.
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/10-vision/vision.md</c> §«Три режима»; вид — ГД-решения 2026-11-23/4 (раскладка Reach, фон
    /// картинкой) и /25 (фон пока заглушка из фигур, раскладка — <c>UI/Beam/MainMenu.uxml</c>). Сбой чтения сейва
    /// пришёл извне игры (диск), поэтому он обязан быть виден игроку, а не только в логе: строка над списком.
    /// </remarks>
    public sealed class MenuScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<Button> _levelButtons = new List<Button>();

        private VisualElement _root;
        private Label _logo;
        private Button _play;
        private Button _settings;
        private Button _quit;
        private Label _levelsCaption;
        private Label _gold;
        private Label _notice;
        private HotkeyBar _bar;
        private SaveLoadStatus _profileStatus;
        private SaveLoadStatus _settingsStatus;

        public MenuScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>«Играть»: в дерево с выбранным уровнем.</summary>
        public event Action PlayRequested;

        /// <summary>Игрок выбрал уровень в карточке; аргумент — номер уровня.</summary>
        public event Action<int> LevelChosen;

        public event Action SettingsRequested;
        public event Action QuitRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Menu, parent, "menu-screen");
            _root.AddToClassList(Ui.Hidden);

            _logo = UiKit.Find<Label>(_root, "menu-logo");
            _notice = UiKit.Find<Label>(_root, "menu-notice");
            _play = MenuItem("menu-play", () => PlayRequested?.Invoke());
            _settings = MenuItem("menu-settings", () => SettingsRequested?.Invoke());
            _quit = MenuItem("menu-quit", () => QuitRequested?.Invoke());
            _levelsCaption = UiKit.Find<Label>(_root, "menu-levels-caption");
            _gold = UiKit.Find<Label>(_root, "menu-gold");

            VisualElement grid = UiKit.Find<VisualElement>(_root, "menu-levels");
            foreach (LevelDefinition level in _progression.Levels)
            {
                int number = level.Number;
                Button button = Ui.Button(grid, $"menu-level-{number}", "menu-level", _ => LevelChosen?.Invoke(number));
                button.text = number.ToString();
                _levelButtons.Add(button);
            }

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "menu-hotkeys"))
                .Add(HotkeyKey.Enter, () => PlayRequested?.Invoke())
                .Add(HotkeyKey.Escape, () => QuitRequested?.Invoke());

            _progression.Profile.Changed += RefreshProgress;
            Refresh();
        }

        /// <summary>Запоминает, чем кончилось чтение сейвов, чтобы показать беду игроку.</summary>
        public void ShowSaveStatus(SaveLoadStatus profile, SaveLoadStatus settings)
        {
            _profileStatus = profile;
            _settingsStatus = settings;
            RefreshNotice();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _logo.text = BeamStyle.Caps(_text.Get(MetaText.MenuTitle));
            _play.text = BeamStyle.Caps(_text.Get(MetaText.MenuPlay));
            _settings.text = BeamStyle.Caps(_text.Get(MetaText.MenuSettings));
            _quit.text = BeamStyle.Caps(_text.Get(MetaText.MenuQuit));
            _levelsCaption.text = BeamStyle.Caps(_text.Get(MetaText.MenuLevels));
            _bar.SetLabels(BeamStyle.Caps(_text.Get(MetaText.MenuPlay)), BeamStyle.Caps(_text.Get(MetaText.MenuQuit)));
            RefreshProgress();
            RefreshNotice();
        }

        private Button MenuItem(string elementName, Action action)
        {
            Button button = UiKit.Find<Button>(_root, elementName);
            button.RegisterCallback<ClickEvent>(_ => action());
            return button;
        }

        private void RefreshProgress()
        {
            for (int i = 0; i < _levelButtons.Count; i++)
            {
                int number = _progression.Levels[i].Number;
                bool unlocked = _progression.IsUnlocked(number);
                _levelButtons[i].SetEnabled(unlocked);
                _levelButtons[i].EnableInClassList("menu-level--selected", number == _progression.Profile.SelectedLevel);
                _levelButtons[i].EnableInClassList("menu-level--cleared", _progression.Profile.IsCleared(number));
            }

            _gold.text = BeamStyle.Caps(_text.Format(MetaText.Gold, MetaText.GoldAmount(_progression.Profile.Gold)));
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
