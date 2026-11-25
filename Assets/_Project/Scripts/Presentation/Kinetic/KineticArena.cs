using System;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Presentation.Crowd;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Показ боя кинетика: толпа, герой, снаряды, эффекты навыков, прицел, вспышки, трупы и осколки. Только читает сим.
    /// Общий у стенда и игры.
    /// </summary>
    /// <remarks>
    /// Эффекты навыков из фигур (ГД-решение 2026-11-23/10, вариант «А»): волна Кулака ветра — полупрозрачный брусок,
    /// вихрь — куча крутящихся кубиков, Поток ветра — кольцо-стенка вокруг героя, Телекинез — кольцо, расходящееся от
    /// героя. Приказ ПКМ (ГД-решения 2026-11-25/4–/6) — кольцо на точке или вокруг выбранного врага; откат приказа —
    /// диск под героем, который растёт до кольца, пока приказ не готов; клик — сжимающееся кольцо, на откате — цвета
    /// вражеских снарядов. Вид толпы — тип и ступень из <see cref="IKineticArmyLook"/>: стенд и игра держат разные ступени, а
    /// рисует их один показ.
    /// </remarks>
    public sealed class KineticArena : IDisposable
    {
        /// <summary>Сколько кубиков в воронке торнадо.</summary>
        private const int VortexCubes = 220;

        private readonly KineticStandConfig _feel;
        private readonly IKineticArmyLook _kinds;
        private readonly CrowdRenderer _renderer;
        private readonly KineticView _view;
        private readonly KineticDebris _debris;
        private readonly KineticBursts _bursts;
        private readonly Mesh[] _typeMeshes;
        private readonly Material[] _tierMaterials;
        private readonly Material _markerMaterial;
        private readonly Mesh _markerMesh;
        private NativeArray<float> _squash;
        private NativeArray<float> _flash;
        private float _vortexSpin;

        /// <param name="feel">Стенд: тема, материалы, габарит героя, числа разрушения.</param>
        /// <param name="kinds">Как выглядит каждый вид толпы.</param>
        /// <param name="capacity">Сколько врагов вмещает арена.</param>
        /// <param name="arenaRadius">Радиус арены, м.</param>
        public KineticArena(KineticStandConfig feel, IKineticArmyLook kinds, int capacity, float arenaRadius)
        {
            _feel = feel;
            _kinds = kinds;
            KineticTheme theme = feel.Theme;
            var bounds = new Bounds(Vector3.zero, new Vector3(arenaRadius * 3f, 60f, arenaRadius * 3f));

            _tierMaterials = new Material[kinds.TierCount];
            for (int tier = 0; tier < _tierMaterials.Length; tier++)
            {
                var material = new Material(feel.ShapeMaterial) { name = $"KineticTier{tier}", enableInstancing = true };
                material.SetColor("_BaseColor", kinds.TierColor(tier));
                material.SetColor("_ShadowTint", theme.ShadowTint);
                _tierMaterials[tier] = material;
            }

            _typeMeshes = new Mesh[kinds.TypeCount];
            var shapes = new CrowdShape[kinds.TypeCount * kinds.TierCount];
            for (int kind = 0; kind < shapes.Length; kind++)
            {
                KineticEnemyType type = kinds.TypeOf(kind);
                int typeIndex = kind / kinds.TierCount;
                if (_typeMeshes[typeIndex] == null) _typeMeshes[typeIndex] = ShapeMeshes.ForEnemy(type.Shape);
                shapes[kind] = new CrowdShape(_typeMeshes[typeIndex], _tierMaterials[kinds.TierOf(kind)], new float3(type.Size.x, type.Size.y, type.Size.x));
            }

            _markerMesh = ShapeMeshes.Prism(4, "KineticUpMarker");
            _markerMaterial = new Material(feel.ShapeMaterial) { name = "KineticUpMarker", enableInstancing = true };
            _markerMaterial.SetColor("_BaseColor", theme.Marker);
            _markerMaterial.SetColor("_ShadowTint", theme.ShadowTint);
            _renderer = new CrowdRenderer(shapes, capacity, feel.TintVariation, feel.Seed, bounds, _markerMesh, _markerMaterial);
            _view = new KineticView(theme, feel.ShapeMaterial, feel.FxMaterial, feel.HeroSize, arenaRadius, bounds);
            _debris = new KineticDebris(feel.Debris, theme, kinds, _typeMeshes, feel.ShapeMaterial, bounds);
            _bursts = new KineticBursts(theme);
            _squash = new NativeArray<float>(capacity, Allocator.Persistent);
            _flash = new NativeArray<float>(capacity, Allocator.Persistent);
        }

        /// <summary>Сколько трупов и осколков сейчас на арене.</summary>
        public (int corpses, int shards) Debris => _debris.Live;

        /// <summary>Убирает трупы, осколки и вспышки: новая попытка начинается с чистой арены.</summary>
        public void Clear()
        {
            _debris.Clear();
            _bursts.Clear();
        }

        /// <summary>Забирает события последнего шага сима: убийства в трупы и осколки, попадания во вспышки.</summary>
        public void Absorb(KineticSim sim)
        {
            _debris.Absorb(sim.Events, sim.Waves, sim.Vortices, sim.Rules.Skills.VortexRadius);
            _bursts.Absorb(sim.Events);
        }

        /// <summary>
        /// Рисует кадр. <paramref name="alpha"/> — доля между прошлым и текущим тиком; <paramref name="gameDt"/> —
        /// игровое время кадра (на паузе ноль). <paramref name="armed"/> — взведённый навык для прицела, −1 — нет;
        /// <paramref name="cursor"/> — точка под курсором, если она есть; <paramref name="click"/> — последний ПКМ.
        /// </summary>
        public void Draw(KineticSim sim, float alpha, float realDt, float gameDt, int armed, float2? cursor, OrderClick? click)
        {
            CrowdSim crowd = sim.Crowd;
            new SquashJob
            {
                Agents = crowd.Current,
                Enemies = sim.Enemies,
                Stats = sim.Stats,
                Squash = _squash,
                Flash = _flash,
            }.Schedule(crowd.Count, 256).Complete();
            _renderer.Render(crowd.Previous, crowd.Current, crowd.Count, alpha, _squash, _flash);

            _view.HeroFlash = _bursts.HeroFlash / 0.12f;
            _view.Show(sim.Hero, sim.Rules.HeroRadius, sim.Shots, alpha, realDt);
            _vortexSpin += gameDt;
            DrawSkills(sim, alpha);
            if (armed >= 0 && cursor.HasValue) DrawAim(sim, (KineticSkill)armed, cursor.Value, alpha);
            DrawOrder(sim, alpha, click);
            _bursts.Draw(_view, gameDt);
            _debris.Draw(gameDt);
            _view.Draw();
        }

        public void Dispose()
        {
            _renderer?.Dispose();
            _view?.Dispose();
            if (_typeMeshes != null)
            {
                foreach (Mesh mesh in _typeMeshes) Object.Destroy(mesh);
            }

            if (_squash.IsCreated) _squash.Dispose();
            if (_flash.IsCreated) _flash.Dispose();
            if (_tierMaterials != null)
            {
                foreach (Material material in _tierMaterials) Object.Destroy(material);
            }

            if (_markerMaterial != null) Object.Destroy(_markerMaterial);
            if (_markerMesh != null) Object.Destroy(_markerMesh);
        }

        private void DrawSkills(KineticSim sim, float alpha)
        {
            KineticTheme theme = _feel.Theme;
            KineticSkillRules rules = sim.Rules.Skills;

            NativeArray<WindWave> waves = sim.Waves;
            for (int i = 0; i < waves.Length; i++)
            {
                WindWave wave = waves[i];
                // Кулак ветра — полупрозрачный брусок, едущий вперёд (ГД-решение 2026-11-23/18): светлое тело, яркое
                // ребро спереди и рваный хвост из кубиков позади.
                float2 center = math.lerp(wave.PreviousCenter, wave.Center, alpha);
                float fade = 1f - 0.6f * wave.Travelled / wave.Range;
                var dir = new Vector3(wave.Direction.x, 0f, wave.Direction.y);
                Quaternion facing = Quaternion.LookRotation(dir);
                var body = new Vector3(center.x, wave.Height * 0.5f, center.y);
                var size = new Vector3(wave.HalfWidth * 2f, wave.Height, wave.HalfLength * 2f);
                _view.FxBoxes.Add(Matrix4x4.TRS(body, facing, size), KineticView.WithAlpha(theme.Hero, 0.28f * fade));
                _view.FxBoxes.Add(Matrix4x4.TRS(body + dir * wave.HalfLength, facing, new Vector3(size.x, size.y, 0.12f)),
                    KineticView.WithAlpha(theme.HeroAccent, 0.75f * fade));
                _view.Discs.Add(Matrix4x4.TRS(new Vector3(center.x, 0.03f, center.y), facing, new Vector3(size.x * 1.1f, 1f, size.z * 1.4f)),
                    KineticView.WithAlpha(theme.Hero, 0.12f * fade));
                for (int k = 0; k < 14; k++)
                {
                    uint hash = math.hash(new uint3(wave.Id, (uint)k, (uint)(wave.Travelled * 4f)));
                    float side = ((hash & 0xFFFF) / 65535f - 0.5f) * size.x;
                    float behind = (((hash >> 16) & 0xFF) / 255f) * size.z * 1.8f + size.z * 0.5f;
                    float up = (((hash >> 24) & 0xFF) / 255f) * size.y;
                    Vector3 right = facing * Vector3.right;
                    Vector3 at = new Vector3(center.x, 0f, center.y) + right * side - dir * behind + Vector3.up * up;
                    _view.Cubes.Add(Matrix4x4.TRS(at, facing, Vector3.one * (0.08f + 0.08f * fade)), k % 2 == 0 ? theme.HeroAccent : theme.Hero);
                }
            }

            NativeArray<Vortex> vortices = sim.Vortices;
            for (int v = 0; v < vortices.Length; v++) DrawVortex(vortices[v], rules, theme);

            if (sim.FlowLeft > 0f)
            {
                float2 hero = math.lerp(sim.Hero.PreviousPosition, sim.Hero.Position, alpha);
                float flicker = 0.85f + 0.15f * math.sin(_vortexSpin * 18f);
                float diameter = rules.FlowRadius * 2f;
                var at = new Vector3(hero.x, 0.05f, hero.y);
                _view.Discs.Add(Matrix4x4.TRS(at, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.18f));
                _view.Rings.Add(Matrix4x4.TRS(at, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.HeroAccent, 0.9f * flicker));

                // Стенка потока — два яруса кубиков, бегущих вокруг героя на высоте снарядов: видно всё время, пока
                // поток держится.
                for (int i = 0; i < 64; i++)
                {
                    float tier = i % 2;
                    float angle = i * (math.PI * 2f / 64f) + _vortexSpin * (1.6f + tier * 0.6f);
                    math.sincos(angle, out float sin, out float cos);
                    var cube = new Vector3(hero.x + cos * rules.FlowRadius, 0.3f + tier * 0.45f + 0.08f * math.sin(angle * 3f), hero.y + sin * rules.FlowRadius);
                    _view.Cubes.Add(Matrix4x4.TRS(cube, Quaternion.Euler(0f, -math.degrees(angle), 45f), Vector3.one * 0.2f), tier > 0f ? theme.Hero : theme.HeroAccent);
                }
            }

            if (sim.PulseRadius >= 0f)
            {
                // Сфера Телекинеза — расходящийся круг: полупрозрачная заливка и яркий фронт, который гаснет к краю.
                float radius = math.lerp(sim.PulsePreviousRadius, sim.PulseRadius, alpha);
                float t = math.saturate(radius / rules.TelekinesisRadius);
                var at = new Vector3(sim.PulseCenter.x, 0.03f, sim.PulseCenter.y);
                var size = new Vector3(radius * 2f, 1f, radius * 2f);
                _view.Discs.Add(Matrix4x4.TRS(at, Quaternion.identity, size), KineticView.WithAlpha(theme.HeroAccent, 0.12f * (1f - t)));
                _view.Rings.Add(Matrix4x4.TRS(at + Vector3.up * 0.01f, Quaternion.identity, size), KineticView.WithAlpha(theme.HeroAccent, 0.9f * (1f - t) + 0.1f));
            }
        }

        /// <summary>
        /// Прицел взведённого навыка: куда пойдёт брусок кулака, где встанет торнадо, докуда достанут поток и сфера.
        /// </summary>
        private void DrawAim(KineticSim sim, KineticSkill skill, float2 cursor, float alpha)
        {
            KineticTheme theme = _feel.Theme;
            KineticSkillRules rules = sim.Rules.Skills;
            float2 hero = math.lerp(sim.Hero.PreviousPosition, sim.Hero.Position, alpha);
            Color line = KineticView.WithAlpha(theme.HeroAccent, 0.5f);
            switch (skill)
            {
                case KineticSkill.WindFist:
                {
                    float2 direction = math.normalizesafe(cursor - hero, sim.Hero.Facing);
                    float length = rules.FistRange + rules.FistLength;
                    float2 middle = hero + direction * (length * 0.5f);
                    Quaternion facing = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y));
                    _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(middle.x, 0.02f, middle.y), facing, new Vector3(rules.FistWidth, 0.02f, length)),
                        KineticView.WithAlpha(theme.Hero, 0.18f));
                    float2 front = hero + direction * length;
                    _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(front.x, 0.03f, front.y), facing, new Vector3(rules.FistWidth, 0.03f, 0.1f)), line);
                    break;
                }

                case KineticSkill.Vortex:
                {
                    float2 offset = cursor - hero;
                    float distance = math.length(offset);
                    float2 at = distance > rules.VortexMaxRange ? hero + offset / distance * rules.VortexMaxRange : cursor;
                    AimRing(at, rules.VortexRadius, line);
                    break;
                }

                case KineticSkill.WindFlow:
                    AimRing(hero, rules.FlowRadius, line);
                    break;

                case KineticSkill.Telekinesis:
                    AimRing(hero, rules.TelekinesisRadius, line);
                    break;
            }
        }

        /// <summary>Куда идёт приказ, сколько до готовности следующего и отметка последнего клика.</summary>
        private void DrawOrder(KineticSim sim, float alpha, OrderClick? click)
        {
            KineticTheme theme = _feel.Theme;
            KineticHero hero = sim.Hero;
            Color mark = KineticView.WithAlpha(theme.HeroAccent, 0.6f);
            if (hero.Alive && hero.Order == HeroOrder.Move)
            {
                OrderRing(hero.OrderPoint, sim.Rules.HeroRadius * 1.5f, mark);
            }
            else if (hero.Alive && hero.Order == HeroOrder.Attack)
            {
                CrowdSim crowd = sim.Crowd;
                CrowdAgent target = crowd.Current[hero.OrderTarget];
                float2 at = math.lerp(crowd.Previous[hero.OrderTarget].Position, target.Position, alpha);
                OrderRing(at, crowd.Kinds[target.Kind].BodyRadius + 0.3f, mark);
            }

            if (sim.Orders && hero.Alive && hero.OrderCooldown > 0f)
            {
                float2 at = math.lerp(hero.PreviousPosition, hero.Position, alpha);
                float size = sim.Rules.HeroRadius * 4f;
                float ready = 1f - math.saturate(hero.OrderCooldown / sim.Rules.OrderCooldown);
                var ground = new Vector3(at.x, 0.03f, at.y);
                _view.Rings.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(size, 1f, size)), KineticView.WithAlpha(theme.HeroAccent, 0.35f));
                _view.Discs.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(size * ready, 1f, size * ready)),
                    KineticView.WithAlpha(theme.HeroAccent, 0.18f));
            }

            if (!click.HasValue) return;

            OrderClick last = click.Value;
            float life = math.saturate(last.Age / KineticOrderInput.ClickShowSeconds);
            Color color = last.Accepted ? theme.HeroAccent : theme.EnemyShot;
            OrderRing(last.Point, math.lerp(1.2f, 0.3f, life), KineticView.WithAlpha(color, 0.9f * (1f - life)));
        }

        private void OrderRing(float2 at, float radius, Color color)
        {
            var size = new Vector3(radius * 2f, 1f, radius * 2f);
            _view.Rings.Add(Matrix4x4.TRS(new Vector3(at.x, 0.045f, at.y), Quaternion.identity, size), color);
        }

        private void AimRing(float2 at, float radius, Color color)
        {
            var size = new Vector3(radius * 2f, 1f, radius * 2f);
            _view.Rings.Add(Matrix4x4.TRS(new Vector3(at.x, 0.04f, at.y), Quaternion.identity, size), color);
            _view.Discs.Add(Matrix4x4.TRS(new Vector3(at.x, 0.035f, at.y), Quaternion.identity, size), KineticView.WithAlpha(color, 0.08f));
        }

        /// <summary>
        /// Вихрь — торнадо из кубиков (ГД-решения 2026-11-23/10, /15): каждый кубик бежит своей спиралью вверх по
        /// воронке, узкой у земли и широкой к верхушке, и на верху растворяется. Параметры кубика зависят только от
        /// его номера, поэтому воронка не дёргается от кадра к кадру.
        /// </summary>
        private void DrawVortex(Vortex vortex, KineticSkillRules rules, KineticTheme theme)
        {
            float life = math.saturate(vortex.Elapsed / rules.VortexDuration);
            float grow = math.saturate(vortex.Elapsed / 0.4f) * (1f - math.saturate((life - 0.88f) / 0.12f));
            var ground = new Vector3(vortex.Center.x, 0.04f, vortex.Center.y);
            float diameter = rules.VortexRadius * 2f;
            _view.Rings.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.45f * grow));
            _view.Discs.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.08f * grow));

            for (int i = 0; i < VortexCubes; i++)
            {
                uint hash = math.hash(new uint2((uint)i, 77u));
                float share = (hash & 0xFFFF) / 65535f;
                float phase = ((hash >> 16) & 0xFFFF) / 65535f;
                float rise = math.frac(phase + _vortexSpin * (0.1f + 0.08f * share));
                float height = rise * rules.VortexHeight * grow;
                float wall = math.lerp(rules.VortexCoreRadius, rules.VortexTopRadius, rise) * (0.85f + 0.3f * share);
                float angle = phase * math.PI * 2f + _vortexSpin * rules.VortexSwirlSpeed * 0.4f / math.max(0.5f, wall);
                math.sincos(angle, out float sin, out float cos);
                var at = new Vector3(vortex.Center.x + cos * wall, height, vortex.Center.y + sin * wall);
                float fade = 1f - math.saturate((rise - 0.85f) / 0.15f);
                float size = (0.1f + 0.2f * rise + 0.08f * share) * grow * fade;
                Color color = i % 3 == 0 ? theme.Hero : theme.HeroAccent;
                _view.Cubes.Add(Matrix4x4.TRS(at, Quaternion.Euler(angle * 60f, angle * 90f, 0f), Vector3.one * size), color);
            }
        }

        /// <summary>
        /// Сплющивание врагов в телеграфе, 0..1: растёт к выстрелу и сбрасывается в момент выстрела — снаряд
        /// вылетает на «распрямлении». И вспышка попадания, 0..1: фигура белеет, как в рефе.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        private struct SquashJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            [ReadOnly] public NativeArray<KineticEnemy> Enemies;
            [ReadOnly] public NativeArray<KineticEnemyStats> Stats;
            [WriteOnly] public NativeArray<float> Squash;
            [WriteOnly] public NativeArray<float> Flash;

            public void Execute(int index)
            {
                KineticEnemy enemy = Enemies[index];
                float total = Stats[Agents[index].Kind].TelegraphSeconds;
                Squash[index] = enemy.Telegraph > 0f && total > 0f ? 1f - enemy.Telegraph / total : 0f;
                Flash[index] = enemy.HitFlash / KineticEnemyJob.HitFlashSeconds;
            }
        }
    }
}
