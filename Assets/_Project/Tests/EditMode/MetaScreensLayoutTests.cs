using System;
using System.IO;
using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;
using ShapesBattler.Presentation.Game;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.UIElements;

namespace ShapesBattler.Tests
{
    /// <summary>
    /// Экраны меты собираются из настоящего <see cref="UiKit"/>: каждое имя, которое код ищет в UXML, там есть.
    /// Шов «раскладка ↔ код» держится строками имён, и разойтись он может, не тронув ни одного .cs.
    /// </summary>
    public sealed class MetaScreensLayoutTests
    {
        private const string KitPath = "Assets/_Project/UI/UiKit.asset";

        private string _directory;
        private HotkeyRouter _hotkeys;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "ShapesBattlerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _hotkeys = new HotkeyRouter();
        }

        [TearDown]
        public void TearDown()
        {
            _hotkeys.Dispose();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void UiKitAssetHasEveryStyle()
        {
            Assert.DoesNotThrow(() => Kit().ValidateStyles());
        }

        [Test]
        public void MenuBuildsFromItsLayout()
        {
            var screen = new MenuScreen(new MetaText(), new SaveSlots(_directory, "test"), NewProgression(), Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void HubBuildsFromItsLayout()
        {
            var screen = new HubScreen(new MetaText(), NewProgression(), Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void EveryGameLevelHasADescriptionInEveryLanguage()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(MetaText.Table);
            var battle = AssetDatabase.LoadAssetAtPath<BattleConfig>("Assets/_Project/Config/BattleConfig.asset");
            foreach (LevelDefinition level in battle.Levels)
            {
                string key = MetaText.LevelDescription(level.Number);
                foreach (StringTable table in collection.StringTables)
                {
                    StringTableEntry entry = table.GetEntry(key);
                    Assert.That(entry != null && !string.IsNullOrEmpty(entry.Value), Is.True,
                        $"{table.LocaleIdentifier.Code} has no '{key}': the hub would show a missing-translation stub.");
                }
            }
        }

        [Test]
        public void SettingsBuildFromTheirLayout()
        {
            var applier = new SettingsApplier(new SettingsStore(_directory, "test"));
            var screen = new SettingsScreen(new MetaText(), applier, Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void TreeBuildsFromItsLayout()
        {
            var dialog = new ConfirmDialog(new MetaText(), Kit(), _hotkeys);
            var screen = new TreeScreen(new MetaText(), NewProgression(), Kit(), _hotkeys, dialog);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
            screen.Dispose();
        }

        [Test]
        public void ResultsBuildFromTheirLayout()
        {
            var screen = new ResultsScreen(new MetaText(), NewProgression(), Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void SlotsBuildFromTheirLayout()
        {
            var dialog = new ConfirmDialog(new MetaText(), Kit(), _hotkeys);
            var screen = new SlotsScreen(new MetaText(), new SaveSlots(_directory, "test"), NewProgression(), dialog, Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void PauseBuildsFromItsLayout()
        {
            var screen = new PauseScreen(new MetaText(), Kit(), _hotkeys);
            Assert.DoesNotThrow(() => screen.Build(new VisualElement()));
        }

        [Test]
        public void DialogBuildsFromItsLayout()
        {
            var dialog = new ConfirmDialog(new MetaText(), Kit(), _hotkeys);
            Assert.DoesNotThrow(() => dialog.Build(new VisualElement()));
        }

        private static UiKit Kit()
        {
            var kit = AssetDatabase.LoadAssetAtPath<UiKit>(KitPath);
            Assert.IsNotNull(kit, $"{KitPath} is missing");
            return kit;
        }

        private Progression NewProgression()
        {
            var battle = AssetDatabase.LoadAssetAtPath<BattleConfig>("Assets/_Project/Config/BattleConfig.asset");
            var tree = AssetDatabase.LoadAssetAtPath<ProgressionConfig>("Assets/_Project/Config/ProgressionConfig.asset");
            var progression = new Progression(battle, tree, new ProfileState(), new ProfileStore(_directory, "test"));
            progression.Load();
            return progression;
        }
    }
}
