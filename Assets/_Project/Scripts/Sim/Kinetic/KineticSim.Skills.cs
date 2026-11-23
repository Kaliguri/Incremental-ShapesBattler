using System;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Волна Кулака ветра в пути: полупрозрачный круг, который идёт вперёд и растёт.</summary>
    public struct WindWave
    {
        /// <summary>Id волны: враг, уже задетый ею, повторно не бьётся.</summary>
        public uint Id;

        public float2 Origin;

        /// <summary>Единичное направление пути.</summary>
        public float2 Direction;

        /// <summary>Сколько метров волна уже прошла и сколько всего пройдёт.</summary>
        public float Travelled, Range;

        /// <summary>Центр и радиус круга на этом тике.</summary>
        public float2 Center;
        public float Radius;

        /// <summary>Центр и радиус на прошлом тике — для интерполяции в показе.</summary>
        public float2 PreviousCenter;
        public float PreviousRadius;
    }

    /// <summary>Вихрь в точке арены.</summary>
    public struct Vortex
    {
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
        private float _flowLeft;

        /// <summary>Волны Кулака ветра в пути.</summary>
        public NativeArray<WindWave> Waves => _waves.AsArray();

        /// <summary>Вихри на арене.</summary>
        public NativeArray<Vortex> Vortices => _vortices.AsArray();

        /// <summary>Сколько секунд ещё действует Поток ветра; ноль — не действует.</summary>
        public float FlowLeft => _flowLeft;

        /// <summary>Сколько секунд осталось до готовности навыка.</summary>
        public float CooldownLeft(KineticSkill skill) => _cooldowns[(int)skill];

        /// <summary>
        /// Просит применить навык на следующем тике. <paramref name="aim"/> — точка арены под курсором: Кулак ветра бьёт
        /// в её сторону, Вихрь встаёт в неё; остальные навыки работают вокруг героя. Возвращает, принят ли каст: на
        /// откате, у мёртвого героя или при уже принятом касте того же навыка — нет.
        /// </summary>
        public bool TryCast(KineticSkill skill, float2 aim)
        {
            if ((int)skill < 0 || (int)skill >= KineticSkillRules.Count) throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            if (!_hero.Alive || _cooldowns[(int)skill] > 0f) return false;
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
            _flowLeft = 0f;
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
                Swirl(vortex.Center, rules);
            }
        }

        /// <summary>Волны Кулака ветра идут вперёд и бьют всех, кого накрыл круг, по разу на волну.</summary>
        private void TickSkills(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            for (int w = _waves.Length - 1; w >= 0; w--)
            {
                WindWave wave = _waves[w];
                wave.PreviousCenter = wave.Center;
                wave.PreviousRadius = wave.Radius;
                wave.Travelled = math.min(wave.Range, wave.Travelled + rules.FistSpeed * dt);
                float progress = wave.Travelled / wave.Range;
                wave.Center = wave.Origin + wave.Direction * wave.Travelled;
                wave.Radius = math.lerp(rules.FistStartRadius, rules.FistEndRadius, progress);

                QueryRadius(wave.Center, wave.Radius, includeAirborne: false);
                for (int q = 0; q < _query.Length; q++)
                {
                    int index = _query[q];
                    KineticEnemy enemy = _enemies[index];
                    if (enemy.WaveStamp == wave.Id) continue;

                    enemy.WaveStamp = wave.Id;
                    _enemies[index] = enemy;

                    // Толкает вдоль волны, чуть разводя в стороны от её оси: толпа расступается веером.
                    float2 radial = math.normalizesafe(_crowd.Current[index].Position - wave.Center, wave.Direction);
                    float2 push = math.normalizesafe(wave.Direction * 0.8f + radial * 0.35f, wave.Direction);
                    Strike(index, rules.FistDamage, push * rules.FistImpulse, rules.FistLift, KineticHit.WindFist);
                }

                if (wave.Travelled >= wave.Range) _waves.RemoveAtSwapBack(w);
                else _waves[w] = wave;
            }
        }

        private void Cast(PendingCast cast)
        {
            KineticSkillRules rules = _rules.Skills;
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
                        Center = _hero.Position,
                        Radius = rules.FistStartRadius,
                        PreviousCenter = _hero.Position,
                        PreviousRadius = rules.FistStartRadius,
                    };
                    _waves.Add(wave);
                    Emit(KineticEventKind.WindFist, _hero.Position, direction, rules.FistRange);
                    break;
                }

                case KineticSkill.Vortex:
                {
                    float distance = math.length(toAim);
                    float2 center = distance > rules.VortexMaxRange ? _hero.Position + direction * rules.VortexMaxRange : cast.Aim;
                    _vortices.Add(new Vortex { Center = center });
                    Emit(KineticEventKind.Vortex, center, float2.zero, rules.VortexRadius);
                    break;
                }

                case KineticSkill.WindFlow:
                    _flowLeft = rules.FlowDuration;
                    Emit(KineticEventKind.WindFlow, _hero.Position, float2.zero, rules.FlowRadius);
                    break;

                case KineticSkill.Telekinesis:
                    Telekinesis(rules);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(cast), cast.Skill, null);
            }
        }

        /// <summary>
        /// Вихрь тянет всех в радиусе по спирали к центру, а стоящих в ядре подбрасывает. Урона сам не наносит: бьёт
        /// падение через кинетику (ГД-решение 2026-11-23/3).
        /// </summary>
        private void Swirl(float2 center, KineticSkillRules rules)
        {
            QueryRadius(center, rules.VortexRadius, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                CrowdAgent agent = _crowd.Current[index];
                float2 toCenter = center - agent.Position;
                float distance = math.length(toCenter);
                float2 inward = distance > 1e-4f ? toCenter / distance : float2.zero;
                float2 tangent = new float2(-inward.y, inward.x);
                float falloff = 1f - math.saturate(distance / rules.VortexRadius) * 0.5f;
                float2 wanted = (tangent * rules.VortexSwirlSpeed + inward * rules.VortexPullSpeed) * falloff;

                // Вихрь держит тело на своей скорости, а не разгоняет его каждый тик: без этого спираль
                // раскручивает тела до потолка скорости за секунду.
                float lift = agent.Pose == CrowdPose.Standing && distance <= rules.VortexCoreRadius ? rules.VortexLiftSpeed : 0f;
                _crowd.AddVelocity(index, wanted - agent.Velocity, lift);

                KineticEnemy enemy = _enemies[index];
                enemy.LastHit = KineticHit.Vortex;
                _enemies[index] = enemy;
            }
        }

        /// <summary>Хватает все вражеские снаряды в полёте и шлёт каждый обратно его отправителю.</summary>
        private void Telekinesis(KineticSkillRules rules)
        {
            RebuildIndexById();
            int grabbed = 0;
            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (!shot.Hostile) continue;

                float2 senderAt = _indexById.TryGetValue(shot.SenderId, out int sender) ? _crowd.Current[sender].Position : shot.SenderOrigin;
                Return(ref shot, math.normalizesafe(senderAt - shot.Position, -math.normalizesafe(shot.Velocity)), rules);
                shot.Kind = ShotKind.Returned;
                shot.TargetId = shot.SenderId;
                _shots[i] = shot;
                grabbed++;
            }

            Emit(KineticEventKind.Telekinesis, _hero.Position, float2.zero, grabbed);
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
