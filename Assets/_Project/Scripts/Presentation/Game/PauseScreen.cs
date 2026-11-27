using System;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Меню паузы по Esc в бою: «Продолжить», «Сдаться», «Древо навыков (только просмотр)», «Настройки», «Выйти в
    /// главное меню», «Выйти из игры».
    /// </summary>
    /// <remarks>
    /// Состав и порядок — ГД-решение 2026-11-23/32, вид — страница «7 Меню паузы» вайрфреймов. Экран только сообщает,
    /// что выбрал игрок: подтверждение того, что заканчивает попытку (/31), и сам конец попытки решает машина режимов.
    ///
    /// Esc в бою ловит отдельный невидимый бар: в бою других баров меты нет, и он единственный в стопке хоткеев.
    /// Пока меню открыто, его бар лежит выше и забирает Esc себе — тот же Esc закрывает меню.
    /// </remarks>
    public sealed class PauseScreen
    {
        private readonly MetaText _text;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly BeamNavigation _navigation = new BeamNavigation();

        private VisualElement _root;
        private BeamTile _resume;
        private BeamTile _surrender;
        private BeamTile _tree;
        private BeamTile _settings;
        private BeamTile _mainMenu;
        private BeamTile _quit;
        private readonly UiCascade _cascade = new UiCascade();
        private HotkeyBar _bar;
        private HotkeyBar _battleBar;

        public PauseScreen(MetaText text, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>Esc в бою: открыть меню.</summary>
        public event Action OpenRequested;

        public event Action ResumeRequested;
        public event Action SurrenderRequested;
        public event Action TreeRequested;
        public event Action SettingsRequested;
        public event Action MainMenuRequested;
        public event Action QuitRequested;

        /// <summary>Открыто ли меню.</summary>
        public bool Visible => _root != null && !_root.ClassListContains(Ui.Hidden);

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Pause, parent, "pause-screen");
            _root.AddToClassList(Ui.Hidden);

            _resume = Item("pause-resume", () => ResumeRequested?.Invoke());
            _surrender = Item("pause-surrender", () => SurrenderRequested?.Invoke());
            _tree = Item("pause-tree", () => TreeRequested?.Invoke());
            _settings = Item("pause-settings", () => SettingsRequested?.Invoke());
            _mainMenu = Item("pause-main-menu", () => MainMenuRequested?.Invoke());
            _quit = Item("pause-quit", () => QuitRequested?.Invoke());

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "pause-hotkeys"))
                .Bind(HotkeyKey.Escape, _resume)
                .AddPair(HotkeyKey.Up, () => _navigation.Move(UnityEngine.Vector2.down), HotkeyKey.Down, () => _navigation.Move(UnityEngine.Vector2.up))
                .Add(HotkeyKey.Enter, _navigation.PressSelected);

            // Невидимый бар боя: контейнер чипов спрятан, клавиша работает.
            VisualElement battleKeys = UiKit.Find<VisualElement>(_root, "pause-battle-keys");
            battleKeys.parent.Remove(battleKeys);
            battleKeys.style.display = DisplayStyle.None;
            _battleBar = new HotkeyBar(_hotkeys, battleKeys).Add(HotkeyKey.Escape, () => OpenRequested?.Invoke());
            Refresh();
        }

        /// <summary>Бой идёт: Esc открывает меню. Вне боя Esc принадлежит экранам меты.</summary>
        public void SetBattleActive(bool active) => _battleBar.SetActive(active);

        public void SetVisible(bool visible)
        {
            bool appearing = visible && _root.ClassListContains(Ui.Hidden);
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (!visible) return;

            _navigation.Select(_resume);

            // Пауза — плитки всплывают каскадом (ГД-решение 2026-11-27/1).
            if (appearing) _cascade.Play(new VisualElement[] { _resume, _surrender, _tree, _settings, _mainMenu, _quit });
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _resume.Title = Caps(MetaText.PauseResume);
            _surrender.Title = Caps(MetaText.PauseSurrender);
            _tree.Title = Caps(MetaText.PauseTree);
            _settings.Title = Caps(MetaText.MenuSettings);
            _mainMenu.Title = Caps(MetaText.HubMenu);
            _quit.Title = Caps(MetaText.MenuQuit);
            _bar.SetLabels(_text.Get(MetaText.HotkeySelect), _text.Get(MetaText.HotkeyOk));
            _battleBar.SetLabels(_text.Get(MetaText.HotkeyMenu));
        }

        private BeamTile Item(string elementName, Action action)
        {
            BeamTile tile = UiKit.Find<BeamTile>(_root, elementName);
            tile.Clicked += action;
            _navigation.Add(tile);
            return tile;
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));
    }
}
