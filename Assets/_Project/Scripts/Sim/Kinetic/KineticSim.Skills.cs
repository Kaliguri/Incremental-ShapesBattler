using System;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Брусок Энергетического кулака в пути: полупрозрачный брусок, который едет вперёд от героя.</summary>
    public struct WindWave
    {
        /// <summary>Id удара: враг, уже задетый им, повторно не бьётся.</summary>
        public uint Id;

        public float2 Origin;

        /// <summary>Единичное направление пути.</summary>
        public float2 Direction;

        /// <summary>Сколько метров брусок уже прошёл и сколько всего пройдёт.</summary>
        public float Travelled, Range;

        /// <summary>Центр бруска на этом тике и на прошлом — для интерполяции в показе.</summary>
        public float2 Center;
        public float2 PreviousCenter;

        /// <summary>Половина ширины поперёк пути, половина длины по ходу и высота бруска, м.</summary>
        public float HalfWidth, HalfLength, Height;

        /// <summary>Урон и толчки с учётом зарядки.</summary>
        public float Damage, Impulse, Lift;

        /// <summary>Попадает ли в брусок круг радиуса <paramref name="radius"/> вокруг точки на земле.</summary>
        public bool Covers(float2 point, float radius)
        {
            float2 offset = point - Center;
            float along = math.dot(offset, Direction);
            float side = math.dot(offset, new float2(-Direction.y, Direction.x));
            return math.abs(along) <= HalfLength + radius && math.abs(side) <= HalfWidth + radius;
        }
    }

    /// <summary>Торнадо в точке арены.</summary>
    public struct Vortex
    {
        /// <summary>Id торнадо: по нему снаряд в воронке находит своё торнадо.</summary>
        public uint Id;

        public float2 Center;

        /// <summary>Сколько секунд торнадо уже крутит.</summary>
        public float Elapsed;
    }

    /// <summary>
    /// Активки кинетика: приём кастов, откаты и мана, ступени и удержания. Сами эффекты — в соседних частях: оборона
    /// (<c>KineticSim.Guard</c>), удары (<c>KineticSim.Strikes</c>), зоны (<c>KineticSim.Zones</c>).
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-26/1. Ввод не знает, как устроена активка: он зовёт <see cref="TryCast"/> (каст,
    /// вторая ступень, рекаст), <see cref="TryBeginHold"/> / <see cref="EndHold"/> (удержание) и каждый кадр
    /// <see cref="SetAim"/>. Касты и отпуски копятся между тиками и разбираются в начале следующего — так ввод с
    /// любой частотой кадров даёт тот же бой.
    ///
    /// Снаряд, который тронул навык героя, бьёт врагов и героя не ранит: деления на «наши» и «чужие» нет (Макс,
    /// 26.11.2026). В коде это <see cref="KineticShot.Hostile"/> = ложь.
    ///
    /// Время двух сортов: длительности эффектов идут секундами сима, а окна, где ждут игрока (рекаст Волны), —
    /// реальными, через <see cref="PassRealTime"/>.
    /// </remarks>
    public sealed partial class KineticSim
    {
        private readonly float[] _cooldowns = new float[KineticSkillRules.Count];
        private NativeList<WindWave> _waves;
        private NativeList<Vortex> _vortices;
        private NativeList<PendingCast> _pending;
        private uint _nextStrikeId;
        private uint _nextVortexId;
        private float2 _aim;

        /// <summary>Бруски Кулака в пути.</summary>
        public NativeArray<WindWave> Waves => _waves.AsArray();

        /// <summary>Торнадо на арене.</summary>
        public NativeArray<Vortex> Vortices => _vortices.AsArray();

        /// <summary>Куда игрок целится сейчас: по ней выходят удержания, отпущенные сами, и Пуля, брошенная сама.</summary>
        public float2 Aim => _aim;

        /// <summary>Открыт ли навык в этой попытке.</summary>
        public bool Has(KineticSkill skill) => (_skills & (KineticSkillSet)(1 << (int)skill)) != 0;

        /// <summary>Сколько секунд осталось до готовности навыка.</summary>
        public float CooldownLeft(KineticSkill skill) => _cooldowns[(int)skill];

        /// <summary>Точка арены под курсором: зовётся каждый кадр.</summary>
        public void SetAim(float2 aim) => _aim = aim;

        /// <summary>
        /// Каст в точку <paramref name="aim"/>. Для двухступенчатых, пока первая ступень идёт, — вторая ступень (бросок
        /// Пули, разрядка Стазиса, толчок Волны в окне рекаста); она бесплатна и не смотрит на откат.
        /// <paramref name="power"/> — доля зарядки 0..1 у кулака и рывка; <paramref name="from"/> — начало вектора у
        /// Сдвига (его центр), без него — <paramref name="aim"/>. Возвращает, принят ли каст: на откате, без маны,
        /// закрытый деревом, у мёртвого героя или при уже принятом касте того же навыка — нет. Удержания этим не
        /// начинаются — для них <see cref="TryBeginHold"/>.
        /// </summary>
        public bool TryCast(KineticSkill skill, float2 aim, float power = 0f, float2? from = null)
        {
            CheckSkill(skill);
            if (!_hero.Alive || Outcome != Battle.BattleOutcome.None || !Has(skill)) return false;

            // Вторая ступень бьёт туда, куда смотрел курсор в момент нажатия: бросок Пули летит к нему.
            _aim = aim;
            if (TryRecast(skill)) return true;
            if (KineticSkillRules.FormOf(skill) == KineticSkillForm.Hold || !Ready(skill)) return false;

            _pending.Add(new PendingCast { Skill = skill, Aim = aim, From = from ?? aim, Power = math.saturate(power) });
            return true;
        }

        /// <summary>
        /// Начинает удержание (Волна отрицания, Разрез мщения). Ложь — не время: откат, мана, уже держится или Волна
        /// ждёт рекаста (тогда нажатие — это <see cref="TryCast"/>).
        /// </summary>
        public bool TryBeginHold(KineticSkill skill, float2 aim)
        {
            CheckSkill(skill);
            if (KineticSkillRules.FormOf(skill) != KineticSkillForm.Hold) throw new ArgumentException($"{skill} is not held.", nameof(skill));
            if (!_hero.Alive || Outcome != Battle.BattleOutcome.None || !Has(skill) || !Ready(skill) || !HoldIdle(skill)) return false;

            _aim = aim;
            _pending.Add(new PendingCast { Skill = skill, Aim = aim, From = aim });
            return true;
        }

        /// <summary>Отпускает удержание; отпуск без идущего удержания ничего не делает.</summary>
        public void EndHold(KineticSkill skill)
        {
            CheckSkill(skill);
            switch (skill)
            {
                case KineticSkill.NegationWave:
                    _negationReleaseAsked = true;
                    break;
                case KineticSkill.VengefulSlash:
                    _slashReleaseAsked = true;
                    break;
                default:
                    throw new ArgumentException($"{skill} is not held.", nameof(skill));
            }
        }

        /// <summary>
        /// Ведёт окна, где ждут игрока, реальным временем кадра: на x2/x3 окно рекаста Волны остаётся тем же для руки.
        /// Бот без кадров зовёт его игровым временем своего шага.
        /// </summary>
        public void PassRealTime(float seconds)
        {
            if (seconds < 0f) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, null);

            TickNegationWindow(seconds);
        }

        /// <summary>Идёт ли сейчас эффект навыка: для подсветки клетки на HUD.</summary>
        public bool IsActive(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist: return _waves.Length > 0;
                case KineticSkill.Tornado: return _vortices.Length > 0;
                case KineticSkill.Destruction: return _destructionLeft > 0f;
                case KineticSkill.NegationWave: return _negation != NegationStage.Idle || _ringRadius >= 0f;
                case KineticSkill.EnergyDash: return _dash.Active;
                case KineticSkill.Impale: return _impales.Length > 0;
                case KineticSkill.Collapse: return _collapses.Length > 0;
                case KineticSkill.Shift: return _shifts.Length > 0;
                case KineticSkill.VengefulSlash: return _slashGuard || _crescents.Length > 0;
                case KineticSkill.TelekineticBullet: return _bulletHolding || _bullets.Length > 0;
                case KineticSkill.Stasis: return _spheres.Length > 0;
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        private static void CheckSkill(KineticSkill skill)
        {
            if ((int)skill < 0 || (int)skill >= KineticSkillRules.Count) throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
        }

        private bool Ready(KineticSkill skill)
        {
            if (_cooldowns[(int)skill] > 0f || _hero.Mana < _rules.Skills.ManaOf(skill)) return false;
            for (int i = 0; i < _pending.Length; i++)
            {
                if (_pending[i].Skill == skill) return false;
            }

            return true;
        }

        /// <summary>Вторая ступень идущего навыка; правда — нажатие ушло в неё.</summary>
        private bool TryRecast(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.TelekineticBullet when _bulletHolding:
                    _bulletThrowAsked = true;
                    return true;
                case KineticSkill.Stasis when _spheres.Length > 0:
                    _stasisReleaseAsked = true;
                    return true;
                case KineticSkill.NegationWave when _negation == NegationStage.Window:
                    _negationPushAsked = true;
                    return true;
                default:
                    return false;
            }
        }

        private bool HoldIdle(KineticSkill skill) =>
            skill == KineticSkill.NegationWave ? _negation == NegationStage.Idle : !_slashGuard;

        private void InitSkills()
        {
            _waves = new NativeList<WindWave>(4, Allocator.Persistent);
            _vortices = new NativeList<Vortex>(4, Allocator.Persistent);
            _pending = new NativeList<PendingCast>(4, Allocator.Persistent);
            InitGuard();
            InitStrikes();
            InitZones();
        }

        private void ResetSkills()
        {
            Array.Clear(_cooldowns, 0, _cooldowns.Length);
            _waves.Clear();
            _vortices.Clear();
            _pending.Clear();
            _nextStrikeId = 0;
            _nextVortexId = 0;
            _aim = _hero.Position + _hero.Facing;
            ResetGuard();
            ResetStrikes();
            ResetZones();
        }

        private void DisposeSkills()
        {
            if (_waves.IsCreated) _waves.Dispose();
            if (_vortices.IsCreated) _vortices.Dispose();
            if (_pending.IsCreated) _pending.Dispose();
            DisposeGuard();
            DisposeStrikes();
            DisposeZones();
        }

        /// <summary>
        /// До шага толпы: откаты, принятые касты и отпуски, затем всё, что держит, тормозит, несёт и толкает тела на
        /// этом шаге.
        /// </summary>
        private void ApplySkillForces(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            for (int i = 0; i < _cooldowns.Length; i++) _cooldowns[i] = math.max(0f, _cooldowns[i] - dt);

            if (_hero.Alive)
            {
                for (int i = 0; i < _pending.Length; i++) Cast(_pending[i]);
            }

            _pending.Clear();
            ApplyGuardForces(dt);
            ApplyStrikeForces(dt);
            ApplyZoneForces(dt);

            for (int v = _vortices.Length - 1; v >= 0; v--)
            {
                Vortex vortex = _vortices[v];
                vortex.Elapsed += dt;
                if (vortex.Elapsed >= rules.VortexDuration)
                {
                    _vortices.RemoveAtSwapBack(v);
                    continue;
                }

                _vortices[v] = vortex;
                Swirl(vortex, rules, dt);
            }

            ApplyHolds(dt);
        }

        /// <summary>После шага толпы и атак врагов, до снарядов: сметающие удары, гашение и заморозка снарядов.</summary>
        private void TickSkills(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            CaptureShots(rules);
            TickWaves(rules, dt);
            TickGuard(dt);
            TickStrikes(dt);
            TickZones();
        }

        private void Cast(PendingCast cast)
        {
            KineticSkillRules rules = _rules.Skills;
            float cost = rules.ManaOf(cast.Skill);
            if (_hero.Mana < cost) return;

            _hero.Mana -= cost;
            _cooldowns[(int)cast.Skill] = rules.CooldownOf(cast.Skill);
            float2 toAim = cast.Aim - _hero.Position;
            float2 direction = math.normalizesafe(toAim, _hero.Facing);

            switch (cast.Skill)
            {
                case KineticSkill.EnergyFist:
                    CastFist(direction, cast.Power, rules);
                    break;

                case KineticSkill.Tornado:
                {
                    float2 center = Clamp(cast.Aim, rules.VortexMaxRange);
                    _vortices.Add(new Vortex { Id = ++_nextVortexId, Center = center });
                    Emit(KineticEventKind.Tornado, center, float2.zero, rules.VortexRadius);
                    break;
                }

                case KineticSkill.Destruction:
                    CastDestruction(rules);
                    break;
                case KineticSkill.NegationWave:
                    BeginPull(rules);
                    break;
                case KineticSkill.VengefulSlash:
                    BeginGuard();
                    break;
                case KineticSkill.EnergyDash:
                    CastDash(direction, cast.Power, rules);
                    break;
                case KineticSkill.Impale:
                    CastImpale(direction, rules);
                    break;
                case KineticSkill.TelekineticBullet:
                    Grab(Clamp(cast.Aim, rules.BulletMaxRange), rules);
                    break;
                case KineticSkill.Collapse:
                    CastCollapse(Clamp(cast.Aim, rules.CollapseMaxRange), direction, rules);
                    break;
                case KineticSkill.Shift:
                {
                    float2 center = Clamp(cast.From, rules.ShiftMaxRange);
                    CastShift(center, math.normalizesafe(cast.Aim - cast.From, direction), rules);
                    break;
                }

                case KineticSkill.Stasis:
                    CastStasis(Clamp(cast.Aim, rules.StasisMaxRange), rules);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(cast), cast.Skill, null);
            }
        }

        /// <summary>Точка не дальше <paramref name="range"/> от героя: курсор дальше — эффект встаёт на краю.</summary>
        private float2 Clamp(float2 point, float range)
        {
            float2 offset = point - _hero.Position;
            float distance = math.length(offset);
            return distance > range ? _hero.Position + offset / distance * range : point;
        }

        /// <summary>Кулак: брусок вперёд к курсору; зарядка растит дальность, урон и отброс до <see cref="KineticSkillRules.FistChargeBoost"/>.</summary>
        private void CastFist(float2 direction, float power, KineticSkillRules rules)
        {
            float boost = math.lerp(1f, rules.FistChargeBoost, power);
            _hero.Facing = direction;
            float2 start = _hero.Position + direction * (rules.FistLength * 0.5f);
            _waves.Add(new WindWave
            {
                Id = ++_nextStrikeId,
                Origin = _hero.Position,
                Direction = direction,
                Range = rules.FistRange * boost,
                HalfWidth = rules.FistWidth * 0.5f,
                HalfLength = rules.FistLength * 0.5f,
                Height = rules.FistHeight,
                Center = start,
                PreviousCenter = start,
                Damage = rules.FistDamage * boost,
                Impulse = rules.FistImpulse * boost,
                Lift = rules.FistLift * boost,
            });
            Emit(KineticEventKind.EnergyFist, _hero.Position, direction, rules.FistRange * boost);
        }

        /// <summary>
        /// Бруски кулака идут вперёд и бьют всех, кого накрыл круг, по разу на брусок, и отбивают снаряды на пути.
        /// </summary>
        private void TickWaves(KineticSkillRules rules, float dt)
        {
            for (int w = _waves.Length - 1; w >= 0; w--)
            {
                WindWave wave = _waves[w];
                wave.PreviousCenter = wave.Center;
                wave.Travelled = math.min(wave.Range, wave.Travelled + rules.FistSpeed * dt);
                wave.Center = wave.Origin + wave.Direction * (wave.Travelled + wave.HalfLength);

                // Брусок высокий: накрывает и тех, кто летит невысоко, но не тех, кто уже над головами.
                QueryRadius(wave.Center, math.sqrt(wave.HalfWidth * wave.HalfWidth + wave.HalfLength * wave.HalfLength), includeAirborne: true);
                for (int q = 0; q < _query.Length; q++)
                {
                    int index = _query[q];
                    KineticEnemy enemy = _enemies[index];
                    CrowdAgent body = _crowd.Current[index];
                    if (enemy.WaveStamp == wave.Id || body.Height > wave.Height) continue;
                    if (!wave.Covers(body.Position, _crowd.Kinds[body.Kind].BodyRadius)) continue;

                    enemy.WaveStamp = wave.Id;
                    _enemies[index] = enemy;

                    // Отбрасывает строго от героя и вверх: враг отлетает, а не сдвигается (ГД-решение 2026-11-23/15).
                    float2 away = math.normalizesafe(body.Position - wave.Origin, wave.Direction);
                    Strike(index, wave.Damage, away * wave.Impulse, wave.Lift, KineticHit.Fist);
                }

                // Вражеские снаряды, которые накрыл брусок, отлетают от героя и бьют врагов.
                for (int i = 0; i < _shots.Length; i++)
                {
                    KineticShot shot = _shots[i];
                    if (!shot.Hostile || shot.TornadoId != 0 || shot.StasisId != 0 || shot.Height > wave.Height || !wave.Covers(shot.Position, shot.Radius)) continue;

                    Return(ref shot, math.normalizesafe(shot.Position - wave.Origin, wave.Direction), rules);
                    _shots[i] = shot;
                    Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
                }

                if (wave.Travelled >= wave.Range) _waves.RemoveAtSwapBack(w);
                else _waves[w] = wave;
            }
        }

        /// <summary>Радиус воронки торнадо на высоте <paramref name="height"/>: узкая у земли, широкая к верхушке.</summary>
        private static float FunnelRadius(KineticSkillRules rules, float height) =>
            math.lerp(rules.VortexCoreRadius, rules.VortexTopRadius, math.saturate(height / rules.VortexHeight));

        /// <summary>Высота, на которой торнадо выкинет тело или снаряд: своя у каждого, от доли высоты до верхушки.</summary>
        private static float EjectHeight(KineticSkillRules rules, uint who, uint vortex)
        {
            float share = (math.hash(new uint2(who, vortex)) & 0xFFFF) / 65535f;
            return rules.VortexHeight * math.lerp(rules.VortexEjectMinShare, 1f, share);
        }

        /// <summary>
        /// Торнадо (ГД-решения 2026-11-23/3, /15): тянет тела с земли к стенке воронки, крутит по ней и поднимает
        /// вверх; на своей высоте каждое тело выкидывает наружу — одних раньше, других с верхушки. Урона само не
        /// наносит: бьёт падение через кинетику. Выкинутое тело воронка не подхватывает, пока оно не встанет;
        /// замороженное и схваченное — не подхватывает вовсе.
        /// </summary>
        /// <remarks>
        /// Торнадо держит тело на своей скорости, а не разгоняет его каждый тик: толчок — разница между желаемой
        /// скоростью и нынешней, а по вертикали ещё и гравитация тика, чтобы тело в стенке шло вверх ровно.
        /// </remarks>
        private void Swirl(Vortex vortex, KineticSkillRules rules, float dt)
        {
            float gravity = _crowd.Physics.Gravity;
            float ground = _crowd.Physics.HitHeight;
            QueryRadius(vortex.Center, math.max(rules.VortexRadius, rules.VortexTopRadius), includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                KineticEnemy enemy = _enemies[index];
                if (enemy.VortexEjected || enemy.Held || enemy.HoldLeft > 0f || enemy.StasisId != 0) continue;

                CrowdAgent agent = _crowd.Current[index];
                float2 toCenter = vortex.Center - agent.Position;
                float distance = math.length(toCenter);
                if (agent.Height <= ground && distance > rules.VortexRadius) continue;
                if (agent.Height > rules.VortexHeight + 1f) continue;

                float2 inward = distance > 1e-4f ? toCenter / distance : new float2(1f, 0f);
                float2 tangent = new float2(-inward.y, inward.x);
                float wall = FunnelRadius(rules, agent.Height);
                float2 wanted = tangent * rules.VortexSwirlSpeed + inward * math.clamp((distance - wall) * 3f, -rules.VortexPullSpeed, rules.VortexPullSpeed);
                float vertical = 0f;

                if (agent.Height >= EjectHeight(rules, enemy.Id, vortex.Id))
                {
                    wanted = -inward * rules.VortexEjectSpeed + tangent * (rules.VortexSwirlSpeed * 0.5f);
                    vertical = rules.VortexEjectSpeed * 0.25f - agent.VerticalSpeed + gravity * dt;
                    enemy.VortexEjected = true;
                }
                else if (distance <= wall * 1.35f + 0.4f)
                {
                    vertical = rules.VortexRiseSpeed - agent.VerticalSpeed + gravity * dt;
                }

                _crowd.AddVelocity(index, wanted - agent.Velocity, vertical);
                enemy.LastHit = KineticHit.Vortex;
                _enemies[index] = enemy;
            }
        }

        /// <summary>Вражеские снаряды, залетевшие в радиус торнадо, уходят в воронку.</summary>
        private void CaptureShots(KineticSkillRules rules)
        {
            for (int v = 0; v < _vortices.Length; v++)
            {
                Vortex vortex = _vortices[v];
                float reach = rules.VortexRadius * rules.VortexRadius;
                for (int i = 0; i < _shots.Length; i++)
                {
                    KineticShot shot = _shots[i];
                    if (!shot.Hostile || shot.TornadoId != 0 || shot.StasisId != 0 || shot.Height > rules.VortexHeight) continue;
                    if (math.distancesq(shot.Position, vortex.Center) > reach) continue;

                    float2 offset = shot.Position - vortex.Center;
                    shot.TornadoId = vortex.Id;
                    shot.Orbit = math.atan2(offset.y, offset.x);
                    shot.EjectHeight = EjectHeight(rules, (uint)i * 2654435761u + shot.SenderId, vortex.Id);
                    shot.Hostile = false;
                    _shots[i] = shot;
                }
            }
        }

        /// <summary>
        /// Снаряд в воронке: кружит по её стенке и поднимается; на своей высоте вылетает наружу и падает дугой во
        /// врагов. Торнадо кончилось раньше — вылетает сразу. Возвращает, отработал ли снаряд (никогда).
        /// </summary>
        private bool UpdateInTornado(ref KineticShot shot, float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            float2 center = shot.Position;
            bool alive = false;
            for (int v = 0; v < _vortices.Length; v++)
            {
                if (_vortices[v].Id != shot.TornadoId) continue;
                center = _vortices[v].Center;
                alive = true;
                break;
            }

            float wall = FunnelRadius(rules, shot.Height);
            if (alive && shot.Height < shot.EjectHeight)
            {
                float2 before = shot.Position;
                shot.Height += rules.VortexRiseSpeed * dt;
                shot.Orbit += rules.VortexSwirlSpeed / math.max(0.5f, wall) * dt;
                math.sincos(shot.Orbit, out float sin, out float cos);
                shot.Position = center + new float2(cos, sin) * FunnelRadius(rules, shot.Height);
                shot.Velocity = (shot.Position - before) / dt;
                return false;
            }

            // Выброс: наружу от оси дугой на землю, с высоты, на которой отпустила воронка.
            float2 outward = math.normalizesafe(shot.Position - center, new float2(1f, 0f));
            float distance = rules.ReturnRange * 0.3f;
            shot.Kind = ShotKind.Flung;
            shot.TornadoId = 0;
            shot.StartHeight = shot.Height;
            shot.Origin = shot.Position;
            shot.Target = shot.Position + outward * distance;
            shot.Elapsed = 0f;
            shot.Duration = distance / rules.ReturnSpeed * 1.5f;
            shot.Velocity = outward * (distance / shot.Duration);
            shot.Apex = distance * _rules.LobArc;
            shot.Damage *= rules.ReturnDamageMultiplier;
            shot.Impulse = rules.ReturnImpulse;
            shot.Radius = _rules.LobRadius;
            return false;
        }

        /// <summary>Отбивает снаряд прямым полётом в заданную сторону: он бьёт первого врага на пути и героя не ранит.</summary>
        private void Return(ref KineticShot shot, float2 direction, KineticSkillRules rules)
        {
            shot.Hostile = false;
            shot.Kind = ShotKind.Reflected;
            shot.TargetId = 0;
            shot.Velocity = direction * rules.ReturnSpeed;
            shot.RangeLeft = rules.ReturnRange;
            shot.Height = math.max(_rules.ShotHeight, shot.Height);
            shot.Damage *= rules.ReturnDamageMultiplier;
            shot.Impulse = rules.ReturnImpulse;
            shot.Lift = 0f;
            shot.Radius = _rules.ShotRadius;
        }

        private struct PendingCast
        {
            public KineticSkill Skill;
            public float2 Aim;
            public float2 From;
            public float Power;
        }
    }
}
