using System;
using ShapesBattler.Meta;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Итоги попытки поверх замершей арены: исход и из чего сложилось зачисленное золото; дальше — в дерево или
    /// сразу снова в бой.
    /// </summary>
    /// <remarks>
    /// Цикл <c>Бой → Итоги → Дерево</c> — <c>gdd/10-vision/vision.md</c>. Золото к этому моменту уже зачислено и
    /// сохранено: экран только показывает <see cref="AttemptResult"/>.
    /// </remarks>
    public sealed class ResultsScreen
    {
        private readonly MetaText _text;
        private readonly Progression _progression;

        private VisualElement _root;
        private Label _title;
        private Label _kills;
        private Label _attempt;
        private Label _firstClear;
        private Label _total;
        private Button _toTree;
        private Button _again;
        private AttemptResult _shown;

        public ResultsScreen(MetaText text, Progression progression)
        {
            _text = text;
            _progression = progression;
        }

        public event Action TreeRequested;

        /// <summary>Снова в бой на выбранном уровне (после первой победы он уже следующий).</summary>
        public event Action BattleRequested;

        public void Build(VisualElement parent)
        {
            _root = Ui.Screen(parent, "results-screen", "meta-overlay");
            VisualElement card = Ui.Box(_root, "meta-card");
            _title = Ui.Label(card, "results-title", "results-title");
            _kills = Ui.Label(card, "results-kills", "results-line");
            _attempt = Ui.Label(card, "results-attempt", "results-line");
            _firstClear = Ui.Label(card, "results-first-clear", "results-line");
            _total = Ui.Label(card, "results-total", "results-total");

            VisualElement row = Ui.Box(card, "stand-row");
            _toTree = Ui.Button(row, "results-to-tree", "meta-button", _ => TreeRequested?.Invoke());
            _toTree.AddToClassList("meta-button--primary");
            _again = Ui.Button(row, "results-again", "meta-button", _ => BattleRequested?.Invoke());
        }

        /// <summary>Показывает итог.</summary>
        public void Show(AttemptResult result)
        {
            _shown = result;
            Refresh();
        }

        public void SetVisible(bool visible) => Ui.SetVisible(_root, visible);

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            AttemptResult result = _shown;
            string titleKey = result.End == AttemptEnd.Victory ? MetaText.ResultVictory
                : result.End == AttemptEnd.Defeat ? MetaText.ResultDefeat
                : MetaText.ResultRetreat;
            _title.text = _text.Get(titleKey);
            _title.EnableInClassList("results-title--defeat", result.End != AttemptEnd.Victory);

            _kills.text = Line(MetaText.ResultKills, result.KillGold);
            _attempt.text = Line(MetaText.ResultAttempt, result.AttemptGold);
            _firstClear.text = Line(MetaText.ResultFirstClear, result.FirstClearGold);
            Ui.SetVisible(_firstClear, result.FirstClearGold > 0d);
            Ui.SetVisible(_attempt, result.End != AttemptEnd.Retreat);
            _total.text = Line(MetaText.ResultTotal, result.Total);

            _toTree.text = _text.Get(MetaText.ResultToTree);
            _again.text = _text.Format(MetaText.TreeBattle, _progression.Profile.SelectedLevel);
        }

        private string Line(string key, double gold) => $"{_text.Get(key)}   +{MetaText.GoldAmount(gold)}";
    }
}
