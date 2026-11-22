using System;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>Фигура, которой рисуется враг.</summary>
    public enum EnemyShape
    {
        Cube = 0,
        HexPrism = 1,
        Pyramid = 2,
    }

    /// <summary>
    /// Один тип врага: как выглядит, как ходит и как бьёт.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c> (три врага: мили, толстый мили, дальник); базовые HP и
    /// золото — <c>gdd/40-progression/economy.md</c>. Порядок врагов в <see cref="BattleConfig"/> задаёт индекс типа
    /// в толпе.
    /// </remarks>
    [CreateAssetMenu(fileName = "Enemy", menuName = "ShapesBattler/Enemy")]
    public sealed class EnemyDefinition : ScriptableObject
    {
        [Tooltip("Строковый id врага вида enemy.name: ключ контента и будущих лок-ключей {id}.name.")]
        [SerializeField] private string _id;

        [Header("Look")]
        [Tooltip("Фигура врага.")]
        [SerializeField] private EnemyShape _shape;

        [Tooltip("Габарит фигуры в метрах: ширина, высота, глубина.")]
        [SerializeField] private Vector3 _size = new Vector3(0.55f, 0.55f, 0.55f);

        [Header("Movement")]
        [Tooltip("Скорость ходьбы в метрах в секунду.")]
        [SerializeField] private float _moveSpeed = 3f;

        [Tooltip("Радиус тела в метрах: две фигуры не подходят ближе суммы радиусов; по нему же попадает фаербол.")]
        [SerializeField] private float _bodyRadius = 0.32f;

        [Tooltip("Дистанция до центра мага, на которой враг останавливается, в метрах. Мили — касание тел: радиус мага плюс свой.")]
        [SerializeField] private float _stopDistance = 0.72f;

        [Tooltip("Ближе этой дистанции до мага враг пятится, в метрах; ноль — не пятится. Дальник держит полосу между ней и остановкой.")]
        [SerializeField] private float _retreatDistance;

        [Header("Combat")]
        [Tooltip("HP на уровне с множителем 1.")]
        [SerializeField] private float _maxHp = 3f;

        [Tooltip("Урон одной атаки: удара телом или шипа.")]
        [SerializeField] private float _damage = 1f;

        [Tooltip("Секунд между атаками.")]
        [SerializeField] private float _attackInterval = 1f;

        [Tooltip("Дистанция от центра врага до центра мага, с которой враг атакует, в метрах.")]
        [SerializeField] private float _attackRange = 1f;

        [Tooltip("Удар телом вплотную или навесной шип.")]
        [SerializeField] private EnemyAttackMode _attackMode;

        [Tooltip("Сколько секунд шип летит до удара; только для навесной атаки.")]
        [SerializeField] private float _projectileFlightTime = 1f;

        [Tooltip("Золото за убийство на уровне с множителем 1.")]
        [SerializeField] private float _goldReward = 1f;

        /// <summary>Строковый id врага.</summary>
        public string Id => _id;

        /// <summary>Фигура врага.</summary>
        public EnemyShape Shape => _shape;

        /// <summary>Габарит фигуры в метрах.</summary>
        public Vector3 Size => _size;

        /// <summary>Как враг ходит — для толпы.</summary>
        public CrowdKind ToKind()
        {
            return new CrowdKind
            {
                MoveSpeed = _moveSpeed,
                BodyRadius = _bodyRadius,
                StopDistance = _stopDistance,
                RetreatDistance = _retreatDistance,
            };
        }

        /// <summary>Как враг бьёт — для боя.</summary>
        public EnemyStats ToStats()
        {
            return new EnemyStats
            {
                MaxHp = _maxHp,
                Damage = _damage,
                AttackInterval = _attackInterval,
                AttackRange = _attackRange,
                AttackMode = _attackMode,
                ProjectileFlightTime = _projectileFlightTime,
                GoldReward = _goldReward,
            };
        }

        /// <summary>Бросает, если ассет собран неверно: пустой id или числа, из которых не собирается враг.</summary>
        public void Validate(int index)
        {
            if (string.IsNullOrWhiteSpace(_id)) throw new InvalidOperationException($"{name}: enemy id is empty.");
            if (_size.x <= 0f || _size.y <= 0f || _size.z <= 0f) throw new InvalidOperationException($"{name}: size must be positive.");
            ToKind().Validate(index);
            ToStats().Validate(index);
        }
    }
}
