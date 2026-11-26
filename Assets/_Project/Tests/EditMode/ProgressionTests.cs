using System;
using System.IO;
using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Game;
using ShapesBattler.Balance;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Kinetic;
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
            var nodeKeys = new System.Collections.Generic.List<string>();
            foreach (UpgradeNode node in tree.Nodes)
            {
                nodeKeys.Add(node.NameKey);
                nodeKeys.Add(node.DescriptionKey);
                if (node.HasBonus) nodeKeys.Add(node.BonusKey);
            }

            AssertTranslated(MetaText.UpgradesTable, nodeKeys.ToArray());
        }

        /// <summary>
        /// Уровни первой цели — демо (роадмап, ГД-решение 2026-11-25/3). Дальше уровни рассчитаны на дерево за взрывами
        /// Гигантизма, где большинство узлов пока «скоро» (ГД-решения 2026-11-25/10, 2026-11-26/4).
        /// </summary>
        private const int FirstGoalLevels = 11;

        [Test]
        public void FullTreeClearsEveryFirstGoalLevelAndTheBareHeroDoesNotClearThemAll()
        {
            // Всё из дерева покупается и работает в бою; голый кинетик проходит только начало, иначе дерево ничего бы не
            // значило. Навыки жмёт бот — так же, как в бот-балансе.
            BattleConfig battle = LoadBattle();
            ProgressionConfig tree = LoadTree();
            KineticLoadout full = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => tree.Get(id).MaxLevel, tree.BaseAttemptGold).Loadout;
            KineticLoadout bare = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, _ => 0, tree.BaseAttemptGold).Loadout;

            using KineticSim sim = BalanceBot.MakeSim(battle);
            int bareWins = 0;
            int cap = ShapesBattler.Core.Timing.SimTime.TickRate * 300;
            Assert.That(battle.Levels.Count, Is.GreaterThanOrEqualTo(FirstGoalLevels), "the game has fewer levels than the first goal");
            for (int i = 0; i < FirstGoalLevels; i++)
            {
                LevelDefinition level = battle.Levels[i];
                BalanceBot.Fight(sim, battle, level, full, 7u, cap);
                Assert.AreEqual(BattleOutcome.Victory, sim.Outcome, $"the full tree loses level {level.Number}");
                BalanceBot.Fight(sim, battle, level, bare, 7u, cap);
                if (sim.Outcome == BattleOutcome.Victory) bareWins++;
            }

            Assert.That(bareWins, Is.LessThan(FirstGoalLevels), "the bare hero clears every level: the tree buys nothing");
        }

        [Test]
        public void PurchasesReachTheLoadoutTheBattleReads()
        {
            Progression progression = NewProgression(out ProfileState profile);
            KineticLoadout bare = progression.Snapshot().Loadout;
            ProgressionConfig tree = progression.Tree;

            profile.AddGold(100000d);
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.tempo"));
            Assert.IsTrue(progression.TryBuy("upgrade.shield"));

            KineticLoadout bought = progression.Snapshot().Loadout;
            UpgradeNode damage = tree.Get("upgrade.damage");
            UpgradeNode tempo = tree.Get("upgrade.tempo");
            Assert.That(bought.Rules.PunchDamage, Is.EqualTo(bare.Rules.PunchDamage + damage.Levels[0].Value + damage.Levels[1].Value).Within(1e-4f));
            Assert.That(bought.Rules.PunchInterval, Is.EqualTo(bare.Rules.PunchInterval * (1f - tempo.Levels[0].Value)).Within(1e-4f));
            Assert.That(bought.Rules.HeroMaxShield, Is.GreaterThan(bare.Rules.HeroMaxShield));
        }

        [Test]
        public void EverySkillHasAnUnlockNodeWithAnIcon()
        {
            // Клетка HUD рисует активку иконкой её узла-открывашки: узла нет — бой падает на первом же кадре.
            ProgressionConfig tree = LoadTree();
            for (int i = 0; i < KineticSkillRules.Count; i++)
            {
                var skill = (KineticSkill)i;
                UpgradeNode node = tree.Get(ShapesBattler.Presentation.Kinetic.KineticSlots.UnlockNodeOf(skill));
                Assert.IsNotNull(node.Icon, $"{skill}: the unlock node {node.Id} has no icon");
            }
        }

        [Test]
        public void SkillsOpenThroughTheTree()
        {
            // ГД-решения 2026-11-24/1, 2026-11-26/1: Энергетический кулак есть сразу, остальные активки покупаются в дереве.
            BattleConfig battle = LoadBattle();
            ProgressionConfig tree = LoadTree();
            KineticLoadout bare = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, _ => 0, tree.BaseAttemptGold).Loadout;
            KineticLoadout full = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => tree.Get(id).MaxLevel, tree.BaseAttemptGold).Loadout;

            Assert.AreEqual(KineticSkillSet.EnergyFist, bare.Skills);
            // Открывашки под узлами «скоро» ждут родителя: дерево открывает только то, до чего можно дойти.
            const KineticSkillSet reachable = KineticSkillSet.EnergyFist | KineticSkillSet.Tornado | KineticSkillSet.Destruction
                | KineticSkillSet.NegationWave | KineticSkillSet.EnergyDash;
            Assert.AreEqual(reachable, full.Skills & reachable);
        }

        [Test]
        public void OrderOpensAndSpeedsUpThroughTheTree()
        {
            // ГД-решение 2026-11-25/5: приказ ПКМ открывается в дереве, откат качается с 7 до 4 с.
            BattleConfig battle = LoadBattle();
            ProgressionConfig tree = LoadTree();
            KineticLoadout bare = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, _ => 0, tree.BaseAttemptGold).Loadout;
            KineticLoadout full = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => tree.Get(id).MaxLevel, tree.BaseAttemptGold).Loadout;

            Assert.IsFalse(bare.Orders);
            Assert.That(bare.Rules.OrderCooldown, Is.EqualTo(7f).Within(1e-4f));
            Assert.IsTrue(full.Orders);
            Assert.That(full.Rules.OrderCooldown, Is.EqualTo(4f).Within(1e-4f));
        }

        [Test]
        public void MaxLevelBonusAppliesOnlyToAMaxedNode()
        {
            // ГД-решение 2026-11-23/32: бонус за максимальный уровень — данные узла, работает только у прокачанного до конца.
            BattleConfig battle = LoadBattle();
            ProgressionConfig tree = LoadTree();
            UpgradeNode damage = tree.Get("upgrade.damage");
            Assume.That(damage.HasBonus && damage.BonusStat == UpgradeStat.PunchImpulse, "the damage node carries a knockback bonus");

            float almost = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => id == damage.Id ? damage.MaxLevel - 1 : 0, 0d).Loadout.Rules.PunchImpulse;
            float maxed = LoadoutBuilder.Build(battle.BaseLoadout, tree.Nodes, id => id == damage.Id ? damage.MaxLevel : 0, 0d).Loadout.Rules.PunchImpulse;

            Assert.AreEqual(battle.BaseLoadout.Rules.PunchImpulse, almost, 1e-4f, "no bonus before the last level");
            Assert.AreEqual(battle.BaseLoadout.Rules.PunchImpulse + damage.BonusValue, maxed, 1e-4f, "the bonus lands with the last level");
        }

        [Test]
        public void OnlyTheParentAndThePriceOpenANode()
        {
            Progression progression = NewProgression(out ProfileState profile);
            ProgressionConfig tree = progression.Tree;
            profile.AddGold(100000d);

            // Гейтов зачистки уровня нет (ГД-решение 2026-11-24/4): ни один уровень не пройден, а навыки уже покупаются.
            Assert.IsTrue(progression.TryBuy("upgrade.vortex"), "a skill under the root opens with gold alone");
            Assert.IsTrue(progression.TryBuy("upgrade.kill_gold"));

            Assert.IsFalse(progression.TryBuy("upgrade.tempo"), "tempo opens only after a level of damage");
            Assert.AreEqual(NodeStatus.Locked, progression.Inspect(tree.Get("upgrade.tempo")).Status);
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.tempo"));
        }

        [Test]
        public void BoughtNodesAndTheirChildrenAreOpenAndOneStepFurtherIsSealed()
        {
            Progression progression = NewProgression(out ProfileState profile);
            ProgressionConfig tree = progression.Tree;
            profile.AddGold(100000d);

            foreach (UpgradeNode node in tree.Nodes)
            {
                int depth = 0;
                for (UpgradeNode walker = node; !walker.IsRoot; walker = tree.Get(walker.ParentId)) depth++;
                // Закрытая стадия прячет узлы целиком, сколько бы шагов до них ни было (ГД-решение 2026-11-25/9).
                NodeVisibility expected = !progression.IsStageOpen(node.Stage) ? NodeVisibility.Hidden
                    : depth <= 1 ? NodeVisibility.Open : depth == 2 ? NodeVisibility.Sealed : NodeVisibility.Hidden;
                Assert.AreEqual(expected, progression.Visibility(node), $"{node.Id} at depth {depth} in a new game");
            }

            Assert.AreEqual(NodeVisibility.Hidden, progression.Visibility(tree.Get("upgrade.knockback")), "two steps away stays hidden");
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.AreEqual(NodeVisibility.Open, progression.Visibility(tree.Get("upgrade.tempo")), "buying the parent opens its children");
            Assert.AreEqual(NodeVisibility.Sealed, progression.Visibility(tree.Get("upgrade.knockback")), "and seals the next step");
        }

        [Test]
        public void StageBehindGigantismStaysClosedUntilItsGigantismIsOwned()
        {
            // «Ромб героя» (ГД-решение 2026-11-25/9): стадию за Гигантизмом открывает купленная ступень с предыдущей,
            // до того её узлы скрыты и не покупаются, а контур дальше ближайшего закрытого не рисуется.
            Progression progression = NewProgression(out ProfileState profile);
            ProgressionConfig tree = progression.Tree;
            int gated = -1;
            for (int i = 1; i < tree.Stages.Count && gated < 0; i++)
            {
                if (tree.Stages[i].OpensWithGigantism) gated = i;
            }

            Assume.That(gated, Is.GreaterThan(0), "the tree has a stage behind Gigantism");
            Assert.IsFalse(progression.IsStageOpen(gated));
            Assert.AreEqual(gated, progression.OpenStageCount(), "every stage before the first gate is open");

            UpgradeNode gigantism = null;
            UpgradeNode behind = null;
            foreach (UpgradeNode node in tree.Nodes)
            {
                if (node.Kind == UpgradeNodeKind.Gigantism && node.Stage == gated - 1) gigantism = node;
                if (node.Stage == gated && behind == null) behind = node;
            }

            Assert.IsNotNull(gigantism, "the gate has its Gigantism node");
            Assert.IsNotNull(behind, "the gated stage has nodes");
            Assert.AreEqual(NodeVisibility.Hidden, progression.Visibility(behind));
            if (!behind.ComingSoon) Assert.AreEqual(NodeStatus.Locked, progression.Inspect(behind).Status);

            profile.SetNodeLevel(gigantism.Id, 1);
            Assert.IsTrue(progression.IsStageOpen(gated), "owning the Gigantism step opens the next rhombus");
        }

        [Test]
        public void ForgetAllResetsEveryNodeAndRefundsEverySpentCoin()
        {
            Progression progression = NewProgression(out ProfileState profile);
            profile.AddGold(100000d);
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.damage"));
            Assert.IsTrue(progression.TryBuy("upgrade.tempo"));
            Assert.IsTrue(progression.TryBuy("upgrade.shield"));

            double refund = progression.ForgetAll();

            Assert.AreEqual(100000d, profile.Gold, 1e-6, "every coin spent comes back");
            Assert.That(refund, Is.GreaterThan(0d));
            foreach (UpgradeNode node in progression.Tree.Nodes) Assert.AreEqual(0, profile.LevelOf(node.Id), node.Id);
            Assert.AreEqual(0d, progression.SpentGold());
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
