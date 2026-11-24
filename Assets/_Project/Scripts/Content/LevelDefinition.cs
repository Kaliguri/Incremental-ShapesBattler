using System;
using ShapesBattler.Sim.Kinetic;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Один уровень: армия, которая стоит строем против героя, и множители силы и награды.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/50-levels/levels.md</c>: число врагов растёт ≈ ×1.25 за уровень, HP мягко, сложность
    /// держит доля старших ступеней цвета (ГД-решение 2026-11-22/19). Вся армия уровня стоит строем с первого кадра,
    /// волн нет (ГД-решение 2026-11-24/1).
    ///
    /// Армия задана числом и долями, а не списком полков: бот подбирает ритм, сдвигая три числа уровня, а не
    /// переписывая состав по фигуре. Раскладка долей детерминирована (наибольший остаток), поэтому один уровень —
    /// одна и та же армия.
    /// </remarks>
    [CreateAssetMenu(fileName = "Level", menuName = "ShapesBattler/Level")]
    public sealed class LevelDefinition : ScriptableObject
    {
        [Tooltip("Номер уровня, с единицы. Полигон носит номер уровня, с которым сравнивается его сила.")]
        [SerializeField] private int _number = 1;

        [Tooltip("Dev-уровень для ручной проверки механик: в игровой список уровней не входит.")]
        [SerializeField] private bool _devOnly;

        [Tooltip("Во сколько раз HP врагов выше базового.")]
        [SerializeField] private float _hpMultiplier = 1f;

        [Tooltip("Во сколько раз золото за убийство выше базового.")]
        [SerializeField] private float _goldMultiplier = 1f;

        [Tooltip("Разовый бонус золотом за первую победу на уровне; у dev-полигона ноль.")]
        [SerializeField] private double _firstClearGold;

        [Tooltip("Сколько врагов в армии.")]
        [SerializeField] private int _armySize = 6;

        [Tooltip("Веса типов врагов по порядку типов конфига боя: ближники, лучники. Нормируются.")]
        [SerializeField] private float[] _typeWeights = { 0.8f, 0.2f };

        [Tooltip("Веса ступеней HP по порядку: красная, оранжевая, жёлтая, фиолетовая. Нормируются.")]
        [SerializeField] private float[] _tierWeights = { 1f };

        /// <summary>Номер уровня.</summary>
        public int Number => _number;

        /// <summary>Dev-уровень, не входит в игру.</summary>
        public bool DevOnly => _devOnly;

        /// <summary>Разовый бонус золотом за первую победу (карточка <c>gdd/40-progression/economy.md</c>).</summary>
        public double FirstClearGold => _firstClearGold;

        /// <summary>Сколько врагов в армии.</summary>
        public int ArmySize => _armySize;

        /// <summary>Множители уровня поверх видов толпы.</summary>
        public KineticLevelScale Scale => new KineticLevelScale { Hp = _hpMultiplier, Gold = _goldMultiplier };

        /// <summary>
        /// Число врагов каждого вида толпы (тип × <paramref name="tierCount"/> + ступень). Доли — произведение весов типа
        /// и ступени, целые — наибольшим остатком, сумма ровно <see cref="ArmySize"/>.
        /// </summary>
        public int[] KindCounts(int typeCount, int tierCount)
        {
            Validate(typeCount, tierCount);

            int kinds = typeCount * tierCount;
            var shares = new double[kinds];
            double total = 0d;
            for (int kind = 0; kind < kinds; kind++)
            {
                shares[kind] = Weight(_typeWeights, kind / tierCount) * Weight(_tierWeights, kind % tierCount);
                total += shares[kind];
            }

            var counts = new int[kinds];
            var remainders = new double[kinds];
            int placed = 0;
            for (int kind = 0; kind < kinds; kind++)
            {
                double exact = _armySize * shares[kind] / total;
                counts[kind] = (int)Math.Floor(exact);
                remainders[kind] = exact - counts[kind];
                placed += counts[kind];
            }

            // Остаток по одному — видам с наибольшей дробью; при равенстве меньший индекс, раскладка детерминирована.
            for (; placed < _armySize; placed++)
            {
                int best = 0;
                for (int kind = 1; kind < kinds; kind++)
                {
                    if (remainders[kind] > remainders[best]) best = kind;
                }

                counts[best]++;
                remainders[best] = -1d;
            }

            return counts;
        }

        /// <summary>Бросает, если уровень собран неверно под конфиг с этим числом типов и ступеней.</summary>
        public void Validate(int typeCount, int tierCount)
        {
            if (_number <= 0) throw new InvalidOperationException($"{name}: level numbers start at 1, got {_number}.");
            if (_armySize <= 0) throw new InvalidOperationException($"{name}: the army must have soldiers, got {_armySize}.");
            if (!(_hpMultiplier > 0f)) throw new InvalidOperationException($"{name}: HP multiplier must be positive.");
            if (!(_goldMultiplier >= 0f)) throw new InvalidOperationException($"{name}: gold multiplier must be non-negative.");
            if (!(_firstClearGold >= 0d)) throw new InvalidOperationException($"{name}: first clear gold must be non-negative.");
            CheckWeights(_typeWeights, typeCount, "type");
            CheckWeights(_tierWeights, tierCount, "tier");
        }

        private void CheckWeights(float[] weights, int limit, string what)
        {
            if (weights == null || weights.Length == 0) throw new InvalidOperationException($"{name}: no {what} weights.");
            if (weights.Length > limit) throw new InvalidOperationException($"{name}: {weights.Length} {what} weights, the battle has {limit}.");
            float sum = 0f;
            foreach (float weight in weights)
            {
                if (!(weight >= 0f)) throw new InvalidOperationException($"{name}: a {what} weight is negative or broken.");
                sum += weight;
            }

            if (!(sum > 0f)) throw new InvalidOperationException($"{name}: {what} weights sum to zero.");
        }

        /// <summary>Вес по индексу; за концом списка — ноль: короткий список весов значит «старших нет».</summary>
        private static double Weight(float[] weights, int index) => index < weights.Length ? weights[index] : 0d;
    }
}
