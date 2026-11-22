using System.Globalization;
using System.IO;
using System.Text;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using UnityEditor;
using UnityEngine;

namespace ShapesBattler.Balance.Editor
{
    /// <summary>Меню бот-баланса: прогон первой цели и отчёт в <c>docs/balance/bot-report.md</c>.</summary>
    public static class BalanceMenu
    {
        private const string BattleConfigPath = "Assets/_Project/Config/BattleConfig.asset";
        private const string ProgressionConfigPath = "Assets/_Project/Config/ProgressionConfig.asset";
        private const string ReportPath = "docs/balance/bot-report.md";

        [MenuItem("Alebardium/Balance/Run Bot")]
        public static void RunBot()
        {
            var battle = AssetDatabase.LoadAssetAtPath<BattleConfig>(BattleConfigPath);
            var tree = AssetDatabase.LoadAssetAtPath<ProgressionConfig>(ProgressionConfigPath);
            BotRun run = BalanceBot.Run(battle, tree, BotOptions.FirstGoal);

            string report = BotReport.ToMarkdown(run, battle.Levels, AntiGrind(battle, tree, run));
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, ReportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report, new UTF8Encoding(false));
            Debug.Log($"Balance bot: {run.Attempts.Count} attempts, level {run.ClearedBy(1800f)} by minute 30. Report: {ReportPath}");
        }

        /// <summary>
        /// Доход в минуту на передовом уровне против уровня ниже — с той силой, что была у бота к 30-й минуте. Передовой
        /// обязан платить больше (карточка экономики, «Анти-гринд»).
        /// </summary>
        public static string AntiGrind(BattleConfig battle, ProgressionConfig tree, BotRun run)
        {
            int frontier = run.ClearedBy(run.Options.DurationSeconds);
            if (frontier < 2) return "Нечего сравнивать: бот не прошёл и двух уровней.";

            var profile = new ProfileState();
            foreach (BotPurchase purchase in run.Purchases) profile.SetNodeLevel(purchase.NodeId, purchase.Level);
            ProgressionSnapshot snapshot = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, profile.LevelOf, tree.BaseAttemptGold);

            var text = new StringBuilder("| Уровень | Золото в минуту |\n|---|---|\n");
            for (int number = frontier - 2; number <= frontier; number++)
            {
                if (number < 1) continue;
                LevelDefinition level = battle.Levels[number - 1];
                double perMinute = BalanceBot.GoldPerMinute(battle, level, snapshot.Loadout, snapshot.AttemptGold, run.Options.OverheadPerAttempt, 7u);
                text.Append("| ").Append(number).Append(" | ").Append(perMinute.ToString("0", CultureInfo.InvariantCulture)).Append(" |\n");
            }

            return text.ToString();
        }
    }
}
