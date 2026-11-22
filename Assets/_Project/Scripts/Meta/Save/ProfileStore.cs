using System;
using System.Collections.Generic;
using System.IO;

namespace ShapesBattler.Meta.Save
{
    /// <summary>Прогресс игрока на диске: плоский DTO по строковым id.</summary>
    public sealed class ProfileData
    {
        /// <summary>Золото на руках.</summary>
        public double Gold;

        /// <summary>Уровень следующей попытки.</summary>
        public int SelectedLevel = 1;

        /// <summary>Купленные уровни по id узла.</summary>
        public Dictionary<string, int> Nodes = new Dictionary<string, int>();

        /// <summary>Номера уровней с победой.</summary>
        public List<int> ClearedLevels = new List<int>();
    }

    /// <summary>
    /// Файл прогресса <c>Saves/profile.json</c>: читает при старте, пишет после каждого изменения.
    /// </summary>
    /// <remarks>
    /// Сейв новее игры не затирается: после такого чтения запись выключена, и <see cref="Status"/> остаётся
    /// <see cref="SaveLoadStatus.TooNew"/> — меню показывает это игроку.
    /// </remarks>
    public sealed class ProfileStore
    {
        /// <summary>Версия схемы <see cref="ProfileData"/>.</summary>
        public const int SchemaVersion = 1;

        private readonly SaveFile _file;

        /// <param name="savesDirectory">Каталог прогресса.</param>
        /// <param name="gameVersion">Версия игры для конверта.</param>
        public ProfileStore(string savesDirectory, string gameVersion)
        {
            if (string.IsNullOrEmpty(savesDirectory)) throw new ArgumentException("Saves directory is empty.", nameof(savesDirectory));
            _file = new SaveFile(Path.Combine(savesDirectory, "profile.json"), SchemaVersion, gameVersion);
        }

        /// <summary>Чем кончилось последнее чтение.</summary>
        public SaveLoadStatus Status { get; private set; } = SaveLoadStatus.Missing;

        /// <summary>Запись выключена: на диске сейв новее игры.</summary>
        public bool ReadOnly => Status == SaveLoadStatus.TooNew;

        /// <summary>Читает прогресс в <paramref name="profile"/>; нечего читать — профиль новой игры.</summary>
        public void Load(ProfileState profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            SaveLoad<ProfileData> result = _file.Load<ProfileData>();
            Status = result.Status;
            if (result.Value != null) profile.Restore(result.Value);
            else profile.Reset();
        }

        /// <summary>Пишет прогресс; при сейве новее игры не пишет ничего.</summary>
        public void Save(ProfileState profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (ReadOnly) return;

            _file.Write(profile.ToData());
        }
    }
}
