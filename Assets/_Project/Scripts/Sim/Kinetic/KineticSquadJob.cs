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
    /// </remarks>
    [BurstCompile(CompileSynchronously = true)]
    public struct KineticSquadJob : IJob
    {
        /// <summary>Как быстро строй доворачивает к герою, рад/с.</summary>
        private const float TurnRate = 1.2f;

        /// <summary>Во сколько раз дальше дистанции залпа боец ещё стреляет: задние ряды отряда стоят дальше переднего.</summary>
        private const float MemberRangeSlack = 1.15f;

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

        /// <summary>Бойцы, выпустившие снаряд на этом тике.</summary>
        public NativeList<int> Shooters;

        /// <summary>Отряды, побежавшие на этом тике.</summary>
        public NativeList<int> Routed;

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

            int losses = math.max(0, squad.Alive - tally.Alive);
            squad.Morale -= Rules.LossMorale * losses / squad.Size;
            float squadHp = squad.Size * Stats[squad.Kind].MaxHp * HpScale;
            squad.Shock = math.max(0f, squad.Shock - Rules.ShockDecay * TickDuration) + Rules.ShockPerSquadHp * tally.Damage / squadHp;
            if (squad.BearerId != 0 && !tally.BearerAlive)
            {
                squad.Morale -= Rules.BearerMorale;
                squad.BearerId = 0;
            }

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

        /// <summary>Строй доворачивает к герою и держит полосу дистанции своего типа; идущий залп доигрывается.</summary>
        private void MoveAndVolley(int s)
        {
            KineticSquad squad = Squads[s];
            if (squad.Alive == 0 || squad.State == SquadState.Routing) return;

            float2 toHero = HeroPosition - squad.Anchor;
            float distance = math.length(toHero);
            if (distance > 1e-4f) squad.Facing = Turn(squad.Facing, toHero / distance, TurnRate * TickDuration);

            KineticEnemyStats stats = Stats[squad.Kind];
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
            if (squad.State == SquadState.Steady)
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

        /// <summary>Цель бойца — место в строю или точка бегства — и его сигнал атаки в идущем залпе.</summary>
        private void Drive(int i)
        {
            KineticEnemy enemy = Enemies[i];
            if (enemy.Hp <= 0f) return;

            CrowdAgent agent = Agents[i];
            KineticSquad squad = Squads[enemy.Squad];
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
                };
                enemy.Signal = -1f;
                Enemies[i] = enemy;
                return;
            }

            Steering[i] = new CrowdSteer
            {
                Active = true,
                Goal = SquadPlan.SlotPosition(squad.Anchor, squad.Facing, squad.Columns, squad.Spacing, enemy.Slot, squad.Alive),
                Heading = SquadPlan.HeadingOf(squad.Facing),
                SpeedScale = 1f,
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
                    if (before < fireAt && enemy.Signal >= fireAt) Shooters.Add(i);
                    if (enemy.Signal >= Rules.SignalSeconds) enemy.Signal = -1f;
                }
            }
            else if (!enemy.Volleyed && canAct)
            {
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

        private static float2 Turn(float2 from, float2 to, float maxAngle)
        {
            float angle = math.atan2(from.x * to.y - from.y * to.x, math.dot(from, to));
            float step = math.clamp(angle, -maxAngle, maxAngle);
            math.sincos(step, out float sin, out float cos);
            return math.normalizesafe(new float2(from.x * cos - from.y * sin, from.x * sin + from.y * cos), to);
        }
    }
}
