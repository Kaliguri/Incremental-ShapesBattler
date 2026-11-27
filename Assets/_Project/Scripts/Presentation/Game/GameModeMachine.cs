using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Presentation.Beam;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Battle;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>Режим игры: какой экран перед игроком.</summary>
    public enum GameMode
    {
        Menu = 0,
        Tree = 1,
        Battle = 2,
        Results = 3,
        Slots = 4,
        Hub = 5,
    }

    /// <summary>
    /// Машина режимов: меню, дерево, бой, итоги. Владеет переходами цикла
    /// <c>Меню → Дерево ⇄ Бой → Итоги → Дерево</c> и мостом «дерево → снимок силы → бой → зачисление».
    /// </summary>
    /// <remarks>
    /// Цикл — <c>gdd/10-vision/vision.md</c> §«Три режима». Одна сцена: арена с камерой живёт всегда, режим только
    /// переключает экраны UI и решает, идёт ли бой. Попытка кончается одним из трёх исходов — победа, смерть или
    /// выход игрока — и каждый сразу зачисляет золото попытки и пишет сейв (<see cref="Progression.Settle"/>).
    /// Настройки — оверлей меню, хаба или паузы, а не режим: из них возвращаются туда же. Меню паузы — тоже оверлей
    /// боя: пока оно открыто, бой держится (<see cref="BattleLoop.SetHeld"/>), а всё, что заканчивает попытку, идёт
    /// через подтверждение (ГД-решения 2026-11-23/31, /32). «Сдаться» показывает итоги, «Главное меню» и «Выход»
    /// зачисляют попытку как отступление без итогов (/34).
    /// </remarks>
    public sealed class GameModeMachine : IStartable, ITickable, IDisposable
    {
        private readonly UIDocument _document;
        private readonly IReadOnlyList<StyleSheet> _styleSheets;
        private readonly BattleConfig _battleConfig;
        private readonly Progression _progression;
        private readonly SaveSlots _saveSlots;
        private readonly SlotsScreen _slots;
        private readonly HubScreen _hub;
        private readonly PauseScreen _pause;
        private readonly SettingsStore _settingsStore;
        private readonly SettingsApplier _settingsApplier;
        private readonly BattleLoop _battle;
        private readonly BattleHud _hud;
        private readonly MenuScreen _menu;
        private readonly SettingsScreen _settings;
        private readonly TreeScreen _tree;
        private readonly ResultsScreen _results;
        private readonly ConfirmDialog _dialog;
        private readonly UiKit _kit;
        private readonly DevPanel _dev;
        private readonly FloatingNumbers _numbers;
        private readonly Camera _camera;
        private readonly List<LevelDefinition> _devLevels = new List<LevelDefinition>();

        private readonly ScreenWipe _wipe = new ScreenWipe();
        private GameMode _mode;
        private bool _slotOpen;

        public GameModeMachine(
            UIDocument document,
            IReadOnlyList<StyleSheet> styleSheets,
            BattleConfig battleConfig,
            Progression progression,
            SaveSlots saveSlots,
            SlotsScreen slots,
            HubScreen hub,
            PauseScreen pause,
            SettingsStore settingsStore,
            SettingsApplier settingsApplier,
            BattleLoop battle,
            BattleHud hud,
            MenuScreen menu,
            SettingsScreen settings,
            TreeScreen tree,
            ResultsScreen results,
            ConfirmDialog dialog,
            UiKit kit,
            DevPanel dev,
            FloatingNumbers numbers,
            Camera camera)
        {
            _document = document;
            _styleSheets = styleSheets;
            _battleConfig = battleConfig;
            _progression = progression;
            _saveSlots = saveSlots;
            _slots = slots;
            _hub = hub;
            _pause = pause;
            _settingsStore = settingsStore;
            _settingsApplier = settingsApplier;
            _battle = battle;
            _hud = hud;
            _menu = menu;
            _settings = settings;
            _tree = tree;
            _results = results;
            _dialog = dialog;
            _kit = kit;
            _dev = dev;
            _numbers = numbers;
            _camera = camera;
        }

        /// <summary>Текущий режим.</summary>
        public GameMode Mode => _mode;

        public void Start()
        {
            _progression.Tree.Validate();
            _settingsStore.Load();
            _settingsApplier.ApplyCurrent();
            _saveSlots.MigrateLegacyProfile();

            VisualElement root = _document.rootVisualElement;
            if (root == null) throw new InvalidOperationException("UIDocument has no root yet: build the screens after OnEnable.");
            foreach (StyleSheet sheet in _styleSheets) root.styleSheets.Add(sheet);
            root.styleSheets.Add(_kit.Theme);
            root.styleSheets.Add(_kit.Components);
            root.styleSheets.Add(_kit.Screens);
            ApplyTheme();

            _hud.Build(root);
            _numbers.Build(_hud.Root, _camera);

            // Экраны меты — свой слой над HUD боя: шрифт Beam (USS .meta-layer) наследуется только ими, HUD боя не трогается.
            var meta = new VisualElement { name = "meta-layer", pickingMode = PickingMode.Ignore };
            meta.AddToClassList("meta-layer");
            root.Add(meta);
            _tree.Build(meta);
            _results.Build(meta);
            _hub.Build(meta);
            _menu.Build(meta);
            _pause.Build(meta);
            _settings.Build(meta);
            _wipe.Build(meta);
            _slots.Build(meta);
            _dialog.Build(meta);
            _battle.Initialize();
            ApplyCastMode();

            _devLevels.AddRange(_battleConfig.Levels);
            _devLevels.Add(_battleConfig.ProvingGround);
            var labels = new List<string>();
            foreach (LevelDefinition level in _devLevels) labels.Add(level.DevOnly ? "Proving" : level.Number.ToString());
            _dev.Build(root, labels);

            _menu.ShowSaveStatus(SaveLoadStatus.Ok, _settingsStore.Status);
            Subscribe();
            Enter(GameMode.Menu);
        }

        /// <summary>Время в игре идёт, пока слот открыт: в хабе, дереве, бою и итогах.</summary>
        public void Tick()
        {
            if (_slotOpen) _progression.Profile.AddPlayTime(Time.unscaledDeltaTime);
        }

        public void Dispose()
        {
            if (_slotOpen) _progression.SaveNow();
            LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            _settingsApplier.Applied -= ApplyTheme;
            _settingsApplier.Applied -= ApplyCastMode;
            _battle.AttemptEnded -= OnAttemptEnded;
            _battle.StatsMeasured -= _dev.ShowStats;
        }

        private void Subscribe()
        {
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
            _settingsApplier.Applied += ApplyTheme;
            _settingsApplier.Applied += ApplyCastMode;

            _menu.ContinueRequested += OpenSlot;
            _menu.NewGameRequested += () => Enter(GameMode.Slots);
            _slots.SlotChosen += OpenSlot;
            _hub.BattleRequested += () => StartAttempt(_progression.SelectedLevel);
            _hub.TreeRequested += () =>
            {
                _tree.SetReadOnly(false);
                Enter(GameMode.Tree);
            };
            _hub.SettingsRequested += () => _settings.SetVisible(true);
            _hub.MenuRequested += ToMainMenu;
            _slots.BackRequested += () => Enter(GameMode.Menu);
            _menu.SettingsRequested += () => _settings.SetVisible(true);
            _menu.QuitRequested += AskQuit;
            _settings.BackRequested += () => _settings.SetVisible(false);

            _tree.BackRequested += OnTreeBack;

            _hud.MenuRequested += OpenPause;
            _pause.OpenRequested += OpenPause;
            _pause.ResumeRequested += ClosePause;
            _pause.SurrenderRequested += () => _dialog.Show(MetaText.DialogSurrenderTitle, MetaText.DialogSurrenderBody, Retreat);
            _pause.TreeRequested += () =>
            {
                _pause.SetVisible(false);
                _tree.SetReadOnly(true);
                _tree.SetVisible(true);
            };
            _pause.SettingsRequested += () => _settings.SetVisible(true);
            _pause.MainMenuRequested += () => _dialog.Show(MetaText.DialogLeaveTitle, MetaText.DialogLeaveBody, LeaveToMainMenu);
            _pause.QuitRequested += () => _dialog.Show(MetaText.DialogQuitTitle, MetaText.DialogQuitBattleBody, LeaveAndQuit);
            _battle.AttemptEnded += OnAttemptEnded;
            _battle.StatsMeasured += _dev.ShowStats;

            _results.TreeRequested += () =>
            {
                _tree.SetReadOnly(false);
                Enter(GameMode.Tree);
            };
            _results.RetryRequested += () => StartAttempt(_battle.Level);
            _results.NextRequested += () =>
            {
                LevelDefinition next = _progression.NextOpenLevel(_battle.Level);
                if (next == null) return;

                _progression.SelectLevel(next.Number);
                StartAttempt(next);
            };

            // Читы правят прогресс открытого слота; без слота им писать некуда.
            _dev.LevelRequested += index =>
            {
                if (_slotOpen) StartAttempt(_devLevels[index]);
            };
            _dev.RestartRequested += () =>
            {
                if (_slotOpen && _battle.Level != null) StartAttempt(_battle.Level);
            };
            _dev.GoldRequested += () =>
            {
                if (_slotOpen) _progression.GrantGold(_dev.GoldPerCheat);
            };
            _dev.BuyAllRequested += () =>
            {
                if (_slotOpen) _progression.BuyAll();
            };
            _dev.ResetRequested += () =>
            {
                if (_slotOpen) _progression.ResetProfile();
            };
            _dev.RevealTreeRequested += () => _tree.SetRevealAll(!_tree.RevealAll);
        }

        private void Enter(GameMode mode)
        {
            // Смена экрана прячется за шторкой из ромбов (ГД-решение 2026-11-27/1); итоги встают поверх боя без неё —
            // у них свой вход, и бой за ними должен оставаться виден.
            if (mode != _mode && mode != GameMode.Results) _wipe.Play();
            _mode = mode;
            _settings.SetVisible(false);
            _pause.SetVisible(false);
            _battle.SetHeld(false);
            _pause.SetBattleActive(mode == GameMode.Battle);
            _menu.SetVisible(mode == GameMode.Menu);
            _tree.SetVisible(mode == GameMode.Tree);
            _hud.SetVisible(mode == GameMode.Battle || mode == GameMode.Results);
            _results.SetVisible(mode == GameMode.Results);
            _slots.SetVisible(mode == GameMode.Slots);
            _hub.SetVisible(mode == GameMode.Hub);
        }

        /// <summary>Вход в слот сохранения: пустой — новая игра в нём (ГД-решения 2026-11-23/27, /30).</summary>
        private void OpenSlot(int index)
        {
            if (_slotOpen) _progression.SaveNow();
            _progression.OpenSlot(_saveSlots.Store(index), DateTime.UtcNow);
            _slotOpen = true;
            _hub.ShowSaveStatus(_progression.ProfileStatus);
            Enter(GameMode.Hub);
        }

        /// <summary>В главное меню: накопленное время в игре пишется в слот.</summary>
        private void ToMainMenu()
        {
            if (_slotOpen) _progression.SaveNow();
            Enter(GameMode.Menu);
        }

        /// <summary>Попытка на уровне: дерево собирает снимок силы, бой получает его готовым.</summary>
        private void StartAttempt(LevelDefinition level)
        {
            ProgressionSnapshot snapshot = _progression.Snapshot();
            _battle.BeginAttempt(level, snapshot.Loadout);
            Enter(GameMode.Battle);
        }

        private void OnAttemptEnded(BattleOutcome outcome, double killGold)
        {
            AttemptEnd end = outcome == BattleOutcome.Victory ? AttemptEnd.Victory : AttemptEnd.Defeat;
            Settle(end, killGold);
        }

        /// <summary>«Сдаться»: исход «отступление», зачисляется золото за убийства, дальше итоги.</summary>
        private void Retreat()
        {
            if (_mode != GameMode.Battle || !_battle.Running) return;

            double killGold = _battle.KillGold;
            _battle.Abort();
            Settle(AttemptEnd.Retreat, killGold);
        }

        /// <summary>Конец попытки без итогов: «Главное меню» и «Выйти из игры» из паузы (ГД-решение 2026-11-23/34).</summary>
        private void SettleSilently()
        {
            if (_mode != GameMode.Battle || !_battle.Running) return;

            double killGold = _battle.KillGold;
            _battle.Abort();
            _progression.Settle(_battle.Level, AttemptEnd.Retreat, killGold);
        }

        private void LeaveToMainMenu()
        {
            SettleSilently();
            ToMainMenu();
        }

        private void LeaveAndQuit()
        {
            SettleSilently();
            if (_slotOpen) _progression.SaveNow();
            Quit();
        }

        /// <summary>
        /// Esc или кнопка меню в бою: бой держится, открывается меню паузы. Взведённый навык классического режима Esc
        /// сперва снимает — пауза открывается вторым нажатием (ГД-решение 2026-11-24/1).
        /// </summary>
        private void OpenPause()
        {
            if (_mode != GameMode.Battle || !_battle.Running || _pause.Visible) return;
            if (_battle.CancelArmedCast()) return;

            _battle.SetHeld(true);
            _pause.SetVisible(true);
        }

        private void ClosePause()
        {
            _pause.SetVisible(false);
            _battle.SetHeld(false);
        }

        /// <summary>«Вернуться» из дерева: в хаб, а из дерева-просмотра — обратно в паузу.</summary>
        private void OnTreeBack()
        {
            if (!_tree.ReadOnly)
            {
                Enter(GameMode.Hub);
                return;
            }

            _tree.SetVisible(false);
            _tree.SetReadOnly(false);
            _pause.SetVisible(true);
        }

        private void Settle(AttemptEnd end, double killGold)
        {
            AttemptResult result = _progression.Settle(_battle.Level, end, killGold);
            _results.Show(result, _progression.NextOpenLevel(_battle.Level) != null);
            Enter(GameMode.Results);
        }

        private void AskQuit() => _dialog.Show(MetaText.DialogQuitTitle, MetaText.DialogQuitBody, Quit);

        /// <summary>Настройки, которые читает бой: режим каста и выключатели веса ударов.</summary>
        private void ApplyCastMode()
        {
            SettingsData settings = _settingsApplier.Current;
            _battle.SetCastMode(settings.CastMode);
            _battle.SetJuice(settings.ScreenShake, settings.HitStop, settings.ScreenFlashes);
        }

        private void ApplyTheme() => BeamStyle.ApplyTheme(_document.rootVisualElement, _settingsApplier.Current.Theme, _settingsApplier.Current.Accent);

        private void OnLocaleChanged(Locale _)
        {
            _hud.Refresh();
            _menu.Refresh();
            _settings.Refresh();
            _tree.Refresh();
            _results.Refresh();
            _slots.Refresh();
            _hub.Refresh();
            _pause.Refresh();
            _dialog.Refresh();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
