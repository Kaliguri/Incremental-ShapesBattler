using System;
using ShapesBattler.Meta;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Итоги попытки на языке Beam поверх замершей арены: плашка исхода и из чего сложилось зачисленное золото;
    /// дальше — в дерево или сразу снова в бой.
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
        private Label _title;
        private GoldLine _kills;
        private GoldLine _attempt;
        private GoldLine _firstClear;
        private GoldLine _total;
        private Button _toTree;
        private Button _again;
        private HotkeyBar _bar;
        private AttemptResult _shown;

        public ResultsScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        public event Action TreeRequested;

        /// <summary>Снова в бой на выбранном уровне (после первой победы он уже следующий).</summary>
        public event Action BattleRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Results, parent, "results-screen");
            _root.AddToClassList(Ui.Hidden);
            _title = UiKit.Find<Label>(_root, "results-title");
            _kills = new GoldLine(_root, "results-kills");
            _attempt = new GoldLine(_root, "results-attempt");
            _firstClear = new GoldLine(_root, "results-first-clear");
            _total = new GoldLine(_root, "results-total");

            _toTree = UiKit.Find<Button>(_root, "results-to-tree");
            _toTree.RegisterCallback<ClickEvent>(_ => TreeRequested?.Invoke());
            _again = UiKit.Find<Button>(_root, "results-again");
            _again.RegisterCallback<ClickEvent>(_ => BattleRequested?.Invoke());

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "results-hotkeys"))
                .Add(HotkeyKey.Escape, () => TreeRequested?.Invoke())
                .Add(HotkeyKey.Enter, () => BattleRequested?.Invoke());
        }

        /// <summary>Показывает итог.</summary>
        public void Show(AttemptResult result)
        {
            _shown = result;
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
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

            _toTree.text = BeamStyle.Caps(_text.Get(MetaText.ResultToTree));
            _again.text = BeamStyle.Caps(_text.Format(MetaText.TreeBattle, _progression.Profile.SelectedLevel));
            _bar.SetLabels(_toTree.text, BeamStyle.Caps(_text.Get(MetaText.HotkeyFight)));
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

            public void Set(string caption, double gold, bool visible)
            {
                _caption.text = BeamStyle.Caps(caption);
                _value.text = "+" + MetaText.GoldAmount(gold);
                Ui.SetVisible(_line, visible);
            }
        }
    }
}
