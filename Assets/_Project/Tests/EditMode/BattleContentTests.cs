using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Sim.Crowd;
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
        public void EveryLevelArmyHoldsMeleeAndArchersAndGrows()
        {
            // ГД-решения 2026-11-22/12 и 2026-11-24/1: с первого уровня в армии и ближники, и лучники; армия растёт от
            // уровня к уровню, и её раскладка по видам даёт ровно её размер. ГД-решение 2026-11-26/4: новые типы входят
            // в уровни 1–30 по одному и, появившись, остаются; к последнему уровню в армии все типы.
            BattleConfig config = LoadConfig();
            int previous = 0;
            var seen = new bool[config.TypeCount];
            foreach (LevelDefinition level in config.Levels)
            {
                int[] counts = level.KindCounts(config.TypeCount, config.TierCount);
                var types = new int[config.TypeCount];
                int total = 0;
                for (int kind = 0; kind < counts.Length; kind++)
                {
                    types[kind / config.TierCount] += counts[kind];
                    total += counts[kind];
                }

                Assert.AreEqual(level.ArmySize, total, $"level {level.Number}: the army splits into a different number of soldiers");
                for (int type = 0; type < types.Length; type++)
                {
                    string typeName = config.TypeOf(type * config.TierCount).Name;
                    if (type < 2) Assert.That(types[type], Is.GreaterThan(0), $"level {level.Number} has no {typeName}");
                    else if (seen[type]) Assert.That(types[type], Is.GreaterThan(0), $"level {level.Number} lost {typeName} after it came in");
                    seen[type] |= types[type] > 0;
                }

                Assert.That(level.ArmySize, Is.GreaterThan(previous), $"level {level.Number} is not bigger than the one before");
                previous = level.ArmySize;
            }

            for (int type = 0; type < seen.Length; type++)
                Assert.IsTrue(seen[type], $"no level brings in {config.TypeOf(type * config.TierCount).Name}");
        }

        [Test]
        public void ArenaHoldsTheBiggestArmyInFormation()
        {
            BattleConfig config = LoadConfig();
            float radius = config.ArenaRadius;
            foreach (LevelDefinition level in config.Levels)
            {
                foreach (CrowdAgent agent in config.DeployArmy(level).Agents)
                    Assert.That(Unity.Mathematics.math.length(agent.Position), Is.LessThan(radius), $"level {level.Number} stands outside the arena");
            }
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
