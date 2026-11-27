using System;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Во сколько раз ранг врага поднимает статы типа (ГД-решение 2026-11-26/2): ранг = цвет + размер, растит всё.
    /// </summary>
    public struct KineticRankScale
    {
        /// <summary>Множитель HP.</summary>
        public float Hp;

        /// <summary>Множитель габарита и радиуса тела.</summary>
        public float Size;

        /// <summary>Множитель массы: отброс и подброс делятся на массу.</summary>
        public float Mass;

        /// <summary>Множитель урона снаряда.</summary>
        public float Damage;

        /// <summary>Ранг без прибавок.</summary>
        public static KineticRankScale One => new KineticRankScale { Hp = 1f, Size = 1f, Mass = 1f, Damage = 1f };
    }

    /// <summary>Один тип врага стенда кинетика: форма, походка, тело, выстрел и отряд.</summary>
    [Serializable]
    public sealed class KineticEnemyType
    {
        [Tooltip("Имя для HUD и логов.")]
        [SerializeField] private string _name = "Melee";

        [Tooltip("Фигура: форма — тип (ГД-решение 2026-11-22/19).")]
        [SerializeField] private EnemyShape _shape = EnemyShape.Cube;

        [Tooltip("Габарит фигуры в метрах: ширина и высота.")]
        [SerializeField] private Vector2 _size = new Vector2(0.55f, 0.55f);

        [Tooltip("Радиус тела для расталкивания, м.")]
        [SerializeField] private float _bodyRadius = 0.32f;

        [Tooltip("Скорость ходьбы, м/с.")]
        [SerializeField] private float _moveSpeed = 3.2f;

        [Tooltip("Дальше этой дистанции до героя идёт к нему, м. Мили — касание тел.")]
        [SerializeField] private float _stopDistance = 0.8f;

        [Tooltip("Ближе этой дистанции до героя пятится, м; ноль — не пятится.")]
        [SerializeField] private float _retreatDistance;

        [Tooltip("Масса для физики толпы: вдвое тяжелее — вдвое ближе летит.")]
        [SerializeField] private float _mass = 1f;

        [Tooltip("HP младшей ступени; старшие умножают его.")]
        [SerializeField] private float _hp = 10f;

        [Tooltip("Чем стреляет: мили — коротким снарядом, дальник — навесом.")]
        [SerializeField] private KineticAttack _attack = KineticAttack.ShortShot;

        [Tooltip("С какой дистанции от передней шеренги до героя отряд начинает залп, м.")]
        [SerializeField] private float _attackRange = 1.6f;

        [Tooltip("Секунд между залпами отряда: залпы редкие (ГД-решение 2026-11-26/2).")]
        [SerializeField] private float _attackInterval = 4f;

        [Tooltip("Сословие отряда: сброд бежит легко и несёт простое знамя, линия держится, элита не бежит.")]
        [SerializeField] private SquadEstate _estate = SquadEstate.Rabble;

        [Tooltip("Сколько бойцов в отряде: вид в армии делится на отряды этого размера.")]
        [SerializeField] private int _squadSize = 12;

        [Tooltip("Урон снаряда.")]
        [SerializeField] private float _shotDamage = 3f;

        [Tooltip("Скорость снаряда, м/с — стат класса (ГД-решение 2026-11-26/2).")]
        [SerializeField] private float _shotSpeed = 5f;

        [Tooltip("Прямой снаряд: сколько метров летит.")]
        [SerializeField] private float _shotRange = 2.2f;

        [Tooltip("Рывковый: скорость тарана, рывка или пике, м/с.")]
        [SerializeField] private float _ramSpeed;

        [Tooltip("Рывковый: урон телом за каждый м/с скорости удара — урон равен скорости.")]
        [SerializeField] private float _ramDamage;

        [Tooltip("Рывковый: на сколько метров за героя проходит рывок.")]
        [SerializeField] private float _ramOvershoot;

        [Tooltip("Рывковый: сколько бойцов отряда рвутся в одном залпе; ноль — весь отряд.")]
        [SerializeField] private int _ramBatch;

        [Tooltip("Ширина переднего угла, в котором работают броня и щит, градусы.")]
        [Range(0f, 360f)] [SerializeField] private float _frontArc = 120f;

        [Tooltip("Доля урона, которую режет броня спереди, 0..1.")]
        [Range(0f, 1f)] [SerializeField] private float _frontCut;

        [Tooltip("Прочность щита младшего ранга: принимает урон спереди, пока не разрушится; ноль — щита нет.")]
        [SerializeField] private float _shieldHp;

        [Tooltip("Тени: дальше этой дистанции от героя отряд невидим и неуязвим, м; ноль — теней нет.")]
        [SerializeField] private float _shadowRange;

        [Tooltip("Летун: высота полёта, м; ноль — ходит по земле.")]
        [SerializeField] private float _altitude;

        [Tooltip("Доля типа в армии; доли нормируются.")]
        [SerializeField] private float _share = 1f;

        [Tooltip("Встаёт шеренгой стрелков позади полков.")]
        [SerializeField] private bool _backLine;

        [Tooltip("Порядок в полку: меньший — ближе к фронту.")]
        [SerializeField] private int _frontOrder = 1;

        public string Name => _name;
        public EnemyShape Shape => _shape;
        public Vector2 Size => _size;
        public float Share => _share;
        public bool BackLine => _backLine;
        public int FrontOrder => _frontOrder;
        public int SquadSize => _squadSize;

        /// <summary>Как ходит вид: ранг крупнее — тело шире.</summary>
        public CrowdKind ToKind(KineticRankScale rank) => new CrowdKind
        {
            MoveSpeed = _moveSpeed,
            BodyRadius = _bodyRadius * rank.Size,
            StopDistance = _stopDistance,
            RetreatDistance = _retreatDistance,
        };

        /// <summary>Как бьёт вид: ранг умножает HP, массу и урон.</summary>
        public KineticEnemyStats ToStats(KineticRankScale rank) => new KineticEnemyStats
        {
            MaxHp = _hp * rank.Hp,
            Mass = _mass * rank.Mass,
            Attack = _attack,
            AttackRange = _attackRange,
            AttackInterval = _attackInterval,
            Estate = _estate,
            ShotDamage = _shotDamage * rank.Damage,
            ShotSpeed = _shotSpeed,
            ShotRange = _shotRange,
            RamSpeed = _ramSpeed,
            RamDamage = _ramDamage * rank.Damage,
            RamOvershoot = _ramOvershoot,
            RamBatch = _ramBatch,
            FrontArc = _frontArc,
            FrontCut = _frontCut,
            ShieldHp = _shieldHp * rank.Hp,
            ShadowRange = _shadowRange,
            Altitude = _altitude,
        };

        /// <summary>Строй вида: сколько, в какой линии и какими отрядами.</summary>
        public ArmyRank ToRank(int kind, int count) =>
            new ArmyRank { Kind = kind, Count = count, BackLine = _backLine, FrontOrder = _frontOrder, SquadSize = _squadSize };
    }

    /// <summary>
    /// Ранг врага стенда: цвет из темы по индексу и рост статов (ГД-решения 2026-11-22/19, 2026-11-26/2).
    /// </summary>
    [Serializable]
    public sealed class KineticTier
    {
        [Tooltip("Во сколько раз HP ранга больше младшего.")]
        [SerializeField] private float _hpMultiplier = 1f;

        [Tooltip("Во сколько раз фигура и тело ранга крупнее младшего.")]
        [SerializeField] private float _sizeMultiplier = 1f;

        [Tooltip("Во сколько раз ранг тяжелее младшего: отброс делится на массу.")]
        [SerializeField] private float _massMultiplier = 1f;

        [Tooltip("Во сколько раз урон ранга больше младшего.")]
        [SerializeField] private float _damageMultiplier = 1f;

        [Tooltip("Доля ранга в армии; доли нормируются.")]
        [SerializeField] private float _share = 1f;

        public float HpMultiplier => _hpMultiplier;
        public float Share => _share;

        public KineticRankScale Scale => new KineticRankScale
        {
            Hp = _hpMultiplier,
            Size = _sizeMultiplier,
            Mass = _massMultiplier,
            Damage = _damageMultiplier,
        };
    }

    /// <summary>
    /// Числа и ссылки стенда кинетика: армия, физика толпы, герой, камера. Стенд — проверка ощущения фазы 7
    /// роадмапа, а не игровой уровень.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Кинетик и снаряды». Вид толпы — тип × ступень:
    /// индекс вида = тип × число ступеней + ступень.
    /// </remarks>
    [CreateAssetMenu(fileName = "KineticStandConfig", menuName = "ShapesBattler/Dev/Kinetic Stand Config")]
    public sealed class KineticStandConfig : ScriptableObject, IKineticArmyLook
    {
        [Header("Look")]
        [Tooltip("Тема цветов мира.")]
        [SerializeField] private KineticTheme _theme;

        [Tooltip("Материал фигур: ShapesBattler/FlatShape с GPU-инстансингом. Цвет задаёт тема.")]
        [SerializeField] private Material _shapeMaterial;

        [Tooltip("Материал полупрозрачных эффектов: ShapesBattler/FlatFx с GPU-инстансингом.")]
        [SerializeField] private Material _fxMaterial;

        [Tooltip("Габарит героя-шашки: ширина и высота, м. Размером с противника (ГД-решение 2026-11-23/15).")]
        [SerializeField] private Vector2 _heroSize = new Vector2(0.55f, 0.55f);

        [Tooltip("Разброс яркости фигур толпы вокруг цвета ступени, доля.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _tintVariation = 0.05f;

        [Tooltip("Непрозрачность фигуры в тенях, 0..1: тело почти прозрачное, контур светится (ГД-решение 2026-11-26/4).")]
        [Range(0f, 1f)] [SerializeField] private float _shadowOpacity = 0.15f;

        [Header("Army")]
        [SerializeField] private KineticEnemyType[] _types = Array.Empty<KineticEnemyType>();
        [SerializeField] private KineticTier[] _tiers = Array.Empty<KineticTier>();

        [Tooltip("Ступени размера армии, которые переключает стенд.")]
        [SerializeField] private int[] _countSteps = { 100, 1000, 3000, 10000 };

        [Tooltip("Индекс ступени, с которой стенд стартует.")]
        [SerializeField] private int _startCountStep = 1;

        [Tooltip("Сид боя. Ненулевой.")]
        [SerializeField] private uint _seed = 20261123;

        [Header("Formation")]
        [Tooltip("Шаг между фигурами в строю, м.")]
        [SerializeField] private float _formationSpacing = 0.9f;

        [Tooltip("От героя до первой шеренги, м.")]
        [SerializeField] private float _frontDistance = 28f;

        [Tooltip("Разрыв между полками, м.")]
        [SerializeField] private float _regimentGap = 2.5f;

        [Tooltip("Разрыв между полками и шеренгой стрелков, м.")]
        [SerializeField] private float _backLineGap = 3f;

        [Tooltip("Во сколько раз фронт армии шире её глубины.")]
        [SerializeField] private float _formationAspect = 3f;

        [Header("Crowd step")]
        [SerializeField] private float _slowDistance = 1.5f;
        [Range(0.05f, 1f)] [SerializeField] private float _separationStiffness = 0.5f;
        [SerializeField] private float _maxPushPerTick = 0.12f;
        [SerializeField] private int _maxNeighbors = 16;
        [SerializeField] private float _turnRateDegrees = 540f;

        [Tooltip("Фигуры не поворачиваются, держат курс строя: так толпа не дрожит и читается как в рефе.")]
        [SerializeField] private bool _fixedHeading = true;

        [Header("Crowd physics")]
        [Tooltip("Гравитация, м/с². Больше земной: полёт короче и читается на 30 Гц.")]
        [SerializeField] private float _gravity = 30f;

        [Tooltip("Торможение скольжения по земле, м/с².")]
        [SerializeField] private float _groundFriction = 16f;

        [Tooltip("Скорость приземления, м/с, с которой тело падает и лежит.")]
        [SerializeField] private float _knockdownSpeed = 4f;

        [Tooltip("Сколько секунд лежит сбитое тело.")]
        [SerializeField] private float _downedSeconds = 1.2f;

        [Tooltip("Скорость отброса, м/с, при которой свой ход гаснет полностью.")]
        [SerializeField] private float _staggerSpeed = 2f;

        [Tooltip("Скорость, м/с, с которой летящий сбивает тех, в кого врезается.")]
        [SerializeField] private float _dominoMinSpeed = 4f;

        [Tooltip("Доля скорости, которую летящий передаёт сбитому.")]
        [Range(0f, 1f)] [SerializeField] private float _dominoTransfer = 0.55f;

        [Tooltip("Доля переданной скорости, уходящая сбитому вверх.")]
        [Range(0f, 1f)] [SerializeField] private float _dominoLift = 0.35f;

        [Tooltip("Доля скорости, которую летящий теряет за каждое сбитое тело.")]
        [Range(0f, 1f)] [SerializeField] private float _dominoLoss = 0.3f;

        [Tooltip("Выше этой высоты летящий проходит над головами, м.")]
        [SerializeField] private float _hitHeight = 0.6f;

        [Tooltip("Потолок скорости тел, м/с.")]
        [SerializeField] private float _maxSpeed = 30f;

        [Tooltip("Скорость, м/с, ниже которой тело остановилось и эпизод удара закрыт.")]
        [SerializeField] private float _restSpeed = 0.5f;

        [Tooltip("Сколько секунд тело встаёт: поворачивается из кувырка в исходную позу и только потом ходит и стреляет.")]
        [SerializeField] private float _recoverSeconds = 0.8f;

        [Tooltip("Скорость кувырка в полёте на каждый м/с удара, рад/с.")]
        [SerializeField] private float _tumbleRate = 0.9f;

        [Tooltip("Скорость вращения вокруг вертикали в полёте на каждый м/с удара, рад/с.")]
        [SerializeField] private float _spinRate = 0.6f;

        [Header("Casting")]
        [Tooltip("Режим выпуска навыков на старте: 0 — по отпусканию (основной), 1 — по нажатию, 2 — клавиша + ЛКМ.")]
        [Range(0, 2)] [SerializeField] private int _defaultCastMode;

        [Header("Hero vitals")]
        [Tooltip("Маг-щит — основное HP: около 80 % эффективного HP (вчетверо больше HP), принимает урон первым.")]
        [SerializeField] private float _heroMaxShield = 1200f;
        [Tooltip("Перезарядка щита в секунду — всегда, без паузы после удара.")]
        [SerializeField] private float _shieldRegen = 120f;
        [Tooltip("Запас маны.")]
        [SerializeField] private float _heroMaxMana = 100f;
        [Tooltip("Восстановление маны в секунду.")]
        [SerializeField] private float _manaRegen = 8f;

        [Header("Hero")]
        [Tooltip("Стенд стартует с бессмертным героем: проверяем ощущение боя, а не то, как быстро герой падает.")]
        [SerializeField] private bool _startImmortal = true;

        [SerializeField] private float _heroRadius = 0.4f;
        [SerializeField] private float _heroSpeed = 2.5f;

        [Tooltip("Откат приказа ПКМ без прокачки, с (ГД-решение 2026-11-25/5): дерево срезает его до 4 с.")]
        [SerializeField] private float _orderCooldown = 7f;

        [Tooltip("Запас вокруг тела врага, м: ПКМ ближе этого к телу выбирает врага целью, а не точку на земле.")]
        [SerializeField] private float _orderPickRadius = 0.8f;
        [SerializeField] private float _heroMaxHp = 300f;
        [Range(0f, 1f)] [SerializeField] private float _dodgeChance = 0.15f;

        [Tooltip("Секунд между ударами: автоатака редкая, но быстрая и отталкивает цель (ГД-решение 2026-11-23/18).")]
        [SerializeField] private float _punchInterval = 1.2f;

        [Tooltip("С какой дистанции до цели бьёт и перестаёт подходить, м.")]
        [SerializeField] private float _punchReach = 20f;

        [Tooltip("Скорость снаряда автоатаки, м/с.")]
        [SerializeField] private float _punchSpeed = 14f;
        [SerializeField] private float _punchRange = 22f;
        [SerializeField] private float _punchRadius = 0.3f;
        [SerializeField] private float _punchDamage = 12f;

        [Tooltip("Толчок удара по плоскости, Н·с: цель отлетает назад.")]
        [SerializeField] private float _punchImpulse = 7f;

        [Tooltip("Толчок удара вверх, Н·с: небольшой — цель приподнимает, и она кувыркается.")]
        [SerializeField] private float _punchLift = 1.5f;

        [Header("Kinetic damage")]
        [Tooltip("Сила удара, м/с, ниже которой кинетика не ранит.")]
        [SerializeField] private float _kineticMinSpeed = 3f;

        [Tooltip("Урон за каждый м/с сверх порога: с высотой падения растёт и урон.")]
        [SerializeField] private float _kineticDamagePerSpeed = 1.1f;

        [Tooltip("Потолок кинетического урона за удар.")]
        [SerializeField] private float _kineticDamageCap = 30f;

        [Tooltip("Разброс кинетического урона, доля: падение с той же высоты убивает не всех.")]
        [Range(0f, 0.9f)] [SerializeField] private float _kineticDamageSpread = 0.25f;

        [Header("Squads")]
        [Tooltip("Сколько залпов идёт одновременно на всю армию — «K».")]
        [SerializeField] private int _maxVolleys = 3;

        [Tooltip("Сдвиг бойцов в залпе: каждый начинает сигнал в случайный миг от нуля до этого, с.")]
        [SerializeField] private float _volleySpread = 0.3f;

        [Tooltip("Сигнал атаки: присел, снаряд набухает, бросок — секунды каждой фазы. Снаряд вылетает после второй.")]
        [SerializeField] private Vector3 _signal = new Vector3(0.4f, 0.4f, 0.15f);

        [Tooltip("Стартовая мораль сброда и линии; элита не бежит.")]
        [SerializeField] private Vector2 _morale = new Vector2(60f, 90f);

        [Tooltip("Сколько морали стоит гибель всего отряда; доля бойцов — та же доля.")]
        [SerializeField] private float _lossMorale = 30f;

        [Tooltip("Шок за урон, равный полному HP отряда; шок вычитается из морали.")]
        [SerializeField] private float _shockPerSquadHp = 25f;

        [Tooltip("Сколько шока гаснет в секунду.")]
        [SerializeField] private float _shockDecay = 15f;

        [Tooltip("Сколько морали стоит смерть знаменосца.")]
        [SerializeField] private float _bearerMorale = 25f;

        [Tooltip("Сколько морали стоит бегство соседнего отряда и в каком радиусе, м.")]
        [SerializeField] private Vector2 _routShake = new Vector2(8f, 15f);

        [Tooltip("Ниже этой морали отряд колеблется: стоит и стреляет реже.")]
        [SerializeField] private float _waverMorale = 20f;

        [Tooltip("Во сколько раз реже стреляет колеблющийся отряд.")]
        [SerializeField] private float _waverIntervalScale = 2f;

        [Tooltip("Во сколько раз быстрее своего хода бегут бегущие.")]
        [SerializeField] private float _routSpeed = 1.3f;

        [Tooltip("Доля хода бойца, с которой идёт строй: бойцы успевают за местами.")]
        [Range(0.1f, 1f)] [SerializeField] private float _anchorPace = 0.9f;

        [Tooltip("За сколько секунд сглаживается шаг героя, по которому враги берут упреждение.")]
        [SerializeField] private float _leadSmoothing = 0.3f;

        [Tooltip("Кава: на сколько градусов от линии «герой — отряд» лежит точка во фланге, откуда идёт таран.")]
        [Range(0f, 180f)] [SerializeField] private float _flankAngle = 70f;

        [Tooltip("Кава: в скольких градусах от точки во фланге отряд считает, что встал, и может таранить.")]
        [SerializeField] private float _flankTolerance = 12f;

        [Tooltip("Летуны: с какой скоростью набирают высоту, м/с.")]
        [SerializeField] private float _climbSpeed = 3f;

        [Tooltip("Ныряльщик бьёт героя, только опустившись ниже этой высоты, м.")]
        [SerializeField] private float _diveHitHeight = 1.4f;

        [Header("Enemy shots")]
        [SerializeField] private float _shotRadius = 0.2f;
        [SerializeField] private float _shotHeight = 0.35f;
        [SerializeField] private float _lobRadius = 0.6f;
        [Tooltip("Высота верхушки навеса в долях дистанции.")]
        [SerializeField] private float _lobArc = 0.2f;

        [Header("Skills: charge")]
        [Tooltip("За сколько реальных секунд зарядка кулака и рывка доходит до полной.")]
        [SerializeField] private float _chargeSeconds = 1f;

        [Header("Skill: Energy Fist")]
        [SerializeField] private float _fistCooldown = 4f;
        [SerializeField] private float _fistMana = 20f;
        [Tooltip("Сколько метров проходит брусок-кулак без зарядки.")]
        [SerializeField] private float _fistRange = 24f;
        [Tooltip("Скорость бруска, м/с.")]
        [SerializeField] private float _fistSpeed = 11f;
        [Tooltip("Ширина бруска поперёк пути, м.")]
        [SerializeField] private float _fistWidth = 4f;
        [Tooltip("Длина бруска по ходу, м.")]
        [SerializeField] private float _fistLength = 2f;
        [Tooltip("Высота бруска, м: сбивает и тех, кто летит невысоко.")]
        [SerializeField] private float _fistHeight = 1.5f;
        [SerializeField] private float _fistDamage = 8f;
        [Tooltip("Толчок от героя, Н·с: враг отлетает, а не сдвигается.")]
        [SerializeField] private float _fistImpulse = 18f;
        [Tooltip("Толчок вверх, Н·с.")]
        [SerializeField] private float _fistLift = 8f;
        [Tooltip("Во сколько раз полная зарядка поднимает дальность, урон и отброс.")]
        [SerializeField] private float _fistChargeBoost = 2f;

        [Header("Skill: Tornado")]
        [SerializeField] private float _vortexCooldown = 9f;
        [SerializeField] private float _vortexMana = 40f;
        [SerializeField] private float _vortexDuration = 5f;
        [Tooltip("Как далеко от героя можно поставить торнадо, м.")]
        [SerializeField] private float _vortexMaxRange = 18f;
        [Tooltip("Радиус на земле, из которого торнадо затягивает тела и снаряды, м.")]
        [SerializeField] private float _vortexRadius = 6f;
        [Tooltip("Радиус воронки у земли, м.")]
        [SerializeField] private float _vortexCoreRadius = 1.2f;
        [Tooltip("Радиус воронки на верхушке, м: торнадо расширяется кверху.")]
        [SerializeField] private float _vortexTopRadius = 5f;
        [Tooltip("Высота воронки, м.")]
        [SerializeField] private float _vortexHeight = 12f;
        [Tooltip("Скорость кружения по воронке, м/с.")]
        [SerializeField] private float _vortexSwirlSpeed = 9f;
        [Tooltip("Скорость затягивания к стенке воронки, м/с.")]
        [SerializeField] private float _vortexPullSpeed = 4f;
        [Tooltip("Скорость подъёма вдоль воронки, м/с.")]
        [SerializeField] private float _vortexRiseSpeed = 5f;
        [Tooltip("Скорость выброса наружу, м/с.")]
        [SerializeField] private float _vortexEjectSpeed = 12f;
        [Tooltip("С какой доли высоты начинаются выбросы: одних выкидывает раньше, других с верхушки.")]
        [Range(0f, 1f)] [SerializeField] private float _vortexEjectMinShare = 0.25f;

        [Header("Skill: Perfect Destruction")]
        [SerializeField] private float _destructionCooldown = 10f;
        [SerializeField] private float _destructionMana = 30f;
        [Tooltip("Сколько секунд гаснут снаряды вокруг героя.")]
        [SerializeField] private float _destructionDuration = 0.5f;
        [Tooltip("Радиус гашения вокруг героя, м.")]
        [SerializeField] private float _destructionRadius = 5f;

        [Header("Skill: Negation Wave")]
        [SerializeField] private float _negationCooldown = 12f;
        [SerializeField] private float _negationMana = 35f;
        [Tooltip("Радиус притяжения и толчка вокруг героя, м.")]
        [SerializeField] private float _negationRadius = 12f;
        [Tooltip("Скорость притяжения в начале удержания и после разгона, м/с.")]
        [SerializeField] private Vector2 _negationPull = new Vector2(2f, 7f);
        [Tooltip("За сколько секунд удержания притяжение разгоняется до наибольшего.")]
        [SerializeField] private float _negationPullRamp = 2f;
        [Tooltip("Сколько секунд можно держать; дольше — отпускается сама.")]
        [SerializeField] private float _negationMaxHold = 3f;
        [Tooltip("Сколько реальных секунд после отпуска ждёт второе нажатие.")]
        [SerializeField] private float _negationWindow = 2f;
        [Tooltip("Каст толчка, с.")]
        [SerializeField] private float _negationCastTime = 0.25f;
        [Tooltip("Скорость фронта толчка, м/с.")]
        [SerializeField] private float _negationPushSpeed = 30f;
        [SerializeField] private float _negationDamage = 4f;
        [Tooltip("Толчок от героя, Н·с.")]
        [SerializeField] private float _negationImpulse = 16f;
        [Tooltip("Толчок вверх, Н·с.")]
        [SerializeField] private float _negationLift = 5f;
        [Tooltip("На каком расстоянии от героя копятся притянутые снаряды, м.")]
        [SerializeField] private float _negationHoverRadius = 1.4f;

        [Header("Skill: Energy Dash")]
        [SerializeField] private float _dashCooldown = 6f;
        [SerializeField] private float _dashMana = 20f;
        [Tooltip("Длина рывка без зарядки и с полной, м.")]
        [SerializeField] private Vector2 _dashDistance = new Vector2(4f, 12f);
        [Tooltip("Скорость героя в рывке, м/с.")]
        [SerializeField] private float _dashSpeed = 28f;
        [Tooltip("Ширина полосы, в которой рывок задевает врагов, м.")]
        [SerializeField] private float _dashWidth = 1.6f;
        [SerializeField] private float _dashDamage = 10f;
        [Tooltip("Толчок вбок от линии рывка, Н·с.")]
        [SerializeField] private float _dashImpulse = 12f;
        [Tooltip("Толчок вверх, Н·с.")]
        [SerializeField] private float _dashLift = 4f;

        [Header("Skill: Impale")]
        [SerializeField] private float _impaleCooldown = 7f;
        [SerializeField] private float _impaleMana = 25f;
        [SerializeField] private float _impaleCastTime = 0.25f;
        [Tooltip("Угол конуса, градусы.")]
        [SerializeField] private float _impaleAngle = 60f;
        [SerializeField] private float _impaleRange = 10f;
        [Tooltip("С какой высоты тело считается в воздухе, м.")]
        [SerializeField] private float _impaleMinHeight = 0.5f;
        [SerializeField] private float _impaleDamage = 18f;
        [Tooltip("Сколько секунд пронзённый висит.")]
        [SerializeField] private float _impaleHang = 2f;

        [Header("Skill: Collapse")]
        [SerializeField] private float _collapseCooldown = 12f;
        [SerializeField] private float _collapseMana = 40f;
        [Tooltip("Сторона квадрата, м.")]
        [SerializeField] private float _collapseSize = 6f;
        [Tooltip("Как далеко от героя можно поставить квадрат, м.")]
        [SerializeField] private float _collapseMaxRange = 18f;
        [Tooltip("Первая стадия: секунды, тормоз 0..1, минимальный урон в начале.")]
        [SerializeField] private Vector3 _collapseSlow = new Vector3(1f, 0.6f, 3f);
        [Tooltip("Вторая стадия: секунды, тормоз 0..1, небольшой урон.")]
        [SerializeField] private Vector3 _collapseCrush = new Vector3(0.5f, 0.98f, 8f);
        [Tooltip("Скорость броска вниз во второй стадии, м/с: летящих роняет.")]
        [SerializeField] private float _collapseSlamSpeed = 18f;

        [Header("Skill: Shift")]
        [SerializeField] private float _shiftCooldown = 10f;
        [SerializeField] private float _shiftMana = 30f;
        [SerializeField] private float _shiftDuration = 3f;
        [Tooltip("Радиус круга, м.")]
        [SerializeField] private float _shiftRadius = 5f;
        [Tooltip("Как далеко от героя можно поставить круг, м.")]
        [SerializeField] private float _shiftMaxRange = 18f;
        [Tooltip("Скорость течения, м/с: идущих против замедляет, по ходу — ускоряет.")]
        [SerializeField] private float _shiftSpeed = 5f;

        [Header("Skill: Vengeful Slash")]
        [SerializeField] private float _slashCooldown = 10f;
        [SerializeField] private float _slashMana = 30f;
        [Tooltip("Доля урона, которую гасит блок.")]
        [Range(0f, 1f)] [SerializeField] private float _slashBlock = 0.5f;
        [Tooltip("Сколько секунд можно держать блок; дальше волна выходит сама.")]
        [SerializeField] private float _slashHold = 2f;
        [Tooltip("Угол полумесяца, градусы.")]
        [SerializeField] private float _slashAngle = 120f;
        [SerializeField] private float _slashRange = 14f;
        [Tooltip("Скорость волны, м/с.")]
        [SerializeField] private float _slashSpeed = 22f;
        [Tooltip("Урон волны без полученного урона — минимальный порог.")]
        [SerializeField] private float _slashDamage = 10f;
        [Tooltip("Прибавка урона волны за каждую единицу урона, пришедшего в блок.")]
        [SerializeField] private float _slashDamagePerTaken = 0.5f;
        [Tooltip("Толчок волны без полученного урона, Н·с.")]
        [SerializeField] private float _slashImpulse = 10f;
        [Tooltip("Прибавка толчка за каждую единицу урона, пришедшего в блок, Н·с.")]
        [SerializeField] private float _slashImpulsePerTaken = 0.2f;
        [Tooltip("Потолок толчка, Н·с.")]
        [SerializeField] private float _slashMaxImpulse = 50f;
        [Tooltip("Толчок вверх, Н·с.")]
        [SerializeField] private float _slashLift = 4f;

        [Header("Skill: Telekinetic Bullet")]
        [SerializeField] private float _bulletCooldown = 9f;
        [SerializeField] private float _bulletMana = 30f;
        [Tooltip("Радиус хватки у курсора, м.")]
        [SerializeField] private float _bulletGrabRadius = 2f;
        [Tooltip("Как далеко от героя можно хватать, м.")]
        [SerializeField] private float _bulletMaxRange = 18f;
        [Tooltip("Сколько секунд кучка висит в ожидании броска.")]
        [SerializeField] private float _bulletHover = 3f;
        [Tooltip("Скорость полёта, м/с.")]
        [SerializeField] private float _bulletSpeed = 22f;
        [Tooltip("Дальность полёта, м.")]
        [SerializeField] private float _bulletRange = 22f;
        [Tooltip("Полуширина прямого попадания, м; сбоку ещё полтора метра расталкивает.")]
        [SerializeField] private float _bulletHalfWidth = 1f;
        [SerializeField] private float _bulletDamage = 15f;
        [Tooltip("Прибавка урона за каждое тело в кучке.")]
        [SerializeField] private float _bulletDamagePerBody = 5f;
        [Tooltip("Толчок прямо попавшим вперёд, Н·с.")]
        [SerializeField] private float _bulletImpulse = 14f;
        [Tooltip("Толчок задетым краем вбок, Н·с.")]
        [SerializeField] private float _bulletSideImpulse = 8f;

        [Header("Skill: Stasis")]
        [SerializeField] private float _stasisCooldown = 14f;
        [SerializeField] private float _stasisMana = 40f;
        [SerializeField] private float _stasisDuration = 2f;
        [Tooltip("Радиус сферы, м.")]
        [SerializeField] private float _stasisRadius = 4f;
        [Tooltip("Как далеко от героя можно поставить сферу, м.")]
        [SerializeField] private float _stasisMaxRange = 18f;
        [Tooltip("Во сколько раз копятся удары по замороженным (ГД-решение 2026-11-26/1: изначально x2).")]
        [SerializeField] private float _stasisMultiplier = 2f;

        [Header("Returned and reflected shots")]
        [Tooltip("Скорость отражённого и возвращённого снаряда, м/с.")]
        [SerializeField] private float _returnSpeed = 6f;
        [Tooltip("Сколько метров летит, если цель потеряна.")]
        [SerializeField] private float _returnRange = 60f;
        [Tooltip("Множитель урона вражеского снаряда, когда он летит обратно.")]
        [SerializeField] private float _returnDamageMultiplier = 3f;
        [Tooltip("Толчок по врагу, Н·с.")]
        [SerializeField] private float _returnImpulse = 5f;

        [Header("Destruction")]
        [Tooltip("Когда тело падает трупом, а когда разлетается осколками; потолки пулов.")]
        [SerializeField] private KineticDebrisSettings _debris = new KineticDebrisSettings();

        [Header("Juice")]
        [Tooltip("Вес ударов: тряска, хит-стоп, вспышка краёв, замедление финала, Bloom.")]
        [SerializeField] private KineticJuiceSettings _juice = new KineticJuiceSettings();

        [Header("Camera")]
        [Tooltip("Наклон камеры от горизонта, градусы: как в рефе — почти сверху.")]
        [Range(30f, 89f)] [SerializeField] private float _cameraPitch = 72f;

        [Tooltip("Поле зрения по вертикали, градусы: узкое — меньше перспективы, толпа читается ровным ковром.")]
        [Range(10f, 60f)] [SerializeField] private float _cameraFov = 30f;

        [Tooltip("Расстояние камеры до якоря при зуме 1, м. Стартовый зум стенд подбирает по ширине армии.")]
        [SerializeField] private float _cameraDistance = 60f;

        [Tooltip("Границы зума колесом мыши.")]
        [SerializeField] private Vector2 _zoomRange = new Vector2(0.3f, 12f);

        [Header("Clock")]
        [SerializeField] private int _maxTicksPerFrameAtX1 = 4;

        public KineticTheme Theme => _theme;
        public Material ShapeMaterial => _shapeMaterial;
        public Material FxMaterial => _fxMaterial;
        public Vector2 HeroSize => _heroSize;
        public float TintVariation => _tintVariation;

        /// <summary>Непрозрачность фигуры в тенях, 0..1.</summary>
        public float ShadowOpacity => _shadowOpacity;
        public int TypeCount => _types.Length;
        public int TierCount => _tiers.Length;
        public int KindCount => _types.Length * _tiers.Length;
        public int[] CountSteps => (int[])_countSteps.Clone();
        public int StartCountStep => _startCountStep;
        public int MaxCount => math.cmax(new int2(_countSteps[_countSteps.Length - 1], 1));
        public uint Seed => _seed;
        public KineticDebrisSettings Debris => _debris;
        public KineticJuiceSettings Juice => _juice;
        public float CameraFov => _cameraFov;
        public int DefaultCastModeIndex => _defaultCastMode;
        public float CameraPitch => _cameraPitch;
        public float CameraDistance => _cameraDistance;

        /// <summary>Смещение камеры от якоря при зуме 1: вверх и назад под наклоном <see cref="_cameraPitch"/>.</summary>
        public Vector3 CameraOffset =>
            Quaternion.Euler(_cameraPitch, 0f, 0f) * Vector3.back * _cameraDistance;
        public Vector2 ZoomRange => _zoomRange;
        public int MaxTicksPerFrameAtX1 => _maxTicksPerFrameAtX1;
        public bool StartImmortal => _startImmortal;

        /// <summary>Тип врага по его номеру: порядок типов — порядок весов типов в уровнях игры.</summary>
        public KineticEnemyType TypeAt(int type) => _types[type];

        public KineticEnemyType TypeOf(int kind) => _types[kind / _tiers.Length];
        public int TierOf(int kind) => kind % _tiers.Length;

        /// <summary>Цвет ступени — из темы.</summary>
        public Color TierColor(int tier) => _theme.Tier(tier);

        /// <summary>Во сколько раз фигура ранга крупнее младшей.</summary>
        public float TierSize(int tier) => _tiers[tier].Scale.Size;

        public CrowdParams ToCrowdParams(float tickDuration) => new CrowdParams
        {
            TickDuration = tickDuration,
            SlowDistance = _slowDistance,
            SeparationStiffness = _separationStiffness,
            MaxPushPerTick = _maxPushPerTick,
            MaxNeighbors = _maxNeighbors,
            TurnRate = math.radians(_turnRateDegrees),
            FixedHeading = _fixedHeading,
        };

        public CrowdPhysics ToPhysics() => new CrowdPhysics
        {
            Enabled = true,
            Gravity = _gravity,
            GroundFriction = _groundFriction,
            KnockdownSpeed = _knockdownSpeed,
            DownedSeconds = _downedSeconds,
            StaggerSpeed = _staggerSpeed,
            DominoMinSpeed = _dominoMinSpeed,
            DominoTransfer = _dominoTransfer,
            DominoLift = _dominoLift,
            DominoLoss = _dominoLoss,
            HitHeight = _hitHeight,
            MaxSpeed = _maxSpeed,
            RestSpeed = _restSpeed,
            RecoverSeconds = _recoverSeconds,
            TumbleRate = _tumbleRate,
            SpinRate = _spinRate,
        };

        /// <param name="arenaRadius">Радиус арены: его считает стенд по размеру самой большой армии.</param>
        public KineticRules ToRules(float arenaRadius) => new KineticRules
        {
            ArenaRadius = arenaRadius,
            HeroRadius = _heroRadius,
            HeroSpeed = _heroSpeed,
            OrderCooldown = _orderCooldown,
            OrderPickRadius = _orderPickRadius,
            HeroMaxHp = _heroMaxHp,
            HeroMaxShield = _heroMaxShield,
            ShieldRegen = _shieldRegen,
            HeroMaxMana = _heroMaxMana,
            ManaRegen = _manaRegen,
            DodgeChance = _dodgeChance,
            PunchInterval = _punchInterval,
            PunchReach = _punchReach,
            PunchSpeed = _punchSpeed,
            PunchRange = _punchRange,
            PunchRadius = _punchRadius,
            PunchDamage = _punchDamage,
            PunchImpulse = _punchImpulse,
            PunchLift = _punchLift,
            KineticMinSpeed = _kineticMinSpeed,
            KineticDamagePerSpeed = _kineticDamagePerSpeed,
            KineticDamageCap = _kineticDamageCap,
            KineticDamageSpread = _kineticDamageSpread,
            ShotRadius = _shotRadius,
            ShotHeight = _shotHeight,
            LobRadius = _lobRadius,
            LobArc = _lobArc,
            Squads = new KineticSquadRules
            {
                MaxVolleys = _maxVolleys,
                VolleySpread = _volleySpread,
                SignalCrouch = _signal.x,
                SignalSwell = _signal.y,
                SignalThrow = _signal.z,
                RabbleMorale = _morale.x,
                LineMorale = _morale.y,
                LossMorale = _lossMorale,
                ShockPerSquadHp = _shockPerSquadHp,
                ShockDecay = _shockDecay,
                BearerMorale = _bearerMorale,
                RoutMorale = _routShake.x,
                RoutRadius = _routShake.y,
                WaverMorale = _waverMorale,
                WaverIntervalScale = _waverIntervalScale,
                RoutSpeed = _routSpeed,
                AnchorPace = _anchorPace,
                LeadSmoothing = _leadSmoothing,
                FlankAngle = _flankAngle,
                FlankTolerance = _flankTolerance,
                ClimbSpeed = _climbSpeed,
                DiveHitHeight = _diveHitHeight,
            },
            Skills = new KineticSkillRules
            {
                ChargeSeconds = _chargeSeconds,
                FistCooldown = _fistCooldown,
                FistMana = _fistMana,
                FistRange = _fistRange,
                FistSpeed = _fistSpeed,
                FistWidth = _fistWidth,
                FistLength = _fistLength,
                FistHeight = _fistHeight,
                FistDamage = _fistDamage,
                FistImpulse = _fistImpulse,
                FistLift = _fistLift,
                FistChargeBoost = _fistChargeBoost,
                VortexCooldown = _vortexCooldown,
                VortexMana = _vortexMana,
                VortexDuration = _vortexDuration,
                VortexMaxRange = _vortexMaxRange,
                VortexRadius = _vortexRadius,
                VortexCoreRadius = _vortexCoreRadius,
                VortexTopRadius = _vortexTopRadius,
                VortexHeight = _vortexHeight,
                VortexSwirlSpeed = _vortexSwirlSpeed,
                VortexPullSpeed = _vortexPullSpeed,
                VortexRiseSpeed = _vortexRiseSpeed,
                VortexEjectSpeed = _vortexEjectSpeed,
                VortexEjectMinShare = _vortexEjectMinShare,
                DestructionCooldown = _destructionCooldown,
                DestructionMana = _destructionMana,
                DestructionDuration = _destructionDuration,
                DestructionRadius = _destructionRadius,
                NegationCooldown = _negationCooldown,
                NegationMana = _negationMana,
                NegationRadius = _negationRadius,
                NegationPullMin = _negationPull.x,
                NegationPullMax = _negationPull.y,
                NegationPullRamp = _negationPullRamp,
                NegationMaxHold = _negationMaxHold,
                NegationWindow = _negationWindow,
                NegationCastTime = _negationCastTime,
                NegationPushSpeed = _negationPushSpeed,
                NegationDamage = _negationDamage,
                NegationImpulse = _negationImpulse,
                NegationLift = _negationLift,
                NegationHoverRadius = _negationHoverRadius,
                DashCooldown = _dashCooldown,
                DashMana = _dashMana,
                DashMinDistance = _dashDistance.x,
                DashMaxDistance = _dashDistance.y,
                DashSpeed = _dashSpeed,
                DashWidth = _dashWidth,
                DashDamage = _dashDamage,
                DashImpulse = _dashImpulse,
                DashLift = _dashLift,
                ImpaleCooldown = _impaleCooldown,
                ImpaleMana = _impaleMana,
                ImpaleCastTime = _impaleCastTime,
                ImpaleAngle = _impaleAngle,
                ImpaleRange = _impaleRange,
                ImpaleMinHeight = _impaleMinHeight,
                ImpaleDamage = _impaleDamage,
                ImpaleHang = _impaleHang,
                CollapseCooldown = _collapseCooldown,
                CollapseMana = _collapseMana,
                CollapseSize = _collapseSize,
                CollapseMaxRange = _collapseMaxRange,
                CollapseSlowSeconds = _collapseSlow.x,
                CollapseSlow = _collapseSlow.y,
                CollapseSlowDamage = _collapseSlow.z,
                CollapseCrushSeconds = _collapseCrush.x,
                CollapseCrush = _collapseCrush.y,
                CollapseCrushDamage = _collapseCrush.z,
                CollapseSlamSpeed = _collapseSlamSpeed,
                ShiftCooldown = _shiftCooldown,
                ShiftMana = _shiftMana,
                ShiftDuration = _shiftDuration,
                ShiftRadius = _shiftRadius,
                ShiftMaxRange = _shiftMaxRange,
                ShiftSpeed = _shiftSpeed,
                SlashCooldown = _slashCooldown,
                SlashMana = _slashMana,
                SlashBlock = _slashBlock,
                SlashHold = _slashHold,
                SlashAngle = _slashAngle,
                SlashRange = _slashRange,
                SlashSpeed = _slashSpeed,
                SlashDamage = _slashDamage,
                SlashDamagePerTaken = _slashDamagePerTaken,
                SlashImpulse = _slashImpulse,
                SlashImpulsePerTaken = _slashImpulsePerTaken,
                SlashMaxImpulse = _slashMaxImpulse,
                SlashLift = _slashLift,
                BulletCooldown = _bulletCooldown,
                BulletMana = _bulletMana,
                BulletGrabRadius = _bulletGrabRadius,
                BulletMaxRange = _bulletMaxRange,
                BulletHover = _bulletHover,
                BulletSpeed = _bulletSpeed,
                BulletRange = _bulletRange,
                BulletHalfWidth = _bulletHalfWidth,
                BulletDamage = _bulletDamage,
                BulletDamagePerBody = _bulletDamagePerBody,
                BulletImpulse = _bulletImpulse,
                BulletSideImpulse = _bulletSideImpulse,
                StasisCooldown = _stasisCooldown,
                StasisMana = _stasisMana,
                StasisDuration = _stasisDuration,
                StasisRadius = _stasisRadius,
                StasisMaxRange = _stasisMaxRange,
                StasisMultiplier = _stasisMultiplier,
                ReturnSpeed = _returnSpeed,
                ReturnRange = _returnRange,
                ReturnDamageMultiplier = _returnDamageMultiplier,
                ReturnImpulse = _returnImpulse,
            },
        };

        public ArmyFormation ToFormation() => new ArmyFormation
        {
            Spacing = _formationSpacing,
            FrontDistance = _frontDistance,
            RegimentGap = _regimentGap,
            BackLineGap = _backLineGap,
            Aspect = _formationAspect,
        };

        /// <summary>Как ходит каждый вид толпы: ранг меняет тело, но не походку.</summary>
        public CrowdKind[] ToKinds()
        {
            var kinds = new CrowdKind[KindCount];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = TypeOf(i).ToKind(_tiers[TierOf(i)].Scale);
            return kinds;
        }

        /// <summary>Как бьёт каждый вид толпы: ранг растит статы типа.</summary>
        public KineticEnemyStats[] ToStats()
        {
            var stats = new KineticEnemyStats[KindCount];
            for (int i = 0; i < stats.Length; i++) stats[i] = TypeOf(i).ToStats(_tiers[TierOf(i)].Scale);
            return stats;
        }

        /// <summary>Состав армии из <paramref name="total"/> фигур: доли типов × доли ступеней, остаток — первому виду.</summary>
        public ArmyRank[] ToRanks(int total)
        {
            float typeSum = 0f, tierSum = 0f;
            foreach (KineticEnemyType type in _types) typeSum += type.Share;
            foreach (KineticTier tier in _tiers) tierSum += tier.Share;

            var ranks = new ArmyRank[KindCount];
            int placed = 0;
            for (int kind = 0; kind < ranks.Length; kind++)
            {
                KineticEnemyType type = TypeOf(kind);
                float share = type.Share / typeSum * (_tiers[TierOf(kind)].Share / tierSum);
                int count = (int)math.floor(total * share);
                ranks[kind] = type.ToRank(kind, count);
                placed += count;
            }

            ranks[0].Count += total - placed;
            return ranks;
        }

        /// <summary>Бросает, если конфиг собран неверно. Пустая ссылка или битое число — баг авторинга, фолбэка нет.</summary>
        public void Validate()
        {
            if (_theme == null) throw new InvalidOperationException($"{name}: theme is not assigned.");
            if (_shapeMaterial == null || !_shapeMaterial.enableInstancing)
                throw new InvalidOperationException($"{name}: shape material is missing or has no GPU instancing.");
            if (_fxMaterial == null || !_fxMaterial.enableInstancing)
                throw new InvalidOperationException($"{name}: fx material is missing or has no GPU instancing.");
            if (_types == null || _types.Length == 0) throw new InvalidOperationException($"{name}: no enemy types.");
            if (_tiers == null || _tiers.Length == 0) throw new InvalidOperationException($"{name}: no tiers.");
            for (int i = 0; i < _types.Length; i++)
            {
                if (_types[i] == null) throw new InvalidOperationException($"{name}: enemy type {i} is empty.");
                if (!(_types[i].Share > 0f)) throw new InvalidOperationException($"{name}: enemy type {i} needs a positive share.");
                if (_types[i].SquadSize <= 0) throw new InvalidOperationException($"{name}: enemy type {i} needs a positive squad size.");
            }

            foreach (KineticTier tier in _tiers)
            {
                KineticRankScale scale = tier?.Scale ?? default;
                if (tier == null || !(tier.Share >= 0f) || !(scale.Hp > 0f) || !(scale.Size > 0f) || !(scale.Mass > 0f) || !(scale.Damage >= 0f))
                    throw new InvalidOperationException($"{name}: a tier has a broken share or rank multiplier.");
            }

            _theme.Validate(_tiers.Length);
            if (_countSteps == null || _countSteps.Length == 0) throw new InvalidOperationException($"{name}: no count steps.");
            if (_startCountStep < 0 || _startCountStep >= _countSteps.Length)
                throw new InvalidOperationException($"{name}: start count step {_startCountStep} is out of {_countSteps.Length}.");
            if (_seed == 0) throw new InvalidOperationException($"{name}: seed must be non-zero.");
            if (!(_zoomRange.x > 0f && _zoomRange.y >= _zoomRange.x)) throw new InvalidOperationException($"{name}: broken zoom range.");
            if (_maxTicksPerFrameAtX1 <= 0) throw new InvalidOperationException($"{name}: max ticks per frame must be positive.");

            if (_debris == null) throw new InvalidOperationException($"{name}: destruction settings are missing.");
            _debris.Validate();
            if (_juice == null) throw new InvalidOperationException($"{name}: juice settings are missing.");
            _juice.Validate();
            ToFormation().Validate();
            ToPhysics().Validate();
            ToRules(100f).Validate();
            foreach (CrowdKind kind in ToKinds()) kind.Validate(0);
            KineticEnemyStats[] stats = ToStats();
            for (int i = 0; i < stats.Length; i++) stats[i].Validate(i);
        }
    }
}
