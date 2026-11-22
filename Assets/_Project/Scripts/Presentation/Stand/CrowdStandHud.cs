using System;
using System.Collections.Generic;
using ShapesBattler.Core.Timing;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Stand
{
    /// <summary>
    /// Панель стенда массовки на UI Toolkit: переключатели числа фигур и скорости, кнопка перезапуска и замер.
    /// </summary>
    /// <remarks>
    /// Стенд — инструмент разработки, а не игровой экран, поэтому подписи не идут через лок-ключи: это числа,
    /// единицы и пара служебных слов, которые игрок не увидит.
    ///
    /// Кнопки слушают <see cref="ClickEvent"/>, а не <c>Button.clicked</c>: такое нажатие можно воспроизвести
    /// из редактора (замер по ступеням без рук).
    /// </remarks>
    public sealed class CrowdStandHud
    {
        private const string ActiveClass = "stand-button--active";

        private readonly UIDocument _document;
        private readonly StyleSheet _styleSheet;
        private readonly List<Button> _countButtons = new List<Button>();
        private readonly List<Button> _speedButtons = new List<Button>();
        private Label _stats;

        public CrowdStandHud(UIDocument document, StyleSheet styleSheet)
        {
            _document = document;
            _styleSheet = styleSheet;
        }

        /// <summary>Игрок выбрал ступень числа фигур; аргумент — индекс ступени.</summary>
        public event Action<int> CountStepRequested;

        /// <summary>Игрок выбрал скорость игры.</summary>
        public event Action<GameSpeed> SpeedRequested;

        /// <summary>Игрок попросил расставить толпу заново.</summary>
        public event Action RespawnRequested;

        /// <summary>Строит панель. Зовётся на старте сцены, когда у документа уже есть корень.</summary>
        public void Build(IReadOnlyList<int> countSteps)
        {
            VisualElement root = _document.rootVisualElement;
            if (root == null) throw new InvalidOperationException("UIDocument has no root yet: build the HUD after OnEnable.");

            root.styleSheets.Add(_styleSheet);

            var panel = new VisualElement { name = "stand-panel" };
            panel.AddToClassList("stand-panel");
            root.Add(panel);

            panel.Add(MakeLabel("Crowd stand", "stand-title"));

            panel.Add(MakeLabel("Shapes", "stand-caption"));
            var countRow = MakeRow(panel);
            for (int i = 0; i < countSteps.Count; i++)
            {
                int step = i;
                Button button = MakeButton(countRow, $"count-{countSteps[i]}", FormatCount(countSteps[i]));
                button.RegisterCallback<ClickEvent>(_ => CountStepRequested?.Invoke(step));
                _countButtons.Add(button);
            }

            panel.Add(MakeLabel("Game speed", "stand-caption"));
            var speedRow = MakeRow(panel);
            foreach (GameSpeed speed in (GameSpeed[])Enum.GetValues(typeof(GameSpeed)))
            {
                GameSpeed captured = speed;
                Button button = MakeButton(speedRow, $"speed-{speed}", $"×{speed.TickMultiplier()}");
                button.RegisterCallback<ClickEvent>(_ => SpeedRequested?.Invoke(captured));
                _speedButtons.Add(button);
            }

            panel.Add(MakeLabel(string.Empty, "stand-caption"));
            Button respawn = MakeButton(MakeRow(panel), "respawn", "Respawn");
            respawn.RegisterCallback<ClickEvent>(_ => RespawnRequested?.Invoke());

            _stats = MakeLabel("measuring...", "stand-stats");
            _stats.name = "stats";
            panel.Add(_stats);
        }

        /// <summary>Подсвечивает выбранные ступени.</summary>
        public void ShowSelection(int countStep, GameSpeed speed)
        {
            for (int i = 0; i < _countButtons.Count; i++) _countButtons[i].EnableInClassList(ActiveClass, i == countStep);
            for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].EnableInClassList(ActiveClass, i == (int)speed);
        }

        /// <summary>Выводит замер.</summary>
        public void ShowStats(FrameStats stats, int agents, long droppedTicks)
        {
            _stats.text =
                $"FPS  {stats.Fps:0}   ({stats.FrameMilliseconds:0.0} ms)\n" +
                $"Shapes  {agents:N0}\n" +
                $"Sim tick  {stats.SimMillisecondsPerTick:0.00} ms   × {stats.TicksPerSecond:0}/s\n" +
                $"Render prep  {stats.RenderMilliseconds:0.00} ms\n" +
                $"Dropped ticks  {droppedTicks}";
        }

        private static string FormatCount(int count) => count % 1000 == 0 ? $"{count / 1000}k" : count.ToString();

        private static Label MakeLabel(string text, string className)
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

        private static Button MakeButton(VisualElement parent, string name, string text)
        {
            var button = new Button { name = name, text = text };
            button.AddToClassList("stand-button");
            parent.Add(button);
            return button;
        }
    }
}
