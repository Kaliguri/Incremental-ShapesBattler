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
    /// Эффекты активок из фигур (ГД-решение 2026-11-23/10, вариант «А»): брусок кулака — полупрозрачный брусок, торнадо —
    /// куча крутящихся кубиков, Разрушение — кольцо-стенка вокруг героя, толчок Волны — кольцо, расходящееся от героя;
    /// остальные активки ГД-решения 2026-11-26/1 — так же кольцами, дугами, брусками и кубиками. Приказ ПКМ (ГД-решения 2026-11-25/4–/6) — кольцо на точке или вокруг выбранного врага; откат приказа —
    /// диск под героем, который растёт до кольца, пока приказ не готов; клик — сжимающееся кольцо, на откате — цвета
    /// вражеских снарядов. Вид толпы — тип и ступень из <see cref="IKineticArmyLook"/>: стенд и игра держат разные ступени, а
    /// рисует их один показ.
    ///
    /// Враги (ГД-решение 2026-11-26/2): сигнал атаки и шаг — деформацией фигуры в вершинном шейдере по фазе экземпляра
    /// (присел → снаряд набухает над головой → бросок), без Animator'ов; у знаменосца сброда — древко с флажком.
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
        private NativeArray<float4> _deform;
        private NativeArray<float> _flash;
        private NativeArray<float> _opacity;
        private NativeArray<int> _bearers;
        private NativeList<int> _swelling;
        private NativeList<int> _shielded;
        private NativeList<int> _rushing;
        private int _dustCursor;
        private readonly float[] _kindHeight;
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
            _kindHeight = new float[shapes.Length];
            for (int kind = 0; kind < shapes.Length; kind++)
            {
                KineticEnemyType type = kinds.TypeOf(kind);
                int typeIndex = kind / kinds.TierCount;
                if (_typeMeshes[typeIndex] == null) _typeMeshes[typeIndex] = ShapeMeshes.ForEnemy(type.Shape);

                // Ранг = цвет + размер (ГД-решение 2026-11-26/2): старший ранг крупнее.
                float rank = kinds.TierSize(kinds.TierOf(kind));
                shapes[kind] = new CrowdShape(_typeMeshes[typeIndex], _tierMaterials[kinds.TierOf(kind)],
                    new float3(type.Size.x, type.Size.y, type.Size.x) * rank);
                _kindHeight[kind] = type.Size.y * rank;
            }

            _markerMesh = ShapeMeshes.Prism(4, "KineticUpMarker");
            _markerMaterial = new Material(feel.ShapeMaterial) { name = "KineticUpMarker", enableInstancing = true };
            _markerMaterial.SetColor("_BaseColor", theme.Marker);
            _markerMaterial.SetColor("_ShadowTint", theme.ShadowTint);
            _renderer = new CrowdRenderer(shapes, capacity, feel.TintVariation, feel.Seed, bounds, _markerMesh, _markerMaterial);
            _view = new KineticView(theme, feel.ShapeMaterial, feel.FxMaterial, feel.HeroSize, arenaRadius, bounds);
            _debris = new KineticDebris(feel.Debris, theme, kinds, _typeMeshes, feel.ShapeMaterial, bounds);
            _bursts = new KineticBursts(theme, feel.HeroSize);
            Juice = new KineticJuice(feel.Juice);
            _deform = new NativeArray<float4>(capacity, Allocator.Persistent);
            _flash = new NativeArray<float>(capacity, Allocator.Persistent);
            _opacity = new NativeArray<float>(capacity, Allocator.Persistent);
            _shielded = new NativeList<int>(256, Allocator.Persistent);
            _bearers = new NativeArray<int>(capacity, Allocator.Persistent);
            _swelling = new NativeList<int>(256, Allocator.Persistent);
            _rushing = new NativeList<int>(256, Allocator.Persistent);
        }

        /// <summary>Вес ударов боя: тряска, хит-стоп, вспышка краёв, финал. Такт берёт из него множитель времени кадра.</summary>
        public KineticJuice Juice { get; }

        /// <summary>Сколько трупов и осколков сейчас на арене.</summary>
        public (int corpses, int shards) Debris => _debris.Live;

        /// <summary>Убирает трупы, осколки и вспышки: новая попытка начинается с чистой арены.</summary>
        public void Clear()
        {
            _debris.Clear();
            _bursts.Clear();
            Juice.Clear();
            _view.HideFallenHero = false;
        }

        /// <summary>
        /// Финал боя (ГД-решение 2026-11-27/1): победа — золотая волна от героя и лучи ки, поражение — герой рассыпается
        /// кубиками и кадр выцветает; оба — с замедлением.
        /// </summary>
        public void Finale(KineticSim sim, bool victory)
        {
            Juice.Finale(victory);
            if (victory)
            {
                _bursts.Victory(sim.Hero.Position);
                return;
            }

            _bursts.Defeat(sim.Hero.Position);
            _view.HideFallenHero = true;
        }

        /// <summary>Забирает события последнего шага сима: убийства в трупы и осколки, попадания во вспышки.</summary>
        public void Absorb(KineticSim sim)
        {
            _debris.Absorb(sim.Events, sim.Waves, sim.Vortices, sim.Rules.Skills.VortexRadius);
            _bursts.Absorb(sim.Events, sim.Hero.Position);
            Juice.Absorb(sim.Events);
        }

        /// <summary>
        /// Рисует кадр. <paramref name="alpha"/> — доля между прошлым и текущим тиком; <paramref name="gameDt"/> —
        /// игровое время кадра (на паузе ноль). <paramref name="cast"/> — ввод активок для прицела взведённого слота,
        /// null — прицела нет; <paramref name="cursor"/> — точка под курсором, если она есть; <paramref name="click"/> —
        /// последний ПКМ.
        /// </summary>
        public void Draw(KineticSim sim, float alpha, float realDt, float gameDt, KineticCastInput cast, float2? cursor, OrderClick? click)
        {
            CrowdSim crowd = sim.Crowd;
            NativeArray<KineticSquad> squads = sim.Squads;
            for (int s = 0; s < squads.Length; s++) _bearers[s] = -1;
            _swelling.Clear();
            if (_swelling.Capacity < crowd.Count) _swelling.Capacity = crowd.Count;
            _shielded.Clear();
            if (_shielded.Capacity < crowd.Count) _shielded.Capacity = crowd.Count;
            _rushing.Clear();
            if (_rushing.Capacity < crowd.Count) _rushing.Capacity = crowd.Count;
            new DeformJob
            {
                Previous = crowd.Previous,
                Current = crowd.Current,
                Kinds = crowd.Kinds,
                Enemies = sim.Enemies,
                Stats = sim.Stats,
                Squads = squads,
                Signal = sim.Rules.Squads,
                HiddenOpacity = _feel.ShadowOpacity,
                TickDuration = crowd.Params.TickDuration,
                Time = _vortexSpin,
                Deform = _deform,
                Flash = _flash,
                Opacity = _opacity,
                Bearers = _bearers,
                Swelling = _swelling.AsParallelWriter(),
                Shielded = _shielded.AsParallelWriter(),
                Rushing = _rushing.AsParallelWriter(),
            }.Schedule(crowd.Count, 256).Complete();
            _renderer.Render(crowd.Previous, crowd.Current, crowd.Count, alpha, _deform, _flash, _opacity);
            DrawSquadMarks(sim, alpha);
            if (gameDt > 0f) KickDust(sim);

            _view.HeroFlash = _bursts.HeroFlash / 0.12f;
            _view.Show(sim.Hero, sim.Rules.HeroRadius, sim.Shots, alpha, realDt);
            _vortexSpin += gameDt;
            DrawSkills(sim, alpha);
            if (cast != null && cast.Armed >= 0 && cursor.HasValue && KineticSlots.TryGetSkill(cast.Armed, out KineticSkill armed))
                DrawAim(sim, armed, cast, cursor.Value, alpha);
            DrawOrder(sim, alpha, click);
            _bursts.Draw(_view, gameDt, math.lerp(sim.Hero.PreviousPosition, sim.Hero.Position, alpha));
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

            if (_deform.IsCreated) _deform.Dispose();
            if (_flash.IsCreated) _flash.Dispose();
            if (_opacity.IsCreated) _opacity.Dispose();
            if (_shielded.IsCreated) _shielded.Dispose();
            if (_bearers.IsCreated) _bearers.Dispose();
            if (_swelling.IsCreated) _swelling.Dispose();
            if (_rushing.IsCreated) _rushing.Dispose();
            if (_tierMaterials != null)
            {
                foreach (Material material in _tierMaterials) Object.Destroy(material);
            }

            if (_markerMaterial != null) Object.Destroy(_markerMaterial);
            if (_markerMesh != null) Object.Destroy(_markerMesh);
        }

        /// <summary>
        /// Снаряд, набухающий над головой во второй фазе сигнала, — ромбик цвета вражеских снарядов, растущий к выстрелу;
        /// знамя сброда — древко с флажком над знаменосцем; щит — плита перед щитоносцем, пока он цел.
        /// </summary>
        private void DrawSquadMarks(KineticSim sim, float alpha)
        {
            KineticTheme theme = _feel.Theme;
            CrowdSim crowd = sim.Crowd;
            KineticSquadRules rules = sim.Rules.Squads;
            NativeArray<KineticEnemy> enemies = sim.Enemies;
            for (int k = 0; k < _swelling.Length; k++)
            {
                int index = _swelling[k];
                CrowdAgent agent = crowd.Current[index];
                float2 at = math.lerp(crowd.Previous[index].Position, agent.Position, alpha);
                float grow = math.saturate((enemies[index].Signal - rules.SignalCrouch) / math.max(1e-3f, rules.SignalSwell));
                float height = agent.Height + _kindHeight[agent.Kind] * (1f - 0.4f) + 0.35f;
                var spin = Quaternion.Euler(45f, _vortexSpin * 360f, 45f);
                _view.Cubes.Add(Matrix4x4.TRS(new Vector3(at.x, height, at.y), spin, Vector3.one * (0.06f + 0.22f * grow)), theme.EnemyShot);
            }

            for (int k = 0; k < _shielded.Length; k++)
            {
                int index = _shielded[k];
                CrowdAgent agent = crowd.Current[index];
                float2 at = math.lerp(crowd.Previous[index].Position, agent.Position, alpha);
                float height = _kindHeight[agent.Kind];
                float wear = enemies[index].Shield / math.max(1e-3f, sim.Stats[agent.Kind].ShieldHp * sim.Scale.Hp);
                var facing = Quaternion.Euler(0f, math.degrees(agent.Heading), 0f);
                Vector3 plate = new Vector3(at.x, agent.Height + height * 0.5f, at.y) + facing * new Vector3(0f, 0f, height * 0.45f);
                Color color = Color.Lerp(_kinds.TierColor(_kinds.TierOf(agent.Kind)), theme.Marker, 0.35f + 0.4f * math.saturate(wear));
                _view.Cubes.Add(Matrix4x4.TRS(plate, facing, new Vector3(height * 0.95f, height * 0.9f, 0.08f)), color);
            }

            NativeArray<KineticSquad> squads = sim.Squads;
            for (int s = 0; s < squads.Length; s++)
            {
                int index = _bearers[s];
                if (index < 0) continue;

                CrowdAgent agent = crowd.Current[index];
                float2 at = math.lerp(crowd.Previous[index].Position, agent.Position, alpha);
                float top = agent.Height + _kindHeight[agent.Kind];
                float pole = 1.1f;

                // Бегущий отряд роняет знамя: древко заваливается назад и флаг блёкнет (ГД-решение 2026-11-27/1).
                bool routed = squads[s].State == SquadState.Routing;
                var facing = Quaternion.Euler(0f, math.degrees(agent.Heading), 0f) * Quaternion.Euler(routed ? -70f : 0f, 0f, 0f);
                Vector3 foot = new Vector3(at.x, top, at.y);
                _view.Cubes.Add(Matrix4x4.TRS(foot + facing * new Vector3(0f, pole * 0.5f, 0f), facing, new Vector3(0.05f, pole, 0.05f)), theme.Marker);
                Vector3 cloth = foot + facing * new Vector3(0.22f, pole - 0.18f, 0f);
                Color flag = Color.Lerp(_kinds.TierColor(_kinds.TierOf(agent.Kind)), Color.white, 0.25f);
                if (routed) flag = Color.Lerp(flag, theme.Corpse, 0.6f);
                _view.Cubes.Add(Matrix4x4.TRS(cloth, facing, new Vector3(0.42f, 0.3f, 0.03f)), flag);
            }
        }

        /// <summary>
        /// Пыль из-под рвущихся врагов — кава на таране, ассасин в рывке (ГД-решение 2026-11-27/1). Перебирает их по кругу
        /// с курсором, а потолок пылинок за кадр держат вспышки: на отряде в сотню тел пылит не каждое тело каждый кадр.
        /// </summary>
        private void KickDust(KineticSim sim)
        {
            int count = _rushing.Length;
            if (count == 0) return;

            CrowdSim crowd = sim.Crowd;
            NativeArray<KineticEnemy> enemies = sim.Enemies;
            for (int k = 0; k < math.min(count, 16); k++)
            {
                int index = _rushing[(_dustCursor + k * 7) % count];
                float2 at = crowd.Current[index].Position;
                float2 ahead = enemies[index].RushTarget - at;
                float length = math.length(ahead);
                if (length < 1e-3f) continue;

                ahead /= length;
                _bursts.Dust(new Vector3(at.x, 0.1f, at.y), new Vector3(-ahead.x, 0f, -ahead.y));
            }

            _dustCursor++;
        }

        private void DrawSkills(KineticSim sim, float alpha)
        {
            KineticTheme theme = _feel.Theme;
            KineticSkillRules rules = sim.Rules.Skills;
            float2 hero = math.lerp(sim.Hero.PreviousPosition, sim.Hero.Position, alpha);

            NativeArray<WindWave> waves = sim.Waves;
            for (int i = 0; i < waves.Length; i++) DrawWave(waves[i], alpha, theme);

            NativeArray<Vortex> vortices = sim.Vortices;
            for (int v = 0; v < vortices.Length; v++) DrawVortex(vortices[v], rules, theme);

            if (sim.DestructionLeft > 0f)
            {
                // Разрушение — золотой купол-кольцо вокруг героя и бегущие по нему кубики: видно, докуда гаснут снаряды.
                float flicker = 0.85f + 0.15f * math.sin(_vortexSpin * 18f);
                DiscAndRing(hero, rules.DestructionRadius, KineticView.WithAlpha(theme.HeroLight, 0.16f), KineticView.WithAlpha(theme.HeroAccentLight, 0.9f * flicker));
                OrbitCubes(hero, rules.DestructionRadius, 48, 0.35f, 1.8f, theme);
            }

            switch (sim.Negation)
            {
                case NegationStage.Pulling:
                {
                    // Притяжение — кольца, сходящиеся к герою: чем дольше держишь, тем гуще.
                    float strength = math.saturate(sim.NegationHeld / rules.NegationPullRamp);
                    for (int k = 0; k < 3; k++)
                    {
                        float phase = 1f - math.frac(_vortexSpin * (0.8f + strength) + k / 3f);
                        float radius = math.lerp(rules.NegationHoverRadius, rules.NegationRadius, phase);
                        Ring(hero, radius, KineticView.WithAlpha(theme.HeroAccentLight, (0.25f + 0.5f * strength) * (1f - phase * 0.6f)));
                    }

                    break;
                }

                case NegationStage.Window:
                case NegationStage.Casting:
                    // Окно рекаста — пульсирующее кольцо у ног: «жми ещё раз».
                    Ring(hero, rules.NegationHoverRadius + 0.3f + 0.15f * math.sin(_vortexSpin * 12f), KineticView.WithAlpha(theme.HeroAccentLight, 0.9f));
                    break;
            }

            if (sim.RingRadius >= 0f)
            {
                float radius = math.lerp(sim.RingPreviousRadius, sim.RingRadius, alpha);
                float t = math.saturate(radius / rules.NegationRadius);
                DiscAndRing(sim.RingCenter, radius, KineticView.WithAlpha(theme.HeroAccentLight, 0.12f * (1f - t)),
                    KineticView.WithAlpha(theme.HeroAccentLight, 0.9f * (1f - t) + 0.1f));
            }

            if (sim.Dash.Active)
            {
                var dir = new Vector3(sim.Dash.Direction.x, 0f, sim.Dash.Direction.y);
                Quaternion facing = Quaternion.LookRotation(dir);
                var at = new Vector3(hero.x, 0.5f, hero.y);
                _view.FxBoxes.Add(Matrix4x4.TRS(at - dir * 1.2f, facing, new Vector3(rules.DashWidth, 0.9f, 2.4f)), KineticView.WithAlpha(theme.HeroLight, 0.25f));
            }

            if (sim.SlashGuard)
            {
                // Блок Разреза — щит-дуга перед героем, ярче с полученным уроном.
                float fill = math.saturate(sim.SlashTaken / 200f);
                float2 toAim = math.normalizesafe(sim.Aim - hero, sim.Hero.Facing);
                ArcCubes(hero, toAim, 1.4f, rules.SlashAngle, 16, 0.5f, 0.18f + 0.12f * fill, theme.HeroAccentLight);
                Ring(hero, 1.2f + 0.2f * math.sin(_vortexSpin * 10f), KineticView.WithAlpha(theme.HeroLight, 0.5f + 0.4f * fill));
            }

            NativeArray<Crescent> crescents = sim.Crescents;
            for (int c = 0; c < crescents.Length; c++)
            {
                Crescent crescent = crescents[c];
                float radius = math.lerp(crescent.PreviousRadius, crescent.Radius, alpha);
                float fade = 1f - 0.7f * radius / rules.SlashRange;
                ArcCubes(crescent.Origin, crescent.Direction, radius, rules.SlashAngle, 28, 0.6f, 0.22f * fade + 0.05f, theme.HeroAccentLight);
            }

            if (sim.BulletHolding)
            {
                // Хватка Пули — кольцо, которое сжимается к броску, и кубики, кружащие над кучкой.
                float left = math.saturate(sim.BulletHoverLeft / rules.BulletHover);
                Ring(sim.BulletCenter, rules.BulletGrabRadius * (0.6f + 0.4f * left), KineticView.WithAlpha(theme.HeroAccentLight, 0.9f));
                OrbitCubes(sim.BulletCenter, rules.BulletGrabRadius * 0.8f, 10, 1.4f, 3f, theme);
            }

            NativeArray<KineticBullet> bullets = sim.Bullets;
            for (int b = 0; b < bullets.Length; b++)
            {
                KineticBullet bullet = bullets[b];
                float2 center = math.lerp(bullet.PreviousCenter, bullet.Center, alpha);
                var dir = new Vector3(bullet.Direction.x, 0f, bullet.Direction.y);
                Quaternion facing = Quaternion.LookRotation(dir);
                float size = rules.BulletHalfWidth * 2f;
                _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(center.x, 0.6f, center.y), facing, new Vector3(size, 1f, size * 1.6f)),
                    KineticView.WithAlpha(theme.HeroAccentLight, 0.45f));
                _view.Discs.Add(Matrix4x4.TRS(new Vector3(center.x, 0.03f, center.y), facing, new Vector3(size + 3f, 1f, size * 2f)),
                    KineticView.WithAlpha(theme.HeroLight, 0.1f));
            }

            NativeArray<CollapseZone> collapses = sim.Collapses;
            for (int z = 0; z < collapses.Length; z++)
            {
                CollapseZone zone = collapses[z];
                bool crush = zone.Elapsed >= rules.CollapseSlowSeconds;
                Quaternion facing = Quaternion.LookRotation(new Vector3(zone.Axis.x, 0f, zone.Axis.y));
                var ground = new Vector3(zone.Center.x, 0.04f, zone.Center.y);
                Color fill = KineticView.WithAlpha(crush ? theme.HeroAccentLight : theme.HeroLight, crush ? 0.32f : 0.16f);
                _view.FxBoxes.Add(Matrix4x4.TRS(ground, facing, new Vector3(rules.CollapseSize, 0.04f, rules.CollapseSize)), fill);

                // Крышка давит сверху: опускается к земле на второй стадии.
                float press = crush ? math.saturate((zone.Elapsed - rules.CollapseSlowSeconds) / rules.CollapseCrushSeconds) : 0f;
                float lid = math.lerp(5f, 0.6f, press);
                _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(zone.Center.x, lid, zone.Center.y), facing, new Vector3(rules.CollapseSize, 0.12f, rules.CollapseSize)),
                    KineticView.WithAlpha(theme.HeroLight, 0.18f + 0.3f * press));
            }

            NativeArray<ShiftZone> shifts = sim.Shifts;
            for (int z = 0; z < shifts.Length; z++)
            {
                ShiftZone zone = shifts[z];
                Ring(zone.Center, rules.ShiftRadius, KineticView.WithAlpha(theme.HeroAccentLight, 0.6f));
                _view.Discs.Add(Matrix4x4.TRS(new Vector3(zone.Center.x, 0.035f, zone.Center.y), Quaternion.identity,
                    new Vector3(rules.ShiftRadius * 2f, 1f, rules.ShiftRadius * 2f)), KineticView.WithAlpha(theme.HeroLight, 0.08f));

                // Течение — полосы кубиков, бегущие по направлению сдвига.
                var dir = new Vector3(zone.Direction.x, 0f, zone.Direction.y);
                Vector3 right = new Vector3(-zone.Direction.y, 0f, zone.Direction.x);
                for (int k = 0; k < 24; k++)
                {
                    uint hash = math.hash(new uint2((uint)k, 911u));
                    float lane = ((hash & 0xFFFF) / 65535f * 2f - 1f) * rules.ShiftRadius * 0.85f;
                    float run = math.frac(((hash >> 16) & 0xFFFF) / 65535f + zone.Elapsed * rules.ShiftSpeed / (rules.ShiftRadius * 2f)) * 2f - 1f;
                    float span = math.sqrt(math.max(0f, rules.ShiftRadius * rules.ShiftRadius - lane * lane));
                    Vector3 at = new Vector3(zone.Center.x, 0.25f, zone.Center.y) + right * lane + dir * (run * span);
                    _view.Cubes.Add(Matrix4x4.TRS(at, Quaternion.LookRotation(dir), new Vector3(0.08f, 0.08f, 0.35f)), theme.HeroAccentLight);
                }
            }

            NativeArray<StasisSphere> spheres = sim.Spheres;
            for (int s = 0; s < spheres.Length; s++)
            {
                StasisSphere sphere = spheres[s];
                float life = math.saturate(sphere.Elapsed / rules.StasisDuration);
                DiscAndRing(sphere.Center, rules.StasisRadius, KineticView.WithAlpha(theme.HeroAccentLight, 0.14f + 0.1f * life),
                    KineticView.WithAlpha(theme.HeroAccentLight, 0.95f));

                // Купол сферы — кольца на высотах, сжимающиеся к разрядке.
                for (int k = 1; k <= 3; k++)
                {
                    float h = rules.StasisRadius * k / 4f;
                    float r = math.sqrt(math.max(0f, rules.StasisRadius * rules.StasisRadius - h * h)) * (1f - 0.15f * life);
                    _view.Rings.Add(Matrix4x4.TRS(new Vector3(sphere.Center.x, h, sphere.Center.y), Quaternion.identity, new Vector3(r * 2f, 1f, r * 2f)),
                        KineticView.WithAlpha(theme.HeroAccentLight, 0.45f));
                }
            }
        }

        /// <summary>
        /// Прицел взведённой активки: куда пойдёт брусок кулака и рывок (длиннее с зарядкой), где встанут торнадо,
        /// квадрат, сфера и хватка, конус пронзания, вектор сдвига, дуга разреза, докуда достанут разрушение и волна.
        /// </summary>
        private void DrawAim(KineticSim sim, KineticSkill skill, KineticCastInput cast, float2 cursor, float alpha)
        {
            KineticTheme theme = _feel.Theme;
            KineticSkillRules rules = sim.Rules.Skills;
            float2 hero = math.lerp(sim.Hero.PreviousPosition, sim.Hero.Position, alpha);
            Color line = KineticView.WithAlpha(theme.HeroAccent, 0.5f);
            float2 direction = math.normalizesafe(cursor - hero, sim.Hero.Facing);
            switch (skill)
            {
                case KineticSkill.EnergyFist:
                    AimStrip(hero, direction, rules.FistRange * math.lerp(1f, rules.FistChargeBoost, cast.Charge) + rules.FistLength, rules.FistWidth, cast.Charge, theme);
                    break;
                case KineticSkill.EnergyDash:
                    AimStrip(hero, direction, math.lerp(rules.DashMinDistance, rules.DashMaxDistance, cast.Charge), rules.DashWidth, cast.Charge, theme);
                    break;
                case KineticSkill.Tornado:
                    AimRing(Clamp(hero, cursor, rules.VortexMaxRange), rules.VortexRadius, line);
                    break;
                case KineticSkill.Destruction:
                    AimRing(hero, rules.DestructionRadius, line);
                    break;
                case KineticSkill.NegationWave:
                    AimRing(hero, rules.NegationRadius, line);
                    break;
                case KineticSkill.Impale:
                    ArcCubes(hero, direction, rules.ImpaleRange, rules.ImpaleAngle, 18, 0.3f, 0.12f, theme.HeroAccent);
                    ArcCubes(hero, direction, rules.ImpaleRange * 0.5f, rules.ImpaleAngle, 10, 0.3f, 0.1f, theme.HeroAccent);
                    break;
                case KineticSkill.Collapse:
                {
                    float2 at = Clamp(hero, cursor, rules.CollapseMaxRange);
                    Quaternion facing = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y));
                    _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(at.x, 0.03f, at.y), facing, new Vector3(rules.CollapseSize, 0.03f, rules.CollapseSize)),
                        KineticView.WithAlpha(theme.Hero, 0.16f));
                    break;
                }

                case KineticSkill.Shift:
                {
                    float2 from = Clamp(hero, cast.VectorFrom ?? cursor, rules.ShiftMaxRange);
                    AimRing(from, rules.ShiftRadius, line);
                    if (!cast.VectorFrom.HasValue) break;

                    float2 flow = math.normalizesafe(cursor - cast.VectorFrom.Value, direction);
                    AimStrip(from, flow, rules.ShiftRadius, 0.3f, 1f, theme);
                    break;
                }

                case KineticSkill.VengefulSlash:
                    ArcCubes(hero, direction, rules.SlashRange, rules.SlashAngle, 24, 0.3f, 0.12f, theme.HeroAccent);
                    break;
                case KineticSkill.TelekineticBullet:
                    if (sim.BulletHolding) AimStrip(sim.BulletCenter, math.normalizesafe(cursor - sim.BulletCenter, direction), rules.BulletRange, rules.BulletHalfWidth * 2f, 0f, theme);
                    else AimRing(Clamp(hero, cursor, rules.BulletMaxRange), rules.BulletGrabRadius, line);
                    break;
                case KineticSkill.Stasis:
                    AimRing(Clamp(hero, cursor, rules.StasisMaxRange), rules.StasisRadius, line);
                    break;
            }
        }

        private static float2 Clamp(float2 hero, float2 point, float range)
        {
            float2 offset = point - hero;
            float distance = math.length(offset);
            return distance > range ? hero + offset / distance * range : point;
        }

        /// <summary>Полоса прицела вперёд от точки с ребром на конце; зарядка подсвечивает её ярче.</summary>
        private void AimStrip(float2 from, float2 direction, float length, float width, float charge, KineticTheme theme)
        {
            float2 middle = from + direction * (length * 0.5f);
            Quaternion facing = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y));
            _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(middle.x, 0.02f, middle.y), facing, new Vector3(width, 0.02f, length)),
                KineticView.WithAlpha(theme.Hero, 0.18f + 0.2f * charge));
            float2 front = from + direction * length;
            _view.FxBoxes.Add(Matrix4x4.TRS(new Vector3(front.x, 0.03f, front.y), facing, new Vector3(width, 0.03f, 0.1f)),
                KineticView.WithAlpha(theme.HeroAccent, 0.5f + 0.5f * charge));
        }

        private void Ring(float2 at, float radius, Color color)
        {
            var size = new Vector3(radius * 2f, 1f, radius * 2f);
            _view.Rings.Add(Matrix4x4.TRS(new Vector3(at.x, 0.05f, at.y), Quaternion.identity, size), color);
        }

        private void DiscAndRing(float2 at, float radius, Color disc, Color ring)
        {
            var size = new Vector3(radius * 2f, 1f, radius * 2f);
            _view.Discs.Add(Matrix4x4.TRS(new Vector3(at.x, 0.04f, at.y), Quaternion.identity, size), disc);
            _view.Rings.Add(Matrix4x4.TRS(new Vector3(at.x, 0.05f, at.y), Quaternion.identity, size), ring);
        }

        /// <summary>Кубики, бегущие по окружности вокруг точки, двумя ярусами.</summary>
        private void OrbitCubes(float2 at, float radius, int count, float height, float speed, KineticTheme theme)
        {
            for (int i = 0; i < count; i++)
            {
                float tier = i % 2;
                float angle = i * (math.PI * 2f / count) + _vortexSpin * (speed + tier * 0.6f);
                math.sincos(angle, out float sin, out float cos);
                var cube = new Vector3(at.x + cos * radius, height + tier * 0.45f, at.y + sin * radius);
                _view.Cubes.Add(Matrix4x4.TRS(cube, Quaternion.Euler(0f, -math.degrees(angle), 45f), Vector3.one * 0.2f), tier > 0f ? theme.HeroLight : theme.HeroAccentLight);
            }
        }

        /// <summary>Дуга из кубиков: полумесяц разреза, конус пронзания, щит блока.</summary>
        private void ArcCubes(float2 at, float2 direction, float radius, float angle, int count, float height, float size, Color color)
        {
            float middle = math.atan2(direction.y, direction.x);
            float half = math.radians(angle * 0.5f);
            for (int i = 0; i < count; i++)
            {
                float a = middle + math.lerp(-half, half, count > 1 ? i / (float)(count - 1) : 0.5f);
                math.sincos(a, out float sin, out float cos);
                var cube = new Vector3(at.x + cos * radius, height, at.y + sin * radius);
                _view.Cubes.Add(Matrix4x4.TRS(cube, Quaternion.Euler(0f, -math.degrees(a), 45f), Vector3.one * size), color);
            }
        }

        /// <summary>
        /// Брусок кулака — полупрозрачный брусок, едущий вперёд (ГД-решение 2026-11-23/18): светлое тело, яркое ребро
        /// спереди и рваный хвост из кубиков позади.
        /// </summary>
        private void DrawWave(WindWave wave, float alpha, KineticTheme theme)
        {
            float2 center = math.lerp(wave.PreviousCenter, wave.Center, alpha);
            float fade = 1f - 0.6f * wave.Travelled / wave.Range;
            var dir = new Vector3(wave.Direction.x, 0f, wave.Direction.y);
            Quaternion facing = Quaternion.LookRotation(dir);
            var body = new Vector3(center.x, wave.Height * 0.5f, center.y);
            var size = new Vector3(wave.HalfWidth * 2f, wave.Height, wave.HalfLength * 2f);
            _view.FxBoxes.Add(Matrix4x4.TRS(body, facing, size), KineticView.WithAlpha(theme.HeroLight, 0.28f * fade));
            _view.FxBoxes.Add(Matrix4x4.TRS(body + dir * wave.HalfLength, facing, new Vector3(size.x, size.y, 0.12f)),
                KineticView.WithAlpha(theme.HeroAccentLight, 0.75f * fade));
            _view.Discs.Add(Matrix4x4.TRS(new Vector3(center.x, 0.03f, center.y), facing, new Vector3(size.x * 1.1f, 1f, size.z * 1.4f)),
                KineticView.WithAlpha(theme.HeroLight, 0.12f * fade));
            for (int k = 0; k < 14; k++)
            {
                uint hash = math.hash(new uint3(wave.Id, (uint)k, (uint)(wave.Travelled * 4f)));
                float side = ((hash & 0xFFFF) / 65535f - 0.5f) * size.x;
                float behind = (((hash >> 16) & 0xFF) / 255f) * size.z * 1.8f + size.z * 0.5f;
                float up = (((hash >> 24) & 0xFF) / 255f) * size.y;
                Vector3 right = facing * Vector3.right;
                Vector3 at = new Vector3(center.x, 0f, center.y) + right * side - dir * behind + Vector3.up * up;
                _view.Cubes.Add(Matrix4x4.TRS(at, facing, Vector3.one * (0.08f + 0.08f * fade)), k % 2 == 0 ? theme.HeroAccentLight : theme.HeroLight);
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
        /// Торнадо из кубиков (ГД-решения 2026-11-23/10, /15): каждый кубик бежит своей спиралью вверх по
        /// воронке, узкой у земли и широкой к верхушке, и на верху растворяется. Параметры кубика зависят только от
        /// его номера, поэтому воронка не дёргается от кадра к кадру.
        /// </summary>
        private void DrawVortex(Vortex vortex, KineticSkillRules rules, KineticTheme theme)
        {
            float life = math.saturate(vortex.Elapsed / rules.VortexDuration);
            float grow = math.saturate(vortex.Elapsed / 0.4f) * (1f - math.saturate((life - 0.88f) / 0.12f));
            var ground = new Vector3(vortex.Center.x, 0.04f, vortex.Center.y);
            float diameter = rules.VortexRadius * 2f;
            _view.Rings.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.HeroLight, 0.45f * grow));
            _view.Discs.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.HeroLight, 0.08f * grow));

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
                Color color = i % 3 == 0 ? theme.HeroLight : theme.HeroAccentLight;
                _view.Cubes.Add(Matrix4x4.TRS(at, Quaternion.Euler(angle * 60f, angle * 90f, 0f), Vector3.one * size), color);
            }
        }

        /// <summary>
        /// Деформация врагов на кадр (x присед, y бросок, z наклон шага, w пружинка шага) по фазе сигнала атаки и по шагу,
        /// вспышка попадания, знаменосцы отрядов и бойцы, над которыми набухает снаряд.
        /// </summary>
        /// <remarks>
        /// Сигнал (ГД-решение 2026-11-26/2): присел — сжатие растёт; набухание — держит присед и чуть дрожит; бросок —
        /// присед отпускается рывком, фигура вытягивается и опадает. Шаг — наклон вперёд и пружинка по ходу, фаза от id
        /// бойца, чтобы строй не шагал в ногу.
        /// </remarks>
        [BurstCompile(CompileSynchronously = true)]
        private struct DeformJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CrowdAgent> Previous;
            [ReadOnly] public NativeArray<CrowdAgent> Current;
            [ReadOnly] public NativeArray<CrowdKind> Kinds;
            [ReadOnly] public NativeArray<KineticEnemy> Enemies;
            [ReadOnly] public NativeArray<KineticEnemyStats> Stats;
            [ReadOnly] public NativeArray<KineticSquad> Squads;
            public KineticSquadRules Signal;
            public float HiddenOpacity;
            public float TickDuration;
            public float Time;
            [WriteOnly] public NativeArray<float4> Deform;
            [WriteOnly] public NativeArray<float> Flash;
            [WriteOnly] public NativeArray<float> Opacity;

            [NativeDisableParallelForRestriction]
            [WriteOnly] public NativeArray<int> Bearers;

            public NativeList<int>.ParallelWriter Swelling;
            public NativeList<int>.ParallelWriter Shielded;
            public NativeList<int>.ParallelWriter Rushing;

            public void Execute(int index)
            {
                KineticEnemy enemy = Enemies[index];
                CrowdAgent agent = Current[index];
                // Бегущий блёкнет (вспышка ниже нуля), но попадание по нему всё равно белеет.
                Flash[index] = enemy.Routed && enemy.HitFlash <= 0f ? -0.65f : enemy.HitFlash / KineticEnemyJob.HitFlashSeconds;
                Opacity[index] = enemy.Hidden ? HiddenOpacity : 1f;
                if (enemy.Shield > 0f) Shielded.AddNoResize(index);
                bool ram = KineticAttacks.IsRam(Stats[agent.Kind].Attack);
                if (ram && enemy.RushLeft > 0f) Rushing.AddNoResize(index);
                if (enemy.Id == Squads[enemy.Squad].BearerId) Bearers[enemy.Squad] = index;

                float4 deform = float4.zero;
                if (enemy.Signal >= 0f)
                {
                    float t = enemy.Signal;
                    float fire = Signal.SignalCrouch + Signal.SignalSwell;
                    if (t < Signal.SignalCrouch)
                    {
                        deform.x = math.smoothstep(0f, math.max(1e-3f, Signal.SignalCrouch), t);
                    }
                    else if (t < fire)
                    {
                        deform.x = 1f - 0.08f * (0.5f + 0.5f * math.sin(t * 60f));
                        if (!ram) Swelling.AddNoResize(index);
                    }
                    else
                    {
                        float u = math.saturate((t - fire) / math.max(1e-3f, Signal.SignalThrow));
                        deform.x = math.saturate(1f - u * 3f);
                        deform.y = math.sin(u * math.PI);
                    }
                }
                else if (agent.Pose == CrowdPose.Standing)
                {
                    float speed = math.distance(Previous[index].Position, agent.Position) / TickDuration;
                    float amount = math.saturate(speed / math.max(0.1f, Kinds[agent.Kind].MoveSpeed));
                    float phase = Time * 9f + (math.hash(new uint2(enemy.Id, 17u)) & 0xFFFF) / 65535f * 6.283f;
                    deform.z = amount * (0.35f + 0.25f * math.sin(phase));
                    deform.w = amount * math.abs(math.sin(phase));
                }

                Deform[index] = deform;
            }
        }
    }
}
