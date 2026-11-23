using System;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Числа физики толпы: полёт с гравитацией, скольжение, падение и подъём, домино. Блиттабельная структура:
    /// целиком уезжает в Burst-джоб.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Кинетик и снаряды» (ГД-решение 2026-11-23/1):
    /// своя кинематика в симе, а не PhysX, чтобы толпа оставалась данными и сим был детерминирован.
    ///
    /// <see cref="None"/> выключает физику целиком: шаг идёт прежней веткой без единого нового действия, так что
    /// бой мага и бот-баланс первой цели ведут себя ровно как до физики.
    ///
    /// Домино — pull-модель: тело само берёт скорость от сильнейшего летящего на него соседа, одного за тик. Это и
    /// есть лимит передач, и он не требует записи в чужие ячейки — шаг остаётся параллельным и не зависит от
    /// порядка обхода. Летящий сам теряет долю скорости за каждое тело, в которое врезался.
    /// </remarks>
    public struct CrowdPhysics
    {
        /// <summary>Физика включена. Выключенная — шаг толпы ровно прежний.</summary>
        public bool Enabled;

        /// <summary>Ускорение свободного падения, м/с². Больше земного: полёт короче и читается на тике 30 Гц.</summary>
        public float Gravity;

        /// <summary>Торможение скольжения по земле, м/с²: за сколько гаснет отброс у стоящего и лежащего.</summary>
        public float GroundFriction;

        /// <summary>Вертикальная скорость приземления, м/с, с которой тело падает и лежит, а не встаёт на ноги сразу.</summary>
        public float KnockdownSpeed;

        /// <summary>Сколько секунд лежит сбитое тело.</summary>
        public float DownedSeconds;

        /// <summary>Скорость отброса, м/с, при которой свой ход к цели гаснет полностью: тело «шатает».</summary>
        public float StaggerSpeed;

        /// <summary>Скорость летящего соседа, м/с, начиная с которой он сбивает тех, в кого врезается.</summary>
        public float DominoMinSpeed;

        /// <summary>Какую долю своей скорости летящий передаёт сбитому (при равной массе), 0..1.</summary>
        public float DominoTransfer;

        /// <summary>Какая доля переданной скорости уходит сбитому вверх: подбрасывает, а не только толкает.</summary>
        public float DominoLift;

        /// <summary>Какую долю скорости летящий теряет за каждое тело, в которое врезался на тике, 0..1.</summary>
        public float DominoLoss;

        /// <summary>Выше этой высоты, м, летящий проходит над телами и никого не сбивает.</summary>
        public float HitHeight;

        /// <summary>Потолок скорости по плоскости и по вертикали, м/с: страховка от разгона цепочкой домино.</summary>
        public float MaxSpeed;

        /// <summary>Скорость, м/с, ниже которой стоящее тело считается остановившимся и эпизод удара закрывается.</summary>
        public float RestSpeed;

        /// <summary>Сколько секунд тело встаёт после падения: поворачивается из кувырка в исходную позу.</summary>
        public float RecoverSeconds;

        /// <summary>Скорость кувырка в полёте на каждый м/с удара, рад/с.</summary>
        public float TumbleRate;

        /// <summary>Скорость вращения вокруг вертикали в полёте на каждый м/с удара, рад/с, с разбросом знака по телу.</summary>
        public float SpinRate;

        /// <summary>Физика выключена: толпа ходит и расталкивается, как до неё.</summary>
        public static CrowdPhysics None => default;

        /// <summary>
        /// Бросает, если из чисел нельзя собрать рабочую физику. Выключенная не проверяется: в ней нечего проверять.
        /// </summary>
        public void Validate()
        {
            if (!Enabled) return;
            if (!(Gravity > 0f)) throw new ArgumentException($"{nameof(Gravity)} must be positive, got {Gravity}.");
            if (!(GroundFriction > 0f)) throw new ArgumentException($"{nameof(GroundFriction)} must be positive, got {GroundFriction}.");
            if (!(KnockdownSpeed >= 0f)) throw new ArgumentException($"{nameof(KnockdownSpeed)} must be non-negative, got {KnockdownSpeed}.");
            if (!(DownedSeconds >= 0f)) throw new ArgumentException($"{nameof(DownedSeconds)} must be non-negative, got {DownedSeconds}.");
            if (!(StaggerSpeed > 0f)) throw new ArgumentException($"{nameof(StaggerSpeed)} must be positive, got {StaggerSpeed}.");
            if (!(DominoMinSpeed > 0f)) throw new ArgumentException($"{nameof(DominoMinSpeed)} must be positive, got {DominoMinSpeed}.");
            if (!(DominoTransfer >= 0f && DominoTransfer <= 1f))
                throw new ArgumentException($"{nameof(DominoTransfer)} must be in [0, 1], got {DominoTransfer}.");
            if (!(DominoLift >= 0f && DominoLift <= 1f)) throw new ArgumentException($"{nameof(DominoLift)} must be in [0, 1], got {DominoLift}.");
            if (!(DominoLoss >= 0f && DominoLoss <= 1f)) throw new ArgumentException($"{nameof(DominoLoss)} must be in [0, 1], got {DominoLoss}.");
            if (!(HitHeight > 0f)) throw new ArgumentException($"{nameof(HitHeight)} must be positive, got {HitHeight}.");
            if (!(MaxSpeed > DominoMinSpeed)) throw new ArgumentException($"{nameof(MaxSpeed)} must exceed {nameof(DominoMinSpeed)}, got {MaxSpeed}.");
            if (!(RecoverSeconds >= 0f)) throw new ArgumentException($"{nameof(RecoverSeconds)} must be non-negative, got {RecoverSeconds}.");
            if (!(TumbleRate >= 0f && SpinRate >= 0f)) throw new ArgumentException("Tumble and spin rates must be non-negative.");
            if (!(RestSpeed > 0f && RestSpeed < DominoMinSpeed))
                throw new ArgumentException($"{nameof(RestSpeed)} must be in (0, {nameof(DominoMinSpeed)}), got {RestSpeed}.");
        }
    }
}
