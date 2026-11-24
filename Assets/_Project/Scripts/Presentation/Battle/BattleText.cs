using System;
using UnityEngine.Localization.Settings;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Игровой текст экрана боя через лок-ключи таблицы <see cref="Table"/> (EN + RU).
    /// </summary>
    /// <remarks>
    /// Ключ без перевода — ошибка авторинга: Localization вернёт заглушку «No translation found», и она будет видна
    /// на экране, а не спрятана. Строки с числами форматируются аргументами (<c>{0}</c>).
    /// </remarks>
    public sealed class BattleText
    {
        /// <summary>Таблица строк экрана боя.</summary>
        public const string Table = "Battle";

        public const string Level = "battle.level";
        public const string ProvingGround = "battle.proving_ground";
        public const string Army = "battle.army";
        public const string Gold = "battle.gold";
        public const string Pause = "battle.pause";
        public const string Menu = "battle.menu";
        public const string Start = "battle.start";
        public const string Fight = "battle.fight";

        /// <summary>Все ключи экрана: по этому списку тест сверяет таблицу.</summary>
        public static readonly string[] AllKeys = { Level, ProvingGround, Army, Gold, Pause, Menu, Start, Fight };

        /// <summary>Строка по ключу на текущем языке.</summary>
        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Localization key is empty.", nameof(key));
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);
        }

        /// <summary>Строка по ключу с подставленными аргументами.</summary>
        public string Format(string key, params object[] arguments)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Localization key is empty.", nameof(key));
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, arguments);
        }
    }
}
