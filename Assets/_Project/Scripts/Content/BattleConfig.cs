using System;
using System.Collections.Generic;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Бой первой цели на кинетике: ощущение со стенда, ступени врагов, уровни, сила голого героя, золото.
    /// </summary>
    /// <remarks>
    /// Замысел — карточки <c>gdd/20-combat/combat.md</c>, <c>gdd/50-levels/levels.md</c> и
    /// <c>gdd/40-progression/economy.md</c>; герой — кинетик (ГД-решения 2026-11-23/2, 2026-11-24/1).
    ///
    /// Ощущение боя — физика толпы, строй, типы врагов, их выстрелы, навыки, тема и камера — берётся из
    /// <see cref="KineticStandConfig"/>, принятого Максом на стенде: у ощущения один владелец, и правка на стенде
    /// сразу видна в игре и в боте. Здесь живёт только то, чего у стенда нет: ступени HP с золотом, уровни, золото по
    /// типу и числа голого героя, которые двигает дерево. Ступени стенда (одна, ГД-решение 2026-11-23/14) игра не
    /// читает — у неё свои четыре.
    ///
    /// Вид толпы — тип × число ступеней + ступень. Арена — круг, в который встаёт самая большая армия, с запасом на
    /// отброс: её радиус считается из строя, а не задаётся руками, и сетка сима собирается под него один раз.
    /// </remarks>
    [CreateAssetMenu(fileName = "BattleConfig", menuName = "ShapesBattler/Battle Config")]
    public sealed class BattleConfig : ScriptableObject, IKineticArmyLook
    {
        [Header("Feel")]
        [Tooltip("Стенд кинетика: физика, строй, типы врагов, навыки, тема, камера. Ощущение принято на нём.")]
        [SerializeField] private KineticStandConfig _arena;

        [Header("Enemies")]
        [Tooltip("Золото за убийство младшей ступени по порядку типов стенда: ближник, лучник, щитоносец, кава, ассасин, ныряльщик.")]
        [SerializeField] private float[] _typeGold = { 1f, 2f };

        [Tooltip("Ранги по порядку: коралл, алый, кармин, бордо (ГД-решение 2026-11-26/2). Цвет — из темы стенда.")]
        [SerializeField] private EnemyTier[] _tiers = Array.Empty<EnemyTier>();

        [Header("Levels")]
        [Tooltip("Уровни игры по порядку номеров.")]
        [SerializeField] private LevelDefinition[] _levels = Array.Empty<LevelDefinition>();

        [Tooltip("Dev-полигон: в игру не входит, открывается с dev-панели.")]
        [SerializeField] private LevelDefinition _provingGround;

        [Header("Hero without upgrades")]
        [Tooltip("HP — крайний ресурс под щитом, не восстанавливается (ГД-решение 2026-11-23/19).")]
        [SerializeField] private float _heroMaxHp = 30f;

        [Tooltip("Маг-щит — основное HP, около 80 % эффективного (ГД-решение 2026-11-23/19).")]
        [SerializeField] private float _heroMaxShield = 120f;

        [Tooltip("Перезарядка щита в секунду — всегда, без паузы.")]
        [SerializeField] private float _shieldRegen = 12f;

        [Tooltip("Запас маны.")]
        [SerializeField] private float _heroMaxMana = 100f;

        [Tooltip("Мана в секунду.")]
        [SerializeField] private float _manaRegen = 8f;

        [Tooltip("Шанс уклониться от любого снаряда, 0..1 (ГД-решение 2026-11-23/3).")]
        [Range(0f, 1f)] [SerializeField] private float _dodgeChance;

        [Tooltip("Урон удара.")]
        [SerializeField] private float _punchDamage = 12f;

        [Tooltip("Секунд между ударами.")]
        [SerializeField] private float _punchInterval = 1.2f;

        [Tooltip("Толчок удара по плоскости, Н·с.")]
        [SerializeField] private float _punchImpulse = 7f;

        [Tooltip("Навыки, открытые без дерева: Энергетический кулак (ГД-решение 2026-11-24/1).")]
        [SerializeField] private KineticSkillSet _startSkills = KineticSkillSet.EnergyFist;

        [Header("Arena")]
        [Tooltip("Запас арены за самым дальним бойцом самой большой армии, м: место для отброса.")]
        [SerializeField] private float _arenaMargin = 20f;

        [Tooltip("Сид боёв: попытка N берёт сид + N.")]
        [SerializeField] private uint _seed = 20261124;

        [NonSerialized] private float _arenaRadius;

        /// <summary>Стенд, с которого берётся ощущение боя.</summary>
        public KineticStandConfig Arena => _arena;

        public IReadOnlyList<EnemyTier> Tiers => _tiers;
        public IReadOnlyList<LevelDefinition> Levels => _levels;
        public LevelDefinition ProvingGround => _provingGround;
        public uint Seed => _seed;

        /// <summary>Сколько типов врагов.</summary>
        public int TypeCount => _arena.TypeCount;

        /// <summary>Сколько ступеней HP.</summary>
        public int TierCount => _tiers.Length;

        /// <summary>Сколько видов в толпе: типы × ступени.</summary>
        public int KindCount => TypeCount * TierCount;

        /// <summary>Тип врага вида.</summary>
        public KineticEnemyType TypeOf(int kind) => _arena.TypeAt(kind / TierCount);

        /// <summary>Ступень вида.</summary>
        public int TierOf(int kind) => kind % TierCount;

        /// <summary>Цвет ранга — из темы стенда (ГД-решение 2026-11-26/2).</summary>
        public Color TierColor(int tier) => _arena.Theme.Tier(tier);

        /// <summary>Во сколько раз фигура ранга крупнее младшей.</summary>
        public float TierSize(int tier) => _tiers[tier].Scale.Size;

        /// <summary>Сколько врагов вмещает арена: самая большая армия, полигон включая.</summary>
        public int Capacity
        {
            get
            {
                int capacity = _provingGround != null ? _provingGround.ArmySize : 1;
                foreach (LevelDefinition level in _levels) capacity = math.max(capacity, level.ArmySize);
                return capacity;
            }
        }

        /// <summary>Радиус арены: самая большая армия в строю плюс запас на отброс.</summary>
        public float ArenaRadius
        {
            get
            {
                if (_arenaRadius > 0f) return _arenaRadius;

                float extent = 0f;
                foreach (CrowdAgent agent in DeployArmy(Biggest()).Agents) extent = math.max(extent, math.length(agent.Position));
                _arenaRadius = extent + _arenaMargin;
                return _arenaRadius;
            }
        }

        public CrowdParams ToCrowdParams(float tickDuration) => _arena.ToCrowdParams(tickDuration);
        public CrowdPhysics ToPhysics() => _arena.ToPhysics();
        public ArmyFormation ToFormation() => _arena.ToFormation();

        /// <summary>Как ходит каждый вид толпы: ранг меняет тело, но не походку.</summary>
        public CrowdKind[] ToKinds()
        {
            var kinds = new CrowdKind[KindCount];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = TypeOf(i).ToKind(_tiers[TierOf(i)].Scale);
            return kinds;
        }

        /// <summary>Как бьёт и сколько стоит каждый вид: ранг растит статы и золото типа.</summary>
        public KineticEnemyStats[] ToStats()
        {
            var stats = new KineticEnemyStats[KindCount];
            for (int i = 0; i < stats.Length; i++)
            {
                EnemyTier tier = _tiers[TierOf(i)];
                stats[i] = TypeOf(i).ToStats(tier.Scale);
                stats[i].Gold = _typeGold[i / TierCount] * tier.GoldMultiplier;
            }

            return stats;
        }

        /// <summary>Числа боя: арена и ощущение — со стенда, герой — голый, без прокачки.</summary>
        public KineticRules ToRules()
        {
            KineticRules rules = _arena.ToRules(ArenaRadius);
            rules.HeroMaxHp = _heroMaxHp;
            rules.HeroMaxShield = _heroMaxShield;
            rules.ShieldRegen = _shieldRegen;
            rules.HeroMaxMana = _heroMaxMana;
            rules.ManaRegen = _manaRegen;
            rules.DodgeChance = _dodgeChance;
            rules.PunchDamage = _punchDamage;
            rules.PunchInterval = _punchInterval;
            rules.PunchImpulse = _punchImpulse;
            return rules;
        }

        /// <summary>Сила героя без прокачки; дерево накладывает покупки поверх неё.</summary>
        public KineticLoadout BaseLoadout => new KineticLoadout { Rules = ToRules(), Skills = _startSkills, GoldMultiplier = 1f };

        /// <summary>Состав армии уровня: число каждого вида, его линия и размер отряда.</summary>
        public ArmyRank[] Ranks(LevelDefinition level)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));

            int[] counts = level.KindCounts(TypeCount, TierCount);
            var ranks = new ArmyRank[counts.Length];
            for (int kind = 0; kind < counts.Length; kind++) ranks[kind] = TypeOf(kind).ToRank(kind, counts[kind]);

            return ranks;
        }

        /// <summary>Армия уровня в строю отрядов: герой в центре арены, армия — на север от него, лицом к нему.</summary>
        public ArmyLayout DeployArmy(LevelDefinition level) => ToFormation().Deploy(Ranks(level), float2.zero, HeroFacing);

        /// <summary>Куда герой смотрит на старте: на армию.</summary>
        public static float2 HeroFacing => new float2(0f, 1f);

        /// <summary>Бросает, если конфиг собран неверно. Пустая ссылка или битое число — баг авторинга, фолбэка нет.</summary>
        public void Validate()
        {
            if (_arena == null) throw new InvalidOperationException($"{name}: the kinetic stand config is not assigned.");
            _arena.Validate();
            if (_typeGold == null || _typeGold.Length != TypeCount)
                throw new InvalidOperationException($"{name}: type gold lists {_typeGold?.Length ?? 0} types, the stand has {TypeCount}.");
            foreach (float gold in _typeGold)
            {
                if (!(gold >= 0f)) throw new InvalidOperationException($"{name}: type gold must be non-negative.");
            }

            if (_tiers == null || _tiers.Length == 0) throw new InvalidOperationException($"{name}: no enemy tiers.");
            for (int i = 0; i < _tiers.Length; i++)
            {
                if (_tiers[i] == null) throw new InvalidOperationException($"{name}: tier slot {i} is empty.");
                _tiers[i].Validate(name, i);
            }

            _arena.Theme.Validate(_tiers.Length);

            if (_levels == null || _levels.Length == 0) throw new InvalidOperationException($"{name}: no levels.");
            for (int i = 0; i < _levels.Length; i++)
            {
                if (_levels[i] == null) throw new InvalidOperationException($"{name}: level slot {i} is empty.");
                if (_levels[i].DevOnly) throw new InvalidOperationException($"{name}: dev-only level '{_levels[i].name}' is in the game list.");
                if (_levels[i].Number != i + 1) throw new InvalidOperationException($"{name}: level slot {i} holds level {_levels[i].Number}.");
                _levels[i].Validate(TypeCount, TierCount);
            }

            if (_provingGround == null) throw new InvalidOperationException($"{name}: proving ground is not assigned.");
            _provingGround.Validate(TypeCount, TierCount);
            if (!(_arenaMargin > 0f)) throw new InvalidOperationException($"{name}: arena margin must be positive.");
            if (_seed == 0) throw new InvalidOperationException($"{name}: seed must be non-zero.");
            BaseLoadout.Validate();
            KineticEnemyStats[] stats = ToStats();
            for (int i = 0; i < stats.Length; i++) stats[i].Validate(i);
        }

        private void OnValidate() => _arenaRadius = 0f;

        private LevelDefinition Biggest()
        {
            LevelDefinition biggest = _provingGround;
            foreach (LevelDefinition level in _levels)
            {
                if (biggest == null || level.ArmySize > biggest.ArmySize) biggest = level;
            }

            return biggest;
        }

        /// <summary>
        /// Ранг врага: цвет + размер, растит все статы и золото поверх типа (ГД-решение 2026-11-26/2: HP и золото
        /// ×1/×2/×4/×8, размер ×1/×1,15/×1,3/×1,5, масса ×1/×1,3/×1,7/×2,25, урон ×1/×1,25/×1,5/×2). Ранг виден глазом —
        /// рост сложности читается цветом и размером толпы, а не скрытым числом (ГД-решение 2026-11-22/19).
        /// </summary>
        [Serializable]
        public sealed class EnemyTier
        {
            [Tooltip("Во сколько раз HP ранга больше младшего.")]
            [SerializeField] private float _hpMultiplier = 1f;

            [Tooltip("Во сколько раз золото ранга больше младшего.")]
            [SerializeField] private float _goldMultiplier = 1f;

            [Tooltip("Во сколько раз фигура и тело ранга крупнее младшего.")]
            [SerializeField] private float _sizeMultiplier = 1f;

            [Tooltip("Во сколько раз ранг тяжелее младшего: отброс делится на массу.")]
            [SerializeField] private float _massMultiplier = 1f;

            [Tooltip("Во сколько раз урон ранга больше младшего.")]
            [SerializeField] private float _damageMultiplier = 1f;

            public float HpMultiplier => _hpMultiplier;
            public float GoldMultiplier => _goldMultiplier;

            public KineticRankScale Scale => new KineticRankScale
            {
                Hp = _hpMultiplier,
                Size = _sizeMultiplier,
                Mass = _massMultiplier,
                Damage = _damageMultiplier,
            };

            public void Validate(string owner, int index)
            {
                if (!(_hpMultiplier > 0f)) throw new InvalidOperationException($"{owner}: tier {index + 1} HP multiplier must be positive.");
                if (!(_goldMultiplier >= 0f)) throw new InvalidOperationException($"{owner}: tier {index + 1} gold multiplier must be non-negative.");
                if (!(_sizeMultiplier > 0f)) throw new InvalidOperationException($"{owner}: tier {index + 1} size multiplier must be positive.");
                if (!(_massMultiplier > 0f)) throw new InvalidOperationException($"{owner}: tier {index + 1} mass multiplier must be positive.");
                if (!(_damageMultiplier >= 0f)) throw new InvalidOperationException($"{owner}: tier {index + 1} damage multiplier must be non-negative.");
            }
        }
    }
}
