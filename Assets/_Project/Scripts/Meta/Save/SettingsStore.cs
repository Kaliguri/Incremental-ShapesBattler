using System;
using System.IO;
using UnityEngine;

namespace ShapesBattler.Meta.Save
{
    /// <summary>Настройки игрока на этом компьютере.</summary>
    /// <remarks>
    /// Состав — ГД-решение 2026-11-22/16: язык, окно и разрешение, громкость; тема UI — 2026-11-23/7, акцент — 2026-11-23/34, режим каста — 2026-11-23/19 и /29. Громкость
    /// хранится раньше звука: звук фазы 5 подключится к этим числам. Ноль в ширине и высоте — «как сейчас»:
    /// разрешение не трогается. Новое поле дописывается с умолчанием: старый файл без него читается без смены схемы.
    /// </remarks>
    public sealed class SettingsData
    {
        /// <summary>Код локали (<c>en</c>, <c>ru</c>); пусто — язык выбирает система при первом запуске.</summary>
        public string Locale = string.Empty;

        /// <summary>Режим окна.</summary>
        public FullScreenMode WindowMode = FullScreenMode.FullScreenWindow;

        /// <summary>Ширина экрана в пикселях; 0 — не трогать.</summary>
        public int Width;

        /// <summary>Высота экрана в пикселях; 0 — не трогать.</summary>
        public int Height;

        /// <summary>Общая громкость, 0..1.</summary>
        public float MasterVolume = 1f;

        /// <summary>Громкость музыки, 0..1.</summary>
        public float MusicVolume = 1f;

        /// <summary>Громкость эффектов, 0..1.</summary>
        public float EffectsVolume = 1f;

        /// <summary>Тема интерфейса; в файле без этого поля — тёмная, основная.</summary>
        public UiTheme Theme = UiTheme.Dark;

        /// <summary>Акцентный цвет интерфейса; в файле без этого поля — янтарь, основной (ГД-решение 2026-11-23/37).</summary>
        public UiAccent Accent = UiAccent.Amber;

        /// <summary>Режим выпуска навыков; в файле без этого поля — по отпусканию, основной (ГД-решение 2026-11-23/19).</summary>
        public CastMode CastMode = CastMode.OnRelease;

        /// <summary>Тряска камеры на тяжёлых ударах; в файле без этого поля — включена (ГД-решение 2026-11-27/1).</summary>
        public bool ScreenShake = true;

        /// <summary>Стоп-кадр на тяжёлых ударах; в файле без этого поля — включён (ГД-решение 2026-11-27/1).</summary>
        public bool HitStop = true;

        /// <summary>Вспышка краёв экрана при ранении; в файле без этого поля — включена (ГД-решение 2026-11-27/1).</summary>
        public bool ScreenFlashes = true;

        /// <summary>Копия: экран правит её и сохраняет целиком.</summary>
        public SettingsData Clone() => (SettingsData)MemberwiseClone();
    }

    /// <summary>Файл настроек <c>Local/settings.json</c>: вне каталога прогресса, в облако не едет.</summary>
    public sealed class SettingsStore
    {
        /// <summary>Версия схемы <see cref="SettingsData"/>.</summary>
        public const int SchemaVersion = 1;

        private readonly SaveFile _file;

        /// <param name="localDirectory">Каталог данных этого компьютера.</param>
        /// <param name="gameVersion">Версия игры для конверта.</param>
        public SettingsStore(string localDirectory, string gameVersion)
        {
            if (string.IsNullOrEmpty(localDirectory)) throw new ArgumentException("Local directory is empty.", nameof(localDirectory));
            _file = new SaveFile(Path.Combine(localDirectory, "settings.json"), SchemaVersion, gameVersion);
        }

        /// <summary>Чем кончилось последнее чтение.</summary>
        public SaveLoadStatus Status { get; private set; } = SaveLoadStatus.Missing;

        /// <summary>Текущие настройки; до <see cref="Load"/> — по умолчанию.</summary>
        public SettingsData Current { get; private set; } = new SettingsData();

        /// <summary>Читает настройки; нечего читать — по умолчанию.</summary>
        public void Load()
        {
            SaveLoad<SettingsData> result = _file.Load<SettingsData>();
            Status = result.Status;
            Current = result.Value ?? new SettingsData();
        }

        /// <summary>Принимает и пишет настройки; при файле новее игры только принимает.</summary>
        public void Save(SettingsData settings)
        {
            Current = settings ?? throw new ArgumentNullException(nameof(settings));
            if (Status == SaveLoadStatus.TooNew) return;

            _file.Write(settings);
        }
    }
}
