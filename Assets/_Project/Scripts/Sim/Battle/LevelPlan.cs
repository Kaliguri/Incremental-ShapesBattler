using System;

namespace ShapesBattler.Sim.Battle
{
    /// <summary>Одна волна уровня: сколько врагов каждого типа и когда она выходит.</summary>
    public sealed class WavePlan
    {
        /// <param name="counts">Число врагов по типам; индекс — тип толпы.</param>
        /// <param name="maxDelay">
        /// Через сколько секунд после прошлой волны эта выходит, даже если арена ещё не зачищена. Зачистка выпускает
        /// волну сразу.
        /// </param>
        public WavePlan(int[] counts, float maxDelay)
        {
            if (counts == null || counts.Length == 0) throw new ArgumentException("A wave needs per-kind counts.", nameof(counts));
            if (!(maxDelay >= 0f)) throw new ArgumentOutOfRangeException(nameof(maxDelay), maxDelay, "Delay must be non-negative.");

            int total = 0;
            foreach (int count in counts)
            {
                if (count < 0) throw new ArgumentException($"Negative enemy count {count} in a wave.", nameof(counts));
                total += count;
            }

            if (total == 0) throw new ArgumentException("A wave must carry at least one enemy.", nameof(counts));

            Counts = (int[])counts.Clone();
            MaxDelay = maxDelay;
            Total = total;
        }

        /// <summary>Число врагов по типам.</summary>
        public int[] Counts { get; }

        /// <summary>Наибольшая пауза после прошлой волны, в секундах.</summary>
        public float MaxDelay { get; }

        /// <summary>Сколько врагов в волне всего.</summary>
        public int Total { get; }
    }

    /// <summary>
    /// Уровень так, как его видит бой: волны и множители силы и награды.
    /// </summary>
    /// <remarks>Замысел уровней — карточка <c>gdd/50-levels/levels.md</c>.</remarks>
    public sealed class LevelPlan
    {
        public LevelPlan(int number, float hpMultiplier, float goldMultiplier, WavePlan[] waves)
        {
            if (number <= 0) throw new ArgumentOutOfRangeException(nameof(number), number, "Level numbers start at 1.");
            if (!(hpMultiplier > 0f)) throw new ArgumentOutOfRangeException(nameof(hpMultiplier), hpMultiplier, null);
            if (!(goldMultiplier >= 0f)) throw new ArgumentOutOfRangeException(nameof(goldMultiplier), goldMultiplier, null);
            if (waves == null || waves.Length == 0) throw new ArgumentException("A level needs at least one wave.", nameof(waves));

            Number = number;
            HpMultiplier = hpMultiplier;
            GoldMultiplier = goldMultiplier;
            Waves = (WavePlan[])waves.Clone();
        }

        /// <summary>Номер уровня, с единицы.</summary>
        public int Number { get; }

        /// <summary>Во сколько раз HP врагов выше базового.</summary>
        public float HpMultiplier { get; }

        /// <summary>Во сколько раз золото за убийство выше базового.</summary>
        public float GoldMultiplier { get; }

        /// <summary>Волны по порядку выхода.</summary>
        public WavePlan[] Waves { get; }

        /// <summary>Сколько врагов на уровне всего.</summary>
        public int TotalEnemies
        {
            get
            {
                int total = 0;
                foreach (WavePlan wave in Waves) total += wave.Total;
                return total;
            }
        }
    }
}
