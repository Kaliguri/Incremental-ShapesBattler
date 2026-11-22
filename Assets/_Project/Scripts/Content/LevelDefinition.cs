using System;
using System.Collections.Generic;
using ShapesBattler.Sim.Battle;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Один уровень: волны врагов и множители силы и награды.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/50-levels/levels.md</c>: HP растёт ≈ ×1.075 за уровень, золото за убийство —
    /// ×1.05 (<c>gdd/40-progression/economy.md</c>). Уровни 1–3 со всеми тремя типами врагов — ГД-решение
    /// 2026-11-22/12.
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

        [Tooltip("Волны по порядку выхода.")]
        [SerializeField] private Wave[] _waves = Array.Empty<Wave>();

        /// <summary>Номер уровня.</summary>
        public int Number => _number;

        /// <summary>Dev-уровень, не входит в игру.</summary>
        public bool DevOnly => _devOnly;

        /// <summary>Разовый бонус золотом за первую победу (карточка <c>gdd/40-progression/economy.md</c>).</summary>
        public double FirstClearGold => _firstClearGold;

        /// <summary>
        /// Собирает уровень для боя. <paramref name="enemyOrder"/> — враги в порядке типов; враг волны, которого нет в
        /// этом списке, или ступень за пределами <paramref name="tierCount"/> — ошибка авторинга. Вид толпы —
        /// тип × <paramref name="tierCount"/> + ступень.
        /// </summary>
        public LevelPlan ToPlan(IReadOnlyList<EnemyDefinition> enemyOrder, int tierCount)
        {
            if (tierCount < 1) throw new ArgumentOutOfRangeException(nameof(tierCount), tierCount, null);
            if (enemyOrder == null) throw new ArgumentNullException(nameof(enemyOrder));
            if (_waves == null || _waves.Length == 0) throw new InvalidOperationException($"{name}: level has no waves.");
            if (!(_firstClearGold >= 0d)) throw new InvalidOperationException($"{name}: first clear gold must be non-negative, got {_firstClearGold}.");

            var waves = new WavePlan[_waves.Length];
            for (int w = 0; w < _waves.Length; w++)
            {
                var counts = new int[enemyOrder.Count * tierCount];
                foreach (EnemyCount entry in _waves[w].Enemies)
                {
                    int type = IndexOf(enemyOrder, entry.Enemy);
                    if (type < 0)
                        throw new InvalidOperationException($"{name}: wave {w + 1} lists an enemy that the battle config does not know.");
                    if (entry.Tier < 0 || entry.Tier >= tierCount)
                        throw new InvalidOperationException($"{name}: wave {w + 1} asks for tier {entry.Tier + 1}, the battle has {tierCount}.");
                    counts[type * tierCount + entry.Tier] += entry.Count;
                }

                waves[w] = new WavePlan(counts, _waves[w].MaxDelay);
            }

            return new LevelPlan(_number, _hpMultiplier, _goldMultiplier, waves);
        }

        private static int IndexOf(IReadOnlyList<EnemyDefinition> enemies, EnemyDefinition enemy)
        {
            if (enemy == null) return -1;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] == enemy) return i;
            }

            return -1;
        }

        /// <summary>Одна волна: состав и наибольшая пауза после прошлой.</summary>
        [Serializable]
        public sealed class Wave
        {
            [Tooltip("Через сколько секунд после прошлой волны эта выходит, даже если арена не зачищена. Зачистка выпускает её сразу.")]
            [SerializeField] private float _maxDelay = 12f;

            [Tooltip("Кто и сколько в волне.")]
            [SerializeField] private EnemyCount[] _enemies = Array.Empty<EnemyCount>();

            public float MaxDelay => _maxDelay;
            public EnemyCount[] Enemies => _enemies;
        }

        /// <summary>Сколько врагов одного типа в волне.</summary>
        [Serializable]
        public sealed class EnemyCount
        {
            [Tooltip("Тип врага.")]
            [SerializeField] private EnemyDefinition _enemy;

            [Tooltip("Сколько их.")]
            [SerializeField] private int _count = 1;

            [Tooltip("Ступень HP с нуля: 0 — младшая. Читается цветом фигуры.")]
            [SerializeField] private int _tier;

            public EnemyDefinition Enemy => _enemy;
            public int Count => _count;
            public int Tier => _tier;
        }
    }
}
