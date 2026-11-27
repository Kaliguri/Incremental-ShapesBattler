using System;
using System.Globalization;
using ShapesBattler.Content;
using UnityEngine.Localization.Settings;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Игровой текст меты через лок-ключи (EN + RU): экраны — таблица <see cref="Table"/>, узлы дерева — таблица
    /// <see cref="UpgradesTable"/> с ключами <c>{id}.name</c> / <c>{id}.desc</c>.
    /// </summary>
    /// <remarks>
    /// Ключ без перевода — ошибка авторинга: Localization вернёт заглушку «No translation found», и она будет видна
    /// на экране. Полноту обеих таблиц сверяют тесты контента.
    /// </remarks>
    public sealed class MetaText
    {
        /// <summary>Таблица строк экранов меты.</summary>
        public const string Table = "Meta";

        /// <summary>Таблица имён и описаний узлов дерева.</summary>
        public const string UpgradesTable = "Upgrades";

        public const string MenuTitle = "menu.title";
        public const string MenuLevels = "menu.levels";
        public const string MenuSettings = "menu.settings";
        public const string MenuQuit = "menu.quit";
        public const string SaveRestored = "menu.save_restored";
        public const string SaveCorrupted = "menu.save_corrupted";
        public const string SaveTooNew = "menu.save_too_new";

        public const string SettingsTitle = "settings.title";
        public const string SettingsLanguage = "settings.language";
        public const string SettingsWindow = "settings.window";
        public const string SettingsFullscreen = "settings.fullscreen";
        public const string SettingsResolution = "settings.resolution";
        public const string SettingsMaster = "settings.master";
        public const string SettingsMusic = "settings.music";
        public const string SettingsEffects = "settings.effects";
        public const string SettingsTheme = "settings.theme";
        public const string SettingsThemeDark = "settings.theme_dark";
        public const string SettingsThemeLight = "settings.theme_light";
        public const string SettingsAccent = "settings.accent";
        public const string SettingsAccentDescription = "settings.accent_desc";
        public const string SettingsAccentAzure = "settings.accent_azure";
        public const string SettingsAccentAmber = "settings.accent_amber";
        public const string SettingsAccentJade = "settings.accent_jade";
        public const string SettingsAccentAmethyst = "settings.accent_amethyst";
        public const string SettingsTabGeneral = "settings.tab_general";
        public const string SettingsTabScreen = "settings.tab_screen";
        public const string SettingsTabAudio = "settings.tab_audio";
        public const string SettingsSectionInterface = "settings.section_interface";
        public const string SettingsSectionVolume = "settings.section_volume";
        public const string SettingsDescription = "settings.desc";
        public const string SettingsLanguageDescription = "settings.language_desc";
        public const string SettingsThemeDescription = "settings.theme_desc";
        public const string SettingsFullscreenDescription = "settings.fullscreen_desc";
        public const string SettingsResolutionDescription = "settings.resolution_desc";
        public const string SettingsMasterDescription = "settings.master_desc";
        public const string SettingsMusicDescription = "settings.music_desc";
        public const string SettingsEffectsDescription = "settings.effects_desc";
        public const string Back = "meta.back";
        public const string Off = "meta.off";
        public const string On = "meta.on";
        public const string HotkeyTabs = "hotkey.tabs";
        public const string HotkeyLevel = "hotkey.level";
        public const string TreeTitle = "tree.title";

        public const string DialogQuitTitle = "dialog.quit_title";
        public const string DialogQuitBody = "dialog.quit_body";
        public const string DialogCancel = "dialog.cancel";
        public const string DialogConfirm = "dialog.confirm";

        public const string Gold = "meta.gold";
        public const string TreeMaxed = "tree.maxed";
        public const string TreeComingSoon = "tree.coming_soon";
        public const string TreeNeedsParent = "tree.needs_parent";
        public const string TreeNeedsParentMax = "tree.needs_parent_max";

        public const string SlotsTitle = "slots.title";
        public const string SlotsSlot = "slots.slot";
        public const string SlotsEmptyHint = "slots.empty_hint";
        public const string SlotsLevel = "slots.level";
        public const string SlotsTree = "slots.tree";
        public const string SlotsPlayed = "slots.played";
        public const string SlotsLastPlayed = "slots.last_played";
        public const string SlotsDelete = "slots.delete";
        public const string DurationFormat = "meta.duration";
        public const string DialogDeleteTitle = "dialog.delete_title";
        public const string DialogDeleteBody = "dialog.delete_body";
        public const string HotkeySelect = "hotkey.select";
        public const string HotkeyNavigate = "hotkey.navigate";

        public const string MenuNewGame = "menu.new_game";
        public const string MenuContinue = "menu.continue";
        public const string MenuContinueCaption = "menu.continue_caption";
        public const string MenuFeedback = "menu.feedback";
        public const string MenuWishlist = "menu.wishlist";
        public const string MenuWishlistCaption = "menu.wishlist_caption";
        public const string MenuSocial = "menu.social";
        public const string HubStart = "hub.start";
        public const string HubUpgrades = "hub.upgrades";
        public const string HubUpgradesCaption = "hub.upgrades_caption";
        public const string HubMenu = "hub.menu";
        public const string HubLevel = "hub.level";
        public const string TreeBack = "tree.back";
        public const string TreeReadOnly = "tree.read_only";
        public const string TreeAffordable = "tree.affordable";
        public const string TreeTooltipLevel = "tree.tooltip_level";
        public const string TreeTooltipCost = "tree.tooltip_cost";
        public const string TreeTooltipMax = "tree.tooltip_max";
        public const string TreeLocked = "tree.locked";
        public const string TreeMove = "tree.move";
        public const string TreeForget = "tree.forget";
        public const string DialogForgetTitle = "dialog.forget_title";
        public const string DialogForgetBody = "dialog.forget_body";
        public const string SettingsTabControls = "settings.tab_controls";
        public const string SettingsSectionSkills = "settings.section_skills";
        public const string SettingsCastMode = "settings.cast_mode";
        public const string SettingsCastModeDescription = "settings.cast_mode_desc";
        public const string SettingsSectionEffects = "settings.section_effects";
        public const string SettingsShake = "settings.shake";
        public const string SettingsShakeDescription = "settings.shake_desc";
        public const string SettingsHitStop = "settings.hit_stop";
        public const string SettingsHitStopDescription = "settings.hit_stop_desc";
        public const string SettingsFlashes = "settings.flashes";
        public const string SettingsFlashesDescription = "settings.flashes_desc";
        public const string SettingsCastOnRelease = "settings.cast_on_release";
        public const string SettingsCastOnPress = "settings.cast_on_press";
        public const string SettingsCastKeyThenClick = "settings.cast_key_then_click";
        public const string PauseResume = "pause.resume";
        public const string PauseSurrender = "pause.surrender";
        public const string PauseTree = "pause.tree";
        public const string HotkeyOk = "hotkey.ok";
        public const string HotkeyMenu = "hotkey.menu";
        public const string ResultAgain = "results.again";
        public const string ResultNext = "results.next";
        public const string ResultRetry = "results.retry";
        public const string DialogSurrenderTitle = "dialog.surrender_title";
        public const string DialogSurrenderBody = "dialog.surrender_body";
        public const string DialogLeaveTitle = "dialog.leave_title";
        public const string DialogLeaveBody = "dialog.leave_body";
        public const string DialogQuitBattleBody = "dialog.quit_battle_body";
        public const string News1Title = "news.1.title";
        public const string News1Body = "news.1.body";
        public const string News2Title = "news.2.title";
        public const string News2Body = "news.2.body";
        public const string News3Title = "news.3.title";
        public const string News3Body = "news.3.body";
        public const string MenuTagline = "menu.tagline";
        public const string ResultVictory = "results.victory";
        public const string ResultDefeat = "results.defeat";
        public const string ResultRetreat = "results.retreat";
        public const string ResultKills = "results.kills";
        public const string ResultAttempt = "results.attempt";
        public const string ResultFirstClear = "results.first_clear";
        public const string ResultTotal = "results.total";

        /// <summary>Все ключи экранов меты: по этому списку тест сверяет таблицу.</summary>
        public static readonly string[] AllKeys =
        {
            News1Title, News1Body, News2Title, News2Body, News3Title, News3Body,
            MenuTagline, MenuTitle, MenuLevels, MenuSettings, MenuQuit, SaveRestored, SaveCorrupted, SaveTooNew, SettingsTitle,
            SettingsLanguage, SettingsWindow, SettingsFullscreen, SettingsResolution, SettingsMaster, SettingsMusic,
            SettingsEffects, SettingsTheme, SettingsThemeDark, SettingsThemeLight, SettingsAccent,
            SettingsAccentDescription, SettingsAccentAzure, SettingsAccentAmber, SettingsAccentJade,
            SettingsAccentAmethyst, SettingsTabGeneral, SettingsTabScreen, SettingsTabAudio, SettingsSectionInterface,
            SettingsSectionVolume, SettingsDescription, SettingsLanguageDescription, SettingsThemeDescription,
            SettingsFullscreenDescription, SettingsResolutionDescription, SettingsMasterDescription,
            SettingsMusicDescription, SettingsEffectsDescription, Back, Off, On, HotkeyTabs, HotkeyLevel, TreeTitle,
            DialogQuitTitle, DialogQuitBody, DialogCancel, DialogConfirm, Gold, TreeMaxed, TreeComingSoon,
            TreeNeedsParent, TreeNeedsParentMax, TreeTooltipMax, TreeLocked, TreeMove, TreeForget, DialogForgetTitle, DialogForgetBody, SlotsTitle, SlotsSlot, SlotsEmptyHint,
            SlotsLevel, SlotsTree, SlotsPlayed, SlotsLastPlayed, SlotsDelete, DurationFormat, DialogDeleteTitle,
            DialogDeleteBody, HotkeySelect, HotkeyNavigate, MenuNewGame, MenuContinue, MenuContinueCaption,
            MenuFeedback, MenuWishlist, MenuWishlistCaption,
            MenuSocial, HubStart, HubUpgrades, HubUpgradesCaption, HubMenu, HubLevel, TreeBack,
            TreeReadOnly, TreeAffordable, TreeTooltipLevel, TreeTooltipCost, SettingsTabControls,
            SettingsSectionSkills, SettingsCastMode, SettingsCastModeDescription, SettingsSectionEffects, SettingsShake,
            SettingsShakeDescription, SettingsHitStop, SettingsHitStopDescription, SettingsFlashes, SettingsFlashesDescription, SettingsCastOnRelease,
            SettingsCastOnPress, SettingsCastKeyThenClick, PauseResume, PauseSurrender,
            PauseTree, HotkeyOk, HotkeyMenu, ResultAgain, DialogSurrenderTitle, DialogSurrenderBody, DialogLeaveTitle,
            DialogLeaveBody, DialogQuitBattleBody, ResultVictory, ResultDefeat, ResultRetreat, ResultKills,
            ResultAttempt, ResultFirstClear, ResultTotal, ResultNext, ResultRetry,
        };

        /// <summary>Префикс ключа описания уровня: <c>level.desc.{N}</c>, строка на каждый игровой уровень.</summary>
        public const string LevelDescriptionPrefix = "level.desc.";

        /// <summary>Ключ описания уровня (ГД-решение 2026-11-23/33: пока строки-заглушки).</summary>
        public static string LevelDescription(int levelNumber) => LevelDescriptionPrefix + levelNumber;

        /// <summary>Время в игре строкой «3 ч 12 мин».</summary>
        public string Duration(double seconds)
        {
            int minutes = (int)Math.Floor(Math.Max(0d, seconds) / 60d);
            return Format(DurationFormat, minutes / 60, minutes % 60);
        }

        /// <summary>Строка экрана по ключу на текущем языке.</summary>
        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Localization key is empty.", nameof(key));
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);
        }

        /// <summary>Строка экрана с подставленными аргументами.</summary>
        public string Format(string key, params object[] arguments)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Localization key is empty.", nameof(key));
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key, arguments);
        }

        /// <summary>Имя узла дерева.</summary>
        public string NodeName(UpgradeNode node) => LocalizationSettings.StringDatabase.GetLocalizedString(UpgradesTable, node.NameKey);

        /// <summary>Описание узла с вкладом уровня <paramref name="levelIndex"/>, подставленным в <c>{0}</c>.</summary>
        public string NodeDescription(UpgradeNode node, int levelIndex)
        {
            string value = node.MaxLevel == 0 ? string.Empty : UpgradeFormat.Value(node.Stat, node.Levels[levelIndex].Value);
            return LocalizationSettings.StringDatabase.GetLocalizedString(UpgradesTable, node.DescriptionKey, new object[] { value });
        }

        /// <summary>Строка бонуса за максимальный уровень с его вкладом в <c>{0}</c>.</summary>
        public string NodeBonus(UpgradeNode node)
        {
            string value = UpgradeFormat.Value(node.BonusStat, node.BonusValue);
            return LocalizationSettings.StringDatabase.GetLocalizedString(UpgradesTable, node.BonusKey, new object[] { value });
        }

        /// <summary>Описание узла с суммарным вкладом <paramref name="value"/>, подставленным в <c>{0}</c>.</summary>
        public string NodeDescriptionFor(UpgradeNode node, float value)
        {
            string formatted = node.MaxLevel == 0 ? string.Empty : UpgradeFormat.Value(node.Stat, value);
            return LocalizationSettings.StringDatabase.GetLocalizedString(UpgradesTable, node.DescriptionKey, new object[] { formatted });
        }

        /// <summary>Золото для экрана: целое, с разрядами.</summary>
        public static string GoldAmount(double gold) => Math.Floor(gold).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');
    }

    /// <summary>Как вклад уровня узла читается игроком: прибавка, доля или срез кулдауна.</summary>
    public static class UpgradeFormat
    {
        /// <summary>Вклад уровня строкой со знаком; у переключателей — пусто.</summary>
        public static string Value(UpgradeStat stat, float value)
        {
            switch (stat)
            {
                case UpgradeStat.None:
                case UpgradeStat.CounterShot:
                case UpgradeStat.ConeUnlock:
                case UpgradeStat.HailUnlock:
                case UpgradeStat.RailgunUnlock:
                case UpgradeStat.HasteUnlock:
                case UpgradeStat.VortexUnlock:
                case UpgradeStat.DestructionUnlock:
                case UpgradeStat.NegationUnlock:
                case UpgradeStat.Planned:
                case UpgradeStat.OrderUnlock:
                case UpgradeStat.DashUnlock:
                case UpgradeStat.ImpaleUnlock:
                case UpgradeStat.CollapseUnlock:
                case UpgradeStat.ShiftUnlock:
                case UpgradeStat.SlashUnlock:
                case UpgradeStat.BulletUnlock:
                case UpgradeStat.StasisUnlock:
                    return string.Empty;

                case UpgradeStat.OrderCooldown:
                    return "−" + value.ToString("0.##", CultureInfo.InvariantCulture);

                case UpgradeStat.FireballCooldown:
                case UpgradeStat.ConeCooldown:
                case UpgradeStat.HailCooldown:
                case UpgradeStat.RailgunCooldown:
                case UpgradeStat.HasteCooldown:
                case UpgradeStat.PunchTempo:
                case UpgradeStat.FistCooldown:
                case UpgradeStat.VortexCooldown:
                case UpgradeStat.DestructionCooldown:
                case UpgradeStat.NegationCooldown:
                    return "−" + Percent(value);

                case UpgradeStat.DodgeChance:
                case UpgradeStat.KillGold:
                case UpgradeStat.HasteStrength:
                    return "+" + Percent(value);

                case UpgradeStat.FireballDamage:
                case UpgradeStat.MaxHp:
                case UpgradeStat.DashDistance:
                case UpgradeStat.AttemptGold:
                case UpgradeStat.FireballPierce:
                case UpgradeStat.FireballExplosion:
                case UpgradeStat.FireballCount:
                case UpgradeStat.HpRegen:
                case UpgradeStat.ConeDamage:
                case UpgradeStat.ConeAngle:
                case UpgradeStat.ConeRange:
                case UpgradeStat.HailArrows:
                case UpgradeStat.HailDamage:
                case UpgradeStat.RailgunLength:
                case UpgradeStat.RailgunWidth:
                case UpgradeStat.RailgunDamage:
                case UpgradeStat.HasteDuration:
                case UpgradeStat.PunchDamage:
                case UpgradeStat.PunchImpulse:
                case UpgradeStat.MaxShield:
                case UpgradeStat.ShieldRegen:
                case UpgradeStat.MaxMana:
                case UpgradeStat.ManaRegen:
                case UpgradeStat.FistDamage:
                case UpgradeStat.FistWidth:
                case UpgradeStat.VortexDuration:
                case UpgradeStat.VortexRadius:
                case UpgradeStat.DestructionDuration:
                case UpgradeStat.DestructionRadius:
                case UpgradeStat.NegationRadius:
                case UpgradeStat.ReturnDamage:
                    return "+" + value.ToString("0.##", CultureInfo.InvariantCulture);

                default:
                    throw new ArgumentOutOfRangeException(nameof(stat), stat, "No display rule for this stat.");
            }
        }

        /// <summary>Римская цифра уровня узла: I, II, III…</summary>
        public static string Roman(int number)
        {
            if (number <= 0) return string.Empty;

            string[] tens = { "", "X", "XX", "XXX" };
            string[] ones = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
            return tens[Math.Min(number / 10, 3)] + ones[number % 10];
        }

        private static string Percent(float share) => (share * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }
}
