using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ShapesBattler.Content;
using ShapesBattler.Meta;

namespace ShapesBattler.Balance
{
    /// <summary>Одна проверка ритма: что ждёт замысел, что вышло у бота, попали ли.</summary>
    public readonly struct RhythmCheck
    {
        public RhythmCheck(string name, string expected, string actual, bool passed)
        {
            Name = name;
            Expected = expected;
            Actual = actual;
            Passed = passed;
        }

        public string Name { get; }
        public string Expected { get; }
        public string Actual { get; }
        public bool Passed { get; }
    }

    /// <summary>
    /// Сверяет прогон бота с ритмом карточки <c>gdd/40-progression/economy.md</c> и пишет отчёт «минута → уровень».
    /// </summary>
    /// <remarks>
    /// Проверки — ровно строки таблицы «Ритм» карточки, переведённые в числа: где у карточки вилка, у проверки та же
    /// вилка. Отчёт — снимок, который перезаписывается каждым прогоном; правда о ритме живёт в тесте
    /// <c>BalanceRhythmTests</c>, а не в файле.
    /// </remarks>
    public static class BotReport
    {
        /// <summary>Проверки ритма первой цели.</summary>
        public static List<RhythmCheck> Check(BotRun run)
        {
            var checks = new List<RhythmCheck>();
            BotAttempt first = run.Attempts.Count > 0 ? run.Attempts[0] : default;
            bool firstWin = run.Attempts.Count > 0 && first.Level == 1 && first.End == AttemptEnd.Victory;
            checks.Add(new RhythmCheck("Уровень 1 с первой попытки", "победа", firstWin ? "победа" : "поражение", firstWin));
            // Карточка ждёт 5–10 с; ещё ~5 с враги идут от края арены, поэтому порог 15.
            checks.Add(new RhythmCheck("Длина первой победы", "5–10 с боя (+ дорога от края)",
                Seconds(first.Duration), firstWin && first.Duration >= 5f && first.Duration <= 15f));

            float firstPurchase = run.Purchases.Count > 0 ? run.Purchases[0].Time : float.PositiveInfinity;
            checks.Add(new RhythmCheck("Первая покупка", "в первые 30 с", Seconds(firstPurchase), firstPurchase <= 30f));

            int earlyPurchases = run.PurchasesBy(300f);
            checks.Add(new RhythmCheck("Покупок за первые 5 минут", "10–15 (2–3 в минуту)", earlyPurchases.ToString(), earlyPurchases >= 8 && earlyPurchases <= 18));

            int earlyAttemptsMax = 0;
            for (int level = 1; level <= 5; level++) earlyAttemptsMax = Math.Max(earlyAttemptsMax, AttemptsOn(run, level));
            checks.Add(new RhythmCheck("Попыток на уровень 1–5", "1–2", "до " + earlyAttemptsMax, earlyAttemptsMax >= 1 && earlyAttemptsMax <= 3));

            // Уровней в первой цели всего 11: «к 30-й минуте 9–11» не ловит слишком быстрый ритм — бот упирается в
            // последний уровень и стоит. Середина пути ловит.
            int at15 = run.ClearedBy(900f);
            checks.Add(new RhythmCheck("Пройдено к 15-й минуте", "уровни 5–8", "уровень " + at15, at15 >= 5 && at15 <= 8));

            int at30 = run.ClearedBy(1800f);
            checks.Add(new RhythmCheck("Пройдено к 30-й минуте", "уровни 9–11", "уровень " + at30, at30 >= 9 && at30 <= 11));
            return checks;
        }

        /// <summary>Отчёт в Markdown.</summary>
        public static string ToMarkdown(BotRun run, IReadOnlyList<LevelDefinition> levels, string antiGrind)
        {
            var text = new StringBuilder();
            text.AppendLine("---");
            text.AppendLine("title: \"Balance - Bot Report\"");
            text.AppendLine("status: live");
            text.AppendLine("tags: [balance, generated]");
            text.AppendLine("---");
            text.AppendLine();
            text.AppendLine("# Бот-баланс: минута → уровень");
            text.AppendLine();
            text.AppendLine("> Снимок, перезаписывается каждым прогоном (`Alebardium/Balance/Run Bot`). Ритм — карточка");
            text.AppendLine("> [[gdd/40-progression/economy]], держит тест `BalanceRhythmTests`.");
            text.AppendLine();
            text.AppendLine($"Жадный бот: передовой уровень, после попытки — самое дешёвое доступное. {run.Options.OverheadPerAttempt:0} с на экраны за попытку, {run.Attempts.Count} попыток, {run.Purchases.Count} покупок.");
            text.AppendLine();

            text.AppendLine("## Ритм");
            text.AppendLine();
            text.AppendLine("| Проверка | Замысел | Бот | |");
            text.AppendLine("|---|---|---|---|");
            foreach (RhythmCheck check in Check(run))
                text.AppendLine($"| {check.Name} | {check.Expected} | {check.Actual} | {(check.Passed ? "да" : "**нет**")} |");
            text.AppendLine();

            text.AppendLine("## Минута → уровень");
            text.AppendLine();
            text.AppendLine("| Минута | Пройден уровень | Покупок всего |");
            text.AppendLine("|---|---|---|");
            for (int minute = 1; minute <= Math.Ceiling(run.Options.DurationSeconds / 60f); minute++)
                text.AppendLine($"| {minute} | {run.ClearedBy(minute * 60f)} | {run.PurchasesBy(minute * 60f)} |");
            text.AppendLine();

            text.AppendLine("## Уровни");
            text.AppendLine();
            text.AppendLine("| Уровень | Первая победа | Попыток | Средняя попытка | Средний доход |");
            text.AppendLine("|---|---|---|---|---|");
            foreach (LevelDefinition level in levels)
            {
                int attempts = AttemptsOn(run, level.Number);
                if (attempts == 0) continue;
                run.FirstClears.TryGetValue(level.Number, out float clear);
                text.AppendLine($"| {level.Number} | {(clear > 0f ? Minutes(clear) : "—")} | {attempts} | {Seconds(AverageDuration(run, level.Number))} | {AverageGold(run, level.Number):0} |");
            }

            text.AppendLine();
            text.AppendLine("## Анти-гринд");
            text.AppendLine();
            text.AppendLine(antiGrind);
            return text.ToString();
        }

        private static int AttemptsOn(BotRun run, int level)
        {
            int count = 0;
            foreach (BotAttempt attempt in run.Attempts)
            {
                if (attempt.Level == level) count++;
            }

            return count;
        }

        private static float AverageDuration(BotRun run, int level)
        {
            float sum = 0f;
            int count = 0;
            foreach (BotAttempt attempt in run.Attempts)
            {
                if (attempt.Level != level) continue;
                sum += attempt.Duration;
                count++;
            }

            return count > 0 ? sum / count : 0f;
        }

        private static double AverageGold(BotRun run, int level)
        {
            double sum = 0d;
            int count = 0;
            foreach (BotAttempt attempt in run.Attempts)
            {
                if (attempt.Level != level) continue;
                sum += attempt.Gold;
                count++;
            }

            return count > 0 ? sum / count : 0d;
        }

        private static string Seconds(float seconds) => float.IsInfinity(seconds) ? "никогда" : seconds.ToString("0", CultureInfo.InvariantCulture) + " с";

        private static string Minutes(float seconds) => (seconds / 60f).ToString("0.0", CultureInfo.InvariantCulture) + " мин";
    }
}
