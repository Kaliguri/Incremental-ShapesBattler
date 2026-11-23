using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ShapesBattler.Meta.Save
{
    /// <summary>Чем кончилось чтение файла сейва.</summary>
    public enum SaveLoadStatus
    {
        /// <summary>Прочитан основной файл.</summary>
        Ok = 0,

        /// <summary>Файла нет: новая игра.</summary>
        Missing = 1,

        /// <summary>Основной файл битый или пропал, прочитана резервная копия <c>.bak</c>.</summary>
        RestoredFromBackup = 2,

        /// <summary>Битый и основной файл, и копия: начинаем с чистого, битый файл отложен в <c>.corrupt</c>.</summary>
        Corrupted = 3,

        /// <summary>Сейв записан более новой игрой: не грузим и не затираем.</summary>
        TooNew = 4,
    }

    /// <summary>Результат чтения: статус и прочитанное значение (<c>null</c>, если читать нечего).</summary>
    public readonly struct SaveLoad<T> where T : class
    {
        public SaveLoad(SaveLoadStatus status, T value)
        {
            Status = status;
            Value = value;
        }

        public SaveLoadStatus Status { get; }
        public T Value { get; }
    }

    /// <summary>
    /// Один JSON-файл сейва в конверте <c>{ schemaVersion, gameVersion, payload }</c> с атомарной записью.
    /// </summary>
    /// <remarks>
    /// Запись идёт во временный файл и встаёт на место через <see cref="File.Replace(string, string, string)"/>, а
    /// прежняя версия уезжает в <c>.bak</c>: падение посреди записи оставляет либо старый, либо новый файл, но не
    /// половину. Служебные суффиксы идут после расширения (<c>profile.json.bak</c>), чтобы маска облака по
    /// <c>*.json</c> их не цепляла.
    ///
    /// Отказ диска приходит извне игры — он обрабатывается, но статус чтения обязан дойти до игрока (политика
    /// фолбэков, <c>code-standards</c> §5): чтение возвращает статус, а не прячет его.
    /// </remarks>
    public sealed class SaveFile
    {
        private const string SchemaField = "schemaVersion";
        private const string GameVersionField = "gameVersion";
        private const string PayloadField = "payload";

        private readonly int _schemaVersion;
        private readonly string _gameVersion;

        /// <param name="path">Путь основного файла.</param>
        /// <param name="schemaVersion">Версия схемы, которую понимает эта игра.</param>
        /// <param name="gameVersion">Версия игры для конверта: по ней разбирают чужие сейвы.</param>
        public SaveFile(string path, int schemaVersion, string gameVersion)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Save path is empty.", nameof(path));
            if (schemaVersion < 1) throw new ArgumentOutOfRangeException(nameof(schemaVersion), schemaVersion, null);

            Path = path;
            _schemaVersion = schemaVersion;
            _gameVersion = gameVersion ?? string.Empty;
        }

        /// <summary>Путь основного файла.</summary>
        public string Path { get; }

        private string BackupPath => Path + ".bak";
        private string TempPath => Path + ".tmp";
        private string CorruptPath => Path + ".corrupt";

        /// <summary>Читает файл; битый основной откладывает в <c>.corrupt</c> и пробует резервную копию.</summary>
        public SaveLoad<T> Load<T>() where T : class
        {
            if (File.Exists(Path))
            {
                ReadResult<T> main = TryRead<T>(Path);
                if (main.TooNew) return new SaveLoad<T>(SaveLoadStatus.TooNew, null);
                if (main.Value != null) return new SaveLoad<T>(SaveLoadStatus.Ok, main.Value);

                if (File.Exists(CorruptPath)) File.Delete(CorruptPath);
                File.Move(Path, CorruptPath);
            }

            if (!File.Exists(BackupPath))
            {
                return new SaveLoad<T>(File.Exists(CorruptPath) ? SaveLoadStatus.Corrupted : SaveLoadStatus.Missing, null);
            }

            ReadResult<T> backup = TryRead<T>(BackupPath);
            if (backup.TooNew) return new SaveLoad<T>(SaveLoadStatus.TooNew, null);
            return backup.Value != null
                ? new SaveLoad<T>(SaveLoadStatus.RestoredFromBackup, backup.Value)
                : new SaveLoad<T>(SaveLoadStatus.Corrupted, null);
        }

        /// <summary>Есть ли на диске что читать: основной файл или резервная копия.</summary>
        public bool Exists => File.Exists(Path) || File.Exists(BackupPath);

        /// <summary>Удаляет основной файл, резервную копию и недописанный временный; отложенный <c>.corrupt</c> не трогает.</summary>
        public void Delete()
        {
            if (File.Exists(Path)) File.Delete(Path);
            if (File.Exists(BackupPath)) File.Delete(BackupPath);
            if (File.Exists(TempPath)) File.Delete(TempPath);
        }

        /// <summary>Пишет файл атомарно; прежняя версия уезжает в <c>.bak</c>.</summary>
        public void Write<T>(T payload) where T : class
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            var envelope = new JObject
            {
                [SchemaField] = _schemaVersion,
                [GameVersionField] = _gameVersion,
                [PayloadField] = JToken.FromObject(payload),
            };

            string directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            File.WriteAllText(TempPath, envelope.ToString(Formatting.Indented));
            if (File.Exists(Path)) File.Replace(TempPath, Path, BackupPath);
            else File.Move(TempPath, Path);
        }

        private ReadResult<T> TryRead<T>(string path) where T : class
        {
            try
            {
                JObject envelope = JObject.Parse(File.ReadAllText(path));
                int schema = envelope.Value<int?>(SchemaField) ?? 0;
                if (schema > _schemaVersion) return new ReadResult<T>(null, true);
                if (schema < 1) return default;

                JToken payload = envelope[PayloadField];
                return payload == null || payload.Type == JTokenType.Null ? default : new ReadResult<T>(payload.ToObject<T>(), false);
            }
            catch (JsonException)
            {
                return default;
            }
            catch (FormatException)
            {
                return default;
            }
            catch (InvalidCastException)
            {
                return default;
            }
        }

        private readonly struct ReadResult<T> where T : class
        {
            public ReadResult(T value, bool tooNew)
            {
                Value = value;
                TooNew = tooNew;
            }

            public T Value { get; }
            public bool TooNew { get; }
        }
    }
}
