using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Что отряд набрал за обход бойцов на тике.</summary>
    public struct SquadTally
    {
        public int Alive;
        public int Standing;
        public float2 PositionSum;
        public float Damage;
        public bool BearerAlive;
        public int Rushing;
    }

    /// <summary>Удар телом по герою за тик: кто ударил, с каким уроном и куда шёл.</summary>
    public struct KineticRam
    {
        public int Index;
        public float Damage;
        public float2 Direction;
    }

    /// <summary>
    /// Решения раз на отряд за тик (ГД-решение 2026-11-26/2): мораль, ход строя, очередь залпов, места бойцов и их
    /// сигнал атаки. Бойцы получают свою цель — место в строю или точку бегства — в <see cref="CrowdSim.Steering"/>.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/20-combat/combat.md</c>, раздел «Враги». Один последовательный проход в фиксированном
    /// порядке: очередь залпов и цепное бегство зависят от порядка отрядов, и бой должен воспроизводиться при одном сиде.
    ///
    /// Порядок: обход бойцов (живые, урон, знаменосец, занятые места) → мораль отрядов → ход строя и залпы → переезд
    /// задних мест в дыры → цели и сигнал бойцов. Одновременно идёт не больше <see cref="KineticSquadRules.MaxVolleys"/>
    /// залпов; готовые отряды ждут очереди, и первым стреляет тот, кто ждёт дольше.
    ///
    /// Сигнал бойца — присед, набухание, бросок; снаряд вылетает на стыке набухания и броска. Сбитый, летящий или
    /// удержанный навыком до выстрела теряет выстрел этого залпа: «отбросить стрелка до выстрела» — защита героя.
    ///
    /// Рывковые (ГД-решение 2026-11-26/4) стоят в той же очереди и подаются тем же сигналом, но на выстреле не стреляют,
    /// а рвутся сквозь героя к точке за ним: кава — строем из фланга, куда заходит дугой; ассасины — каждый в героя;
    /// ныряльщики — пике с высоты в точку упреждения, после которого погибают. Удар телом засчитывается по отрезку,
    /// пройденному за тик (на скорости тарана тело перескакивает героя за тик), и раз за рывок; урон — скорость удара.
    /// </remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct KineticSquadJob : IJob
    {
        /// <summary>Как быстро строй доворачивает к герою, рад/с.</summary>
        private const float TurnRate = 1.2f;

        /// <summary>Во сколько раз дальше дистанции залпа боец ещё стреляет: задние ряды отряда стоят дальше переднего.</summary>
        private const float MemberRangeSlack = 1.15f;

        /// <summary>Сколько секунд рывок длится сверх расчётного: тело в толпе идёт медленнее чистой скорости.</summary>
        private const float RushSlack = 0.5f;

        /// <summary>Ближе этого к точке рывка, м, — рывок кончился.</summary>
        private const float RushArrive = 0.4f;

        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        [ReadOnly] public NativeArray<CrowdKind> Kinds;
        [ReadOnly] public NativeArray<KineticEnemyStats> Stats;
        public NativeArray<KineticEnemy> Enemies;
        public NativeArray<KineticSquad> Squads;
        public NativeArray<CrowdSteer> Steering;
        public NativeArray<SquadTally> Tally;
        public NativeArray<int> SlotOwner;
        public int Count;
        public int SquadCount;
        public float2 HeroPosition;
        public bool HeroAlive;
        public float TickDuration;
        public float ArenaRadius;
        public float HpScale;
        public KineticSquadRules Rules;

        /// <summary>Радиус тела героя, м: по нему удар телом.</summary>
        public float HeroRadius;

        /// <summary>Сглаженная скорость шага героя: рывки целятся с упреждением, как снаряды.</summary>
        public float2 HeroWalk;

        /// <summary>Точка приказа в точку: упреждение не уходит дальше неё.</summary>
        public float2 HeroOrderPoint;

        /// <summary>Герой идёт по приказу в точку.</summary>
        public bool HeroMoveOrder;

        /// <summary>Бойцы, выпустившие снаряд на этом тике.</summary>
        public NativeList<int> Shooters;

        /// <summary>Отряды, побежавшие на этом тике.</summary>
        public NativeList<int> Routed;

        /// <summary>Удары телом по герою на этом тике.</summary>
        public NativeList<KineticRam> Rams;

        /// <summary>Отряды, вышедшие из теней на этом тике.</summary>
        public NativeList<int> Revealed;

        public void Execute()
        {
            CountMembers();
            for (int s = 0; s < SquadCount; s++) UpdateMorale(s);
            for (int s = 0; s < SquadCount; s++) MoveAndVolley(s);
            StartVolleys();
            for (int s = 0; s < SquadCount; s++) Repack(s);
            for (int i = 0; i < Count; i++) Drive(i);
        }

        private void CountMembers()
        {
            for (int s = 0; s < SquadCount; s++)
            {
                Tally[s] = default;
                KineticSquad squad = Squads[s];
                for (int k = 0; k < squad.Size; k++) SlotOwner[squad.SlotStart + k] = -1;
            }

            for (int i = 0; i < Count; i++)
            {
                KineticEnemy enemy = Enemies[i];
                SquadTally tally = Tally[enemy.Squad];
                tally.Damage += math.clamp(enemy.LastHp - enemy.Hp, 0f, math.max(0f, enemy.LastHp));
                enemy.LastHp = math.max(0f, enemy.Hp);
                Enemies[i] = enemy;
                if (enemy.Hp <= 0f)
                {
                    Tally[enemy.Squad] = tally;
                    continue;
                }

                KineticSquad squad = Squads[enemy.Squad];
                tally.Alive++;
                CrowdAgent agent = Agents[i];
                if (agent.Pose == CrowdPose.Standing)
                {
                    tally.Standing++;
                    tally.PositionSum += agent.Position;
                }

                if (enemy.Id == squad.BearerId) tally.BearerAlive = true;
                if (enemy.RushLeft > 0f) tally.Rushing++;
                if (enemy.Slot < squad.Size) SlotOwner[squad.SlotStart + enemy.Slot] = i;
                Tally[enemy.Squad] = tally;
            }
        }

        /// <summary>Мораль: потери, шок от урона за последнее время, знаменосец; ниже порогов — колеблется и бежит.</summary>
        private void UpdateMorale(int s)
        {
            KineticSquad squad = Squads[s];
            SquadTally tally = Tally[s];
            if (squad.Alive == 0 && tally.Alive == 0) return;

            // Погибшие в своём пике — не потери: ныряльщик идёт в пике, чтобы погибнуть.
            int losses = math.max(0, squad.Alive - tally.Alive - squad.Sacrificed);
            squad.Sacrificed = 0;
            squad.Morale -= Rules.LossMorale * losses / squad.Size;
            float squadHp = squad.Size * Stats[squad.Kind].MaxHp * HpScale;
            squad.Shock = math.max(0f, squad.Shock - Rules.ShockDecay * TickDuration) + Rules.ShockPerSquadHp * tally.Damage / squadHp;
            if (squad.BearerId != 0 && !tally.BearerAlive)
            {
                squad.Morale -= Rules.BearerMorale;
                squad.BearerId = 0;
            }

            // Таран кончился — следующий заход с другого фланга.
            bool wasRushing = squad.Rushing;
            squad.Rushing = tally.Rushing > 0;
            if (wasRushing && !squad.Rushing) squad.HasFlank = false;

            squad.Alive = tally.Alive;
            if (tally.Standing > 0) squad.Centroid = tally.PositionSum / tally.Standing;

            bool fearless = Stats[squad.Kind].Estate == SquadEstate.Elite;
            if (squad.State != SquadState.Routing && !fearless && squad.Alive > 0)
            {
                if (squad.Effective <= 0f)
                {
                    squad.State = SquadState.Routing;
                    squad.VolleyClock = -1f;
                    Squads[s] = squad;
                    Routed.Add(s);
                    ShakeNeighbours(s, squad.Centroid);
                    return;
                }

                squad.State = squad.Effective < Rules.WaverMorale ? SquadState.Wavering : SquadState.Steady;
            }

            Squads[s] = squad;
        }

        /// <summary>Бегство отряда бьёт по морали соседей: так бегство идёт цепочкой.</summary>
        private void ShakeNeighbours(int routed, float2 at)
        {
            for (int o = 0; o < SquadCount; o++)
            {
                if (o == routed) continue;

                KineticSquad other = Squads[o];
                if (other.Alive == 0 || other.State == SquadState.Routing) continue;
                if (math.distance(other.Centroid, at) > Rules.RoutRadius) continue;

                other.Morale -= Rules.RoutMorale;
                Squads[o] = other;
            }
        }

        /// <summary>
        /// Строй доворачивает к герою и держит полосу дистанции своего типа; идущий залп доигрывается. Кава вместо полосы
        /// заходит во фланг; отряд в тенях проявляется, подойдя к герою на дальность теней.
        /// </summary>
        private void MoveAndVolley(int s)
        {
            KineticSquad squad = Squads[s];
            if (squad.Alive == 0 || squad.State == SquadState.Routing) return;

            float2 toHero = HeroPosition - squad.Anchor;
            float distance = math.length(toHero);
            if (distance > 1e-4f) squad.Facing = Turn(squad.Facing, toHero / distance, TurnRate * TickDuration);

            KineticEnemyStats stats = Stats[squad.Kind];
            if (stats.ShadowRange > 0f && !squad.Revealed && HeroAlive && distance <= stats.ShadowRange)
            {
                squad.Revealed = true;
                Revealed.Add(s);
            }

            if (squad.VolleyClock >= 0f)
            {
                squad.VolleyClock += TickDuration;
                if (squad.VolleyClock >= Rules.VolleySpread + Rules.SignalSeconds)
                {
                    squad.VolleyClock = -1f;
                    squad.VolleyCooldown = stats.AttackInterval * (squad.State == SquadState.Wavering ? Rules.WaverIntervalScale : 1f);
                }

                Squads[s] = squad;
                return;
            }

            squad.VolleyCooldown -= TickDuration;
            squad.Ready = !squad.Rushing && (stats.ShadowRange <= 0f || squad.Revealed);
            if (stats.Attack == KineticAttack.Charge)
            {
                // Строй тарана едет за бойцами: после тарана он собирается там, где они остановились.
                if (squad.Rushing) squad.Anchor = squad.Centroid;
                else if (squad.State == SquadState.Steady) Flank(ref squad, s);
                else squad.Ready = false;
            }
            else if (squad.State == SquadState.Steady)
            {
                CrowdKind kind = Kinds[squad.Kind];
                int rows = (squad.Alive + squad.Columns - 1) / squad.Columns;
                float2 blockCenter = squad.Anchor - squad.Facing * ((rows - 1) * squad.Spacing * 0.5f);

                // Строй не убегает от отставших: сбитых и отброшенных он ждёт.
                float lag = math.distance(squad.Centroid, blockCenter);
                float pace = kind.MoveSpeed * Rules.AnchorPace * math.saturate(1.5f - lag * 0.5f) * TickDuration;
                float2 direction = distance > 1e-4f ? toHero / distance : squad.Facing;
                if (distance > kind.StopDistance) squad.Anchor += direction * math.min(pace, distance - kind.StopDistance);
                else if (distance < kind.RetreatDistance) squad.Anchor -= direction * math.min(pace, kind.RetreatDistance - distance);

                float limit = ArenaRadius - 2f;
                float radius = math.length(squad.Anchor);
                if (radius > limit) squad.Anchor *= limit / radius;
            }

            Squads[s] = squad;
        }

        /// <summary>
        /// Кава: строй заходит дугой во фланг — по окружности дистанции тарана вокруг героя к точке в стороне от линии
        /// «герой — отряд», — и, встав в ней, готов таранить. Фланг чередуется от захода к заходу.
        /// </summary>
        private void Flank(ref KineticSquad squad, int s)
        {
            CrowdKind kind = Kinds[squad.Kind];
            float2 fromHero = squad.Anchor - HeroPosition;
            float radius = math.length(fromHero);
            float angle = math.atan2(fromHero.y, fromHero.x);
            if (!squad.HasFlank)
            {
                float side = ((s + (int)squad.Volleys) & 1) == 0 ? 1f : -1f;
                squad.FlankAngle = angle + math.radians(Rules.FlankAngle) * side;
                squad.HasFlank = true;
            }

            int rows = (squad.Alive + squad.Columns - 1) / squad.Columns;
            float2 blockCenter = squad.Anchor - squad.Facing * ((rows - 1) * squad.Spacing * 0.5f);
            float lag = math.distance(squad.Centroid, blockCenter);
            float pace = kind.MoveSpeed * Rules.AnchorPace * math.saturate(1.5f - lag * 0.25f) * TickDuration;

            float turn = math.atan2(math.sin(squad.FlankAngle - angle), math.cos(squad.FlankAngle - angle));
            float targetRadius = math.min(kind.StopDistance, ArenaRadius - 3f);
            float nextRadius = radius + math.clamp(targetRadius - radius, -pace, pace);
            float arc = pace / math.max(1f, radius);
            float nextAngle = angle + math.clamp(turn, -arc, arc);
            squad.Anchor = HeroPosition + new float2(math.cos(nextAngle), math.sin(nextAngle)) * nextRadius;
            squad.Ready = squad.Ready && math.abs(turn) <= math.radians(Rules.FlankTolerance) && math.abs(targetRadius - radius) < 3f;
        }

        /// <summary>
        /// Точка упреждения для рывка из <paramref name="from"/>: герой плюс его сглаженный шаг на время рывка, не дальше
        /// точки приказа — то же правило, что у снарядов (ГД-решение 2026-11-26/2).
        /// </summary>
        private float2 Lead(float2 from, float speed)
        {
            float2 aim = HeroPosition;
            for (int k = 0; k < 2; k++) aim = HeroPosition + HeroWalk * (math.distance(from, aim) / speed);
            if (HeroMoveOrder && math.distancesq(aim, HeroPosition) > math.distancesq(HeroOrderPoint, HeroPosition)) aim = HeroOrderPoint;
            return aim;
        }

        /// <summary>Очередь залпов: пока идёт меньше K, начинает тот готовый отряд в дистанции, кто ждёт дольше.</summary>
        private void StartVolleys()
        {
            if (!HeroAlive) return;

            int running = 0;
            for (int s = 0; s < SquadCount; s++)
            {
                if (Squads[s].VolleyClock >= 0f) running++;
            }

            while (running < Rules.MaxVolleys)
            {
                int best = -1;
                float bestCooldown = 0f;
                for (int s = 0; s < SquadCount; s++)
                {
                    KineticSquad squad = Squads[s];
                    if (squad.Alive == 0 || squad.State == SquadState.Routing || squad.VolleyClock >= 0f || squad.VolleyCooldown > 0f) continue;
                    if (!squad.Ready) continue;
                    if (math.distance(squad.Anchor, HeroPosition) > Stats[squad.Kind].AttackRange) continue;
                    if (best >= 0 && squad.VolleyCooldown >= bestCooldown) continue;

                    best = s;
                    bestCooldown = squad.VolleyCooldown;
                }

                if (best < 0) return;

                KineticSquad chosen = Squads[best];
                chosen.VolleyClock = 0f;
                chosen.Volleys++;
                Squads[best] = chosen;
                running++;
            }
        }

        /// <summary>Убитые оставили дыры: задние места переезжают в них, занятые остаются <c>0..Alive-1</c>.</summary>
        private void Repack(int s)
        {
            KineticSquad squad = Squads[s];
            int hole = 0;
            int back = squad.Size - 1;
            while (true)
            {
                while (hole < squad.Alive && SlotOwner[squad.SlotStart + hole] >= 0) hole++;
                while (back >= squad.Alive && SlotOwner[squad.SlotStart + back] < 0) back--;
                if (hole >= squad.Alive || back < squad.Alive) return;

                int owner = SlotOwner[squad.SlotStart + back];
                KineticEnemy enemy = Enemies[owner];
                enemy.Slot = hole;
                Enemies[owner] = enemy;
                SlotOwner[squad.SlotStart + hole] = owner;
                SlotOwner[squad.SlotStart + back] = -1;
            }
        }

        /// <summary>
        /// Цель бойца — место в строю, точка рывка или точка бегства — и его сигнал атаки в идущем залпе. Рвущийся боец
        /// ведёт свой рывок сам: строй его не держит.
        /// </summary>
        private void Drive(int i)
        {
            KineticEnemy enemy = Enemies[i];
            if (enemy.Hp <= 0f) return;

            CrowdAgent agent = Agents[i];
            KineticSquad squad = Squads[enemy.Squad];
            KineticEnemyStats stats = Stats[agent.Kind];
            float2 lastPosition = enemy.LastPosition;
            float lastHeight = enemy.LastHeight;
            enemy.LastPosition = agent.Position;
            enemy.LastHeight = agent.Height;
            enemy.Hidden = stats.ShadowRange > 0f && !squad.Revealed;

            if (squad.State == SquadState.Routing)
            {
                // Бежит от героя и к краю арены: точка впереди по ходу, чтобы не останавливаться.
                float2 away = math.normalizesafe(agent.Position - HeroPosition, new float2(0f, 1f));
                float2 outward = math.normalizesafe(agent.Position, away);
                float2 run = math.normalizesafe(away + outward, away);
                Steering[i] = new CrowdSteer
                {
                    Active = true,
                    Goal = agent.Position + run * 10f,
                    Heading = SquadPlan.HeadingOf(run),
                    SpeedScale = Rules.RoutSpeed,
                    Altitude = stats.Altitude,
                    ClimbSpeed = Rules.ClimbSpeed,
                };
                enemy.Signal = -1f;
                enemy.RushLeft = 0f;
                Enemies[i] = enemy;
                return;
            }

            if (enemy.RushLeft > 0f)
            {
                Rush(i, ref enemy, agent, stats, lastPosition, lastHeight);
                Enemies[i] = enemy;
                return;
            }

            Steering[i] = new CrowdSteer
            {
                Active = true,
                Goal = SquadPlan.SlotPosition(squad.Anchor, squad.Facing, squad.Columns, squad.Spacing, enemy.Slot, squad.Alive),
                Heading = SquadPlan.HeadingOf(squad.Facing),
                SpeedScale = 1f,
                Altitude = stats.Altitude,
                ClimbSpeed = Rules.ClimbSpeed,
            };

            if (squad.VolleyClock < 0f)
            {
                enemy.Signal = -1f;
                enemy.Volleyed = false;
                Enemies[i] = enemy;
                return;
            }

            bool canAct = HeroAlive && agent.Pose == CrowdPose.Standing && !enemy.Held;
            float fireAt = Rules.SignalCrouch + Rules.SignalSwell;
            if (enemy.Signal >= 0f)
            {
                if (!canAct && enemy.Signal < fireAt)
                {
                    enemy.Signal = -1f;
                }
                else
                {
                    float before = enemy.Signal;
                    enemy.Signal += TickDuration;
                    if (before < fireAt && enemy.Signal >= fireAt)
                    {
                        if (KineticAttacks.IsRam(stats.Attack)) StartRush(ref enemy, agent, stats, squad);
                        else Shooters.Add(i);
                    }

                    if (enemy.Signal >= Rules.SignalSeconds) enemy.Signal = -1f;
                }
            }
            else if (!enemy.Volleyed && canAct)
            {
                // Рывковых в залпе рвётся не больше своей порции — передние места.
                if (stats.RamBatch > 0 && enemy.Slot >= stats.RamBatch)
                {
                    enemy.Volleyed = true;
                    Enemies[i] = enemy;
                    return;
                }

                // Сдвиг бойца в залпе — свой в каждом залпе, но без случайности: сим детерминирован.
                uint hash = math.hash(new uint2(enemy.Id, squad.Volleys));
                float delay = (hash & 0xFFFF) / 65535f * Rules.VolleySpread;
                float range = Stats[agent.Kind].AttackRange * MemberRangeSlack;
                if (squad.VolleyClock >= delay && math.distancesq(agent.Position, HeroPosition) <= range * range)
                {
                    enemy.Signal = 0f;
                    enemy.Volleyed = true;
                }
            }

            Enemies[i] = enemy;
        }

        /// <summary>
        /// Начало рывка на выстреле сигнала: кава идёт строем — каждый по своей линии вдоль хода отряда; ассасин и
        /// ныряльщик — каждый в точку упреждения. Точка рывка — за героем на <see cref="KineticEnemyStats.RamOvershoot"/>.
        /// </summary>
        private void StartRush(ref KineticEnemy enemy, CrowdAgent agent, KineticEnemyStats stats, KineticSquad squad)
        {
            float2 target;
            if (stats.Attack == KineticAttack.Charge)
            {
                float2 aim = Lead(squad.Anchor, stats.RamSpeed);
                float2 line = math.normalizesafe(aim - squad.Anchor, squad.Facing);
                float through = math.dot(aim - agent.Position, line);
                target = agent.Position + line * (math.max(0f, through) + stats.RamOvershoot);
            }
            else
            {
                float2 aim = Lead(agent.Position, stats.RamSpeed);
                float2 line = math.normalizesafe(aim - agent.Position, squad.Facing);
                target = aim + line * stats.RamOvershoot;
            }

            float limit = ArenaRadius - 1f;
            if (math.lengthsq(target) > limit * limit) target = math.normalize(target) * limit;

            enemy.RushTarget = target;
            enemy.RushLeft = math.distance(agent.Position, target) / stats.RamSpeed + RushSlack;
            enemy.RushHit = false;
        }

        /// <summary>
        /// Тик рывка: боец идёт к точке рывка на скорости тарана, а прошёл сквозь героя — бьёт его телом, раз за рывок.
        /// Сбитый, подброшенный или удержанный навыком рывок теряет. Ныряльщик сбрасывает высоту так, чтобы коснуться
        /// земли в точке, и на земле или на ударе погибает.
        /// </summary>
        private void Rush(int i, ref KineticEnemy enemy, CrowdAgent agent, KineticEnemyStats stats, float2 lastPosition, float lastHeight)
        {
            bool dive = stats.Attack == KineticAttack.Dive;
            if (enemy.Held || agent.Pose != CrowdPose.Standing)
            {
                enemy.RushLeft = 0f;
                return;
            }

            float2 move = agent.Position - lastPosition;
            if (!enemy.RushHit && HeroAlive && (!dive || agent.Height <= Rules.DiveHitHeight))
            {
                float reach = HeroRadius + Kinds[agent.Kind].BodyRadius;
                if (SegmentHitsCircle(lastPosition, agent.Position, HeroPosition, reach))
                {
                    float fall = dive ? math.max(0f, lastHeight - agent.Height) : 0f;
                    float speed = math.sqrt(math.lengthsq(move) + fall * fall) / TickDuration;
                    Rams.Add(new KineticRam
                    {
                        Index = i,
                        Damage = speed * stats.RamDamage,
                        Direction = math.normalizesafe(move, math.normalizesafe(HeroPosition - lastPosition)),
                    });
                    enemy.RushHit = true;
                }
            }

            float2 toTarget = enemy.RushTarget - agent.Position;
            float left = math.length(toTarget);
            enemy.RushLeft -= TickDuration;
            if (dive && (enemy.RushHit || agent.Height <= 0.05f || enemy.RushLeft <= 0f))
            {
                // Пике кончается смертью ныряльщика: попал он или ударился о землю.
                enemy.Hp = 0f;
                enemy.LastHit = KineticHit.Kinetic;
                enemy.LastImpulse = move / TickDuration;
                enemy.RushLeft = 0f;
                KineticSquad squad = Squads[enemy.Squad];
                squad.Sacrificed++;
                Squads[enemy.Squad] = squad;
                return;
            }

            if (left <= RushArrive || enemy.RushLeft <= 0f)
            {
                enemy.RushLeft = 0f;
                return;
            }

            float2 direction = toTarget / left;
            float time = left / stats.RamSpeed;
            Steering[i] = new CrowdSteer
            {
                Active = true,
                Goal = enemy.RushTarget,
                Heading = SquadPlan.HeadingOf(direction),
                SpeedScale = stats.RamSpeed / math.max(0.1f, Kinds[agent.Kind].MoveSpeed),
                Altitude = dive ? 0f : stats.Altitude,
                ClimbSpeed = dive ? math.max(Rules.ClimbSpeed, agent.Height / math.max(TickDuration, time)) : Rules.ClimbSpeed,
            };
        }

        private static bool SegmentHitsCircle(float2 a, float2 b, float2 center, float radius)
        {
            float2 ab = b - a;
            float lengthSq = math.lengthsq(ab);
            float t = lengthSq > 1e-8f ? math.saturate(math.dot(center - a, ab) / lengthSq) : 0f;
            return math.distancesq(a + ab * t, center) <= radius * radius;
        }

        private static float2 Turn(float2 from, float2 to, float maxAngle)
        {
            float angle = math.atan2(from.x * to.y - from.y * to.x, math.dot(from, to));
            float step = math.clamp(angle, -maxAngle, maxAngle);
            math.sincos(step, out float sin, out float cos);
            return math.normalizesafe(new float2(from.x * cos - from.y * sin, from.x * sin + from.y * cos), to);
        }
    }
}
