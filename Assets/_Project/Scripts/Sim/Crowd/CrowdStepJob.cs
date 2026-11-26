using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Crowd
{
    /// <summary>
    /// Один тик толпы для одной фигуры: шаг к своей дистанции от цели плюс расталкивание с соседями по сетке.
    /// </summary>
    /// <remarks>
    /// Читает только состояние прошлого тика и пишет в отдельный буфер, поэтому результат не зависит от того,
    /// в каком порядке потоки обойдут фигуры: каждая видит соседей такими, какими они были до тика.
    ///
    /// Расталкивание — позиционное, а не силовое: каждая пара снимает долю своего перекрытия, по половине на
    /// фигуру. Силы с интегрированием скорости дают на плотной толпе дрожь и разлёт; сдвиг позиций с потолком
    /// <see cref="CrowdParams.MaxPushPerTick"/> устойчив при любой плотности. Дистанция контакта пары — сумма
    /// радиусов тел её типов.
    ///
    /// С включённой <see cref="CrowdPhysics"/> шаг идёт своей веткой (<see cref="ExecutePhysics"/>): импульсы,
    /// полёт, падение, домино. Выключенная физика не трогает ни одного числа прежней ветки.
    /// </remarks>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Default, FloatPrecision = FloatPrecision.Standard)]
    public struct CrowdStepJob : IJobParallelFor
    {
        public CrowdParams Params;
        public SpatialGridLayout Layout;

        [ReadOnly] public NativeArray<CrowdKind> Kinds;
        [ReadOnly] public NativeArray<CrowdAgent> Current;
        [ReadOnly] public NativeArray<int> CellStart;
        [ReadOnly] public NativeArray<int> SortedAgents;

        public CrowdPhysics Physics;

        /// <summary>Масса каждого типа: домино передаёт скорость в отношении масс.</summary>
        [ReadOnly] public NativeArray<float> KindMass;

        /// <summary>Входящие толчки по индексам фигур: (x, y) — скорость по плоскости, z — вверх.</summary>
        [ReadOnly] public NativeArray<float3> Impulses;

        /// <summary>Применить <see cref="Impulses"/> на этом тике; в цепочке тиков — только на первом.</summary>
        public bool ApplyImpulses;

        /// <summary>Приказы навыков на шаг по индексам фигур: заморозка, тормоз, течение.</summary>
        [ReadOnly] public NativeArray<CrowdControl> Controls;

        /// <summary>Читать <see cref="Controls"/> на этом тике; в цепочке тиков — только на первом.</summary>
        public bool ApplyControls;

        /// <summary>Свои цели фигур: место в строю или точка бегства. Читает только ветка с физикой.</summary>
        [ReadOnly] public NativeArray<CrowdSteer> Steering;

        [WriteOnly] public NativeArray<CrowdAgent> Next;

        /// <summary>
        /// Потолок скорости кувырка и вращения, рад/с: тело, которое торнадо подхватывает каждый тик, иначе
        /// раскручивалось бы без конца.
        /// </summary>
        private const float MaxTumbleSpeed = 14f;

        /// <summary>Косинус половины угла конуса, в котором сосед считается стоящим впереди.</summary>
        private const float FrontConeCos = 0.5f;

        /// <summary>
        /// Доля дистанции контакта, на которой напор к цели гаснет полностью: от контакта до неё ход плавно
        /// сходит на нет, так что фигуры встают плотно, но не вдавливаются друг в друга.
        /// </summary>
        private const float BlockedAtContactShare = 0.8f;

        public void Execute(int index)
        {
            if (Physics.Enabled)
            {
                ExecutePhysics(index);
                return;
            }

            CrowdAgent self = Current[index];
            CrowdKind kind = Kinds[self.Kind];
            float2 position = self.Position;

            float2 moveDirection = MoveDirection(position, kind, out float speedFactor);
            float2 push = SeparationPush(index, position, kind.BodyRadius, moveDirection, out float freeAhead);
            float2 drive = moveDirection * (kind.MoveSpeed * speedFactor * freeAhead * Params.TickDuration);
            float2 displacement = drive + push;

            Next[index] = new CrowdAgent
            {
                Position = position + displacement,
                Heading = Params.FixedHeading ? self.Heading : TurnTowards(self.Heading, displacement, kind.MoveSpeed),
                Kind = self.Kind,
            };
        }

        /// <summary>
        /// Тик фигуры с физикой: толчки из ящика → контакты с соседями (расталкивание, домино) → полёт или скольжение
        /// → свой ход, если стоит на ногах.
        /// </summary>
        private void ExecutePhysics(int index)
        {
            CrowdAgent self = Current[index];
            CrowdKind kind = Kinds[self.Kind];
            float dt = Params.TickDuration;

            float2 position = self.Position;
            float2 velocity = self.Velocity;
            float verticalSpeed = self.VerticalSpeed;
            float height = self.Height;
            CrowdPose pose = self.Pose;
            float poseTimer = self.PoseTimer;
            bool spent = self.KineticSpent;
            float impact = 0f;
            float heading = self.Heading;
            float tumble = self.Tumble;
            float tumbleSpeed = self.TumbleSpeed;
            float tumbleYaw = self.TumbleYaw;
            float spinSpeed = self.SpinSpeed;

            if (ApplyImpulses)
            {
                float3 kick = Impulses[index];
                velocity += kick.xy;
                verticalSpeed += kick.z;
                if (kick.z > 0f)
                {
                    pose = CrowdPose.Airborne;
                    Kick(index, kick, ref tumbleSpeed, ref tumbleYaw, ref spinSpeed);
                }
            }

            CrowdControl control = ApplyControls ? Controls[index] : default;
            if (control.Held)
            {
                // Заморозка: тело стоит, где стояло, и не падает; толчки уже легли в скорость и сработают, когда
                // навык его отпустит.
                self.Velocity = velocity;
                self.VerticalSpeed = verticalSpeed;
                self.Pose = pose;
                self.TumbleSpeed = tumbleSpeed;
                self.TumbleYaw = tumbleYaw;
                self.SpinSpeed = spinSpeed;
                self.Impact = 0f;
                Next[index] = self;
                return;
            }

            CrowdSteer steer = Steering[index];
            float homeHeading = steer.Active ? steer.Heading : self.HomeHeading;
            float speedFactor = 0f;
            float2 moveDirection = pose != CrowdPose.Standing ? float2.zero
                : steer.Active ? SteerDirection(position, steer, out speedFactor)
                : MoveDirection(position, kind, out speedFactor);

            float2 push = float2.zero;
            float freeAhead = 1f;
            if (height <= Physics.HitHeight)
            {
                push = Contacts(index, position, velocity, kind.BodyRadius, KindMass[self.Kind], moveDirection,
                    out freeAhead, out float2 dominoKick, out float dominoClosing, out int hits);

                if (dominoClosing > 0f)
                {
                    velocity += dominoKick;
                    float lift = math.length(dominoKick) * Physics.DominoLift;
                    if (lift > 0f)
                    {
                        verticalSpeed += lift;
                        pose = CrowdPose.Airborne;
                        Kick(index, new float3(dominoKick, lift), ref tumbleSpeed, ref tumbleYaw, ref spinSpeed);
                    }

                    if (!spent)
                    {
                        impact = dominoClosing;
                        spent = true;
                    }
                }

                if (hits > 0) velocity *= math.pow(1f - Physics.DominoLoss, hits);
            }

            if (pose == CrowdPose.Airborne)
            {
                verticalSpeed -= Physics.Gravity * dt;
                height += verticalSpeed * dt;
                tumble += tumbleSpeed * dt;
                heading += spinSpeed * dt;
                if (height <= 0f)
                {
                    // Падает на грань: кувырок встаёт на ближайшую четверть оборота в пределах полуоборота — на бок,
                    // на спину или на верх, — вращение гаснет о землю.
                    tumble = math.atan2(math.sin(tumble), math.cos(tumble));
                    tumble = math.round(tumble / (math.PI * 0.5f)) * (math.PI * 0.5f);
                    tumbleSpeed = 0f;
                    spinSpeed = 0f;
                    float landing = -verticalSpeed;
                    height = 0f;
                    verticalSpeed = 0f;
                    if (!spent && landing > 0f)
                    {
                        impact = math.max(impact, landing);
                        spent = true;
                    }

                    if (landing >= Physics.KnockdownSpeed)
                    {
                        pose = CrowdPose.Downed;
                        poseTimer = Physics.DownedSeconds;
                    }
                    else
                    {
                        pose = CrowdPose.Recovering;
                        poseTimer = RecoverTime(tumble);
                    }
                }
            }
            else
            {
                float speed = math.length(velocity);
                if (speed > 0f) velocity *= math.max(0f, speed - Physics.GroundFriction * dt) / speed;
            }

            if (pose == CrowdPose.Downed)
            {
                poseTimer -= dt;
                if (poseTimer <= 0f)
                {
                    // Поднялся с земли — эпизод удара закрыт, даже если его ещё тащит: иначе тело, которое без
                    // остановки крутит вихрь, получило бы урон от падения один раз за весь вихрь.
                    pose = CrowdPose.Recovering;
                    poseTimer = RecoverTime(tumble);
                    spent = false;
                }
            }
            else if (pose == CrowdPose.Recovering)
            {
                // Рекавери: из кувырка и разворота тело равномерно возвращается в исходную позу и только потом
                // встаёт на ноги — идти и стрелять можно лишь из неё (ГД-решение 2026-11-23/15).
                float share = poseTimer > dt ? dt / poseTimer : 1f;
                tumble = math.lerp(tumble, 0f, share);
                float turn = homeHeading - heading;
                heading += math.atan2(math.sin(turn), math.cos(turn)) * share;
                poseTimer -= dt;
                if (poseTimer <= 0f)
                {
                    pose = CrowdPose.Standing;
                    poseTimer = 0f;
                    tumble = 0f;
                    heading = homeHeading;
                }
            }

            velocity = ClampLength(velocity, Physics.MaxSpeed);
            verticalSpeed = math.clamp(verticalSpeed, -Physics.MaxSpeed, Physics.MaxSpeed);

            if (pose == CrowdPose.Standing && steer.Active && (height > 0f || steer.Altitude > 0f))
            {
                // Летун на ногах держит свою высоту без гравитации: набирает её и сбрасывает к цели строя.
                float climb = steer.ClimbSpeed * dt;
                height = math.max(0f, height + math.clamp(steer.Altitude - height, -climb, climb));
                verticalSpeed = 0f;
            }

            float2 drive = float2.zero;
            if (pose == CrowdPose.Standing)
            {
                float stagger = 1f - math.saturate(math.length(velocity) / Physics.StaggerSpeed);
                drive = moveDirection * (kind.MoveSpeed * speedFactor * freeAhead * stagger * dt);
            }

            // Тормоз режет свой ход и полёт по плоскости, но не расталкивание: иначе замедленная гуща схлопнулась бы.
            float2 displacement = (drive + velocity * dt) * (1f - control.Brake) + push + control.Drift * dt;
            if (pose == CrowdPose.Standing && math.lengthsq(velocity) < Physics.RestSpeed * Physics.RestSpeed) spent = false;

            // Фигура в строю держит курс отряда и доворачивает к нему плавно; без строя — прежнее правило.
            float nextHeading = pose != CrowdPose.Standing ? heading
                : steer.Active ? TurnToAngle(heading, steer.Heading)
                : !Params.FixedHeading ? TurnTowards(heading, drive + push, kind.MoveSpeed) : heading;

            Next[index] = new CrowdAgent
            {
                Position = position + displacement,
                Heading = nextHeading,
                Kind = self.Kind,
                Velocity = velocity,
                Height = height,
                VerticalSpeed = verticalSpeed,
                Pose = pose,
                PoseTimer = poseTimer,
                Impact = impact,
                KineticSpent = spent,
                Tumble = tumble,
                TumbleSpeed = tumbleSpeed,
                TumbleYaw = tumbleYaw,
                SpinSpeed = spinSpeed,
                HomeHeading = homeHeading,
            };
        }

        /// <summary>
        /// Сколько тело переворачивается на свою верхнюю грань: <see cref="CrowdPhysics.RecoverSeconds"/> на четверть
        /// оборота — с бока быстрее, со спины вдвое дольше, вставшее на верх только доворачивает курс.
        /// </summary>
        private float RecoverTime(float tumble) =>
            Physics.RecoverSeconds * math.max(0.35f, math.abs(tumble) / (math.PI * 0.5f));

        /// <summary>
        /// Удар, оторвавший тело от земли, закручивает его: кувырок по ходу удара и вращение вокруг вертикали со
        /// знаком и долей, зависящими только от фигуры — разброс без случайности, сим детерминирован.
        /// </summary>
        private void Kick(int index, float3 kick, ref float tumbleSpeed, ref float tumbleYaw, ref float spinSpeed)
        {
            float strength = math.length(kick);
            float horizontal = math.length(kick.xy);
            if (horizontal > 1e-3f) tumbleYaw = math.atan2(kick.x, kick.y);

            uint hash = math.hash(new uint2((uint)index, 0x9E37u));
            float share = 0.6f + 0.8f * ((hash & 0xFFFF) / 65535f);
            float sign = (hash & 0x10000u) != 0 ? 1f : -1f;
            tumbleSpeed = math.min(MaxTumbleSpeed, tumbleSpeed + math.max(horizontal, strength * 0.5f) * Physics.TumbleRate * share);
            spinSpeed = math.clamp(spinSpeed + strength * Physics.SpinRate * share * sign, -MaxTumbleSpeed, MaxTumbleSpeed);
        }

        /// <summary>
        /// Обход соседей с физикой: расталкивание и свободный ход (как в прежней ветке), толчок от сильнейшего
        /// налетающего соседа и число тел, в которые налетает сама фигура.
        /// </summary>
        /// <remarks>
        /// Домино считается по скорости сближения пары вдоль линии центров, а не по скорости соседа: когда сбитый
        /// уже летит вровень с налетевшим, сближения нет, и цепочка не разгоняет его на каждом тике заново. Соседи
        /// выше <see cref="CrowdPhysics.HitHeight"/> пролетают над толпой и не задевают никого.
        /// </remarks>
        private float2 Contacts(int index, float2 position, float2 velocity, float bodyRadius, float mass, float2 moveDirection,
            out float freeAhead, out float2 dominoKick, out float dominoClosing, out int hits)
        {
            int2 center = Layout.CellCoord(position);
            float2 push = float2.zero;
            int neighbors = 0;
            freeAhead = 1f;
            dominoKick = float2.zero;
            dominoClosing = 0f;
            hits = 0;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int2 coord = center + new int2(dx, dy);
                    if (math.any(coord < 0) || math.any(coord >= Layout.Dimensions)) continue;

                    int cell = Layout.CellIndex(coord);
                    int end = CellStart[cell + 1];
                    for (int k = CellStart[cell]; k < end; k++)
                    {
                        int other = SortedAgents[k];
                        if (other == index) continue;

                        CrowdAgent neighbour = Current[other];
                        if (neighbour.Height > Physics.HitHeight) continue;

                        float reach = bodyRadius + Kinds[neighbour.Kind].BodyRadius;
                        float2 away = position - neighbour.Position;
                        float distanceSq = math.lengthsq(away);
                        if (distanceSq >= reach * reach) continue;

                        float distance = math.sqrt(distanceSq);
                        float2 direction = distance > 1e-5f ? away / distance : CoincidentDirection(index, other);
                        push += direction * ((reach - distance) * 0.5f);

                        if (math.dot(-direction, moveDirection) > FrontConeCos)
                        {
                            float blockStart = reach * BlockedAtContactShare;
                            freeAhead = math.min(freeAhead, math.saturate((distance - blockStart) / (reach - blockStart)));
                        }

                        // Сближение пары одинаково для обеих сторон, поэтому налетевшим считается тот, чья собственная
                        // скорость вдоль линии центров больше; при равенстве — меньший индекс. Так обе стороны
                        // приходят к одному ответу, не видя решения друг друга.
                        float theirs = math.dot(neighbour.Velocity, direction);
                        float mine = math.dot(velocity, -direction);
                        float closing = theirs + mine;
                        if (closing >= Physics.DominoMinSpeed)
                        {
                            bool theyHit = theirs > mine || (theirs == mine && other < index);
                            if (!theyHit)
                            {
                                hits++;
                            }
                            else if (closing > dominoClosing)
                            {
                                float massRatio = math.clamp(KindMass[neighbour.Kind] / mass, 0.25f, 2f);
                                dominoClosing = closing;
                                dominoKick = direction * (closing * Physics.DominoTransfer * massRatio);
                            }
                        }

                        if (++neighbors >= Params.MaxNeighbors) return Clamp(push * Params.SeparationStiffness);
                    }
                }
            }

            return Clamp(push * Params.SeparationStiffness);
        }

        private static float2 ClampLength(float2 value, float max)
        {
            float lengthSq = math.lengthsq(value);
            return lengthSq > max * max ? value * (max / math.sqrt(lengthSq)) : value;
        }

        /// <summary>
        /// Единичное направление хода — к цели, если фигура дальше своей дистанции, и от неё, если ближе дистанции
        /// отступа, — и доля полной скорости с плавным торможением у края полосы.
        /// </summary>
        private float2 MoveDirection(float2 position, CrowdKind kind, out float speedFactor)
        {
            float2 toGoal = Params.Goal - position;
            float distance = math.length(toGoal);
            speedFactor = 0f;
            if (distance < 1e-5f) return float2.zero;

            float2 direction = toGoal / distance;
            if (distance > kind.StopDistance)
            {
                speedFactor = math.saturate((distance - kind.StopDistance) / Params.SlowDistance);
                return direction;
            }

            if (distance < kind.RetreatDistance)
            {
                speedFactor = math.saturate((kind.RetreatDistance - distance) / Params.SlowDistance);
                return -direction;
            }

            return float2.zero;
        }

        /// <summary>
        /// Направление к своей цели и доля скорости: у цели ход плавно гаснет, множитель цели разгоняет догоняющих и
        /// бегущих.
        /// </summary>
        private float2 SteerDirection(float2 position, CrowdSteer steer, out float speedFactor)
        {
            float2 toGoal = steer.Goal - position;
            float distance = math.length(toGoal);
            speedFactor = 0f;
            if (distance < 0.02f) return float2.zero;

            speedFactor = math.saturate(distance / Params.SlowDistance) * steer.SpeedScale;
            return toGoal / distance;
        }

        private float TurnToAngle(float heading, float target)
        {
            float delta = target - heading;
            delta = math.atan2(math.sin(delta), math.cos(delta));
            float maxTurn = Params.TurnRate * Params.TickDuration;
            return heading + math.clamp(delta, -maxTurn, maxTurn);
        }

        /// <summary>
        /// Сдвиг от расталкивания и доля свободного хода вперёд, 0..1.
        /// </summary>
        /// <remarks>
        /// Свободный ход гасит напор, когда прямо по курсу вплотную стоит сосед. Без него каждый слой толпы давит
        /// на следующий, сжатие копится к ядру, и позиционное расталкивание его не разжимает: 2 000 фигур под
        /// постоянным напором складывались в тысячи вложенных пар (тест «толпа не схлопывается»).
        /// </remarks>
        private float2 SeparationPush(int index, float2 position, float bodyRadius, float2 moveDirection, out float freeAhead)
        {
            int2 center = Layout.CellCoord(position);
            float2 push = float2.zero;
            int neighbors = 0;
            freeAhead = 1f;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int2 coord = center + new int2(dx, dy);
                    if (math.any(coord < 0) || math.any(coord >= Layout.Dimensions)) continue;

                    int cell = Layout.CellIndex(coord);
                    int end = CellStart[cell + 1];
                    for (int k = CellStart[cell]; k < end; k++)
                    {
                        int other = SortedAgents[k];
                        if (other == index) continue;

                        CrowdAgent neighbour = Current[other];
                        float reach = bodyRadius + Kinds[neighbour.Kind].BodyRadius;
                        float2 away = position - neighbour.Position;
                        float distanceSq = math.lengthsq(away);
                        if (distanceSq >= reach * reach) continue;

                        float distance = math.sqrt(distanceSq);
                        float2 direction = distance > 1e-5f ? away / distance : CoincidentDirection(index, other);
                        push += direction * ((reach - distance) * 0.5f);

                        // Сосед впереди, если он в конусе ±60° от курса.
                        if (math.dot(-direction, moveDirection) > FrontConeCos)
                        {
                            float blockStart = reach * BlockedAtContactShare;
                            freeAhead = math.min(freeAhead, math.saturate((distance - blockStart) / (reach - blockStart)));
                        }

                        if (++neighbors >= Params.MaxNeighbors) return Clamp(push * Params.SeparationStiffness);
                    }
                }
            }

            return Clamp(push * Params.SeparationStiffness);
        }

        private float2 Clamp(float2 push)
        {
            float lengthSq = math.lengthsq(push);
            float max = Params.MaxPushPerTick;
            return lengthSq > max * max ? push * (max / math.sqrt(lengthSq)) : push;
        }

        /// <summary>
        /// Направление развода двух фигур, стоящих в одной точке. Зависит только от пары и противоположно для двух
        /// её сторон, поэтому фигуры расходятся, а не уезжают вместе.
        /// </summary>
        private static float2 CoincidentDirection(int self, int other)
        {
            uint low = (uint)math.min(self, other);
            uint high = (uint)math.max(self, other);
            float angle = (math.hash(new uint2(low, high)) & 0xFFFF) / 65536f * (2f * math.PI);
            math.sincos(angle, out float sin, out float cos);
            float side = self < other ? 1f : -1f;
            return new float2(cos, sin) * side;
        }

        private float TurnTowards(float heading, float2 displacement, float moveSpeed)
        {
            // Доворот только на заметном шаге: в сжатой толпе сдвиги от расталкивания мелкие и
            // разнонаправленные, и следование за ними крутит фигуру на месте.
            float minStep = moveSpeed * Params.TickDuration * 0.25f;
            if (math.lengthsq(displacement) < minStep * minStep) return heading;

            float target = math.atan2(displacement.x, displacement.y);
            float delta = target - heading;
            delta = math.atan2(math.sin(delta), math.cos(delta));
            float maxTurn = Params.TurnRate * Params.TickDuration;
            return heading + math.clamp(delta, -maxTurn, maxTurn);
        }
    }
}
