namespace ShapesBattler.Content
{
    /// <summary>
    /// Какую величину героя двигает узел дерева. Значение уровня узла читается по правилу его стата.
    /// </summary>
    /// <remarks>
    /// Члены 1–30 — статы мага первой цели. Маг снят в фазе 8 (ГД-решение 2026-11-23/2); их номера заняты навсегда,
    /// а читаются из них только общие: HP, уклонение и золото. Бой кинетика их остальные не знает — узел с таким статом
    /// ловит <c>Meta/LoadoutBuilder</c>.
    /// Словарь усилений — карточка <c>gdd/30-spells/spells.md</c>, узлы — <c>gdd/40-progression/upgrade-tree.md</c>.
    /// Значения уходят в ассет конфига прокачки: члены только дописываются в конец.
    /// </remarks>
    public enum UpgradeStat
    {
        /// <summary>Корень дерева: ничего не двигает, есть сразу.</summary>
        None = 0,

        /// <summary>Урон фаербола, прибавка за уровень.</summary>
        FireballDamage = 1,

        /// <summary>Темп фаербола: каждый уровень умножает кулдаун на (1 − значение).</summary>
        FireballCooldown = 2,

        /// <summary>Наибольшее HP, прибавка за уровень.</summary>
        MaxHp = 3,

        /// <summary>Шанс уклонения, прибавка доли 0..1 за уровень.</summary>
        DodgeChance = 4,

        /// <summary>Длина рывка уклонения, прибавка метров за уровень.</summary>
        DashDistance = 5,

        /// <summary>Ответный выстрел: включается первым уровнем, значение не читается.</summary>
        CounterShot = 6,

        /// <summary>Золото за убийство: прибавка доли к множителю за уровень.</summary>
        KillGold = 7,

        /// <summary>Плата за попытку: прибавка золота за уровень.</summary>
        AttemptGold = 8,

        /// <summary>Пробитие фаербола: прибавка целей за уровень.</summary>
        FireballPierce = 9,

        /// <summary>Взрыв фаербола: прибавка радиуса в метрах за уровень.</summary>
        FireballExplosion = 10,

        /// <summary>Мультизалп: прибавка фаерболов в залпе за уровень.</summary>
        FireballCount = 11,

        /// <summary>Реген HP: прибавка HP в секунду за уровень.</summary>
        HpRegen = 12,

        /// <summary>Конус: открывается первым уровнем.</summary>
        ConeUnlock = 13,

        /// <summary>Урон конуса, прибавка за уровень.</summary>
        ConeDamage = 14,

        /// <summary>Угол конуса, прибавка градусов за уровень.</summary>
        ConeAngle = 15,

        /// <summary>Дальность конуса, прибавка метров за уровень.</summary>
        ConeRange = 16,

        /// <summary>Кулдаун конуса: каждый уровень умножает его на (1 − значение).</summary>
        ConeCooldown = 17,

        /// <summary>Град маг-стрел: открывается первым уровнем.</summary>
        HailUnlock = 18,

        /// <summary>Стрел в залпе града, прибавка за уровень.</summary>
        HailArrows = 19,

        /// <summary>Урон стрелы града, прибавка за уровень.</summary>
        HailDamage = 20,

        /// <summary>Кулдаун града: каждый уровень умножает его на (1 − значение).</summary>
        HailCooldown = 21,

        /// <summary>Рейлган: открывается первым уровнем.</summary>
        RailgunUnlock = 22,

        /// <summary>Длина луча рейлгана, прибавка метров за уровень.</summary>
        RailgunLength = 23,

        /// <summary>Ширина луча рейлгана, прибавка метров за уровень.</summary>
        RailgunWidth = 24,

        /// <summary>Урон рейлгана, прибавка за уровень.</summary>
        RailgunDamage = 25,

        /// <summary>Кулдаун рейлгана: каждый уровень умножает его на (1 − значение).</summary>
        RailgunCooldown = 26,

        /// <summary>Ускорение: открывается первым уровнем.</summary>
        HasteUnlock = 27,

        /// <summary>Длительность ускорения, прибавка секунд за уровень.</summary>
        HasteDuration = 28,

        /// <summary>Сила ускорения: прибавка доли к скорости бега и шансу уклонения за уровень.</summary>
        HasteStrength = 29,

        /// <summary>Кулдаун ускорения: каждый уровень умножает его на (1 − значение).</summary>
        HasteCooldown = 30,

        /// <summary>Урон удара героя, прибавка за уровень.</summary>
        PunchDamage = 31,

        /// <summary>Темп удара: каждый уровень умножает паузу между ударами на (1 − значение).</summary>
        PunchTempo = 32,

        /// <summary>Отброс удара: прибавка толчка, Н·с, за уровень.</summary>
        PunchImpulse = 33,

        /// <summary>Ёмкость маг-щита, прибавка за уровень.</summary>
        MaxShield = 34,

        /// <summary>Перезарядка щита в секунду, прибавка за уровень.</summary>
        ShieldRegen = 35,

        /// <summary>Запас маны, прибавка за уровень.</summary>
        MaxMana = 36,

        /// <summary>Мана в секунду, прибавка за уровень.</summary>
        ManaRegen = 37,

        /// <summary>Кулак ветра: урон, прибавка за уровень.</summary>
        FistDamage = 38,

        /// <summary>Кулак ветра: ширина бруска, прибавка метров за уровень.</summary>
        FistWidth = 39,

        /// <summary>Кулак ветра: откат, каждый уровень умножает его на (1 − значение).</summary>
        FistCooldown = 40,

        /// <summary>Вихрь: открывается первым уровнем.</summary>
        VortexUnlock = 41,

        /// <summary>Вихрь: длительность, прибавка секунд за уровень.</summary>
        VortexDuration = 42,

        /// <summary>Вихрь: радиус затягивания, прибавка метров за уровень.</summary>
        VortexRadius = 43,

        /// <summary>Вихрь: откат, каждый уровень умножает его на (1 − значение).</summary>
        VortexCooldown = 44,

        /// <summary>Поток ветра: открывается первым уровнем.</summary>
        FlowUnlock = 45,

        /// <summary>Поток ветра: длительность, прибавка секунд за уровень.</summary>
        FlowDuration = 46,

        /// <summary>Поток ветра: радиус отражения, прибавка метров за уровень.</summary>
        FlowRadius = 47,

        /// <summary>Поток ветра: откат, каждый уровень умножает его на (1 − значение).</summary>
        FlowCooldown = 48,

        /// <summary>Телекинез: открывается первым уровнем.</summary>
        TelekinesisUnlock = 49,

        /// <summary>Телекинез: радиус сферы, прибавка метров за уровень.</summary>
        TelekinesisRadius = 50,

        /// <summary>Телекинез: откат, каждый уровень умножает его на (1 − значение).</summary>
        TelekinesisCooldown = 51,

        /// <summary>Отражённые и возвращённые снаряды: прибавка к множителю их урона за уровень.</summary>
        ReturnDamage = 52,

        /// <summary>
        /// Механики узла в бою ещё нет: стат появится вместе с ней. Разрешён только узлу «скоро» — его вид и место в
        /// дереве уже есть (ГД-решение 2026-11-25/10), а покупать ещё нечего.
        /// </summary>
        Planned = 53,

        /// <summary>Приказ ПКМ: открывается первым уровнем (ГД-решение 2026-11-25/5).</summary>
        OrderUnlock = 54,

        /// <summary>Откат приказа ПКМ: каждый уровень срезает столько секунд (7 → 4 с).</summary>
        OrderCooldown = 55,
    }
}
