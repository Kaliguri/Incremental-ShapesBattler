using System;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>
    /// Сословие — роль отряда в армии (ГД-решение 2026-11-26/2): от него мораль и знамя. Значения уходят в конфиги:
    /// только дописываются в конец.
    /// </summary>
    public enum SquadEstate : byte
    {
        /// <summary>Сброд: сотни, простой знаменосец, бежит легко.</summary>
        Rabble = 0,

        /// <summary>Линия: десятки, держится.</summary>
        Line = 1,

        /// <summary>Элита: 4/8/16, не бежит.</summary>
        Elite = 2,
    }

    /// <summary>Каков отряд сейчас по морали.</summary>
    public enum SquadState : byte
    {
        /// <summary>Стоит: идёт и бьёт как обычно.</summary>
        Steady = 0,

        /// <summary>Колеблется: не идёт вперёд и стреляет вдвое реже.</summary>
        Wavering = 1,

        /// <summary>Бежит к краю арены, не стреляет; обратно не собирается.</summary>
        Routing = 2,
    }

    /// <summary>
    /// Отряд — единица поведения врагов (ГД-решение 2026-11-26/2): однородный по типу и рангу, решения раз на отряд,
    /// каждый боец держит своё место в строю. Лежит массивом рядом с толпой; боец знает номер своего отряда.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Враги». Строй — блок рядов за <see cref="Anchor"/>:
    /// место <c>k</c> — ряд <c>k / Columns</c>, колонка <c>k % Columns</c>, последний ряд центрирован. Убитые оставляют
    /// дыры, и задние места переезжают в них: занятые места всегда <c>0..Alive-1</c>.
    /// </remarks>
    public struct KineticSquad
    {
        /// <summary>Вид толпы бойцов: тип × ступень.</summary>
        public int Kind;

        /// <summary>Середина переднего ряда, м.</summary>
        public float2 Anchor;

        /// <summary>Куда смотрит строй: единичный вектор к герою.</summary>
        public float2 Facing;

        /// <summary>Мест в ряду.</summary>
        public int Columns;

        /// <summary>Шаг между местами, м.</summary>
        public float Spacing;

        /// <summary>Сколько бойцов встало в строй.</summary>
        public int Size;

        /// <summary>Где в общей таблице мест начинаются места отряда.</summary>
        public int SlotStart;

        /// <summary>Сколько живых на прошлом тике: разница с нынешним — потери.</summary>
        public int Alive;

        /// <summary>Средняя точка живых бойцов на ногах, м: строй не уходит от отставших.</summary>
        public float2 Centroid;

        /// <summary>Постоянная часть морали: стартовая минус потери и знаменосец.</summary>
        public float Morale;

        /// <summary>Шок от недавнего урона: вычитается из морали и гаснет со временем.</summary>
        public float Shock;

        public SquadState State;

        /// <summary>Секунд до готовности залпа; ниже нуля — сколько отряд ждёт очереди.</summary>
        public float VolleyCooldown;

        /// <summary>Секунд с начала идущего залпа; меньше нуля — залпа нет.</summary>
        public float VolleyClock;

        /// <summary>Сколько залпов отряд начал: от номера зависит сдвиг бойцов в залпе.</summary>
        public uint Volleys;

        /// <summary>Id знаменосца; ноль — знамени нет или оно пало.</summary>
        public uint BearerId;

        /// <summary>Кава: угол точки во фланге вокруг героя, рад; к ней строй заходит дугой перед тараном.</summary>
        public float FlankAngle;

        /// <summary>Кава: точка во фланге выбрана; сбрасывается после тарана — следующий заход с другого фланга.</summary>
        public bool HasFlank;

        /// <summary>Отряд готов начать залп: у кавы — стоит во фланге; у остальных — всегда.</summary>
        public bool Ready;

        /// <summary>Хоть один боец в рывке: у кавы строй едет за бойцами, а не бойцы за строем.</summary>
        public bool Rushing;

        /// <summary>Тени: отряд подошёл к герою и проявился; обратно в тени не уходит.</summary>
        public bool Revealed;

        /// <summary>Сколько бойцов погибло в своём пике с прошлого тика: такие потери мораль не бьют.</summary>
        public int Sacrificed;

        /// <summary>Мораль с шоком: по ней отряд колеблется и бежит.</summary>
        public float Effective => Morale - Shock;
    }

    /// <summary>
    /// Числа отрядов, залпов, сигнала атаки и морали (ГД-решение 2026-11-26/2). Значения приходят из конфига.
    /// </summary>
    public struct KineticSquadRules
    {
        /// <summary>Сколько залпов идёт одновременно на всю армию — «K».</summary>
        public int MaxVolleys;

        /// <summary>Сдвиг бойцов в залпе: каждый начинает сигнал в случайный миг от 0 до этого, с.</summary>
        public float VolleySpread;

        /// <summary>Сигнал, фаза 1: присел — сжатие и заряд, с.</summary>
        public float SignalCrouch;

        /// <summary>Сигнал, фаза 2: снаряд набухает над фигурой, с. Снаряд вылетает в конце фазы.</summary>
        public float SignalSwell;

        /// <summary>Сигнал, фаза 3: бросок — вытяжка фигуры после выстрела, с.</summary>
        public float SignalThrow;

        /// <summary>Стартовая мораль сброда.</summary>
        public float RabbleMorale;

        /// <summary>Стартовая мораль линии.</summary>
        public float LineMorale;

        /// <summary>Сколько морали стоит гибель всего отряда; потеря доли бойцов — та же доля этого числа.</summary>
        public float LossMorale;

        /// <summary>Шок за урон, равный полному HP отряда; меньший урон — доля этого числа.</summary>
        public float ShockPerSquadHp;

        /// <summary>Сколько шока гаснет в секунду.</summary>
        public float ShockDecay;

        /// <summary>Сколько морали стоит смерть знаменосца.</summary>
        public float BearerMorale;

        /// <summary>Сколько морали стоит бегство соседнего отряда — так бегство идёт цепочкой.</summary>
        public float RoutMorale;

        /// <summary>В каком радиусе от побежавшего отряда соседи теряют мораль, м.</summary>
        public float RoutRadius;

        /// <summary>Ниже этой морали отряд колеблется.</summary>
        public float WaverMorale;

        /// <summary>Во сколько раз реже стреляет колеблющийся отряд.</summary>
        public float WaverIntervalScale;

        /// <summary>Во сколько раз быстрее своего хода бегут бегущие.</summary>
        public float RoutSpeed;

        /// <summary>Доля хода бойца, с которой идёт строй: бойцы успевают за своими местами.</summary>
        public float AnchorPace;

        /// <summary>За сколько секунд сглаживается скорость шага героя, по которой враги берут упреждение.</summary>
        public float LeadSmoothing;

        /// <summary>Кава: на сколько градусов от линии «герой — отряд» лежит точка во фланге, откуда идёт таран.</summary>
        public float FlankAngle;

        /// <summary>Кава: в скольких градусах от точки во фланге отряд считает, что встал, и может таранить.</summary>
        public float FlankTolerance;

        /// <summary>Летуны: с какой скоростью набирают высоту, м/с.</summary>
        public float ClimbSpeed;

        /// <summary>Ныряльщик бьёт героя, только опустившись ниже этой высоты, м: над головой он пролетает.</summary>
        public float DiveHitHeight;

        /// <summary>Полная длина сигнала: от приседа до конца броска, с.</summary>
        public float SignalSeconds => SignalCrouch + SignalSwell + SignalThrow;

        /// <summary>Стартовая мораль сословия; у элиты она бесконечна — элита не бежит.</summary>
        public float MoraleOf(SquadEstate estate) => estate switch
        {
            SquadEstate.Rabble => RabbleMorale,
            SquadEstate.Line => LineMorale,
            _ => float.PositiveInfinity,
        };

        /// <summary>Бросает, если из чисел не собираются отряды. Отказ — ошибка конфига.</summary>
        public void Validate()
        {
            if (MaxVolleys <= 0) throw new ArgumentException($"{nameof(MaxVolleys)} must be positive, got {MaxVolleys}.");
            NonNegative(VolleySpread, nameof(VolleySpread));
            NonNegative(SignalCrouch, nameof(SignalCrouch));
            NonNegative(SignalSwell, nameof(SignalSwell));
            NonNegative(SignalThrow, nameof(SignalThrow));
            if (!(SignalCrouch + SignalSwell > 0f)) throw new ArgumentException("The attack signal must last before the shot.");
            Positive(RabbleMorale, nameof(RabbleMorale));
            Positive(LineMorale, nameof(LineMorale));
            NonNegative(LossMorale, nameof(LossMorale));
            NonNegative(ShockPerSquadHp, nameof(ShockPerSquadHp));
            NonNegative(ShockDecay, nameof(ShockDecay));
            NonNegative(BearerMorale, nameof(BearerMorale));
            NonNegative(RoutMorale, nameof(RoutMorale));
            NonNegative(RoutRadius, nameof(RoutRadius));
            NonNegative(WaverMorale, nameof(WaverMorale));
            if (!(WaverIntervalScale >= 1f)) throw new ArgumentException($"{nameof(WaverIntervalScale)} must be at least 1, got {WaverIntervalScale}.");
            Positive(RoutSpeed, nameof(RoutSpeed));
            if (!(AnchorPace > 0f && AnchorPace <= 1f)) throw new ArgumentException($"{nameof(AnchorPace)} must be in (0, 1], got {AnchorPace}.");
            Positive(LeadSmoothing, nameof(LeadSmoothing));
            if (!(FlankAngle >= 0f && FlankAngle <= 180f)) throw new ArgumentException($"{nameof(FlankAngle)} must be in [0, 180], got {FlankAngle}.");
            Positive(FlankTolerance, nameof(FlankTolerance));
            Positive(ClimbSpeed, nameof(ClimbSpeed));
            Positive(DiveHitHeight, nameof(DiveHitHeight));
        }

        private static void Positive(float value, string name)
        {
            if (!(value > 0f)) throw new ArgumentException($"{name} must be positive, got {value}.");
        }

        private static void NonNegative(float value, string name)
        {
            if (!(value >= 0f)) throw new ArgumentException($"{name} must be non-negative, got {value}.");
        }
    }

    /// <summary>Отряд в плане расстановки: какие фигуры его и где стоит его строй.</summary>
    public struct SquadPlan
    {
        /// <summary>Вид толпы бойцов.</summary>
        public int Kind;

        /// <summary>Первая фигура отряда в массиве расстановки; фигуры отряда идут подряд по местам.</summary>
        public int Start;

        /// <summary>Сколько фигур.</summary>
        public int Count;

        /// <summary>Мест в ряду.</summary>
        public int Columns;

        /// <summary>Шаг между местами, м.</summary>
        public float Spacing;

        /// <summary>Середина переднего ряда, м.</summary>
        public float2 Anchor;

        /// <summary>Куда смотрит строй: единичный вектор к герою.</summary>
        public float2 Facing;

        /// <summary>Где на арене место <paramref name="slot"/> строя из <paramref name="alive"/> бойцов.</summary>
        public static float2 SlotPosition(float2 anchor, float2 facing, int columns, float spacing, int slot, int alive)
        {
            int row = slot / columns;
            int column = slot % columns;
            int inRow = math.clamp(alive - row * columns, 1, columns);
            float2 right = new float2(facing.y, -facing.x);
            return anchor + right * ((column - (inRow - 1) * 0.5f) * spacing) - facing * (row * spacing);
        }

        /// <summary>Курс фигуры, смотрящей по <paramref name="facing"/>: 0 — в +Z мира.</summary>
        public static float HeadingOf(float2 facing) => math.atan2(facing.x, facing.y);
    }
}
