using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Sim.Kinetic
{
    /// <summary>Квадрат Обрушить на арене.</summary>
    public struct CollapseZone
    {
        public float2 Center;

        /// <summary>Единичная ось квадрата — от героя к курсору в момент каста.</summary>
        public float2 Axis;

        /// <summary>Сколько секунд квадрат уже стоит.</summary>
        public float Elapsed;

        /// <summary>Минимальный урон первой стадии и бросок второй уже были.</summary>
        public bool Touched, Crushed;

        /// <summary>Накрывает ли квадрат стороной <paramref name="size"/> круг радиуса <paramref name="radius"/>.</summary>
        public bool Covers(float2 point, float radius, float size)
        {
            float2 offset = point - Center;
            float half = size * 0.5f + radius;
            return math.abs(math.dot(offset, Axis)) <= half && math.abs(math.dot(offset, new float2(-Axis.y, Axis.x))) <= half;
        }
    }

    /// <summary>Круг Сдвига на арене.</summary>
    public struct ShiftZone
    {
        public float2 Center;

        /// <summary>Единичное направление течения.</summary>
        public float2 Direction;

        /// <summary>Сколько секунд круг уже стоит.</summary>
        public float Elapsed;
    }

    /// <summary>Сфера Стазиса на арене.</summary>
    public struct StasisSphere
    {
        /// <summary>Id сферы: по нему тела и снаряды знают, где заморожены.</summary>
        public uint Id;

        public float2 Center;

        /// <summary>Сколько секунд сфера уже стоит.</summary>
        public float Elapsed;
    }

    /// <summary>
    /// Зоны кинетика: Обрушить, Сдвиг, Стазис (ГД-решение 2026-11-26/1) — и удержание тел навыками: подвес, хватка,
    /// заморозка.
    /// </summary>
    /// <remarks>
    /// Удержание идёт через приказы шага толпы (<see cref="CrowdSim.Hold"/>): они живут один шаг, поэтому каждый тик
    /// бой обходит врагов и ставит их заново, пока у кого-то идёт удержание. Обход — только при живых удержаниях
    /// (<c>_holdsLive</c>): без них на 10 000 телах лишнего прохода нет.
    /// </remarks>
    public sealed partial class KineticSim
    {
        private NativeList<CollapseZone> _collapses;
        private NativeList<ShiftZone> _shifts;
        private NativeList<StasisSphere> _spheres;
        private bool _stasisReleaseAsked;
        private uint _nextSphereId;
        private bool _holdsLive;

        /// <summary>Квадраты Обрушить на арене.</summary>
        public NativeArray<CollapseZone> Collapses => _collapses.AsArray();

        /// <summary>Круги Сдвига на арене.</summary>
        public NativeArray<ShiftZone> Shifts => _shifts.AsArray();

        /// <summary>Сферы Стазиса на арене.</summary>
        public NativeArray<StasisSphere> Spheres => _spheres.AsArray();

        private void InitZones()
        {
            _collapses = new NativeList<CollapseZone>(2, Allocator.Persistent);
            _shifts = new NativeList<ShiftZone>(2, Allocator.Persistent);
            _spheres = new NativeList<StasisSphere>(2, Allocator.Persistent);
        }

        private void ResetZones()
        {
            _collapses.Clear();
            _shifts.Clear();
            _spheres.Clear();
            _stasisReleaseAsked = false;
            _nextSphereId = 0;
            _holdsLive = false;
        }

        private void DisposeZones()
        {
            if (_collapses.IsCreated) _collapses.Dispose();
            if (_shifts.IsCreated) _shifts.Dispose();
            if (_spheres.IsCreated) _spheres.Dispose();
        }

        private void CastCollapse(float2 center, float2 axis, KineticSkillRules rules)
        {
            _collapses.Add(new CollapseZone { Center = center, Axis = axis });
            Emit(KineticEventKind.Collapse, center, axis, rules.CollapseSize);
        }

        private void CastShift(float2 center, float2 direction, KineticSkillRules rules)
        {
            _shifts.Add(new ShiftZone { Center = center, Direction = direction });
            Emit(KineticEventKind.Shift, center, direction, rules.ShiftRadius);
        }

        private void CastStasis(float2 center, KineticSkillRules rules)
        {
            _spheres.Add(new StasisSphere { Id = ++_nextSphereId, Center = center });
            _holdsLive = true;
            Emit(KineticEventKind.Stasis, center, float2.zero, rules.StasisRadius);
        }

        /// <summary>До шага толпы: тормоз и бросок Обрушить, течение Сдвига, разрядка Стазиса.</summary>
        private void ApplyZoneForces(float dt)
        {
            KineticSkillRules rules = _rules.Skills;
            for (int z = _collapses.Length - 1; z >= 0; z--)
            {
                CollapseZone zone = _collapses[z];
                if (zone.Elapsed >= rules.CollapseSlowSeconds + rules.CollapseCrushSeconds)
                {
                    _collapses.RemoveAtSwapBack(z);
                    continue;
                }

                Collapse(ref zone, rules);
                zone.Elapsed += dt;
                _collapses[z] = zone;
            }

            for (int z = _shifts.Length - 1; z >= 0; z--)
            {
                ShiftZone zone = _shifts[z];
                if (zone.Elapsed >= rules.ShiftDuration)
                {
                    _shifts.RemoveAtSwapBack(z);
                    continue;
                }

                QueryRadius(zone.Center, rules.ShiftRadius, includeAirborne: true);
                for (int q = 0; q < _query.Length; q++) _crowd.Drift(_query[q], zone.Direction * rules.ShiftSpeed);
                zone.Elapsed += dt;
                _shifts[z] = zone;
            }

            for (int s = _spheres.Length - 1; s >= 0; s--)
            {
                StasisSphere sphere = _spheres[s];
                sphere.Elapsed += dt;
                if (_stasisReleaseAsked || sphere.Elapsed >= rules.StasisDuration)
                {
                    ReleaseStasis(sphere.Id);
                    _spheres.RemoveAtSwapBack(s);
                    continue;
                }

                _spheres[s] = sphere;
            }

            _stasisReleaseAsked = false;
        }

        /// <summary>
        /// Обрушить (ГД-решение 2026-11-26/1): первая стадия — тормоз 60% и минимальный урон, вторая — тормоз 98%,
        /// небольшой урон и бросок вниз: летящих роняет, и урон падения у них выше от скорости удара о землю.
        /// </summary>
        private void Collapse(ref CollapseZone zone, KineticSkillRules rules)
        {
            bool crush = zone.Elapsed >= rules.CollapseSlowSeconds;
            float brake = crush ? rules.CollapseCrush : rules.CollapseSlow;
            bool touch = !zone.Touched;
            bool slam = crush && !zone.Crushed;
            float hitHeight = _crowd.Physics.HitHeight;

            QueryRadius(zone.Center, rules.CollapseSize * 0.71f, includeAirborne: true);
            for (int q = 0; q < _query.Length; q++)
            {
                int index = _query[q];
                CrowdAgent body = _crowd.Current[index];
                if (!zone.Covers(body.Position, _crowd.Kinds[body.Kind].BodyRadius, rules.CollapseSize)) continue;

                _crowd.Brake(index, brake);
                if (touch) Strike(index, rules.CollapseSlowDamage, float2.zero, 0f, KineticHit.Kinetic);
                if (!slam) continue;

                Strike(index, rules.CollapseCrushDamage, float2.zero, 0f, KineticHit.Kinetic);
                if (body.Height > hitHeight) _crowd.AddVelocity(index, float2.zero, -rules.CollapseSlamSpeed - math.max(0f, body.VerticalSpeed));
            }

            zone.Touched = true;
            if (!slam) return;

            zone.Crushed = true;
            Emit(KineticEventKind.CollapseCrush, zone.Center, zone.Axis, rules.CollapseSize);
        }

        /// <summary>
        /// Стазис отпускает: накопленный урон ложится разом, накопленные толчки уже в скорости тел и срабатывают на
        /// ближайшем шаге; замороженные снаряды летят дальше и героя уже не ранят — их тронул навык героя.
        /// </summary>
        private void ReleaseStasis(uint id)
        {
            for (int i = 0; i < _crowd.Count; i++)
            {
                KineticEnemy enemy = _enemies[i];
                if (enemy.StasisId != id) continue;

                enemy.Hp -= enemy.StoredDamage;
                if (enemy.StoredDamage > 0f) enemy.HitFlash = KineticEnemyJob.HitFlashSeconds;
                enemy.StoredDamage = 0f;
                enemy.StasisId = 0;
                _enemies[i] = enemy;
            }

            for (int i = 0; i < _shots.Length; i++)
            {
                KineticShot shot = _shots[i];
                if (shot.StasisId != id) continue;

                shot.StasisId = 0;
                shot.Hostile = false;
                _shots[i] = shot;
            }

            Emit(KineticEventKind.StasisRelease, float2.zero, float2.zero, 0f);
        }

        /// <summary>
        /// Удержание тел на этом шаге: в сферы Стазиса входят новые тела, подвес и хватка идут своим временем; все
        /// удержанные замирают и не стреляют.
        /// </summary>
        private void ApplyHolds(float dt)
        {
            if (!_holdsLive) return;

            KineticSkillRules rules = _rules.Skills;
            for (int s = 0; s < _spheres.Length; s++)
            {
                StasisSphere sphere = _spheres[s];
                QueryRadius(sphere.Center, rules.StasisRadius, includeAirborne: true);
                for (int q = 0; q < _query.Length; q++)
                {
                    int index = _query[q];
                    KineticEnemy enemy = _enemies[index];
                    if (enemy.StasisId != 0) continue;

                    enemy.StasisId = sphere.Id;
                    _enemies[index] = enemy;
                }
            }

            bool any = _spheres.Length > 0;
            for (int i = 0; i < _crowd.Count; i++)
            {
                KineticEnemy enemy = _enemies[i];
                bool held = enemy.StasisId != 0 || enemy.HoldLeft > 0f;
                if (enemy.HoldLeft > 0f) enemy.HoldLeft = math.max(0f, enemy.HoldLeft - dt);
                if (held != enemy.Held || enemy.HoldLeft > 0f)
                {
                    enemy.Held = held;
                    _enemies[i] = enemy;
                }

                if (!held) continue;

                _crowd.Hold(i);
                any = true;
            }

            _holdsLive = any;
        }

        /// <summary>После шага толпы: снаряды в сферах Стазиса замирают.</summary>
        private void TickZones()
        {
            KineticSkillRules rules = _rules.Skills;
            float reach = rules.StasisRadius * rules.StasisRadius;
            for (int s = 0; s < _spheres.Length; s++)
            {
                StasisSphere sphere = _spheres[s];
                for (int i = 0; i < _shots.Length; i++)
                {
                    KineticShot shot = _shots[i];
                    if (shot.StasisId != 0 || shot.TornadoId != 0 || shot.Kind == ShotKind.Gathered) continue;
                    if (math.distancesq(shot.Position, sphere.Center) > reach) continue;

                    shot.StasisId = sphere.Id;
                    _shots[i] = shot;
                }
            }
        }
    }
}
