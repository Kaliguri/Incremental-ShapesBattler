using System;
using System.Collections.Generic;
using ShapesBattler.Core.Timing;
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
    /// Экран боя на UI Toolkit: верхняя плашка (уровень, волна, HP, золото) и управление темпом — скорость игры,
    /// пауза, выход из боя.
    /// </summary>
    /// <remarks>
    /// Весь текст идёт через лок-ключи (<see cref="BattleText"/>); <see cref="Refresh"/> пересобирает его при смене
    /// языка. Итог попытки — отдельный экран меты, dev-инструменты — <c>DevPanel</c>.
    ///
    /// Кнопки слушают <see cref="ClickEvent"/>, а не <c>Button.clicked</c>: такое нажатие можно воспроизвести из
    /// редактора.
    /// </remarks>
    public sealed class BattleHud
    {
        private const string ActiveClass = "stand-button--active";
        private const string HiddenClass = "battle-hidden";

        private readonly BattleText _text;
        private readonly List<Button> _speedButtons = new List<Button>();

        private VisualElement _root;
        private Label _title;
        private VisualElement _hpFill;
        private Label _hpLabel;
        private Label _gold;
        private Button _pauseButton;
        private Button _exitButton;
        private BattleHudState _shown;
        private bool _hasShown;

        public BattleHud(BattleText text)
        {
            _text = text;
        }

        /// <summary>Игрок выбрал скорость игры.</summary>
        public event Action<GameSpeed> SpeedRequested;

        /// <summary>Игрок нажал паузу.</summary>
        public event Action PauseToggled;

        /// <summary>Игрок вышел из боя: попытка кончается отступлением.</summary>
        public event Action ExitRequested;

        /// <summary>Строит экран внутри <paramref name="parent"/>; до <see cref="SetVisible"/> он скрыт.</summary>
        public void Build(VisualElement parent)
        {
            _root = new VisualElement { name = "battle-screen", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("screen");
            _root.AddToClassList(HiddenClass);
            parent.Add(_root);

            BuildTopBar(_root);
            BuildControls(_root);
            Refresh();
        }

        /// <summary>Корень экрана: слой цифр боя строится внутри него и прячется вместе с ним.</summary>
        public VisualElement Root => _root;

        /// <summary>Показывает или прячет экран.</summary>
        public void SetVisible(bool visible) => _root.EnableInClassList(HiddenClass, !visible);

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _pauseButton.text = _text.Get(BattleText.Pause);
            _exitButton.text = _text.Get(BattleText.Exit);
            _hasShown = false;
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

        /// <summary>Подсвечивает выбранную скорость и паузу.</summary>
        public void ShowTempo(GameSpeed speed, bool paused)
        {
            for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].EnableInClassList(ActiveClass, i == (int)speed);
            _pauseButton.EnableInClassList(ActiveClass, paused);
        }

        private void BuildTopBar(VisualElement root)
        {
            var bar = new VisualElement { name = "battle-top", pickingMode = PickingMode.Ignore };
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

        private void BuildControls(VisualElement root)
        {
            var panel = new VisualElement { name = "battle-controls" };
            panel.AddToClassList("battle-controls");
            root.Add(panel);

            foreach (GameSpeed speed in (GameSpeed[])Enum.GetValues(typeof(GameSpeed)))
            {
                GameSpeed captured = speed;
                Button button = MakeButton(panel, $"speed-{speed}", $"×{speed.TickMultiplier()}", "stand-button");
                button.RegisterCallback<ClickEvent>(_ => SpeedRequested?.Invoke(captured));
                _speedButtons.Add(button);
            }

            _pauseButton = MakeButton(panel, "pause", string.Empty, "stand-button");
            _pauseButton.RegisterCallback<ClickEvent>(_ => PauseToggled?.Invoke());
            _exitButton = MakeButton(panel, "exit", string.Empty, "stand-button");
            _exitButton.RegisterCallback<ClickEvent>(_ => ExitRequested?.Invoke());
        }

        private static Label MakeLabel(string name, string className)
        {
            var label = new Label { name = name };
            label.AddToClassList(className);
            return label;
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
