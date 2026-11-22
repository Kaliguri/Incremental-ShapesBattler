using System;
using System.Collections.Generic;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Battle;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>Что видит игрок на экране боя: уровень, волна, HP, золото попытки.</summary>
    public struct BattleHudState
    {
        public int LevelNumber;
        public bool ProvingGround;
        public int WavesSpawned;
        public int WaveCount;
        public float Hp;
        public float MaxHp;
        public double Gold;
    }

    /// <summary>
    /// Экран боя на UI Toolkit: верхняя плашка игрока, итог попытки и dev-панель фазы 2.
    /// </summary>
    /// <remarks>
    /// Плашка и итог — игровой текст, он идёт через лок-ключи (<see cref="BattleText"/>). Dev-панель (выбор уровня,
    /// скорость, снимок силы, замер) — инструмент разработки до меню фазы 3, её подписи не локализуются, как и на
    /// стенде массовки; стиль её кнопок общий со стендом.
    ///
    /// Кнопки слушают <see cref="ClickEvent"/>, а не <c>Button.clicked</c>: такое нажатие можно воспроизвести из
    /// редактора.
    /// </remarks>
    public sealed class BattleHud
    {
        private const string ActiveClass = "stand-button--active";
        private const string HiddenClass = "battle-hidden";

        private readonly UIDocument _document;
        private readonly IReadOnlyList<StyleSheet> _styleSheets;
        private readonly BattleText _text;
        private readonly List<Button> _levelButtons = new List<Button>();
        private readonly List<Button> _speedButtons = new List<Button>();

        private Label _title;
        private VisualElement _hpFill;
        private Label _hpLabel;
        private Label _gold;
        private VisualElement _result;
        private Label _resultTitle;
        private Label _resultGold;
        private Button _nextButton;
        private Button _pauseButton;
        private Button _baseLoadoutButton;
        private Button _devLoadoutButton;
        private Label _stats;
        private BattleHudState _shown;
        private bool _hasShown;

        public BattleHud(UIDocument document, IReadOnlyList<StyleSheet> styleSheets, BattleText text)
        {
            _document = document;
            _styleSheets = styleSheets;
            _text = text;
        }

        /// <summary>Игрок выбрал уровень; аргумент — индекс в списке, переданном в <see cref="Build"/>.</summary>
        public event Action<int> LevelRequested;

        /// <summary>Игрок выбрал скорость игры.</summary>
        public event Action<GameSpeed> SpeedRequested;

        /// <summary>Игрок нажал паузу.</summary>
        public event Action PauseToggled;

        /// <summary>Выбран снимок силы мага: <c>true</c> — dev-«прокачанный».</summary>
        public event Action<bool> LoadoutRequested;

        /// <summary>Игрок попросил переиграть попытку.</summary>
        public event Action RetryRequested;

        /// <summary>Игрок попросил следующий уровень.</summary>
        public event Action NextRequested;

        /// <summary>Строит экран. <paramref name="levelLabels"/> — подписи кнопок dev-выбора уровня.</summary>
        public void Build(IReadOnlyList<string> levelLabels)
        {
            VisualElement root = _document.rootVisualElement;
            if (root == null) throw new InvalidOperationException("UIDocument has no root yet: build the HUD after OnEnable.");
            foreach (StyleSheet sheet in _styleSheets) root.styleSheets.Add(sheet);

            BuildTopBar(root);
            BuildResult(root);
            BuildDevPanel(root, levelLabels);
        }

        /// <summary>Обновляет плашку; тексты пересобираются, только когда меняется число.</summary>
        public void ShowState(BattleHudState state)
        {
            bool first = !_hasShown;
            if (first || state.LevelNumber != _shown.LevelNumber || state.ProvingGround != _shown.ProvingGround ||
                state.WavesSpawned != _shown.WavesSpawned || state.WaveCount != _shown.WaveCount)
            {
                string level = state.ProvingGround ? _text.Get(BattleText.ProvingGround) : _text.Format(BattleText.Level, state.LevelNumber);
                _title.text = $"{level}  ·  {_text.Format(BattleText.Wave, Mathf.Max(1, state.WavesSpawned), state.WaveCount)}";
            }

            if (first || !Mathf.Approximately(state.Hp, _shown.Hp) || !Mathf.Approximately(state.MaxHp, _shown.MaxHp))
            {
                float share = state.MaxHp > 0f ? Mathf.Clamp01(state.Hp / state.MaxHp) : 0f;
                _hpFill.style.width = Length.Percent(share * 100f);
                _hpLabel.text = $"{Mathf.CeilToInt(Mathf.Max(0f, state.Hp))} / {Mathf.CeilToInt(state.MaxHp)}";
            }

            if (first || Math.Floor(state.Gold) != Math.Floor(_shown.Gold))
                _gold.text = _text.Format(BattleText.Gold, Math.Floor(state.Gold));

            _shown = state;
            _hasShown = true;
        }

        /// <summary>Показывает итог попытки или прячет его (<see cref="BattleOutcome.None"/>).</summary>
        public void ShowOutcome(BattleOutcome outcome, double gold, bool hasNext)
        {
            _result.EnableInClassList(HiddenClass, outcome == BattleOutcome.None);
            if (outcome == BattleOutcome.None) return;

            _resultTitle.text = _text.Get(outcome == BattleOutcome.Victory ? BattleText.Victory : BattleText.Defeat);
            _resultTitle.EnableInClassList("battle-result-title--defeat", outcome == BattleOutcome.Defeat);
            _resultGold.text = _text.Format(BattleText.GoldEarned, Math.Floor(gold));
            _nextButton.EnableInClassList(HiddenClass, !(outcome == BattleOutcome.Victory && hasNext));
        }

        /// <summary>Подсвечивает выбранное на dev-панели.</summary>
        public void ShowSelection(int levelIndex, GameSpeed speed, bool paused, bool devLoadout)
        {
            for (int i = 0; i < _levelButtons.Count; i++) _levelButtons[i].EnableInClassList(ActiveClass, i == levelIndex);
            for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].EnableInClassList(ActiveClass, i == (int)speed);
            _pauseButton.EnableInClassList(ActiveClass, paused);
            _baseLoadoutButton.EnableInClassList(ActiveClass, !devLoadout);
            _devLoadoutButton.EnableInClassList(ActiveClass, devLoadout);
        }

        /// <summary>Выводит замер и счётчики попытки на dev-панель.</summary>
        public void ShowStats(double fps, int enemies, BattleReport total)
        {
            _stats.text =
                $"FPS  {fps:0}\n" +
                $"Enemies  {enemies}\n" +
                $"Kills  {total.Kills}\n" +
                $"Spikes  {total.SpikesThrown}   dodged {total.Dodges}\n" +
                $"Counter-shots  {total.CounterShots}\n" +
                $"Damage taken  {total.DamageTaken:0.#}";
        }

        private void BuildTopBar(VisualElement root)
        {
            var bar = new VisualElement { name = "battle-top" };
            bar.AddToClassList("battle-top");
            root.Add(bar);

            _title = MakeLabel("battle-title", "battle-title");
            bar.Add(_title);

            var hpBar = new VisualElement { name = "hp-bar" };
            hpBar.AddToClassList("battle-hp");
            _hpFill = new VisualElement { name = "hp-fill" };
            _hpFill.AddToClassList("battle-hp-fill");
            hpBar.Add(_hpFill);
            _hpLabel = MakeLabel("hp-label", "battle-hp-label");
            hpBar.Add(_hpLabel);
            bar.Add(hpBar);

            _gold = MakeLabel("gold", "battle-gold");
            bar.Add(_gold);
        }

        private void BuildResult(VisualElement root)
        {
            _result = new VisualElement { name = "battle-result" };
            _result.AddToClassList("battle-result");
            _result.AddToClassList(HiddenClass);
            root.Add(_result);

            var card = new VisualElement();
            card.AddToClassList("battle-result-card");
            _result.Add(card);

            _resultTitle = MakeLabel("result-title", "battle-result-title");
            card.Add(_resultTitle);
            _resultGold = MakeLabel("result-gold", "battle-result-gold");
            card.Add(_resultGold);

            var row = new VisualElement();
            row.AddToClassList("stand-row");
            card.Add(row);
            Button retry = MakeButton(row, "retry", _text.Get(BattleText.Retry), "battle-result-button");
            retry.RegisterCallback<ClickEvent>(_ => RetryRequested?.Invoke());
            _nextButton = MakeButton(row, "next", _text.Get(BattleText.Next), "battle-result-button");
            _nextButton.RegisterCallback<ClickEvent>(_ => NextRequested?.Invoke());
        }

        private void BuildDevPanel(VisualElement root, IReadOnlyList<string> levelLabels)
        {
            var panel = new VisualElement { name = "battle-dev" };
            panel.AddToClassList("stand-panel");
            panel.AddToClassList("battle-dev");
            root.Add(panel);

            panel.Add(MakeText("Battle (dev)", "stand-title"));

            panel.Add(MakeText("Level", "stand-caption"));
            VisualElement levelRow = MakeRow(panel);
            for (int i = 0; i < levelLabels.Count; i++)
            {
                int index = i;
                Button button = MakeButton(levelRow, $"level-{i}", levelLabels[i], "stand-button");
                button.RegisterCallback<ClickEvent>(_ => LevelRequested?.Invoke(index));
                _levelButtons.Add(button);
            }

            panel.Add(MakeText("Game speed", "stand-caption"));
            VisualElement speedRow = MakeRow(panel);
            foreach (GameSpeed speed in (GameSpeed[])Enum.GetValues(typeof(GameSpeed)))
            {
                GameSpeed captured = speed;
                Button button = MakeButton(speedRow, $"speed-{speed}", $"×{speed.TickMultiplier()}", "stand-button");
                button.RegisterCallback<ClickEvent>(_ => SpeedRequested?.Invoke(captured));
                _speedButtons.Add(button);
            }

            _pauseButton = MakeButton(speedRow, "pause", "Pause", "stand-button");
            _pauseButton.RegisterCallback<ClickEvent>(_ => PauseToggled?.Invoke());

            panel.Add(MakeText("Hero loadout", "stand-caption"));
            VisualElement loadoutRow = MakeRow(panel);
            _baseLoadoutButton = MakeButton(loadoutRow, "loadout-base", "Base", "stand-button");
            _baseLoadoutButton.RegisterCallback<ClickEvent>(_ => LoadoutRequested?.Invoke(false));
            _devLoadoutButton = MakeButton(loadoutRow, "loadout-dev", "Upgraded", "stand-button");
            _devLoadoutButton.RegisterCallback<ClickEvent>(_ => LoadoutRequested?.Invoke(true));

            panel.Add(MakeText(string.Empty, "stand-caption"));
            Button restart = MakeButton(MakeRow(panel), "restart", "Restart", "stand-button");
            restart.RegisterCallback<ClickEvent>(_ => RetryRequested?.Invoke());

            _stats = MakeText("measuring...", "stand-stats");
            _stats.name = "stats";
            panel.Add(_stats);
        }

        private static Label MakeLabel(string name, string className)
        {
            var label = new Label { name = name };
            label.AddToClassList(className);
            return label;
        }

        private static Label MakeText(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        private static VisualElement MakeRow(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("stand-row");
            parent.Add(row);
            return row;
        }

        private static Button MakeButton(VisualElement parent, string name, string text, string className)
        {
            var button = new Button { name = name, text = text };
            button.AddToClassList(className);
            parent.Add(button);
            return button;
        }
    }
}
