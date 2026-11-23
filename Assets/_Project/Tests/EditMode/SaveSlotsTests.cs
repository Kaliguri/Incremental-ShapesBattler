using System;
using System.IO;
using NUnit.Framework;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;

namespace ShapesBattler.Tests
{
    /// <summary>
    /// Три слота сохранения: прогресс единственного профиля переезжает в слот 1 и не теряется, повторный запуск не
    /// затирает слот, «Продолжить» берёт слот с самым свежим входом, удаление стирает слот (ГД-решения 2026-11-23/27,
    /// /30, /33).
    /// </summary>
    public sealed class SaveSlotsTests
    {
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
        public void LegacyProfileMovesToSlotOneWithItsProgress()
        {
            var legacy = new ProfileState();
            legacy.AddGold(1234d);
            legacy.SetNodeLevel("fireball_damage", 2);
            new ProfileStore(_directory, "test").Save(legacy);

            var slots = new SaveSlots(_directory, "test");
            Assert.That(slots.MigrateLegacyProfile(), Is.True);

            var restored = new ProfileState();
            slots.Store(0).Load(restored);
            Assert.That(restored.Gold, Is.EqualTo(1234d));
            Assert.That(restored.LevelOf("fireball_damage"), Is.EqualTo(2));
            Assert.That(File.Exists(Path.Combine(_directory, ProfileStore.LegacyFileName)), Is.False, "The old file must not migrate twice.");
            Assert.That(File.Exists(Path.Combine(_directory, ProfileStore.LegacyFileName + ".migrated")), Is.True, "The old file is kept aside, not erased.");
        }

        [Test]
        public void MigrationNeverOverwritesAnOccupiedSlotOne()
        {
            var slots = new SaveSlots(_directory, "test");
            var fresh = new ProfileState();
            fresh.AddGold(5d);
            slots.Store(0).Save(fresh);

            var legacy = new ProfileState();
            legacy.AddGold(999d);
            new ProfileStore(_directory, "test").Save(legacy);

            Assert.That(slots.MigrateLegacyProfile(), Is.False);
            var restored = new ProfileState();
            slots.Store(0).Load(restored);
            Assert.That(restored.Gold, Is.EqualTo(5d));
        }

        [Test]
        public void LastPlayedIsTheSlotWithTheFreshestEntry()
        {
            var slots = new SaveSlots(_directory, "test");
            Assert.That(slots.LastPlayed(), Is.EqualTo(-1), "No saves yet: nothing to continue.");

            Save(slots, 0, new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc));
            Save(slots, 2, new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc));
            Save(slots, 1, new DateTime(2026, 11, 21, 10, 0, 0, DateTimeKind.Utc));

            Assert.That(slots.LastPlayed(), Is.EqualTo(2));
        }

        [Test]
        public void DeletedSlotReadsAsNewGame()
        {
            var slots = new SaveSlots(_directory, "test");
            Save(slots, 1, DateTime.UtcNow);
            Save(slots, 1, DateTime.UtcNow);
            Assert.That(slots.Store(1).Exists, Is.True);

            slots.Store(1).Delete();

            Assert.That(slots.Store(1).Exists, Is.False, "Delete must take the backup too, or the slot comes back from it.");
            Assert.That(slots.Store(1).Peek().Value, Is.Null);
        }

        [Test]
        public void PlayTimeAndLastEntrySurviveTheSaveRoundTrip()
        {
            var slots = new SaveSlots(_directory, "test");
            var profile = new ProfileState();
            var entry = new DateTime(2026, 11, 23, 12, 30, 0, DateTimeKind.Utc);
            profile.AddPlayTime(3725d);
            profile.MarkPlayed(entry);
            slots.Store(0).Save(profile);

            ProfileData data = slots.Store(0).Peek().Value;
            Assert.That(data.PlayedSeconds, Is.EqualTo(3725d));
            Assert.That(data.LastPlayedUtc.ToUniversalTime(), Is.EqualTo(entry));
        }

        [Test]
        public void ProfileWrittenBeforeSlotsReadsWithZeroPlayTime()
        {
            // Файл первой схемы без полей времени: читается без смены схемы, время — с нуля.
            File.WriteAllText(Path.Combine(_directory, SaveSlots.FileName(0)),
                "{ \"schemaVersion\": 1, \"gameVersion\": \"0.1\", \"payload\": { \"Gold\": 7, \"SelectedLevel\": 1 } }");
            var slots = new SaveSlots(_directory, "test");

            ProfileData data = slots.Store(0).Peek().Value;
            Assert.That(data.Gold, Is.EqualTo(7d));
            Assert.That(data.PlayedSeconds, Is.Zero);
            Assert.That(data.LastPlayedUtc, Is.EqualTo(DateTime.MinValue));
        }

        private static void Save(SaveSlots slots, int index, DateTime entry)
        {
            var profile = new ProfileState();
            profile.MarkPlayed(entry);
            slots.Store(index).Save(profile);
        }
    }
}
