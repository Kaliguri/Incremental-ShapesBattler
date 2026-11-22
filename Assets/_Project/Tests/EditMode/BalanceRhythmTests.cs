using System.Collections.Generic;
using NUnit.Framework;
using ShapesBattler.Balance;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using UnityEditor;

namespace ShapesBattler.Tests.Balance
{
    /// <summary>
    /// Ритм первой цели держится на числах контента: жадный бот проходит карточку экономики по всем строкам «Ритма»,
    /// а передовой уровень платит в минуту больше старого. Правка цены, уровня или ступени, сломавшая ритм, краснеет
    /// здесь, а не в ощущениях через неделю.
    /// </summary>
    public sealed class BalanceRhythmTests
    {
        private const string BattleConfigPath = "Assets/_Project/Config/BattleConfig.asset";
        private const string ProgressionConfigPath = "Assets/_Project/Config/ProgressionConfig.asset";

        [Test]
        public void GreedyBotKeepsTheRhythmOfTheEconomyCard()
        {
            BotRun run = BalanceBot.Run(Load<BattleConfig>(BattleConfigPath), Load<ProgressionConfig>(ProgressionConfigPath), BotOptions.FirstGoal);

            var failed = new List<string>();
            foreach (RhythmCheck check in BotReport.Check(run))
            {
                if (!check.Passed) failed.Add($"{check.Name}: ждали {check.Expected}, вышло {check.Actual}");
            }

            Assert.IsEmpty(failed, string.Join("\n", failed));
        }

        [Test]
        public void FrontierPaysMorePerMinuteThanTheLevelBelow()
        {
            // Анти-гринд из карточки экономики: фарм старого уровня не выгоднее передового.
            BattleConfig battle = Load<BattleConfig>(BattleConfigPath);
            ProgressionConfig tree = Load<ProgressionConfig>(ProgressionConfigPath);
            BotRun run = BalanceBot.Run(battle, tree, BotOptions.FirstGoal);
            int frontier = run.ClearedBy(run.Options.DurationSeconds);
            Assume.That(frontier, Is.GreaterThanOrEqualTo(2), "the bot cleared fewer than two levels");

            var profile = new ProfileState();
            foreach (BotPurchase purchase in run.Purchases) profile.SetNodeLevel(purchase.NodeId, purchase.Level);
            ProgressionSnapshot snapshot = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, profile.LevelOf, tree.BaseAttemptGold);

            double below = BalanceBot.GoldPerMinute(battle, battle.Levels[frontier - 2], snapshot.Loadout, snapshot.AttemptGold, run.Options.OverheadPerAttempt, 7u);
            double top = BalanceBot.GoldPerMinute(battle, battle.Levels[frontier - 1], snapshot.Loadout, snapshot.AttemptGold, run.Options.OverheadPerAttempt, 7u);
            Assert.That(top, Is.GreaterThan(below), $"level {frontier} pays {top:0}/min, level {frontier - 1} pays {below:0}/min");
        }

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"no asset at {path}");
            return asset;
        }
    }
}
