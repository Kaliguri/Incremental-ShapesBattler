using System;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Кулак ветра в пути: полупрозрачный брусок, который едет вперёд от героя.</summary>
    public struct WindWave
    {
        /// <summary>Id волны: враг, уже задетый ею, повторно не бьётся.</summary>
        public uint Id;

        public float2 Origin;

        /// <summary>Единичное направление пути.</summary>
        public float2 Direction;

        /// <summary>Сколько метров волна уже прошла и сколько всего пройдёт.</summary>
        public float Travelled, Range;

        /// <summary>Центр бруска на этом тике и на прошлом — для интерполяции в показе.</summary>
        public float2 Center;
        public float2 PreviousCenter;

        /// <summary>Половина ширины поперёк пути, половина длины по ходу и высота бруска, м.</summary>
        public float HalfWidth, HalfLength, Height;

        /// <summary>Попадает ли в брусок круг радиуса <paramref name="radius"/> вокруг точки на земле.</summary>
        public bool Covers(float2 point, float radius)
        {
            float2 offset = point - Center;
            float along = math.dot(offset, Direction);
            float side = math.dot(offset, new float2(-Direction.y, Direction.x));
            return math.abs(along) <= HalfLength + radius && math.abs(side) <= HalfWidth + radius;
        }
    }

    /// <summary>Вихрь-торнадо в точке арены.</summary>
    public struct Vortex
    {
        /// <summary>Id торнадо: по нему снаряд в воронке находит своё торнадо.</summary>
        public uint Id;

        public float2 Center;

        /// <summary>Сколько секунд вихрь уже крутит.</summary>
        public float Elapsed;
    }

    public sealed partial class KineticSim
    {
        private readonly float[] _cooldowns = new float[KineticSkillRules.Count];
        private NativeList<WindWave> _waves;
        private NativeList<Vortex> _vortices;
        private NativeList<PendingCast> _pending;
        private uint _nextWaveId;
        private uint _nextVortexId;
        private float _flowLeft;
        private float2 _pulseCenter;
        private float _pulseRadius = -1f;
        private float _pulsePreviousRadius = -1f;

        /// <summary>Волны Кулака ветра в пути.</summary>
        public NativeArray<WindWave> Waves => _waves.AsArray();

        /// <summary>Вихри на арене.</summary>
        public NativeArray<Vortex> Vortices => _vortices.AsArray();

        /// <summary>Сколько секунд ещё действует Поток ветра; ноль — не действует.</summary>
        public float FlowLeft => _flowLeft;

        /// <summary>Центр сферы Телекинеза — где стоял герой, когда её выпустил.</summary>
        public float2 PulseCenter => _pulseCenter;

        /// <summary>Радиус сферы Телекинеза на этом тике; меньше нуля — сферы нет.</summary>
        public float PulseRadius => _pulseRadius;

        /// <summary>Радиус сферы Телекинеза на прошлом тике — для интерполяции в показе.</summary>
        public float PulsePreviousRadius => _pulsePreviousRadius;

        /// <summary>Открыт ли навык в этой попытке.</summary>
        public bool Has(KineticSkill skill) => (_skills & (KineticSkillSet)(1 << (int)skill)) != 0;

        /// <summary>Сколько секунд осталось до готовности навыка.</summary>
        public float CooldownLeft(KineticSkill skill) => _cooldowns[(int)skill];

        /// <summary>
        /// Просит применить навык на следующем тике. <paramref name="aim"/> — точка арены под курсором: Кулак ветра бьёт
        /// в её сторону, Вихрь встаёт в неё; остальные навыки работают вокруг героя. Возвращает, принят ли каст: на
        /// откате, без маны, закрытый деревом, у мёртвого героя или при уже принятом касте того же навыка — нет.
        /// </summary>
        public bool TryCast(KineticSkill skill, float2 aim)
        {
            if ((int)skill < 0 || (int)skill >= KineticSkillRules.Count) throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            if (!_hero.Alive || !Has(skill) || _cooldowns[(int)skill] > 0f || _hero.Mana < _rules.Skills.ManaOf(skill)) return false;
            for (int i = 0; i < _pending.Length; i++)
            {
                if (_pending[i].Skill == skill) return false;
            }

            _pending.Add(new PendingCast { Skill = skill, Aim = aim });
            return true;
        }

        private void InitSkills()
        {
            _waves = new NativeList<WindWave>(4, Allocator.Persistent);
            _vortices = new NativeList<Vortex>(4, Allocator.Persistent);
            _pending = new NativeList<PendingCast>(4, Allocator.Persistent);
        }

        private void ResetSkills()
        {
            Array.Clear(_cooldowns, 0, _cooldowns.Length);
            _waves.Clear();
            _vortices.Clear();
            _pending.Clear();
            _nextWaveId = 0;
            _nextVortexId = 0;
            _flowLeft = 0f;
            _pulseRadius = -1f;
            _pulsePreviousRadius = -1f;
        }

        private void DisposeSkills()
        {
            if (_waves.IsCreated) _waves.Dispose();
            if (_vortices.IsCreated) _vortices.Dispose();
            if (_pending.IsCreated) _pending.Dispose();
        }

        /// <summary>Касты, принятые между тиками, и толчки вихрей — в ящик толпы до её шага.</summary>
        private void ApplySkillForces(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            for (int i = 0; i < _cooldowns.Length; i++) _cooldowns[i] = math.max(0f, _cooldowns[i] - dt);
            _flowLeft = math.max(0f, _flowLeft - dt);

            if (_hero.Alive)
            {
                for (int i = 0; i < _pending.Length; i++) Cast(_pending[i]);
            }

            _pending.Clear();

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
        }

        /// <summary>
        /// Торнадо подхватывает вражеские снаряды; волны Кулака ветра идут вперёд и бьют всех, кого накрыл круг, по
        /// разу на волну, и отбивают снаряды на пути.
        /// </summary>
        private void TickSkills(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            CaptureShots(rules);
            SpreadPulse(rules, dt);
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
                    float2 away = math.normalizesafe(_crowd.Current[index].Position - wave.Origin, wave.Direction);
                    Strike(index, rules.FistDamage, away * rules.FistImpulse, rules.FistLift, KineticHit.WindFist);
                }

                // Вражеские снаряды, которые накрыл брусок, отлетают от героя и становятся его снарядами.
                for (int i = 0; i < _shots.Length; i++)
                {
                    KineticShot shot = _shots[i];
                    if (!shot.Hostile || shot.TornadoId != 0 || shot.Height > wave.Height || !wave.Covers(shot.Position, shot.Radius)) continue;

                    Return(ref shot, math.normalizesafe(shot.Position - wave.Origin, wave.Direction), rules);
                    shot.Kind = ShotKind.Reflected;
                    _shots[i] = shot;
                    Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
                }

                if (wave.Travelled >= wave.Range) _waves.RemoveAtSwapBack(w);
                else _waves[w] = wave;
            }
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
                case KineticSkill.WindFist:
                {
                    _hero.Facing = direction;
                    var wave = new WindWave
                    {
                        Id = ++_nextWaveId,
                        Origin = _hero.Position,
                        Direction = direction,
                        Range = rules.FistRange,
                        HalfWidth = rules.FistWidth * 0.5f,
                        HalfLength = rules.FistLength * 0.5f,
                        Height = rules.FistHeight,
                        Center = _hero.Position + direction * (rules.FistLength * 0.5f),
                        PreviousCenter = _hero.Position + direction * (rules.FistLength * 0.5f),
                    };
                    _waves.Add(wave);
                    Emit(KineticEventKind.WindFist, _hero.Position, direction, rules.FistRange);
                    break;
                }

                case KineticSkill.Vortex:
                {
                    float distance = math.length(toAim);
                    float2 center = distance > rules.VortexMaxRange ? _hero.Position + direction * rules.VortexMaxRange : cast.Aim;
                    _vortices.Add(new Vortex { Id = ++_nextVortexId, Center = center });
                    Emit(KineticEventKind.Vortex, center, float2.zero, rules.VortexRadius);
                    break;
                }

                case KineticSkill.WindFlow:
                    _flowLeft = rules.FlowDuration;
                    Emit(KineticEventKind.WindFlow, _hero.Position, float2.zero, rules.FlowRadius);
                    break;

                case KineticSkill.Telekinesis:
                    _pulseCenter = _hero.Position;
                    _pulseRadius = 0f;
                    _pulsePreviousRadius = 0f;
                    Emit(KineticEventKind.Telekinesis, _hero.Position, float2.zero, rules.TelekinesisRadius);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(cast), cast.Skill, null);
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
        /// наносит: бьёт падение через кинетику. Выкинутое тело воронка не подхватывает, пока оно не встанет.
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
                if (enemy.VortexEjected) continue;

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
                    if (!shot.Hostile || shot.TornadoId != 0 || shot.Height > rules.VortexHeight) continue;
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
        /// Снаряд в воронке: кружит по её стенке и поднимается; на своей высоте вылетает наружу и падает дугой уже
        /// снарядом героя. Торнадо кончилось раньше — вылетает сразу. Возвращает, отработал ли снаряд (никогда).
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

        /// <summary>
        /// Сфера Телекинеза (ГД-решение 2026-11-23/17): расходится от точки выпуска и отталкивает от героя каждый
        /// вражеский снаряд, через который прошёл её фронт, — он становится снарядом героя. Снаряды за фронтом и
        /// снаряды, залетевшие внутрь уже после него, не трогает.
        /// </summary>
        private void SpreadPulse(KineticSkillRules rules, float dt)
        {
            if (_pulseRadius < 0f) return;

            _pulsePreviousRadius = _pulseRadius;
            _pulseRadius = math.min(rules.TelekinesisRadius, _pulseRadius + rules.TelekinesisSpeed * dt);
            float inner = _pulsePreviousRadius - 0.5f;
            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (!shot.Hostile || shot.TornadoId != 0) continue;

                float distance = math.distance(shot.Position, _pulseCenter);
                if (distance < inner || distance > _pulseRadius) continue;

                Return(ref shot, math.normalizesafe(shot.Position - _pulseCenter, -math.normalizesafe(shot.Velocity)), rules);
                shot.Kind = ShotKind.Returned;
                _shots[i] = shot;
                Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
            }

            if (_pulseRadius >= rules.TelekinesisRadius) _pulseRadius = _pulsePreviousRadius = -1f;
        }

        /// <summary>
        /// Зеркально отражает вражеский снаряд, вошедший в Поток ветра: от окружности вокруг героя, как от стенки.
        /// Возвращает, отразился ли.
        /// </summary>
        private bool TryReflect(ref KineticShot shot)
        {
            if (_flowLeft <= 0f || !shot.Hostile) return false;

            float2 fromHero = shot.Position - _hero.Position;
            float distance = math.length(fromHero);
            if (distance > _rules.Skills.FlowRadius) return false;

            float2 normal = distance > 1e-4f ? fromHero / distance : -math.normalizesafe(shot.Velocity, new float2(0f, 1f));
            float2 velocity = shot.Kind == ShotKind.Lob ? shot.Target - shot.Origin : shot.Velocity;

            // Снаряд, уже уходящий от героя, не трогаем; летящий к нему — зеркалим по нормали окружности.
            float along = math.dot(velocity, normal);
            float2 mirrored = along < 0f ? velocity - 2f * along * normal : velocity;
            Return(ref shot, math.normalizesafe(mirrored, normal), _rules.Skills);
            shot.Kind = ShotKind.Reflected;
            Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
            return true;
        }

        /// <summary>Переводит вражеский снаряд на сторону героя: прямой полёт в заданную сторону.</summary>
        private void Return(ref KineticShot shot, float2 direction, KineticSkillRules rules)
        {
            shot.Hostile = false;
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
        }
    }
}
