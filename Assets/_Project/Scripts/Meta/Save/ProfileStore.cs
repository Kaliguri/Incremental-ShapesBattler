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

        /// <summary>Время в игре на этом слоте, секунды; в файле без поля — ноль.</summary>
        public double PlayedSeconds;

        /// <summary>Последний вход в слот, UTC; в файле без поля — <see cref="DateTime.MinValue"/>, «не входили».</summary>
        public DateTime LastPlayedUtc = DateTime.MinValue;
    }

    /// <summary>
    /// Файл прогресса одного слота (<c>Saves/slot-N.json</c>, до слотов — <c>Saves/profile.json</c>): читает при входе
    /// в слот, пишет после каждого изменения.
    /// </summary>
    /// <remarks>
    /// Сейв новее игры не затирается: после такого чтения запись выключена, и <see cref="Status"/> остаётся
    /// <see cref="SaveLoadStatus.TooNew"/> — меню показывает это игроку. Новые поля <see cref="ProfileData"/> дописываются
    /// с умолчанием: старый файл без них читается без смены схемы.
    /// </remarks>
    public sealed class ProfileStore
    {
        /// <summary>Версия схемы <see cref="ProfileData"/>.</summary>
        public const int SchemaVersion = 1;

        private readonly SaveFile _file;

        /// <summary>Имя файла единственного профиля до слотов: из него переезжает слот 1.</summary>
        public const string LegacyFileName = "profile.json";

        /// <param name="savesDirectory">Каталог прогресса.</param>
        /// <param name="gameVersion">Версия игры для конверта.</param>
        public ProfileStore(string savesDirectory, string gameVersion) : this(savesDirectory, LegacyFileName, gameVersion)
        {
        }

        /// <param name="savesDirectory">Каталог прогресса.</param>
        /// <param name="fileName">Имя файла в каталоге.</param>
        /// <param name="gameVersion">Версия игры для конверта.</param>
        public ProfileStore(string savesDirectory, string fileName, string gameVersion)
        {
            if (string.IsNullOrEmpty(savesDirectory)) throw new ArgumentException("Saves directory is empty.", nameof(savesDirectory));
            if (string.IsNullOrEmpty(fileName)) throw new ArgumentException("Save file name is empty.", nameof(fileName));
            _file = new SaveFile(Path.Combine(savesDirectory, fileName), SchemaVersion, gameVersion);
        }

        /// <summary>Путь основного файла.</summary>
        public string FilePath => _file.Path;

        /// <summary>Есть ли сейв на диске.</summary>
        public bool Exists => _file.Exists;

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

        /// <summary>Читает сводку слота, не трогая текущий профиль: для карточек выбора сохранения.</summary>
        public SaveLoad<ProfileData> Peek() => _file.Load<ProfileData>();

        /// <summary>Стирает сейв слота с диска; следующее чтение — новая игра.</summary>
        public void Delete()
        {
            _file.Delete();
            Status = SaveLoadStatus.Missing;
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
