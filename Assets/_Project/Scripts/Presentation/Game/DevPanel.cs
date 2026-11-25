using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Dev-панель поверх всех режимов: бой на любом уровне и полигоне, переиграть, читы прогресса, замер.
    /// Прячется и показывается клавишей F1.
    /// </summary>
    /// <remarks>
    /// Читы заменили захардкоженный снимок «прокачанного» мага (ГД-решение 2026-11-22/14): проверка уровней идёт
    /// через настоящее дерево. Подписи инструмента разработки не локализуются, как и на стенде массовки. В
    /// отладочной сборке (и в редакторе) панель видна с первого кадра.
    /// </remarks>
    public sealed class DevPanel : IDisposable
    {
        private const float GoldCheat = 100f;

        private readonly InputAction _toggle = new InputAction("ToggleDevPanel", InputActionType.Button, "<Keyboard>/f1");

        private VisualElement _root;
        private Label _stats;

        /// <summary>Бой на уровне по индексу в списке, переданном в <see cref="Build"/>.</summary>
        public event Action<int> LevelRequested;

        public event Action RestartRequested;
        public event Action GoldRequested;
        public event Action BuyAllRequested;
        public event Action ResetRequested;

        /// <summary>Показать дерево целиком, минуя видимость и стадии: смотреть итоговый образ (ГД-решение 2026-11-25/10).</summary>
        public event Action RevealTreeRequested;

        /// <summary>Сколько золота даёт чит.</summary>
        public double GoldPerCheat => GoldCheat;

        /// <summary>Строит панель. <paramref name="levelLabels"/> — подписи кнопок уровней.</summary>
        public void Build(VisualElement parent, IReadOnlyList<string> levelLabels)
        {
            _root = new VisualElement { name = "dev-panel" };
            _root.AddToClassList("stand-panel");
            _root.AddToClassList("battle-dev");
            parent.Add(_root);

            AddText("Dev (F1)", "stand-title");
            AddText("Battle on level", "stand-caption");
            VisualElement levelRow = Row();
            for (int i = 0; i < levelLabels.Count; i++)
            {
                int index = i;
                AddButton(levelRow, $"dev-level-{i}", levelLabels[i], () => LevelRequested?.Invoke(index));
            }

            AddText("Progress", "stand-caption");
            VisualElement cheatRow = Row();
            AddButton(cheatRow, "dev-gold", $"+{GoldCheat:0} gold", () => GoldRequested?.Invoke());
            AddButton(cheatRow, "dev-buy-all", "Buy all", () => BuyAllRequested?.Invoke());
            AddButton(cheatRow, "dev-reset", "Reset save", () => ResetRequested?.Invoke());
            AddButton(cheatRow, "dev-reveal-tree", "Reveal tree", () => RevealTreeRequested?.Invoke());

            AddText(string.Empty, "stand-caption");
            AddButton(Row(), "dev-restart", "Restart battle", () => RestartRequested?.Invoke());

            _stats = AddText("measuring...", "stand-stats");
            _stats.name = "dev-stats";

            // Панель стартует скрытой и открывается по F1, когда нужна (ГД-решение 2026-11-25/2).
            Ui.SetVisible(_root, false);
            _toggle.performed += OnToggle;
            _toggle.Enable();
        }

        /// <summary>Выводит замер и счётчики попытки.</summary>
        public void ShowStats(double fps, int enemies, int kills, int shots)
        {
            _stats.text =
                $"FPS  {fps:0}\n" +
                $"Enemies  {enemies}\n" +
                $"Kills  {kills}\n" +
                $"Shots in flight  {shots}";
        }

        public void Dispose()
        {
            _toggle.performed -= OnToggle;
            _toggle.Dispose();
        }

        private void OnToggle(InputAction.CallbackContext _) => Ui.SetVisible(_root, _root.ClassListContains(Ui.Hidden));

        private VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("stand-row");
            _root.Add(row);
            return row;
        }

        private Label AddText(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            _root.Add(label);
            return label;
        }

        private static void AddButton(VisualElement parent, string name, string text, Action onClick)
        {
            Button button = Ui.Button(parent, name, "stand-button", _ => onClick());
            button.text = text;
        }
    }
}
