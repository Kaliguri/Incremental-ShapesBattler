using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Где Волна отрицания в своём цикле.</summary>
    public enum NegationStage : byte
    {
        /// <summary>Не идёт.</summary>
        Idle = 0,

        /// <summary>Клавиша держится: тянет врагов и снаряды к герою.</summary>
        Pulling = 1,

        /// <summary>Отпущена: ждёт второго нажатия, пока не выйдет окно рекаста.</summary>
        Window = 2,

        /// <summary>Второе нажатие принято: идёт каст толчка.</summary>
        Casting = 3,
    }

    /// <summary>Полумесяц Разреза мщения: дуга, расходящаяся от точки выпуска к курсору.</summary>
    public struct Crescent
    {
        /// <summary>Id удара: враг, уже задетый дугой, повторно не бьётся.</summary>
        public uint Id;

        public float2 Origin;

        /// <summary>Единичное направление середины дуги.</summary>
        public float2 Direction;

        /// <summary>Радиус фронта на этом тике и на прошлом, м.</summary>
        public float Radius, PreviousRadius;

        /// <summary>Урон и толчок волны — от полученного в блоке урона.</summary>
        public float Damage, Impulse;
    }

    /// <summary>Оборона кинетика: Идеальное разрушение, Волна отрицания, Разрез мщения (ГД-решение 2026-11-26/1).</summary>
    public sealed partial class KineticSim
    {
        private float _destructionLeft;
        private NegationStage _negation;
        private float _negationHeld;
        private float _negationWindow;
        private float _negationCast;
        private bool _negationReleaseAsked;
        private bool _negationPushAsked;
        private float2 _ringCenter;
        private float _ringRadius = -1f;
        private float _ringPreviousRadius = -1f;
        private uint _ringId;
        private bool _slashGuard;
        private float _slashHeld;
        private float _slashTaken;
        private bool _slashReleaseAsked;
        private NativeList<Crescent> _crescents;

        /// <summary>Сколько секунд ещё гаснут снаряды вокруг героя; ноль — Разрушение не идёт.</summary>
        public float DestructionLeft => _destructionLeft;

        /// <summary>Где Волна отрицания в своём цикле.</summary>
        public NegationStage Negation => _negation;

        /// <summary>Сколько секунд держится притяжение Волны.</summary>
        public float NegationHeld => _negationHeld;

        /// <summary>Сколько реальных секунд ещё ждёт рекаст Волны.</summary>
        public float NegationWindow => _negationWindow;

        /// <summary>Центр фронта толчка Волны — где стоял герой, когда толкнул.</summary>
        public float2 RingCenter => _ringCenter;

        /// <summary>Радиус фронта толчка Волны на этом тике; меньше нуля — фронта нет.</summary>
        public float RingRadius => _ringRadius;

        /// <summary>Радиус фронта толчка на прошлом тике — для интерполяции в показе.</summary>
        public float RingPreviousRadius => _ringPreviousRadius;

        /// <summary>Поднят ли блок Разреза: герой стоит и гасит долю урона.</summary>
        public bool SlashGuard => _slashGuard;

        /// <summary>Сколько урона пришло в блок до гашения — от него сила волны.</summary>
        public float SlashTaken => _slashTaken;

        /// <summary>Сколько секунд держится блок.</summary>
        public float SlashHeld => _slashHeld;

        /// <summary>Полумесяцы Разреза в пути.</summary>
        public NativeArray<Crescent> Crescents => _crescents.AsArray();

        private void InitGuard() => _crescents = new NativeList<Crescent>(2, Allocator.Persistent);

        private void ResetGuard()
        {
            _destructionLeft = 0f;
            _negation = NegationStage.Idle;
            _negationHeld = _negationWindow = _negationCast = 0f;
            _negationReleaseAsked = _negationPushAsked = false;
            _ringRadius = _ringPreviousRadius = -1f;
            _slashGuard = false;
            _slashHeld = _slashTaken = 0f;
            _slashReleaseAsked = false;
            _crescents.Clear();
        }

        private void DisposeGuard()
        {
            if (_crescents.IsCreated) _crescents.Dispose();
        }

        private void CastDestruction(KineticSkillRules rules)
        {
            _destructionLeft = rules.DestructionDuration;
            Emit(KineticEventKind.Destruction, _hero.Position, float2.zero, rules.DestructionRadius);
        }

        private void BeginPull(KineticSkillRules rules)
        {
            _negation = NegationStage.Pulling;
            _negationHeld = 0f;
            Emit(KineticEventKind.NegationPull, _hero.Position, float2.zero, rules.NegationRadius);
        }

        private void BeginGuard()
        {
            _slashGuard = true;
            _slashHeld = 0f;
            _slashTaken = 0f;
            _hero.Order = HeroOrder.None;
            _hero.OrderTarget = -1;
            Emit(KineticEventKind.SlashGuard, _hero.Position, _hero.Facing, 0f);
        }

        /// <summary>До шага толпы: отпуски и рекасты, притяжение Волны, ход блока Разреза.</summary>
        private void ApplyGuardForces(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            _destructionLeft = math.max(0f, _destructionLeft - dt);

            if (_negation == NegationStage.Pulling)
            {
                _negationHeld += dt;
                if (_negationReleaseAsked || _negationHeld >= rules.NegationMaxHold || !_hero.Alive)
                {
                    _negation = NegationStage.Window;
                    _negationWindow = rules.NegationWindow;
                }
                else
                {
                    Pull(rules);
                }
            }

            _negationReleaseAsked = false;
            if (_negationPushAsked && _negation == NegationStage.Window)
            {
                _negation = NegationStage.Casting;
                _negationCast = rules.NegationCastTime;
            }

            _negationPushAsked = false;
            if (_negation == NegationStage.Casting)
            {
                _negationCast -= dt;
                if (_negationCast <= 0f) Push(rules);
            }

            if (_slashGuard)
            {
                _slashHeld += dt;
                if (_slashReleaseAsked || _slashHeld >= rules.SlashHold || !_hero.Alive) ReleaseSlash(rules);
            }

            _slashReleaseAsked = false;
        }

        /// <summary>
        /// Притяжение Волны: тела в радиусе несёт к герою течением, тем быстрее, чем дольше держится клавиша
        /// (ГД-решение 2026-11-26/1). Течение, а не толчок: отпустил — тянуть перестало сразу.
        /// </summary>
        private void Pull(KineticSkillRules rules)
        {
            float speed = math.lerp(rules.NegationPullMin, rules.NegationPullMax, math.saturate(_negationHeld / rules.NegationPullRamp));
            QueryRadius(_hero.Position, rules.NegationRadius, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                float2 toHero = _hero.Position - _crowd.Current[index].Position;
                float distance = math.length(toHero);
                if (distance <= rules.NegationHoverRadius + _rules.HeroRadius) continue;

                _crowd.Drift(index, toHero / distance * speed);
            }
        }

        /// <summary>Окно рекаста Волны идёт реальным временем; вышло — притянутые снаряды разлетаются во врагов.</summary>
        private void TickNegationWindow(float seconds)
        {
            if (_negation != NegationStage.Window) return;

            _negationWindow -= seconds;
            if (_negationWindow > 0f) return;

            _negationWindow = 0f;
            _negation = NegationStage.Idle;
            ScatterGathered(_rules.Skills);
        }

        /// <summary>Толчок Волны: притянутые снаряды уходят наружу, от героя расходится фронт.</summary>
        private void Push(KineticSkillRules rules)
        {
            _negation = NegationStage.Idle;
            _ringCenter = _hero.Position;
            _ringRadius = 0f;
            _ringPreviousRadius = 0f;
            _ringId = ++_nextStrikeId;
            ScatterGathered(rules);
            Emit(KineticEventKind.NegationPush, _hero.Position, float2.zero, rules.NegationRadius);
        }

        private void ScatterGathered(KineticSkillRules rules)
        {
            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (shot.Kind != ShotKind.Gathered) continue;

                Return(ref shot, math.normalizesafe(shot.Position - _hero.Position, new float2(0f, 1f)), rules);
                _shots[i] = shot;
                Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
            }
        }

        private void ReleaseSlash(KineticSkillRules rules)
        {
            _slashGuard = false;
            float damage = rules.SlashDamage + _slashTaken * rules.SlashDamagePerTaken;
            float impulse = math.min(rules.SlashMaxImpulse, rules.SlashImpulse + _slashTaken * rules.SlashImpulsePerTaken);
            float2 direction = math.normalizesafe(_aim - _hero.Position, _hero.Facing);
            _hero.Facing = direction;
            _crescents.Add(new Crescent
            {
                Id = ++_nextStrikeId,
                Origin = _hero.Position,
                Direction = direction,
                Radius = 0f,
                PreviousRadius = 0f,
                Damage = damage,
                Impulse = impulse,
            });
            Emit(KineticEventKind.SlashRelease, _hero.Position, direction, damage);
        }

        /// <summary>Урон в блок Разреза: копится полностью, до героя доходит остаток после гашения.</summary>
        private float GuardDamage(float damage)
        {
            if (!_slashGuard) return damage;

            _slashTaken += damage;
            return damage * (1f - _rules.Skills.SlashBlock);
        }

        /// <summary>После шага толпы: гашение снарядов, притяжение снарядов, фронт толчка, полумесяцы.</summary>
        private void TickGuard(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            if (_destructionLeft > 0f) DestroyShots(rules);
            if (_negation == NegationStage.Pulling) GatherShots(rules);
            SpreadRing(rules, dt);
            TickCrescents(rules, dt);
        }

        /// <summary>Идеальное разрушение: все обычные вражеские снаряды в радиусе вокруг героя гаснут.</summary>
        private void DestroyShots(KineticSkillRules rules)
        {
            float reach = rules.DestructionRadius * rules.DestructionRadius;
            for (int i = _shots.Length - 1; i >= 0; i--)
            {
                KineticShot shot = _shots[i];
                if (!shot.Hostile || math.distancesq(shot.Position, _hero.Position) > reach) continue;

                Emit(KineticEventKind.ShotDestroyed, shot.Position, shot.Velocity, 0f);
                _shots.RemoveAtSwapBack(i);
            }
        }

        /// <summary>Притяжение снарядов: вражеский снаряд в радиусе Волны становится безвредным и висит вокруг героя.</summary>
        private void GatherShots(KineticSkillRules rules)
        {
            float reach = rules.NegationRadius * rules.NegationRadius;
            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (!shot.Hostile || shot.TornadoId != 0 || shot.StasisId != 0) continue;
                if (math.distancesq(shot.Position, _hero.Position) > reach) continue;

                shot.Hostile = false;
                shot.Kind = ShotKind.Gathered;
                shot.Height = math.max(_rules.ShotHeight, shot.Height);
                shot.Radius = _rules.ShotRadius;
                _shots[i] = shot;
            }
        }

        /// <summary>Притянутый снаряд подтягивается к кольцу вокруг героя и кружит по нему, пока толчок не отправит.</summary>
        private bool UpdateGathered(ref KineticShot shot, float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            float2 fromHero = shot.Position - _hero.Position;
            float distance = math.length(fromHero);
            float2 outward = distance > 1e-4f ? fromHero / distance : new float2(0f, 1f);
            float2 tangent = new float2(-outward.y, outward.x);
            float2 wanted = -outward * math.clamp((distance - rules.NegationHoverRadius) * 4f, -rules.ReturnSpeed * 2f, rules.ReturnSpeed * 2f)
                + tangent * 2f;
            shot.Velocity = wanted;
            shot.Position += wanted * dt;
            shot.Height = math.lerp(shot.Height, _rules.ShotHeight + 0.6f, math.saturate(dt * 4f));
            return false;
        }

        /// <summary>
        /// Фронт толчка Волны расходится от героя: врагов, через которых прошёл, ранит и отбрасывает от героя и вверх,
        /// вражеские снаряды на пути отбивает наружу — во врагов.
        /// </summary>
        private void SpreadRing(KineticSkillRules rules, float dt)
        {
            if (_ringRadius < 0f) return;

            _ringPreviousRadius = _ringRadius;
            _ringRadius = math.min(rules.NegationRadius, _ringRadius + rules.NegationPushSpeed * dt);
            float inner = _ringPreviousRadius - 0.5f;

            QueryRadius(_ringCenter, _ringRadius, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                KineticEnemy enemy = _enemies[index];
                CrowdAgent body = _crowd.Current[index];
                float distance = math.distance(body.Position, _ringCenter);
                if (enemy.WaveStamp == _ringId || distance < inner - _crowd.Kinds[body.Kind].BodyRadius) continue;

                enemy.WaveStamp = _ringId;
                _enemies[index] = enemy;
                float2 away = math.normalizesafe(body.Position - _ringCenter, new float2(0f, 1f));
                Strike(index, rules.NegationDamage, away * rules.NegationImpulse, rules.NegationLift, KineticHit.Shot);
            }

            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (!shot.Hostile || shot.TornadoId != 0 || shot.StasisId != 0) continue;

                float distance = math.distance(shot.Position, _ringCenter);
                if (distance < inner || distance > _ringRadius) continue;

                Return(ref shot, math.normalizesafe(shot.Position - _ringCenter, -math.normalizesafe(shot.Velocity)), rules);
                _shots[i] = shot;
                Emit(KineticEventKind.Reflect, shot.Position, shot.Velocity, 0f);
            }

            if (_ringRadius >= rules.NegationRadius) _ringRadius = _ringPreviousRadius = -1f;
        }

        /// <summary>Полумесяц Разреза: дуга расходится к курсору и бьёт всех, через кого прошла, по разу.</summary>
        private void TickCrescents(KineticSkillRules rules, float dt)
        {
            float halfCos = math.cos(math.radians(rules.SlashAngle * 0.5f));
            for (int c = _crescents.Length - 1; c >= 0; c--)
            {
                Crescent crescent = _crescents[c];
                crescent.PreviousRadius = crescent.Radius;
                crescent.Radius = math.min(rules.SlashRange, crescent.Radius + rules.SlashSpeed * dt);
                float inner = crescent.PreviousRadius - 0.5f;

                QueryRadius(crescent.Origin, crescent.Radius, includeAirborne: true);
                for (int q = 0; q < _query.Length; q++)
                {
                    int index = _query[q];
                    KineticEnemy enemy = _enemies[index];
                    CrowdAgent body = _crowd.Current[index];
                    float2 offset = body.Position - crescent.Origin;
                    float distance = math.length(offset);
                    if (enemy.WaveStamp == crescent.Id || distance < inner - _crowd.Kinds[body.Kind].BodyRadius) continue;

                    float2 away = distance > 1e-4f ? offset / distance : crescent.Direction;
                    if (math.dot(away, crescent.Direction) < halfCos) continue;

                    enemy.WaveStamp = crescent.Id;
                    _enemies[index] = enemy;
                    Strike(index, crescent.Damage, away * crescent.Impulse, rules.SlashLift, KineticHit.Fist);
                }

                if (crescent.Radius >= rules.SlashRange) _crescents.RemoveAtSwapBack(c);
                else _crescents[c] = crescent;
            }
        }
    }
}
