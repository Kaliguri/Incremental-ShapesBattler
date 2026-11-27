using System;
using System.Collections.Generic;
using LitMotion;
using ShapesBattler.Meta;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Итоги попытки на языке Beam поверх замершей арены: плашка исхода и из чего сложилось зачисленное золото;
    /// дальше — «Прокачка» (дерево) или «Ещё раз» (ГД-решение 2026-11-23/34).
    /// </summary>
    /// <remarks>
    /// Цикл <c>Бой → Итоги → Дерево</c> — <c>gdd/10-vision/vision.md</c>; вид — ГД-решение 2026-11-23/4, раскладка —
    /// <c>UI/Beam/Results.uxml</c>. Золото к этому моменту уже зачислено и сохранено: экран только показывает
    /// <see cref="AttemptResult"/>.
    /// </remarks>
    public sealed class ResultsScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;

        private VisualElement _root;
        private BeamTitle _title;
        private GoldLine _kills;
        private GoldLine _attempt;
        private GoldLine _firstClear;
        private GoldLine _total;
        private BeamButton _next;
        private BeamButton _retry;
        private BeamButton _toTree;
        private HotkeyBar _bar;
        private AttemptResult _shown;
        private bool _nextOpen;
        private readonly UiCascade _cascade = new UiCascade();
        private readonly List<MotionHandle> _counts = new List<MotionHandle>();

        public ResultsScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>Игрок выбрал прокачку.</summary>
        public event Action TreeRequested;

        /// <summary>Игрок выбрал следующий уровень: кнопка доступна, только когда он открыт.</summary>
        public event Action NextRequested;

        /// <summary>Игрок переигрывает тот же уровень.</summary>
        public event Action RetryRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Results, parent, "results-screen");
            _root.AddToClassList(Ui.Hidden);
            _title = UiKit.Find<BeamTitle>(_root, "results-title");
            _kills = new GoldLine(_root, "results-kills");
            _attempt = new GoldLine(_root, "results-attempt");
            _firstClear = new GoldLine(_root, "results-first-clear");
            _total = new GoldLine(_root, "results-total");

            _next = UiKit.Find<BeamButton>(_root, "results-next");
            _next.Clicked += () => NextRequested?.Invoke();
            _retry = UiKit.Find<BeamButton>(_root, "results-retry");
            _retry.Clicked += () => RetryRequested?.Invoke();
            _toTree = UiKit.Find<BeamButton>(_root, "results-to-tree");
            _toTree.Clicked += () => TreeRequested?.Invoke();

            // Клавиши вписаны в кнопки (ГД-решение 2026-11-24/3): отдельного бара под ними нет.
            Ui.SetVisible(UiKit.Find<VisualElement>(_root, "results-hotkeys"), false);
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "results-hotkeys"))
                .Bind(HotkeyKey.Enter, _next)
                .Bind(HotkeyKey.R, _retry)
                .Bind(HotkeyKey.Escape, _toTree);
        }

        /// <summary>Показывает итог.</summary>
        /// <summary>
        /// Показывает итоги. <paramref name="nextOpen"/> — следующий уровень открыт: иначе «Next level» видна, но в стиле
        /// disabled (ГД-решение 2026-11-24/3).
        /// </summary>
        public void Show(AttemptResult result, bool nextOpen)
        {
            _shown = result;
            _nextOpen = nextOpen;
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            bool appearing = visible && _root.ClassListContains(Ui.Hidden);
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (appearing) PlayEntrance();
        }

        /// <summary>
        /// Вход итогов (ГД-решение 2026-11-27/1): строки всплывают по очереди, суммы набегают от нуля, на победе из
        /// заголовка брызжут ромбики акцентом.
        /// </summary>
        private void PlayEntrance()
        {
            foreach (MotionHandle count in _counts)
            {
                if (count.IsActive()) count.Complete();
            }

            _counts.Clear();
            _cascade.Play(new VisualElement[] { _title, _kills.Line, _attempt.Line, _firstClear.Line, _total.Line, _next, _retry, _toTree });
            AttemptResult result = _shown;
            _counts.Add(_kills.CountUp(result.KillGold, 0.1f));
            _counts.Add(_attempt.CountUp(result.AttemptGold, 0.15f));
            _counts.Add(_firstClear.CountUp(result.FirstClearGold, 0.2f));
            _counts.Add(_total.CountUp(result.Total, 0.3f));
            if (result.End != AttemptEnd.Victory) return;

            // Ромбики считаются от разложенного заголовка: на первом кадре экрана его ещё нет.
            _root.schedule.Execute(() => UiJuice.Burst(_root, _title, 18)).StartingIn(60);
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            AttemptResult result = _shown;
            string titleKey = result.End == AttemptEnd.Victory ? MetaText.ResultVictory
                : result.End == AttemptEnd.Defeat ? MetaText.ResultDefeat
                : MetaText.ResultRetreat;
            _title.text = BeamStyle.Caps(_text.Get(titleKey));
            _title.EnableInClassList("beam-title--danger", result.End == AttemptEnd.Defeat);
            _title.EnableInClassList("beam-title--dim", result.End == AttemptEnd.Retreat);

            _kills.Set(_text.Get(MetaText.ResultKills), result.KillGold, true);
            _attempt.Set(_text.Get(MetaText.ResultAttempt), result.AttemptGold, result.End != AttemptEnd.Retreat);
            _firstClear.Set(_text.Get(MetaText.ResultFirstClear), result.FirstClearGold, result.FirstClearGold > 0d);
            _total.Set(_text.Get(MetaText.ResultTotal), result.Total, true);

            _next.Text = BeamStyle.Caps(_text.Get(MetaText.ResultNext));
            _next.Available = _nextOpen;
            _retry.Text = BeamStyle.Caps(_text.Get(MetaText.ResultRetry));
            _toTree.Text = BeamStyle.Caps(_text.Get(MetaText.HubUpgrades));
        }

        /// <summary>Строка золота: подпись слева, «+N» справа, над тонкой линией.</summary>
        private readonly struct GoldLine
        {
            private readonly VisualElement _line;
            private readonly Label _caption;
            private readonly Label _value;

            public GoldLine(VisualElement root, string elementName)
            {
                _caption = UiKit.Find<Label>(root, elementName);
                _value = UiKit.Find<Label>(root, elementName + "-value");
                _line = _caption.parent;
            }

            /// <summary>Вся строка: подпись, сумма и линия.</summary>
            public VisualElement Line => _line;

            /// <summary>Сумма набегает от нуля до <paramref name="gold"/>.</summary>
            public MotionHandle CountUp(double gold, float delay) =>
                UiJuice.CountUp(_value, gold, 0.7f, delay, value => "+" + MetaText.GoldAmount(value));

            public void Set(string caption, double gold, bool visible)
            {
                _caption.text = BeamStyle.Caps(caption);
                _value.text = "+" + MetaText.GoldAmount(gold);
                Ui.SetVisible(_line, visible);
            }
        }
    }
}
