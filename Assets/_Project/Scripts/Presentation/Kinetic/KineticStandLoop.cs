using System;
using System.Diagnostics;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Presentation.Crowd;
using ShapesBattler.Presentation.Stand;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Burst;
using Unity.Cinemachine;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Сцена стенда: камера, её якорь и пол — то, что лоопу нужно из мира.</summary>
    public readonly struct KineticStandScene
    {
        public KineticStandScene(Camera camera, CinemachineFollow follow, Transform anchor, Renderer floor)
        {
            Camera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            Follow = follow != null ? follow : throw new ArgumentNullException(nameof(follow));
            Anchor = anchor != null ? anchor : throw new ArgumentNullException(nameof(anchor));
            Floor = floor != null ? floor : throw new ArgumentNullException(nameof(floor));
        }

        public Camera Camera { get; }
        public CinemachineFollow Follow { get; }
        public Transform Anchor { get; }
        public Renderer Floor { get; }
    }

    /// <summary>
    /// Такт стенда кинетика: ввод → часы → тики боя → показ толпы, героя, снарядов и эффектов → камера → панель.
    /// </summary>
    /// <remarks>
    /// Стенд — фаза 7 роадмапа: проверка ощущения кинетика на физике толпы, рядом с первой целью и без её правки.
    /// Бой стартует картиной «один против армии» (ГД-решение 2026-11-23/13): армия стоит строем, бой на паузе,
    /// пока игрок не нажмёт пробел. Скорость игры — <c>Tab</c> по кругу и кнопки панели: цифры заняты навыками
    /// (ГД-решение 2026-11-23/6). Навыки с целью бьют в точку под курсором (ГД-решение 2026-11-23/12).
    ///
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; время берётся
    /// немасштабированное.
    /// </remarks>
    public sealed partial class KineticStandLoop : IStartable, ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;
        private const float CameraFollowRate = 3f;

        private readonly KineticStandConfig _config;
        private readonly KineticStandHud _hud;
        private readonly KineticStandScene _scene;
        private readonly FrameStats _stats = new FrameStats(StatsWindowSeconds);
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private int[] _countSteps;
        private KineticSim _sim;
        private CrowdRenderer _renderer;
        private KineticView _view;
        private KineticDebris _debris;
        private KineticBursts _bursts;
        private Mesh[] _typeMeshes;
        private FixedTickClock _clock;
        private Material[] _tierMaterials;
        private Material _markerMaterial;
        private Mesh _markerMesh;
        private NativeArray<float> _squash;
        private NativeArray<float> _flash;
        private ArmyFormation _formation;
        private float2 _armyCenter;
        private int _countStep;
        private GameSpeed _speed = GameSpeed.X1;
        private bool _paused = true;
        private bool _fightStarted;
        private float _zoom = 1f;
        private bool _snapCamera;

        private InputAction _pauseKey;
        private InputAction _speedKey;

        public KineticStandLoop(KineticStandConfig config, KineticStandHud hud, KineticStandScene scene)
        {
            _config = config;
            _hud = hud;
            _scene = scene;
        }

        public void Start()
        {
            _config.Validate();
            _countSteps = _config.CountSteps;
            _formation = _config.ToFormation();

            KineticEnemyStats[] stats = _config.ToStats();
            CrowdKind[] kinds = _config.ToKinds();
            int capacity = _config.MaxCount;
            float arenaRadius = ArenaRadiusFor(capacity);

            _sim = new KineticSim(capacity, _config.ToCrowdParams(SimTime.TickDuration), kinds, stats, _config.ToPhysics(),
                _config.ToRules(arenaRadius));
            _squash = new NativeArray<float>(capacity, Allocator.Persistent);
            _flash = new NativeArray<float>(capacity, Allocator.Persistent);

            var bounds = new Bounds(Vector3.zero, new Vector3(arenaRadius * 3f, 60f, arenaRadius * 3f));
            CrowdShape[] shapes = BuildShapes();
            _markerMesh = ShapeMeshes.Prism(4, "KineticUpMarker");
            _markerMaterial = new Material(_config.ShapeMaterial) { name = "KineticUpMarker", enableInstancing = true };
            _markerMaterial.SetColor("_BaseColor", _config.Theme.Marker);
            _markerMaterial.SetColor("_ShadowTint", _config.Theme.ShadowTint);
            _renderer = new CrowdRenderer(shapes, capacity, _config.TintVariation, _config.Seed, bounds, _markerMesh, _markerMaterial);
            _view = new KineticView(_config.Theme, _config.ShapeMaterial, _config.FxMaterial, _config.HeroSize, arenaRadius, bounds);
            _debris = new KineticDebris(_config, _typeMeshes, _config.ShapeMaterial, bounds);
            _bursts = new KineticBursts(_config.Theme);
            _clock = new FixedTickClock(SimTime.TickRate, _config.MaxTicksPerFrameAtX1);

            ApplyTheme(arenaRadius);
            BindInput();
            StartSkills();

            _hud.Build(_countSteps, SkillSlots);
            _hud.CountStepRequested += OnCountStepRequested;
            _hud.SpeedRequested += OnSpeedRequested;
            _hud.PauseToggled += TogglePause;
            _hud.ImmortalToggled += ToggleImmortal;
            _hud.RespawnRequested += Respawn;

            _countStep = _config.StartCountStep;
            _sim.Immortal = _config.StartImmortal;
            Respawn();
        }

        public void Tick()
        {
            double delta = Time.unscaledDeltaTime;
            ReadSkillInput();
            int ticks = _paused ? 0 : _clock.Advance(delta, _speed);

            _stopwatch.Restart();
            if (ticks > 0)
            {
                _sim.Step(ticks);
                _debris.Absorb(_sim.Events, _sim.Waves, _sim.Vortices, _sim.Rules.Skills.VortexRadius);
                _bursts.Absorb(_sim.Events);
            }

            double simMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            float alpha = _paused ? 1f : _clock.Alpha;
            _stopwatch.Restart();
            CrowdSim crowd = _sim.Crowd;
            new SquashJob
            {
                Agents = crowd.Current,
                Enemies = _sim.Enemies,
                Stats = _sim.Stats,
                Squash = _squash,
                Flash = _flash,
            }.Schedule(crowd.Count, 256).Complete();
            _renderer.Render(crowd.Previous, crowd.Current, crowd.Count, alpha, _squash, _flash);
            float gameDelta = _paused ? 0f : (float)delta * _speed.TickMultiplier();
            _view.HeroFlash = _bursts.HeroFlash / 0.12f;
            _view.Show(_sim.Hero, _sim.Rules.HeroRadius, _sim.Shots, alpha, (float)delta);
            ShowSkills(alpha, (float)delta);
            _bursts.Draw(_view, gameDelta);
            _debris.Draw(gameDelta);
            _view.Draw();
            double renderMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            MoveCamera((float)delta, alpha);
            _hud.ShowHero(_sim.Hero.Hp, _sim.Rules.HeroMaxHp);
            if (!_sim.Hero.Alive) _hud.ShowBanner("The hero fell", "RESPAWN", "AGAIN");
            else if (_fightStarted && crowd.Count == 0) _hud.ShowBanner("The army is broken");

            if (_stats.AddFrame(delta, ticks, simMilliseconds, renderMilliseconds))
                _hud.ShowStats(_stats, crowd.Count, _sim.Kills, _sim.Shots.Length, _debris.Live, _clock.DroppedTicks);
        }

        public void Dispose()
        {
            if (_hud != null)
            {
                _hud.CountStepRequested -= OnCountStepRequested;
                _hud.SpeedRequested -= OnSpeedRequested;
                _hud.PauseToggled -= TogglePause;
                _hud.ImmortalToggled -= ToggleImmortal;
                _hud.RespawnRequested -= Respawn;
            }

            _pauseKey?.Dispose();
            _speedKey?.Dispose();
            DisposeSkills();
            _renderer?.Dispose();
            _view?.Dispose();
            if (_typeMeshes != null)
            {
                foreach (Mesh mesh in _typeMeshes) Object.Destroy(mesh);
            }
            _sim?.Dispose();
            if (_squash.IsCreated) _squash.Dispose();
            if (_flash.IsCreated) _flash.Dispose();
            if (_tierMaterials != null)
            {
                foreach (Material material in _tierMaterials) Object.Destroy(material);
            }

            if (_markerMaterial != null) Object.Destroy(_markerMaterial);
            if (_markerMesh != null) Object.Destroy(_markerMesh);
        }

        /// <summary>Радиус арены, в которую встаёт самая большая армия стенда, с запасом на отброс.</summary>
        private float ArenaRadiusFor(int count)
        {
            CrowdAgent[] army = _formation.Deploy(_config.ToRanks(count), float2.zero, new float2(0f, 1f));
            float extent = 0f;
            foreach (CrowdAgent agent in army) extent = math.max(extent, math.length(agent.Position));
            return extent + 20f;
        }

        /// <summary>Вид каждого вида толпы: сетка по типу, материал по ступени — цвет ступени из темы.</summary>
        private CrowdShape[] BuildShapes()
        {
            KineticTheme theme = _config.Theme;
            _tierMaterials = new Material[_config.TierCount];
            for (int tier = 0; tier < _tierMaterials.Length; tier++)
            {
                var material = new Material(_config.ShapeMaterial) { name = $"KineticTier{tier}", enableInstancing = true };
                material.SetColor("_BaseColor", theme.Tier(tier));
                material.SetColor("_ShadowTint", theme.ShadowTint);
                _tierMaterials[tier] = material;
            }

            var meshes = new Mesh[_config.TypeCount];
            _typeMeshes = meshes;
            var shapes = new CrowdShape[_config.KindCount];
            for (int kind = 0; kind < shapes.Length; kind++)
            {
                KineticEnemyType type = _config.TypeOf(kind);
                int typeIndex = kind / _config.TierCount;
                if (meshes[typeIndex] == null) meshes[typeIndex] = ShapeMeshes.ForEnemy(type.Shape);
                shapes[kind] = new CrowdShape(meshes[typeIndex], _tierMaterials[_config.TierOf(kind)],
                    new float3(type.Size.x, type.Size.y, type.Size.x));
            }

            return shapes;
        }

        private void ApplyTheme(float arenaRadius)
        {
            // Камера как в рефе: почти сверху и узким объективом, чтобы толпа читалась ровным ковром.
            var virtualCamera = _scene.Follow.GetComponent<CinemachineCamera>();
            if (virtualCamera == null) throw new InvalidOperationException("Stand camera has no CinemachineCamera next to its Follow.");
            Vector3 offset = _config.CameraOffset;
            virtualCamera.transform.rotation = Quaternion.LookRotation(-offset, Vector3.up);
            LensSettings lens = virtualCamera.Lens;
            lens.FieldOfView = _config.CameraFov;
            lens.FarClipPlane = 2000f;
            virtualCamera.Lens = lens;

            KineticTheme theme = _config.Theme;
            _scene.Camera.clearFlags = CameraClearFlags.SolidColor;
            _scene.Camera.backgroundColor = theme.Background;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = theme.Ambient;

            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", theme.Ground);
            block.SetColor("_ShadowTint", theme.ShadowTint);
            _scene.Floor.SetPropertyBlock(block);

            // Пол — плоскость Unity 10×10 м: масштаб в десятых долях диаметра арены.
            float scale = arenaRadius * 2.4f / 10f;
            _scene.Floor.transform.localScale = new Vector3(scale, 1f, scale);
        }

        private void BindInput()
        {
            _pauseKey = new InputAction("Pause", InputActionType.Button, "<Keyboard>/space");
            _pauseKey.performed += _ => TogglePause();
            _pauseKey.Enable();

            _speedKey = new InputAction("Speed", InputActionType.Button, "<Keyboard>/tab");
            _speedKey.performed += _ => OnSpeedRequested((GameSpeed)(((int)_speed + 1) % Enum.GetValues(typeof(GameSpeed)).Length));
            _speedKey.Enable();
        }

        /// <summary>Точка арены под курсором; ложь, если курсор смотрит мимо земли.</summary>
        private bool TryCursorOnGround(out float2 point)
        {
            point = float2.zero;
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;

            Ray ray = _scene.Camera.ScreenPointToRay(mouse.position.ReadValue());
            if (ray.direction.y > -1e-4f) return false;

            float distance = -ray.origin.y / ray.direction.y;
            Vector3 hit = ray.origin + ray.direction * distance;
            point = new float2(hit.x, hit.z);
            return true;
        }

        private void MoveCamera(float realDt, float alpha)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (math.abs(scroll) > 0.01f)
                    _zoom = math.clamp(_zoom * math.pow(0.9f, math.sign(scroll)), _config.ZoomRange.x, _config.ZoomRange.y);
            }

            // До боя камера держит в кадре и героя, и армию; в бою — идёт за героем.
            KineticHero hero = _sim.Hero;
            float2 heroAt = math.lerp(hero.PreviousPosition, hero.Position, alpha);
            float2 target = _fightStarted ? heroAt : math.lerp(heroAt, _armyCenter, 0.5f);
            // Кадр центрируется по свободной от панели части экрана: якорь уходит влево на половину закрытой полосы.
            float visibleWidth = 2f * _config.CameraOffset.magnitude * _zoom * math.tan(math.radians(_config.CameraFov) * 0.5f) *
                math.max(1f, _scene.Camera.aspect);
            target.x -= visibleWidth * _hud.PanelShare * 0.5f;
            Vector3 current = _snapCamera ? new Vector3(target.x, 0f, target.y) : _scene.Anchor.position;
            _snapCamera = false;
            Vector3 wanted = new Vector3(target.x, 0f, target.y);
            _scene.Anchor.position = Vector3.Lerp(current, wanted, 1f - math.exp(-CameraFollowRate * realDt));
            _scene.Follow.FollowOffset = _config.CameraOffset * _zoom;
        }

        private void OnCountStepRequested(int step)
        {
            _countStep = step;
            Respawn();
        }

        private void OnSpeedRequested(GameSpeed speed)
        {
            _speed = speed;
            if (_fightStarted) _paused = false;
            ShowSelection();
        }

        private void TogglePause()
        {
            _paused = !_paused;
            if (!_paused && !_fightStarted)
            {
                _fightStarted = true;
                _hud.ShowBanner(string.Empty);
            }

            _clock.Reset();
            ShowSelection();
        }

        private void ToggleImmortal()
        {
            _sim.Immortal = !_sim.Immortal;
            ShowSelection();
        }

        private void Respawn()
        {
            int count = _countSteps[_countStep];
            var facing = new float2(0f, 1f);
            CrowdAgent[] army = _formation.Deploy(_config.ToRanks(count), float2.zero, facing);
            _sim.Deploy(army, float2.zero, facing, _config.Seed);

            float2 sum = float2.zero;
            float width = 0f;
            foreach (CrowdAgent agent in army)
            {
                sum += agent.Position;
                width = math.max(width, math.abs(agent.Position.x));
            }

            _armyCenter = army.Length > 0 ? sum / army.Length : float2.zero;
            _zoom = math.clamp(FrameZoom(width * 2f, math.length(_armyCenter) * 2f), _config.ZoomRange.x, _config.ZoomRange.y);
            _scene.Anchor.position = new Vector3(_armyCenter.x * 0.5f, 0f, _armyCenter.y * 0.5f);
            _snapCamera = true;

            _paused = true;
            _fightStarted = false;
            _clock.Reset();
            ResetSkillView();
            _debris.Clear();
            _bursts.Clear();
            _hud.ShowBanner($"One against {count:N0}", "SPACE", "FIGHT");
            ShowSelection();
        }

        /// <summary>
        /// Зум, при котором в кадр целиком входят армия шириной <paramref name="width"/> и путь от героя до её тыла
        /// длиной <paramref name="depth"/> — «один против армии» с первого кадра, с запасом по краям.
        /// </summary>
        private float FrameZoom(float width, float depth)
        {
            float halfFov = math.radians(_config.CameraFov) * 0.5f;
            float aspect = math.max(1f, _scene.Camera.aspect);
            float pitch = math.asin(math.saturate(_config.CameraOffset.y / _config.CameraOffset.magnitude));
            float free = 1f - _hud.PanelShare;
            float distanceForWidth = width * 1.2f / (2f * math.tan(halfFov) * aspect * math.max(0.4f, free));
            float distanceForDepth = depth * 1.25f * math.sin(pitch) / (2f * math.tan(halfFov));
            return math.max(distanceForWidth, distanceForDepth) / _config.CameraOffset.magnitude;
        }

        private void ShowSelection() => _hud.ShowSelection(_countStep, _speed, _paused, _sim.Immortal);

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
