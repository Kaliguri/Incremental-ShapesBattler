using System;
using System.IO;

namespace ShapesBattler.Meta.Save
{
    /// <summary>
    /// Три слота сохранения в <c>Saves/slot-1.json</c> … <c>slot-3.json</c> и переезд единственного профиля в слот 1.
    /// </summary>
    /// <remarks>
    /// Три слота — ГД-решение 2026-11-23/27; прогресс до слотов не теряется и переезжает в слот 1 (/33). Переезд
    /// копирует файл (и его <c>.bak</c>), а старый <c>profile.json</c> откладывает в <c>profile.json.migrated</c>, а не
    /// стирает: если в новой схеме что-то пойдёт не так, исходник прогресса лежит рядом. Переезд идёт, только пока
    /// слот 1 пуст: повторный запуск не затрёт новую игру старым профилем.
    /// </remarks>
    public sealed class SaveSlots
    {
        /// <summary>Сколько слотов.</summary>
        public const int Count = 3;

        private const string MigratedSuffix = ".migrated";

        private readonly string _directory;
        private readonly ProfileStore[] _stores = new ProfileStore[Count];

        /// <param name="savesDirectory">Каталог прогресса.</param>
        /// <param name="gameVersion">Версия игры для конверта.</param>
        public SaveSlots(string savesDirectory, string gameVersion)
        {
            if (string.IsNullOrEmpty(savesDirectory)) throw new ArgumentException("Saves directory is empty.", nameof(savesDirectory));

            _directory = savesDirectory;
            for (int i = 0; i < Count; i++) _stores[i] = new ProfileStore(savesDirectory, FileName(i), gameVersion);
        }

        /// <summary>Имя файла слота по индексу 0..2.</summary>
        public static string FileName(int index) => $"slot-{index + 1}.json";

        /// <summary>Хранилище слота по индексу 0..2.</summary>
        public ProfileStore Store(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index), index, $"Slot index must be 0..{Count - 1}.");
            return _stores[index];
        }

        /// <summary>
        /// Переносит прогресс единственного профиля в слот 1, если тот пуст. Возвращает, был ли перенос.
        /// </summary>
        public bool MigrateLegacyProfile()
        {
            string legacy = Path.Combine(_directory, ProfileStore.LegacyFileName);
            string legacyBackup = legacy + ".bak";
            if (!File.Exists(legacy) && !File.Exists(legacyBackup)) return false;
            if (_stores[0].Exists) return false;

            string slot = _stores[0].FilePath;
            if (File.Exists(legacy)) File.Copy(legacy, slot);
            if (File.Exists(legacyBackup)) File.Copy(legacyBackup, slot + ".bak");

            if (File.Exists(legacy)) Retire(legacy);
            if (File.Exists(legacyBackup)) Retire(legacyBackup);
            return true;
        }

        /// <summary>Слот с самым свежим входом; −1 — ни в одном слоте нет сейва.</summary>
        /// <remarks>Плитка «Продолжить» берёт его (ГД-решение 2026-11-23/27).</remarks>
        public int LastPlayed()
        {
            int best = -1;
            DateTime bestTime = DateTime.MinValue;
            for (int i = 0; i < Count; i++)
            {
                SaveLoad<ProfileData> peek = _stores[i].Peek();
                if (peek.Value == null) continue;

                if (best < 0 || peek.Value.LastPlayedUtc > bestTime)
                {
                    best = i;
                    bestTime = peek.Value.LastPlayedUtc;
                }
            }

            return best;
        }

        private static void Retire(string path)
        {
            string retired = path + MigratedSuffix;
            if (File.Exists(retired)) File.Delete(retired);
            File.Move(path, retired);
        }
    }
}
