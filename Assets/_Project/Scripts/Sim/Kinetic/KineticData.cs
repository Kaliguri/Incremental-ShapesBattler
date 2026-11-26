using System;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Чем враг стреляет. Все атаки — снаряды (ГД-решение 2026-11-23/2).</summary>
    public enum KineticAttack
    {
        /// <summary>Мили: короткий быстрый снаряд в упор.</summary>
        ShortShot = 0,

        /// <summary>Дальник: навесной снаряд в точку упреждения, без доводки в полёте.</summary>
        Lob = 1,

        /// <summary>
        /// Кава: отряд заходит дугой во фланг и таранит строем насквозь (ГД-решение 2026-11-26/4). Бьёт телом, урон —
        /// скорость удара.
        /// </summary>
        Charge = 2,

        /// <summary>Ассасины: подходят в тенях и рывками проходят сквозь героя. Бьют телом, урон — скорость удара.</summary>
        Blink = 3,

        /// <summary>Ныряльщики: держат высоту над героем и пикируют стрелой; после пике погибают. Бьют телом.</summary>
        Dive = 4,
    }

    /// <summary>Свойства вида атаки.</summary>
    public static class KineticAttacks
    {
        /// <summary>
        /// Рывковый: бьёт телом, а не снарядом (ГД-решение 2026-11-26/4) — исключение из «все атаки — снаряды». Разрушение
        /// и аура таких не гасят; ответ — замедления, Стазис, Разрез мщения.
        /// </summary>
        public static bool IsRam(KineticAttack attack) => attack >= KineticAttack.Charge;
    }

    /// <summary>Каким ударом враг получил последний урон: от него показ выбирает, как тело разрушается.</summary>
    public enum KineticHit : byte
    {
        /// <summary>Удар героя в ближнем бою. Кулак разносит.</summary>
        Punch = 0,

        /// <summary>Снаряд, отбитый или возвращённый героем.</summary>
        Shot = 1,

        /// <summary>Режущий удар активки: кулак, рывок, разрез, пуля. Режет.</summary>
        Fist = 2,

        /// <summary>Торнадо, включая падение из него. Торнадо крошит.</summary>
        Vortex = 3,

        /// <summary>Кинетика: приземление или домино.</summary>
        Kinetic = 4,
    }

    /// <summary>
    /// Боевые числа одного вида толпы (тип × ступень). Индекс совпадает с <see cref="Crowd.CrowdAgent.Kind"/>.
    /// Блиттабельная структура: таблица уезжает в Burst-джоб атак.
    /// </summary>
    /// <remarks>Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Кинетик и снаряды».</remarks>
    public struct KineticEnemyStats
    {
        /// <summary>HP вида с учётом ступени.</summary>
        public float MaxHp;

        /// <summary>Масса тела для физики толпы: тяжёлый летит ближе.</summary>
        public float Mass;

        /// <summary>Чем стреляет.</summary>
        public KineticAttack Attack;

        /// <summary>С какой дистанции до героя отряд начинает залп, м.</summary>
        public float AttackRange;

        /// <summary>Секунд между залпами отряда (ГД-решение 2026-11-26/2: залпы редкие).</summary>
        public float AttackInterval;

        /// <summary>Сословие отряда: от него мораль и знамя.</summary>
        public SquadEstate Estate;

        /// <summary>Урон снаряда.</summary>
        public float ShotDamage;

        /// <summary>
        /// Скорость снаряда по земле, м/с — стат класса (ГД-решение 2026-11-26/2). Навес летит столько, сколько нужно на
        /// дистанцию с этой скоростью, а не заданное время (ГД-решение 2026-11-23/18).
        /// </summary>
        public float ShotSpeed;

        /// <summary>Прямой снаряд: сколько метров летит.</summary>
        public float ShotRange;

        /// <summary>Золото за убийство вида с учётом ступени, до множителей уровня и прокачки.</summary>
        public float Gold;

        /// <summary>Рывковый: скорость тарана, рывка или пике, м/с.</summary>
        public float RamSpeed;

        /// <summary>Рывковый: урон телом за каждый м/с скорости удара — урон равен скорости (ГД-решение 2026-11-26/4).</summary>
        public float RamDamage;

        /// <summary>Рывковый: на сколько метров за героя проходит рывок — насквозь, а не до него.</summary>
        public float RamOvershoot;

        /// <summary>Рывковый: сколько бойцов отряда рвутся в одном залпе; ноль — весь отряд.</summary>
        public int RamBatch;

        /// <summary>Ширина переднего угла, в котором работают броня и щит, градусы.</summary>
        public float FrontArc;

        /// <summary>Доля урона, которую режет броня спереди, 0..1: у кавы 0,5.</summary>
        public float FrontCut;

        /// <summary>Прочность щита младшего ранга: принимает урон спереди, пока не разрушится; ноль — щита нет.</summary>
        public float ShieldHp;

        /// <summary>Тени: дальше этой дистанции от героя отряд невидим и неуязвим, м; ноль — теней нет.</summary>
        public float ShadowRange;

        /// <summary>Летун: высота полёта, м; ноль — ходит по земле.</summary>
        public float Altitude;

        /// <summary>Бросает, если из чисел не собирается рабочий враг.</summary>
        public void Validate(int index)
        {
            if (!(MaxHp > 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(MaxHp)} must be positive, got {MaxHp}.");
            if (!(Mass > 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(Mass)} must be positive, got {Mass}.");
            if (!(AttackRange > 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(AttackRange)} must be positive, got {AttackRange}.");
            if (!(AttackInterval > 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(AttackInterval)} must be positive, got {AttackInterval}.");
            if (!(ShotDamage >= 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(ShotDamage)} must be non-negative, got {ShotDamage}.");
            if (!(Gold >= 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(Gold)} must be non-negative, got {Gold}.");
            if (!(ShotSpeed > 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(ShotSpeed)} must be positive, got {ShotSpeed}.");
            if (Attack == KineticAttack.ShortShot && !(ShotRange > 0f))
                throw new ArgumentException($"Enemy kind {index}: a short shot needs a positive {nameof(ShotRange)}.");
            if (KineticAttacks.IsRam(Attack) && !(RamSpeed > 0f && RamDamage >= 0f && RamOvershoot >= 0f && RamBatch >= 0))
                throw new ArgumentException($"Enemy kind {index}: a ram needs a positive {nameof(RamSpeed)} and non-negative damage, overshoot and batch.");
            if (Attack == KineticAttack.Dive && !(Altitude > 0f))
                throw new ArgumentException($"Enemy kind {index}: a diver needs a positive {nameof(Altitude)}.");
            if (!(Altitude >= 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(Altitude)} must be non-negative, got {Altitude}.");
            if (!(FrontArc >= 0f && FrontArc <= 360f)) throw new ArgumentException($"Enemy kind {index}: {nameof(FrontArc)} must be in [0, 360], got {FrontArc}.");
            if (!(FrontCut >= 0f && FrontCut <= 1f)) throw new ArgumentException($"Enemy kind {index}: {nameof(FrontCut)} must be in [0, 1], got {FrontCut}.");
            if (!(ShieldHp >= 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(ShieldHp)} must be non-negative, got {ShieldHp}.");
            if (!(ShadowRange >= 0f)) throw new ArgumentException($"Enemy kind {index}: {nameof(ShadowRange)} must be non-negative, got {ShadowRange}.");
        }
    }

    /// <summary>Боевое состояние одного врага; лежит по тем же индексам, что и толпа.</summary>
    public struct KineticEnemy
    {
        /// <summary>Стабильный id на бой, с единицы: по нему снаряд находит отправителя.</summary>
        public uint Id;

        /// <summary>Сколько HP осталось; ноль и ниже — убит, уйдёт в конце тика.</summary>
        public float Hp;

        /// <summary>Номер отряда в <see cref="KineticSim.Squads"/>.</summary>
        public int Squad;

        /// <summary>Место в строю отряда; занятые места — <c>0..Alive-1</c>.</summary>
        public int Slot;

        /// <summary>
        /// Секунд с начала сигнала атаки (присел → набухает → бросок, ГД-решение 2026-11-26/2); меньше нуля — сигнала нет.
        /// Снаряд вылетает, когда сигнал проходит присед и набухание.
        /// </summary>
        public float Signal;

        /// <summary>В идущем залпе боец уже выстрелил или потерял выстрел — второй раз не начинает.</summary>
        public bool Volleyed;

        /// <summary>HP на прошлом тике: разница — урон, от которого у отряда шок.</summary>
        public float LastHp;

        /// <summary>Отряд бойца побежал, и боец уже засчитан убитым с золотом; убьют или уйдёт за край — второй раз не платит.</summary>
        public bool Routed;

        /// <summary>Каким ударом получен последний урон.</summary>
        public KineticHit LastHit;

        /// <summary>Скорость, которую дал последний удар, м/с: с ней тело разлетается в показе.</summary>
        public float2 LastImpulse;

        /// <summary>
        /// Id последнего сметающего удара, задевшего врага (брусок кулака, рывок, фронт волны, полумесяц, пуля): один
        /// удар бьёт врага один раз. Счётчик id общий у всех таких ударов.
        /// </summary>
        public uint WaveStamp;

        /// <summary>Секунд до конца вспышки попадания: показ белит фигуру, пока она идёт.</summary>
        public float HitFlash;

        /// <summary>Торнадо уже выкинуло тело: до того как оно встанет, воронка его не подхватывает снова.</summary>
        public bool VortexEjected;

        /// <summary>Сколько секунд сима тело ещё держит навык (подвес Пронзания, хватка Пули); ноль — не держит.</summary>
        public float HoldLeft;

        /// <summary>Тело держат на этом тике — заморозка, подвес или хватка: не стреляет и сигнал теряет.</summary>
        public bool Held;

        /// <summary>Сфера Стазиса, в которой тело заморожено; ноль — не в стазисе.</summary>
        public uint StasisId;

        /// <summary>Урон, накопленный в стазисе с множителем: ляжет разом, когда сфера отпустит.</summary>
        public float StoredDamage;

        /// <summary>Кучка Пули, в которую тело схвачено; ноль — не схвачено. Своя пуля его не бьёт.</summary>
        public uint BulletId;

        /// <summary>Сколько прочности осталось у щита; ноль — щита нет или он разрушен.</summary>
        public float Shield;

        /// <summary>В тенях: невидим, неуязвим и не цель для навыков, пока отряд не подошёл (ГД-решение 2026-11-26/4).</summary>
        public bool Hidden;

        /// <summary>Рывковый: секунд рывка осталось; ноль — не рвётся.</summary>
        public float RushLeft;

        /// <summary>Рывковый: куда идёт рывок — точка за героем, м.</summary>
        public float2 RushTarget;

        /// <summary>Рывковый: этот рывок уже ударил героя — один рывок бьёт раз.</summary>
        public bool RushHit;

        /// <summary>Позиция на прошлом тике: по ней скорость удара телом и отрезок, которым тело прошло сквозь героя.</summary>
        public float2 LastPosition;

        /// <summary>Высота на прошлом тике, м: вертикальная часть скорости пике.</summary>
        public float LastHeight;
    }

    /// <summary>Герой кинетика на арене.</summary>
    public struct KineticHero
    {
        public float2 Position;
        public float2 PreviousPosition;

        /// <summary>Куда смотрит: единичный вектор на плоскости.</summary>
        public float2 Facing;

        /// <summary>Крайний ресурс: тратится, только когда щит пуст, и сам не восстанавливается.</summary>
        public float Hp;

        /// <summary>Маг-щит — основное HP героя: принимает урон первым и всё время быстро перезаряжается.</summary>
        public float Shield;

        /// <summary>Мана: навыки тратят её вместе с откатом; копится сама.</summary>
        public float Mana;

        /// <summary>Секунд до следующего удара.</summary>
        public float PunchCooldown;

        /// <summary>Чем занят по приказу ПКМ; без приказа идёт к ближайшим.</summary>
        public HeroOrder Order;

        /// <summary>Куда идёт по приказу <see cref="HeroOrder.Move"/>.</summary>
        public float2 OrderPoint;

        /// <summary>Индекс толпы цели приказа <see cref="HeroOrder.Attack"/>; −1 — цели нет.</summary>
        public int OrderTarget;

        /// <summary>Секунд до следующего приказа.</summary>
        public float OrderCooldown;

        /// <summary>
        /// Сглаженная скорость шага, м/с: по ней враги берут упреждение (ГД-решение 2026-11-26/2). Рывок в неё не входит.
        /// </summary>
        public float2 WalkVelocity;

        /// <summary>Жив ли. Бессмертный не умирает: HP не опускается ниже единицы.</summary>
        public bool Alive => Hp > 0f;
    }

    /// <summary>Приказ ПКМ, которым занят герой (ГД-решения 2026-11-25/4–/6).</summary>
    public enum HeroOrder : byte
    {
        /// <summary>Приказа нет: герой сам идёт к ближайшим и бьёт АА.</summary>
        None = 0,

        /// <summary>Идёт в точку и по пути бьёт АА ближайших; в точке приказ кончается.</summary>
        Move = 1,

        /// <summary>Идёт к выбранному врагу и бьёт его; со смертью цели приказ кончается.</summary>
        Attack = 2,
    }

    /// <summary>Чей снаряд и как летит.</summary>
    public enum ShotKind : byte
    {
        /// <summary>Удар героя: короткий прямой снаряд.</summary>
        Punch = 0,

        /// <summary>Короткий прямой снаряд мили-врага.</summary>
        Short = 1,

        /// <summary>Навесной снаряд дальника.</summary>
        Lob = 2,

        /// <summary>
        /// Снаряд, который ведёт врага <see cref="KineticShot.TargetId"/> и бьёт только его. Сейчас навыки так не стреляют:
        /// член держит номер для будущих наводящихся снарядов.
        /// </summary>
        Returned = 3,

        /// <summary>Снаряд, отбитый навыком героя (кулак, Волна, разрядка Стазиса): бьёт первого врага на пути.</summary>
        Reflected = 4,

        /// <summary>Снаряд, выкинутый торнадо: падает дугой с высоты и бьёт всех в радиусе точки падения.</summary>
        Flung = 5,

        /// <summary>Снаряд, притянутый Волной отрицания: висит вокруг героя, пока толчок его не отправит.</summary>
        Gathered = 6,
    }

    /// <summary>
    /// Чем снаряд выглядит. Задаётся при выстреле и не меняется: отбитый, отражённый или возвращённый снаряд
    /// остаётся той же фигурой, меняется только сторона (ГД-решение 2026-11-23/16). Пока у всех одна форма — стрела
    /// (ГД-решение 2026-11-23/17); остальные фигуры ждут, когда снаряды разойдутся по виду.
    /// </summary>
    public enum ShotShape : byte
    {
        /// <summary>Удар героя — кубик.</summary>
        Cube = 0,

        /// <summary>Плевок ближника — мелкий ромбик.</summary>
        Diamond = 1,

        /// <summary>Стрела лучника — тонкая игла носом по полёту.</summary>
        Arrow = 2,
    }

    /// <summary>Один снаряд в полёте. Высоту сим ведёт сам: показ только рисует.</summary>
    public struct KineticShot
    {
        public ShotKind Kind;

        /// <summary>Фигура снаряда: с ней он вылетел и с ней долетит, чей бы он ни стал.</summary>
        public ShotShape Shape;

        /// <summary>Летит в героя; иначе — во врагов.</summary>
        public bool Hostile;

        public float2 Position;
        public float2 PreviousPosition;
        public float Height;
        public float PreviousHeight;

        /// <summary>Прямой полёт: скорость по плоскости, м/с.</summary>
        public float2 Velocity;

        /// <summary>Прямой полёт: сколько метров осталось.</summary>
        public float RangeLeft;

        /// <summary>Навес: откуда и куда.</summary>
        public float2 Origin, Target;

        /// <summary>Навес: секунд в полёте и всего.</summary>
        public float Elapsed, Duration;

        /// <summary>Радиус попадания, м.</summary>
        public float Radius;

        public float Damage;

        /// <summary>Толчок по попаданию во врага, Н·с, по направлению полёта; и вверх.</summary>
        public float Impulse, Lift;

        /// <summary>Id врага-отправителя; ноль — снаряд героя.</summary>
        public uint SenderId;

        /// <summary>Откуда выпущен: сюда возвращается снаряд, если отправителя уже нет.</summary>
        public float2 SenderOrigin;

        /// <summary>Возвращённый снаряд ведёт этого врага и бьёт только его; ноль — не ведёт никого.</summary>
        public uint TargetId;

        /// <summary>Бросок уклонения по этому снаряду уже был.</summary>
        public bool DodgeRolled;

        /// <summary>Навес: высота, с которой начинается дуга. Ноль — с земли; выкинутый торнадо — с высоты выброса.</summary>
        public float StartHeight;

        /// <summary>Навес: высота верхушки дуги над прямой от старта к точке падения, м.</summary>
        public float Apex;

        /// <summary>Торнадо, которое крутит снаряд; ноль — не крутит.</summary>
        public uint TornadoId;

        /// <summary>В торнадо: угол на окружности воронки, рад.</summary>
        public float Orbit;

        /// <summary>В торнадо: на какой высоте снаряд выкинет.</summary>
        public float EjectHeight;

        /// <summary>Сфера Стазиса, в которой снаряд заморожен; ноль — летит.</summary>
        public uint StasisId;
    }

    /// <summary>Что случилось на тике — для показа, звука и HUD.</summary>
    public enum KineticEventKind : byte
    {
        /// <summary>Враг убит: <see cref="KineticEvent.Direction"/> — скорость удара, <see cref="KineticEvent.Value"/> — перебор урона в долях HP.</summary>
        Kill = 0,

        /// <summary>Герой получил урон: <see cref="KineticEvent.Value"/> — сколько.</summary>
        HeroHit = 1,

        /// <summary>Герой уклонился от снаряда: <see cref="KineticEvent.Direction"/> — откуда летел.</summary>
        Dodge = 2,

        /// <summary>Герой ударил: <see cref="KineticEvent.Direction"/> — куда.</summary>
        Punch = 3,

        /// <summary>Снаряд попал во врага.</summary>
        ShotHit = 4,

        /// <summary>Навесной снаряд упал.</summary>
        LobImpact = 5,

        /// <summary>Враг выстрелил: <see cref="KineticEvent.Direction"/> — куда, <see cref="KineticEvent.Value"/> — чем.</summary>
        EnemyShot = 6,

        /// <summary>Кулак: <see cref="KineticEvent.Direction"/> — куда, <see cref="KineticEvent.Value"/> — дальность.</summary>
        EnergyFist = 7,

        /// <summary>Торнадо встало: <see cref="KineticEvent.Value"/> — радиус.</summary>
        Tornado = 8,

        /// <summary>Разрушение включено: <see cref="KineticEvent.Value"/> — радиус.</summary>
        Destruction = 9,

        /// <summary>Снаряд отбит навыком и полетел во врагов.</summary>
        Reflect = 10,

        /// <summary>Снаряд погашен Разрушением.</summary>
        ShotDestroyed = 11,

        /// <summary>Волна отрицания начала тянуть: <see cref="KineticEvent.Value"/> — радиус.</summary>
        NegationPull = 12,

        /// <summary>Волна отрицания толкнула: <see cref="KineticEvent.Value"/> — радиус.</summary>
        NegationPush = 13,

        /// <summary>Рывок: <see cref="KineticEvent.Direction"/> — куда, <see cref="KineticEvent.Value"/> — длина.</summary>
        EnergyDash = 14,

        /// <summary>Пронзание ударило конусом: <see cref="KineticEvent.Direction"/> — куда, <see cref="KineticEvent.Value"/> — дальность.</summary>
        Impale = 15,

        /// <summary>Обрушить встало: <see cref="KineticEvent.Value"/> — сторона квадрата.</summary>
        Collapse = 16,

        /// <summary>Обрушить пошло во вторую стадию — бросок вниз.</summary>
        CollapseCrush = 17,

        /// <summary>Сдвиг встал: <see cref="KineticEvent.Direction"/> — куда несёт, <see cref="KineticEvent.Value"/> — радиус.</summary>
        Shift = 18,

        /// <summary>Разрез: блок поднят.</summary>
        SlashGuard = 19,

        /// <summary>Разрез: волна вышла; <see cref="KineticEvent.Direction"/> — куда, <see cref="KineticEvent.Value"/> — урон волны.</summary>
        SlashRelease = 20,

        /// <summary>Пуля схватила кучку: <see cref="KineticEvent.Value"/> — сколько тел.</summary>
        BulletGrab = 21,

        /// <summary>Пуля полетела: <see cref="KineticEvent.Direction"/> — куда.</summary>
        BulletThrow = 22,

        /// <summary>Сфера Стазиса встала: <see cref="KineticEvent.Value"/> — радиус.</summary>
        Stasis = 23,

        /// <summary>Стазис отпустил всё разом.</summary>
        StasisRelease = 24,

        /// <summary>Отряд побежал: <see cref="KineticEvent.Position"/> — его строй, <see cref="KineticEvent.Value"/> — сколько бойцов.</summary>
        SquadRouted = 25,

        /// <summary>Отряд вышел из теней: позиция — его середина, значение — число бойцов.</summary>
        Revealed = 26,

        /// <summary>Щит бойца разрушен: позиция — боец, направление — откуда пришёл удар.</summary>
        ShieldBroken = 27,

        /// <summary>Рывковый ударил героя телом: позиция — герой, направление — ход удара, значение — урон.</summary>
        Rammed = 28,
    }

    /// <summary>
    /// Одно событие боя кинетика. Сим копит их за тик и отдаёт пачкой: кор «толпа — данные» запрещает поштучную
    /// рассылку на сотнях убийств в секунду.
    /// </summary>
    public struct KineticEvent
    {
        public KineticEventKind Kind;

        /// <summary>Точка на плоскости арены.</summary>
        public float2 Position;

        /// <summary>Высота над землёй, м.</summary>
        public float Height;

        /// <summary>Направление или скорость; смысл — по <see cref="Kind"/>.</summary>
        public float2 Direction;

        /// <summary>Число события; смысл — по <see cref="Kind"/>.</summary>
        public float Value;

        /// <summary>Вид толпы для убийства; иначе −1.</summary>
        public int EnemyKind;

        /// <summary>Тип удара для убийства.</summary>
        public KineticHit Hit;

        /// <summary>Золото за убийство с множителями уровня и прокачки; иначе ноль.</summary>
        public float Gold;
    }
}
