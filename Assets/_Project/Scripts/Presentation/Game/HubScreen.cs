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
    /// Хаб слота: «Начать уровень», «Прокачка» с золотом и числом доступных покупок, настройки, главное меню, список
    /// уровней и описание выбранного.
    /// </summary>
    /// <remarks>
    /// Раскладка Макса со страницы «2 Хаб» вайрфреймов (ГД-решения 2026-11-23/27, /29): уровни и всё, что относится к
    /// прохождению, живут здесь, а не в главном меню. Описания уровней — строки-заглушки с ключами
    /// <c>level.desc.{N}</c> (/33). Стрелки вверх-вниз листают открытые уровни, Enter начинает выбранный.
    /// </remarks>
    public sealed class HubScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<BeamListItem> _levelItems = new List<BeamListItem>();

        private VisualElement _root;
        private Label _notice;
        private BeamTile _start;
        private BeamTile _upgrades;
        private BeamTile _settings;
        private BeamTile _menu;
        private BeamTitle _levelsTitle;
        private ScrollView _levelList;
        private Label _descriptionTitle;
        private Label _descriptionText;
        private BeamProfileChip _profile;
        private HotkeyBar _bar;
        private int _slot = -1;
        private SaveLoadStatus _profileStatus;

        public HubScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>«Начать уровень»: попытка на выбранном уровне.</summary>
        public event Action BattleRequested;

        /// <summary>«Прокачка»: в дерево.</summary>
        public event Action TreeRequested;

        public event Action SettingsRequested;

        /// <summary>«Главное меню».</summary>
        public event Action MenuRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Hub, parent, "hub-screen");
            _root.AddToClassList(Ui.Hidden);
            _notice = UiKit.Find<Label>(_root, "hub-notice");

            _start = Tile("hub-start", () => BattleRequested?.Invoke());
            _upgrades = Tile("hub-upgrades", () => TreeRequested?.Invoke());
            _settings = Tile("hub-settings", () => SettingsRequested?.Invoke());
            _menu = Tile("hub-menu", () => MenuRequested?.Invoke());
            _levelsTitle = UiKit.Find<BeamTitle>(_root, "hub-levels-title");
            _levelList = UiKit.Find<ScrollView>(_root, "hub-level-list");
            _descriptionTitle = UiKit.Find<Label>(_root, "hub-description-title");
            _descriptionText = UiKit.Find<Label>(_root, "hub-description-text");
            _profile = UiKit.Find<BeamProfileChip>(_root, "hub-profile");

            foreach (LevelDefinition level in _progression.Levels)
            {
                int number = level.Number;
                var item = new BeamListItem { name = $"hub-level-{number}" };
                item.Clicked += () => Select(number);
                _levelList.Add(item);
                _levelItems.Add(item);
            }

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "hub-hotkeys"))
                .Add(HotkeyKey.Enter, () => BattleRequested?.Invoke())
                .Add(HotkeyKey.Escape, () => MenuRequested?.Invoke())
                .AddPair(HotkeyKey.Up, () => Step(-1), HotkeyKey.Down, () => Step(1));

            _progression.Profile.Changed += RefreshProgress;
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (visible) RefreshProgress();
        }

        /// <summary>Слот, в котором играет игрок: его номер на чипе слева снизу.</summary>
        public void SetSlot(int index)
        {
            _slot = index;
            RefreshSlot();
        }

        /// <summary>Запоминает, чем кончилось чтение слота: беда с диском видна игроку.</summary>
        public void ShowSaveStatus(SaveLoadStatus profile)
        {
            _profileStatus = profile;
            RefreshNotice();
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _start.Title = Caps(MetaText.HubStart);
            _upgrades.Title = Caps(MetaText.HubUpgrades);
            _settings.Title = Caps(MetaText.MenuSettings);
            _menu.Title = Caps(MetaText.HubMenu);
            _levelsTitle.text = Caps(MetaText.MenuLevels);
            _bar.SetLabels(_text.Get(MetaText.HubStart), _text.Get(MetaText.HubMenu), _text.Get(MetaText.HotkeyLevel));
            RefreshProgress();
            RefreshNotice();
            RefreshSlot();
        }

        private void RefreshSlot() => _profile.SetText(_slot < 0 ? string.Empty : _text.Format(MetaText.SlotsSlot, _slot + 1));

        private void RefreshProgress()
        {
            if (_root == null) return;

            int selected = _progression.Profile.SelectedLevel;
            _start.Caption = BeamStyle.Caps(_text.Format(MetaText.HubLevel, selected));
            _upgrades.Caption = _text.Format(MetaText.HubUpgradesCaption,
                MetaText.GoldAmount(_progression.Profile.Gold), _progression.AffordableCount());

            for (int i = 0; i < _levelItems.Count; i++)
            {
                int number = _progression.Levels[i].Number;
                bool unlocked = _progression.IsUnlocked(number);
                bool cleared = _progression.Profile.IsCleared(number);
                BeamListItem item = _levelItems[i];
                string state = cleared ? Caps(MetaText.HubCleared) : unlocked ? string.Empty : Caps(MetaText.HubLocked);
                item.SetText(number.ToString("00"), BeamStyle.Caps(_text.Format(MetaText.HubLevel, number)), state);
                item.Available = unlocked;
                item.SetDone(cleared);
                item.SetCurrent(number == selected);
            }

            _descriptionTitle.text = BeamStyle.Caps(_text.Format(MetaText.HubLevel, selected));
            _descriptionText.text = _text.Get(MetaText.LevelDescription(selected));
        }

        private void Select(int number)
        {
            if (_progression.IsUnlocked(number)) _progression.SelectLevel(number);
        }

        /// <summary>Ближайший открытый уровень вверх (−1) или вниз (+1) по списку.</summary>
        private void Step(int direction)
        {
            IReadOnlyList<LevelDefinition> levels = _progression.Levels;
            int current = -1;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i].Number == _progression.Profile.SelectedLevel) current = i;
            }

            for (int i = current + direction; i >= 0 && i < levels.Count; i += direction)
            {
                if (!_progression.IsUnlocked(levels[i].Number)) continue;

                _progression.SelectLevel(levels[i].Number);
                _levelList.ScrollTo(_levelItems[i]);
                return;
            }
        }

        private BeamTile Tile(string elementName, Action action)
        {
            BeamTile tile = UiKit.Find<BeamTile>(_root, elementName);
            tile.Clicked += action;
            return tile;
        }

        private void RefreshNotice()
        {
            string notice = MenuScreen.NoticeKey(_profileStatus);
            _notice.text = notice == null ? string.Empty : _text.Get(notice);
            Ui.SetVisible(_notice, notice != null);
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));
    }
}
