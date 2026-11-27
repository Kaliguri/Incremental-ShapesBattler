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
    /// прохождению, живут здесь, а не в главном меню. Уровень выбирается плиткой (/37). Описания уровней — строки-заглушки
    /// с ключами <c>level.desc.{N}</c> (/33). Стрелки влево-вправо листают открытые уровни, Enter начинает выбранный.
    /// </remarks>
    public sealed class HubScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<BeamLevelTile> _levelItems = new List<BeamLevelTile>();
        private readonly UiCascade _cascade = new UiCascade();

        private VisualElement _root;
        private Label _notice;
        private BeamTile _start;
        private BeamTile _upgrades;
        private BeamTile _settings;
        private BeamTile _menu;
        private BeamTitle _levelsTitle;
        private VisualElement _levelGrid;
        private Label _descriptionTitle;
        private Label _descriptionText;
        private HotkeyBar _bar;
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
            _levelGrid = UiKit.Find<VisualElement>(_root, "hub-level-grid");
            _descriptionTitle = UiKit.Find<Label>(_root, "hub-description-title");
            _descriptionText = UiKit.Find<Label>(_root, "hub-description-text");

            foreach (LevelDefinition level in _progression.Levels)
            {
                int number = level.Number;
                var item = new BeamLevelTile { name = $"hub-level-{number}" };
                item.SetNumber(number);
                item.Clicked += () => Select(number);
                _levelGrid.Add(item);
                _levelItems.Add(item);
            }

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "hub-hotkeys"))
                .Bind(HotkeyKey.Enter, _start)
                .Bind(HotkeyKey.Escape, _menu)
                .AddPair(HotkeyKey.Left, () => Step(-1), HotkeyKey.Right, () => Step(1));

            _progression.Profile.Changed += RefreshProgress;
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            bool appearing = visible && _root.ClassListContains(Ui.Hidden);
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (!visible) return;

            RefreshProgress();

            // Вход в хаб — плитки, затем уровни всплывают каскадом (ГД-решение 2026-11-27/1).
            if (!appearing) return;

            var order = new List<VisualElement> { _start, _upgrades, _settings, _menu };
            order.AddRange(_levelItems);
            _cascade.Play(order);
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
            _bar.SetLabels(_text.Get(MetaText.HotkeyLevel));
            RefreshProgress();
            RefreshNotice();
        }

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
                BeamLevelTile item = _levelItems[i];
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

        /// <summary>Ближайший открытый уровень влево (−1) или вправо (+1) по сетке.</summary>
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
