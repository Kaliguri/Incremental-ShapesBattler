using System;
using System.IO;
using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Game;
using ShapesBattler.Sim.Battle;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace ShapesBattler.Tests.Meta
{
    public sealed class ProgressionTests
    {
        private const string BattleConfigPath = "Assets/_Project/Config/BattleConfig.asset";
        private const string ProgressionConfigPath = "Assets/_Project/Config/ProgressionConfig.asset";

        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "ShapesBattlerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void ProgressionConfigAssetIsValid()
        {
            LoadTree().Validate();
        }

        [Test]
        public void EveryBuyableNodeMovesAStatTheBattleReads()
        {
            // ГД-решение 2026-11-22/15: узел без механики в бою помечен «скоро», иначе покупка ничего бы не дала.
            foreach (UpgradeNode node in LoadTree().Nodes)
            {
                if (node.IsRoot || node.ComingSoon) continue;
                Assert.IsTrue(LoadoutBuilder.Supports(node.Stat), $"{node.Id} is buyable, but the battle does not read {node.Stat}");
            }
        }

        [Test]
        public void VfxConfigAssetIsValid()
        {
            var config = AssetDatabase.LoadAssetAtPath<ShapesBattler.Presentation.Vfx.VfxConfig>("Assets/_Project/Config/VfxConfig.asset");
            Assert.IsNotNull(config, "no VFX config asset");
            config.Validate();
        }

        [Test]
        public void EveryStatHasADisplayRule()
        {
            foreach (UpgradeStat stat in (UpgradeStat[])Enum.GetValues(typeof(UpgradeStat)))
                Assert.DoesNotThrow(() => UpgradeFormat.Value(stat, 1f), $"no display rule for {stat}");
        }

        [Test]
        public void EveryMetaScreenKeyAndNodeKeyIsTranslatedInEveryLocale()
        {
            AssertTranslated(MetaText.Table, MetaText.AllKeys);

            ProgressionConfig tree = LoadTree();
            var nodeKeys = new string[tree.Nodes.Count * 2];
            for (int i = 0; i < tree.Nodes.Count; i++)
            {
                nodeKeys[i * 2] = tree.Nodes[i].NameKey;
                nodeKeys[i * 2 + 1] = tree.Nodes[i].DescriptionKey;
            }

            AssertTranslated(MetaText.UpgradesTable, nodeKeys);
        }

        [Test]
        public void FullTreeClearsEveryGameLevelAndTheBareMageDoesNotClearThemAll()
        {
            // Роадмап фазы 4: всё из дерева покупается и работает в бою. Голый маг проходит только начало, иначе
            // дерево ничего бы не значило.
            BattleConfig battle = LoadBattle();
            ProgressionConfig tree = LoadTree();
            HeroLoadout full = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => tree.Get(id).MaxLevel, tree.BaseAttemptGold).Loadout;
            HeroLoadout bare = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, _ => 0, tree.BaseAttemptGold).Loadout;

            using var sim = new BattleSim(battle.Capacity, battle.ToCrowdParams(ShapesBattler.Core.Timing.SimTime.TickDuration),
                battle.ToKinds(), battle.ToEnemyStats(), battle.ToRules());
            int bareWins = 0;
            foreach (LevelDefinition level in battle.Levels)
            {
                Assert.AreEqual(BattleOutcome.Victory, Play(sim, level.ToPlan(battle.Enemies), full), $"the full tree loses level {level.Number}");
                if (Play(sim, level.ToPlan(battle.Enemies), bare) == BattleOutcome.Victory) bareWins++;
            }

            Assert.That(bareWins, Is.LessThan(battle.Levels.Count), "the bare mage clears every level: the tree buys nothing");
        }

        private static BattleOutcome Play(BattleSim sim, LevelPlan level, HeroLoadout loadout)
        {
            sim.Begin(level, loadout, 7u);
            for (int tick = 0; tick < ShapesBattler.Core.Timing.SimTime.TickRate * 300 && sim.Outcome == BattleOutcome.None; tick += 30) sim.Step(30);
            return sim.Outcome;
        }

        [Test]
        public void PurchasesReachTheLoadoutTheBattleReads()
        {
            Progression progression = NewProgression(out ProfileState profile);
            HeroLoadout bare = progression.Snapshot().Loadout;

            profile.AddGold(1000d);
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.tempo"));
            Assert.IsTrue(progression.TryBuy("upgrade.hp"));

            HeroLoadout bought = progression.Snapshot().Loadout;
            Assert.That(bought.FireballDamage, Is.EqualTo(bare.FireballDamage + 2f).Within(1e-4f));
            Assert.That(bought.FireballCooldown, Is.EqualTo(bare.FireballCooldown * 0.8f).Within(1e-4f));
            Assert.That(bought.MaxHp, Is.GreaterThan(bare.MaxHp));
        }

        [Test]
        public void GatesHoldUntilParentAndClearAreMet()
        {
            Progression progression = NewProgression(out ProfileState profile);
            ProgressionConfig tree = progression.Tree;
            profile.AddGold(100000d);

            Assert.IsFalse(progression.TryBuy("upgrade.tempo"), "tempo opens only after a level of damage");
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.tempo"));

            NodeInfo gold = progression.Inspect(tree.Get("upgrade.kill_gold"));
            Assert.AreEqual(NodeStatus.Locked, gold.Status);
            Assert.AreEqual(tree.Get("upgrade.kill_gold").RequiredClearedLevel, gold.MissingClear);
            profile.MarkCleared(tree.Get("upgrade.kill_gold").RequiredClearedLevel);
            Assert.IsTrue(progression.TryBuy("upgrade.kill_gold"));

            Assert.AreEqual(NodeStatus.ComingSoon, progression.Inspect(tree.Get("upgrade.railgun")).Status);
            Assert.IsFalse(progression.TryBuy("upgrade.railgun"));
        }

        [Test]
        public void PurchaseNeedsGoldAndSpendsIt()
        {
            Progression progression = NewProgression(out ProfileState profile);
            double price = progression.Tree.Get("upgrade.damage").Levels[0].Cost;

            Assert.IsFalse(progression.TryBuy("upgrade.damage"), "no gold, no purchase");
            profile.AddGold(price);
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.AreEqual(0d, profile.Gold);
        }

        [Test]
        public void AttemptGoldIsBankedAndSavedOnEveryOutcome()
        {
            // Столп vision: золото попытки сохраняется при любом исходе.
            foreach (AttemptEnd end in new[] { AttemptEnd.Defeat, AttemptEnd.Retreat, AttemptEnd.Victory })
            {
                Progression progression = NewProgression(out ProfileState profile, Path.Combine(_directory, end.ToString()));
                LevelDefinition level = progression.Levels[0];
                AttemptResult result = progression.Settle(level, end, 7d);

                Assert.AreEqual(7d, result.KillGold);
                double expectedAttempt = end == AttemptEnd.Retreat ? 0d : progression.Tree.BaseAttemptGold;
                Assert.That(result.AttemptGold, Is.EqualTo(expectedAttempt), $"{end}: attempt gold");
                Assert.AreEqual(result.Total, profile.Gold, 1e-9, $"{end}: gold on hand");

                var reloaded = new ProfileState();
                new ProfileStore(Path.Combine(_directory, end.ToString()), "test").Load(reloaded);
                Assert.AreEqual(profile.Gold, reloaded.Gold, 1e-9, $"{end}: gold was not saved");
            }
        }

        [Test]
        public void InstantRetreatPrintsNoGold()
        {
            // Анти-гринд: «В бой → Выйти» без убийств не должно приносить ничего.
            Progression progression = NewProgression(out ProfileState profile);
            AttemptResult result = progression.Settle(progression.Levels[0], AttemptEnd.Retreat, 0d);
            Assert.AreEqual(0d, result.Total);
            Assert.AreEqual(0d, profile.Gold);
        }

        [Test]
        public void FirstClearPaysOnceUnlocksAndSelectsTheNextLevel()
        {
            Progression progression = NewProgression(out ProfileState profile);
            LevelDefinition first = progression.Levels[0];
            int next = progression.Levels[1].Number;
            Assert.IsFalse(progression.IsUnlocked(next));

            AttemptResult win = progression.Settle(first, AttemptEnd.Victory, 0d);
            Assert.AreEqual(first.FirstClearGold, win.FirstClearGold);
            Assert.IsTrue(progression.IsUnlocked(next));
            Assert.AreEqual(next, profile.SelectedLevel);

            AttemptResult again = progression.Settle(first, AttemptEnd.Victory, 0d);
            Assert.AreEqual(0d, again.FirstClearGold, "the first clear bonus pays once");
        }

        [Test]
        public void SaveRoundTripsProgress()
        {
            var profile = new ProfileState();
            profile.AddGold(42.5d);
            profile.SetNodeLevel("upgrade.damage", 2);
            profile.MarkCleared(1);
            profile.SelectLevel(2);
            new ProfileStore(_directory, "test").Save(profile);

            var loaded = new ProfileState();
            var store = new ProfileStore(_directory, "test");
            store.Load(loaded);

            Assert.AreEqual(SaveLoadStatus.Ok, store.Status);
            Assert.AreEqual(42.5d, loaded.Gold);
            Assert.AreEqual(2, loaded.LevelOf("upgrade.damage"));
            Assert.IsTrue(loaded.IsCleared(1));
            Assert.AreEqual(2, loaded.SelectedLevel);
        }

        [Test]
        public void BrokenSaveIsRestoredFromBackupAndKeptAside()
        {
            var store = new ProfileStore(_directory, "test");
            var profile = new ProfileState();
            profile.AddGold(10d);
            store.Save(profile);
            profile.AddGold(5d);
            store.Save(profile);

            string path = Path.Combine(_directory, "profile.json");
            File.WriteAllText(path, "{ not json");

            var loaded = new ProfileState();
            store.Load(loaded);
            Assert.AreEqual(SaveLoadStatus.RestoredFromBackup, store.Status);
            Assert.AreEqual(10d, loaded.Gold, "the backup holds the previous write");
            Assert.IsTrue(File.Exists(path + ".corrupt"));
        }

        [Test]
        public void SaveFromNewerGameIsNeitherLoadedNorOverwritten()
        {
            string path = Path.Combine(_directory, "profile.json");
            const string future = "{\"schemaVersion\": 99, \"gameVersion\": \"9.9\", \"payload\": {\"Gold\": 5}}";
            File.WriteAllText(path, future);

            var store = new ProfileStore(_directory, "test");
            var profile = new ProfileState();
            store.Load(profile);
            Assert.AreEqual(SaveLoadStatus.TooNew, store.Status);

            profile.AddGold(1d);
            store.Save(profile);
            Assert.AreEqual(future, File.ReadAllText(path));
        }

        private Progression NewProgression(out ProfileState profile, string directory = null)
        {
            profile = new ProfileState();
            var progression = new Progression(LoadBattle(), LoadTree(), profile, new ProfileStore(directory ?? _directory, "test"));
            progression.Load();
            return progression;
        }

        private static void AssertTranslated(string tableName, string[] keys)
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(tableName);
            Assert.IsNotNull(collection, $"string table collection '{tableName}' is missing");
            Assert.That(collection.StringTables.Count, Is.GreaterThanOrEqualTo(2), "EN and RU tables are expected");

            foreach (StringTable table in collection.StringTables)
            {
                foreach (string key in keys)
                {
                    StringTableEntry entry = table.GetEntry(key);
                    Assert.IsNotNull(entry, $"{tableName}/{table.LocaleIdentifier.Code}: no entry for {key}");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Value), $"{tableName}/{table.LocaleIdentifier.Code}: empty value for {key}");
                }
            }
        }

        private static BattleConfig LoadBattle()
        {
            var config = AssetDatabase.LoadAssetAtPath<BattleConfig>(BattleConfigPath);
            Assert.IsNotNull(config, $"no battle config at {BattleConfigPath}");
            return config;
        }

        private static ProgressionConfig LoadTree()
        {
            var config = AssetDatabase.LoadAssetAtPath<ProgressionConfig>(ProgressionConfigPath);
            Assert.IsNotNull(config, $"no progression config at {ProgressionConfigPath}");
            return config;
        }
    }
}
