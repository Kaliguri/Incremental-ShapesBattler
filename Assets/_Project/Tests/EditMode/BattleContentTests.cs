using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Sim.Battle;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;

namespace ShapesBattler.Tests.Battle
{
    public sealed class BattleContentTests
    {
        private const string ConfigPath = "Assets/_Project/Config/BattleConfig.asset";

        [Test]
        public void BattleConfigAssetIsValid()
        {
            LoadConfig().Validate();
        }

        [Test]
        public void FirstThreeLevelsFieldEveryEnemyKindAndLevelOneIsNotCubesOnly()
        {
            // ГД-решение 2026-11-22/12: первые уровни — не «один, два, три куба», дальник уже на первом.
            BattleConfig config = LoadConfig();
            var fielded = new bool[config.Enemies.Count];
            for (int level = 0; level < 3; level++)
            {
                LevelPlan plan = config.Plan(config.Levels[level]);
                int kindsOnLevel = 0;
                var onLevel = new bool[fielded.Length];
                foreach (WavePlan wave in plan.Waves)
                {
                    for (int kind = 0; kind < wave.Counts.Length; kind++)
                    {
                        if (wave.Counts[kind] > 0) onLevel[kind / config.Tiers.Count] = true;
                    }
                }

                for (int kind = 0; kind < onLevel.Length; kind++)
                {
                    fielded[kind] |= onLevel[kind];
                    if (onLevel[kind]) kindsOnLevel++;
                }

                Assert.That(kindsOnLevel, Is.GreaterThan(1), $"level {plan.Number} fields a single enemy kind");
            }

            for (int kind = 0; kind < fielded.Length; kind++)
                Assert.IsTrue(fielded[kind], $"levels 1-3 never field {config.Enemies[kind].Id}");
        }

        [Test]
        public void EveryBattleScreenKeyIsTranslatedInEveryLocale()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(BattleText.Table);
            Assert.IsNotNull(collection, $"string table collection '{BattleText.Table}' is missing");
            Assert.That(collection.StringTables.Count, Is.GreaterThanOrEqualTo(2), "EN and RU tables are expected");

            foreach (StringTable table in collection.StringTables)
            {
                foreach (string key in BattleText.AllKeys)
                {
                    StringTableEntry entry = table.GetEntry(key);
                    Assert.IsNotNull(entry, $"{table.LocaleIdentifier.Code}: no entry for {key}");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Value), $"{table.LocaleIdentifier.Code}: empty value for {key}");
                }
            }
        }

        private static BattleConfig LoadConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<BattleConfig>(ConfigPath);
            Assert.IsNotNull(config, $"no battle config at {ConfigPath}");
            return config;
        }
    }
}
