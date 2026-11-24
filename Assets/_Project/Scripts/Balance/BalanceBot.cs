using System;
using System.Collections.Generic;
using System.IO;
using ShapesBattler.Content;
using ShapesBattler.Core.Timing;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Kinetic;

namespace ShapesBattler.Balance
{
    /// <summary>Как играет бот и сколько.</summary>
    public struct BotOptions
    {
        /// <summary>Сколько секунд игры прогнать.</summary>
        public float DurationSeconds;

        /// <summary>Сколько секунд на попытку уходит мимо боя: итоги, дерево, кнопка «в бой».</summary>
        public float OverheadPerAttempt;

        /// <summary>Потолок одной попытки в секундах боя: дольше — бой завис, это дефект контента.</summary>
        public float AttemptCapSeconds;

        /// <summary>Сид первой попытки; каждая следующая берёт следующий.</summary>
        public uint Seed;

        /// <summary>
        /// Тридцать минут, двенадцать секунд на экраны за попытку, пять минут потолок попытки. Двенадцать — живой игрок:
        /// прочитать итоги, выбрать покупку в дереве, нажать «в бой»; пять секунд давали ритм быстрее человеческого.
        /// </summary>
        public static BotOptions FirstGoal => new BotOptions { DurationSeconds = 1800f, OverheadPerAttempt = 12f, AttemptCapSeconds = 300f, Seed = 1u };
    }

    /// <summary>Одна попытка бота.</summary>
    public struct BotAttempt
    {
        public float StartTime;
        public int Level;
        public AttemptEnd End;
        public float Duration;
        public double Gold;
        public int PurchasesAfter;
    }

    /// <summary>Одна покупка бота.</summary>
    public struct BotPurchase
    {
        public float Time;
        public string NodeId;
        public int Level;
        public double Cost;
    }

    /// <summary>Что бот сделал за прогон.</summary>
    public sealed class BotRun
    {
        public readonly List<BotAttempt> Attempts = new List<BotAttempt>();
        public readonly List<BotPurchase> Purchases = new List<BotPurchase>();

        /// <summary>Номер уровня → секунда первой победы на нём.</summary>
        public readonly SortedDictionary<int, float> FirstClears = new SortedDictionary<int, float>();

        public BotOptions Options;

        /// <summary>Наибольший уровень с победой к секунде <paramref name="time"/>; 0 — ни одной.</summary>
        public int ClearedBy(float time)
        {
            int best = 0;
            foreach (KeyValuePair<int, float> clear in FirstClears)
            {
                if (clear.Value <= time) best = Math.Max(best, clear.Key);
            }

            return best;
        }

        /// <summary>Сколько покупок сделано к секунде <paramref name="time"/>.</summary>
        public int PurchasesBy(float time)
        {
            int count = 0;
            foreach (BotPurchase purchase in Purchases)
            {
                if (purchase.Time <= time) count++;
            }

            return count;
        }
    }

    /// <summary>
    /// Headless-игрок: играет передовой уровень, после каждой попытки скупает самое дешёвое доступное, и так до
    /// конца отпущенного времени. Отвечает на вопрос «минута → уровень».
    /// </summary>
    /// <remarks>
    /// Роадмап фаз 6 и 8, ритм — карточка <c>gdd/40-progression/economy.md</c>. Бот гоняет те же <see cref="KineticSim"/>
    /// и <see cref="Progression"/>, что игра: другого пути от покупки к силе нет, и расхождение «бот видит одно,
    /// игрок другое» невозможно. Сейв пишется во временную папку, сейв игрока не трогается. Политика жадная и
    /// глупая нарочно: если ритм держится у неё, игрок с головой его не сломает, а кривую, где бот застревает,
    /// игрок пройдёт фармом — это и ловит отчёт.
    /// </remarks>
    public static class BalanceBot
    {
        /// <summary>Прогоняет бота и возвращает, что он сделал.</summary>
        public static BotRun Run(BattleConfig battle, ProgressionConfig tree, BotOptions options)
        {
            if (battle == null) throw new ArgumentNullException(nameof(battle));
            if (tree == null) throw new ArgumentNullException(nameof(tree));

            string directory = Path.Combine(Path.GetTempPath(), "ShapesBattlerBot", Guid.NewGuid().ToString("N"));
            var run = new BotRun { Options = options };
            var profile = new ProfileState();
            var progression = new Progression(battle, tree, profile, new ProfileStore(directory, "bot"));
            progression.Load();

            using KineticSim sim = MakeSim(battle);
            try
            {
                float time = 0f;
                uint seed = options.Seed;
                int capTicks = (int)(options.AttemptCapSeconds * SimTime.TickRate);
                while (time < options.DurationSeconds)
                {
                    LevelDefinition level = Frontier(progression);
                    progression.SelectLevel(level.Number);
                    Fight(sim, battle, level, progression.Snapshot().Loadout, seed++, capTicks);

                    AttemptEnd end = sim.Outcome == BattleOutcome.Victory ? AttemptEnd.Victory : AttemptEnd.Defeat;
                    AttemptResult result = progression.Settle(level, end, sim.Gold);
                    float start = time;
                    time += sim.Elapsed + options.OverheadPerAttempt;
                    if (end == AttemptEnd.Victory && !run.FirstClears.ContainsKey(level.Number)) run.FirstClears[level.Number] = time;

                    int bought = BuyGreedy(progression, run, time);
                    run.Attempts.Add(new BotAttempt
                    {
                        StartTime = start,
                        Level = level.Number,
                        End = end,
                        Duration = sim.Elapsed,
                        Gold = result.Total,
                        PurchasesAfter = bought,
                    });

                    // Последний уровень пройден — дальше игры нет, бот бы только фармил.
                    if (end == AttemptEnd.Victory && level == progression.Levels[progression.Levels.Count - 1]) break;
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }

            return run;
        }

        /// <summary>Доход в минуту на уровне со снимком: для проверки анти-гринда (передовой должен платить больше).</summary>
        public static double GoldPerMinute(BattleConfig battle, LevelDefinition level, KineticLoadout loadout, double attemptGold, float overhead, uint seed)
        {
            using KineticSim sim = MakeSim(battle);
            Fight(sim, battle, level, loadout, seed, SimTime.TickRate * 300);
            return (sim.Gold + attemptGold) / ((sim.Elapsed + overhead) / 60.0);
        }

        /// <summary>Сим боя игры: тот же конфиг и та же арена, что у <c>Presentation/Battle/BattleLoop</c>.</summary>
        public static KineticSim MakeSim(BattleConfig battle) =>
            new KineticSim(battle.Capacity, battle.ToCrowdParams(SimTime.TickDuration), battle.ToKinds(), battle.ToStats(), battle.ToPhysics(), battle.ToRules());

        /// <summary>Одна попытка: армия уровня в строю, бот жмёт навыки, пока не будет исхода или потолка тиков.</summary>
        public static void Fight(KineticSim sim, BattleConfig battle, LevelDefinition level, KineticLoadout loadout, uint seed, int capTicks)
        {
            sim.Deploy(battle.DeployArmy(level), Unity.Mathematics.float2.zero, BattleConfig.HeroFacing, loadout, level.Scale, seed);
            for (int tick = 0; tick < capTicks && sim.Outcome == BattleOutcome.None; tick += BotPilot.TicksPerDecision)
            {
                BotPilot.Cast(sim);
                sim.Step(BotPilot.TicksPerDecision);
            }
        }

        /// <summary>Наибольший открытый уровень.</summary>
        private static LevelDefinition Frontier(Progression progression)
        {
            LevelDefinition frontier = progression.Levels[0];
            foreach (LevelDefinition level in progression.Levels)
            {
                if (progression.IsUnlocked(level.Number)) frontier = level;
            }

            return frontier;
        }

        /// <summary>Покупает самое дешёвое доступное, пока хватает золота. Возвращает, сколько куплено.</summary>
        private static int BuyGreedy(Progression progression, BotRun run, float time)
        {
            int bought = 0;
            while (true)
            {
                UpgradeNode cheapest = null;
                double cheapestCost = double.MaxValue;
                foreach (UpgradeNode node in progression.Tree.Nodes)
                {
                    NodeInfo info = progression.Inspect(node);
                    if (info.Status != NodeStatus.Affordable || info.NextCost >= cheapestCost) continue;

                    cheapest = node;
                    cheapestCost = info.NextCost;
                }

                if (cheapest == null) return bought;

                if (!progression.TryBuy(cheapest.Id)) throw new InvalidOperationException($"An affordable node '{cheapest.Id}' refused the purchase.");
                run.Purchases.Add(new BotPurchase { Time = time, NodeId = cheapest.Id, Level = progression.Profile.LevelOf(cheapest.Id), Cost = cheapestCost });
                bought++;
            }
        }
    }
}
