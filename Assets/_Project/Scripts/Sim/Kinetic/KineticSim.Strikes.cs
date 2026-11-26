using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Энергетический рывок героя в пути.</summary>
    public struct HeroDash
    {
        public bool Active;

        /// <summary>Id удара: враг, уже задетый рывком, повторно не бьётся.</summary>
        public uint Id;

        /// <summary>Единичное направление рывка.</summary>
        public float2 Direction;

        /// <summary>Сколько метров рывка осталось.</summary>
        public float Left;
    }

    /// <summary>Пронзание в касте: ударит конусом, когда каст выйдет.</summary>
    public struct ImpaleCast
    {
        /// <summary>Единичное направление конуса — к курсору в момент нажатия.</summary>
        public float2 Direction;

        /// <summary>Сколько секунд каста осталось.</summary>
        public float Left;
    }

    /// <summary>Телекинетическая пуля в полёте: кучка, летящая к курсору одним телом.</summary>
    public struct KineticBullet
    {
        /// <summary>Id удара и кучки: схваченные ею тела она не бьёт, задетые бьёт по разу.</summary>
        public uint Id;

        public float2 Origin;

        /// <summary>Единичное направление полёта.</summary>
        public float2 Direction;

        /// <summary>Сколько метров пуля уже пролетела.</summary>
        public float Travelled;

        /// <summary>Центр на этом тике и на прошлом — для интерполяции в показе.</summary>
        public float2 Center, PreviousCenter;

        /// <summary>Урон и толчок прямого попадания — с массой кучки.</summary>
        public float Damage, Impulse;

        /// <summary>Сколько тел в кучке.</summary>
        public int Count;
    }

    /// <summary>Удары кинетика: Энергетический рывок, Пронзание, Телекинетическая пуля (ГД-решение 2026-11-26/1).</summary>
    public sealed partial class KineticSim
    {
        private HeroDash _dash;
        private NativeList<ImpaleCast> _impales;
        private NativeList<KineticBullet> _bullets;
        private bool _bulletHolding;
        private uint _bulletId;
        private float2 _bulletCenter;
        private float _bulletHoverLeft;
        private int _bulletCount;
        private bool _bulletThrowAsked;

        /// <summary>Рывок героя; <see cref="HeroDash.Active"/> ложно — героя не несёт.</summary>
        public HeroDash Dash => _dash;

        /// <summary>Пронзания в касте.</summary>
        public NativeArray<ImpaleCast> Impales => _impales.AsArray();

        /// <summary>Пули в полёте.</summary>
        public NativeArray<KineticBullet> Bullets => _bullets.AsArray();

        /// <summary>Держит ли Пуля схваченную кучку в ожидании броска.</summary>
        public bool BulletHolding => _bulletHolding;

        /// <summary>Где висит схваченная кучка.</summary>
        public float2 BulletCenter => _bulletCenter;

        /// <summary>Сколько секунд кучка ещё ждёт броска.</summary>
        public float BulletHoverLeft => _bulletHoverLeft;

        private void InitStrikes()
        {
            _impales = new NativeList<ImpaleCast>(2, Allocator.Persistent);
            _bullets = new NativeList<KineticBullet>(2, Allocator.Persistent);
        }

        private void ResetStrikes()
        {
            _dash = default;
            _impales.Clear();
            _bullets.Clear();
            _bulletHolding = false;
            _bulletId = 0;
            _bulletCount = 0;
            _bulletHoverLeft = 0f;
            _bulletThrowAsked = false;
        }

        private void DisposeStrikes()
        {
            if (_impales.IsCreated) _impales.Dispose();
            if (_bullets.IsCreated) _bullets.Dispose();
        }

        private void CastDash(float2 direction, float power, KineticSkillRules rules)
        {
            float length = math.lerp(rules.DashMinDistance, rules.DashMaxDistance, power);
            _hero.Facing = direction;
            _hero.Order = HeroOrder.None;
            _hero.OrderTarget = -1;
            _dash = new HeroDash { Active = true, Id = ++_nextStrikeId, Direction = direction, Left = length };
            Emit(KineticEventKind.EnergyDash, _hero.Position, direction, length);
        }

        /// <summary>Шаг героя в рывке: по прямой и сквозь тела; край арены рывок обрывает.</summary>
        private void MoveDash(float dt)
        {
            float step = math.min(_rules.Skills.DashSpeed * dt, _dash.Left);
            float2 position = _hero.Position + _dash.Direction * step;
            float limit = _rules.ArenaRadius - _rules.HeroRadius;
            float radius = math.length(position);
            if (radius > limit)
            {
                position *= limit / radius;
                _dash.Left = 0f;
            }

            _hero.Position = position;
            _dash.Left -= step;
        }

        private void CastImpale(float2 direction, KineticSkillRules rules)
        {
            _hero.Facing = direction;
            _impales.Add(new ImpaleCast { Direction = direction, Left = rules.ImpaleCastTime });
        }

        /// <summary>
        /// Хватка Пули: тела в малом круге у курсора — одно или несколько — замирают и висят, пока их не метнут.
        /// Пустая хватка тоже летит — сгустком без массы.
        /// </summary>
        private void Grab(float2 center, KineticSkillRules rules)
        {
            _bulletHolding = true;
            _bulletId = ++_nextStrikeId;
            _bulletCenter = center;
            _bulletHoverLeft = rules.BulletHover;
            _bulletCount = 0;

            QueryRadius(center, rules.BulletGrabRadius, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                KineticEnemy enemy = _enemies[index];
                if (enemy.StasisId != 0) continue;

                CrowdAgent body = _crowd.Current[index];
                enemy.BulletId = _bulletId;
                enemy.HoldLeft = rules.BulletHover + 1f;
                _enemies[index] = enemy;
                _crowd.AddVelocity(index, -body.Velocity, -body.VerticalSpeed);
                _bulletCount++;
            }

            if (_bulletCount > 0) _holdsLive = true;
            Emit(KineticEventKind.BulletGrab, center, float2.zero, _bulletCount);
        }

        /// <summary>До шага толпы: бросок Пули — по второму нажатию или когда кучка провисела своё.</summary>
        private void ApplyStrikeForces(float dt)
        {
            if (_bulletHolding)
            {
                _bulletHoverLeft -= dt;
                if (_bulletThrowAsked || _bulletHoverLeft <= 0f || !_hero.Alive) Throw(_rules.Skills);
            }

            _bulletThrowAsked = false;
        }

        /// <summary>
        /// Бросок: кучка летит к курсору одним телом, масса суммируется — урон и толчок растут с числом тел. Схваченные
        /// тела срываются с места вслед, а их толчок о соседей доделывает физика толпы.
        /// </summary>
        private void Throw(KineticSkillRules rules)
        {
            _bulletHolding = false;
            float2 direction = math.normalizesafe(_aim - _bulletCenter, math.normalizesafe(_bulletCenter - _hero.Position, _hero.Facing));
            for (int i = 0; i < _crowd.Count; i++)
            {
                KineticEnemy enemy = _enemies[i];
                if (enemy.BulletId != _bulletId) continue;

                enemy.HoldLeft = 0f;
                _enemies[i] = enemy;
                _crowd.AddVelocity(i, direction * rules.BulletSpeed, 1f);
            }

            float mass = 1f + 0.25f * _bulletCount;
            _bullets.Add(new KineticBullet
            {
                Id = _bulletId,
                Origin = _bulletCenter,
                Direction = direction,
                Center = _bulletCenter,
                PreviousCenter = _bulletCenter,
                Damage = rules.BulletDamage + rules.BulletDamagePerBody * _bulletCount,
                Impulse = rules.BulletImpulse * mass,
                Count = _bulletCount,
            });
            Emit(KineticEventKind.BulletThrow, _bulletCenter, direction, _bulletCount);
        }

        /// <summary>После шага толпы: удары рывка, конусы Пронзания, полёт пуль.</summary>
        private void TickStrikes(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            if (_dash.Active)
            {
                DashHits(rules);
                if (_dash.Left <= 0f) _dash.Active = false;
            }

            for (int i = _impales.Length - 1; i >= 0; i--)
            {
                ImpaleCast cast = _impales[i];
                cast.Left -= dt;
                if (cast.Left > 0f)
                {
                    _impales[i] = cast;
                    continue;
                }

                Impale(cast.Direction, rules);
                _impales.RemoveAtSwapBack(i);
            }

            for (int b = _bullets.Length - 1; b >= 0; b--)
            {
                KineticBullet bullet = _bullets[b];
                bullet.PreviousCenter = bullet.Center;
                bullet.Travelled = math.min(rules.BulletRange, bullet.Travelled + rules.BulletSpeed * dt);
                bullet.Center = bullet.Origin + bullet.Direction * bullet.Travelled;
                BulletHits(bullet, rules);
                if (bullet.Travelled < rules.BulletRange)
                {
                    _bullets[b] = bullet;
                    continue;
                }

                for (int i = 0; i < _crowd.Count; i++)
                {
                    KineticEnemy enemy = _enemies[i];
                    if (enemy.BulletId != bullet.Id) continue;
                    enemy.BulletId = 0;
                    _enemies[i] = enemy;
                }

                _bullets.RemoveAtSwapBack(b);
            }
        }

        /// <summary>Рывок сносит тех, кто на полосе: урон и толчок вбок от линии рывка, немного вперёд и вверх.</summary>
        private void DashHits(KineticSkillRules rules)
        {
            QueryRadius(_hero.Position, rules.DashWidth * 0.5f, includeAirborne: false);
            float2 side = new float2(-_dash.Direction.y, _dash.Direction.x);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                KineticEnemy enemy = _enemies[index];
                if (enemy.WaveStamp == _dash.Id) continue;

                enemy.WaveStamp = _dash.Id;
                _enemies[index] = enemy;
                float2 offset = _crowd.Current[index].Position - _hero.Position;
                float sign = math.dot(offset, side) >= 0f ? 1f : -1f;
                float2 push = math.normalizesafe(side * sign + _dash.Direction * 0.35f) * rules.DashImpulse;
                Strike(index, rules.DashDamage, push, rules.DashLift, KineticHit.Fist);
            }
        }

        /// <summary>
        /// Пронзание (ГД-решение 2026-11-26/1): конус от героя бьёт только тех, кто в воздухе, — ранит и подвешивает на
        /// месте. Наземных не трогает: землю даёт возвышение Подсечка (ГД-решение 2026-11-25/7). Исключение — кава: её
        /// Пронзание оглушает на земле тем же подвесом, и таран обрывается (таблица активок, ГД-решение 2026-11-26/1).
        /// </summary>
        private void Impale(float2 direction, KineticSkillRules rules)
        {
            float halfCos = math.cos(math.radians(rules.ImpaleAngle * 0.5f));
            QueryRadius(_hero.Position, rules.ImpaleRange, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                CrowdAgent body = _crowd.Current[index];
                if (body.Height < rules.ImpaleMinHeight && _stats[body.Kind].Attack != KineticAttack.Charge) continue;

                float2 offset = body.Position - _hero.Position;
                float distance = math.length(offset);
                if (distance > 1e-4f && math.dot(offset / distance, direction) < halfCos) continue;

                Strike(index, rules.ImpaleDamage, float2.zero, 0f, KineticHit.Shot);
                KineticEnemy enemy = _enemies[index];
                enemy.HoldLeft = math.max(enemy.HoldLeft, rules.ImpaleHang);
                _enemies[index] = enemy;
                _crowd.AddVelocity(index, -body.Velocity, -body.VerticalSpeed);
                _holdsLive = true;
            }

            Emit(KineticEventKind.Impale, _hero.Position, direction, rules.ImpaleRange);
        }

        /// <summary>
        /// Пуля на пути: кого задела напрямую — пробивает уроном и толкает вперёд, кто сбоку — расталкивает
        /// перпендикулярно линии полёта (ГД-решение 2026-11-26/1). Каждого по разу; свою кучку не бьёт.
        /// </summary>
        private void BulletHits(KineticBullet bullet, KineticSkillRules rules)
        {
            float side = rules.BulletHalfWidth + 1.5f;
            float2 across = new float2(-bullet.Direction.y, bullet.Direction.x);
            QueryRadius(bullet.Center, side, includeAirborne: false);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                KineticEnemy enemy = _enemies[index];
                if (enemy.WaveStamp == bullet.Id || enemy.BulletId == bullet.Id) continue;

                CrowdAgent body = _crowd.Current[index];
                float offset = math.dot(body.Position - bullet.Center, across);
                enemy.WaveStamp = bullet.Id;
                _enemies[index] = enemy;
                if (math.abs(offset) <= rules.BulletHalfWidth + _crowd.Kinds[body.Kind].BodyRadius)
                    Strike(index, bullet.Damage, bullet.Direction * bullet.Impulse, 2f, KineticHit.Fist);
                else
                    Strike(index, 0f, across * (offset >= 0f ? 1f : -1f) * rules.BulletSideImpulse, 0f, KineticHit.Shot);
            }
        }
    }
}
