using System;
using System.Diagnostics;
using ShapesBattler.Content;
using ShapesBattler.Core.Timing;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Stand;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Такт стенда кинетика: ввод → часы → тики боя → показ → камера → панель.
    /// </summary>
    /// <remarks>
    /// Стенд — фаза 7 роадмапа: проверка ощущения кинетика на физике толпы; после фазы 8 — полигон рядом с игрой. Бой
    /// стартует картиной «один против армии» (ГД-решение 2026-11-23/13): армия стоит строем, бой на паузе, пока игрок
    /// не нажмёт пробел. Скорость игры — <c>Tab</c> по кругу и кнопки панели: цифры заняты навыками (ГД-решение
    /// 2026-11-23/6). Показ, ввод навыков и приказа ПКМ и камера — общие с игрой (<see cref="KineticArena"/>,
    /// <see cref="KineticCastInput"/>, <see cref="KineticOrderInput"/>, <see cref="KineticCameraRig"/>).
    ///
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; время берётся
    /// немасштабированное.
    /// </remarks>
    public sealed partial class KineticStandLoop : IStartable, ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;

        private readonly KineticStandConfig _config;
        private readonly KineticStandHud _hud;
        private readonly KineticScene _scene;
        private readonly FrameStats _stats = new FrameStats(StatsWindowSeconds);
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private int[] _countSteps;
        private KineticSim _sim;
        private KineticArena _arena;
        private KineticCameraRig _camera;
        private KineticCastInput _cast;
        private KineticOrderInput _order;
        private FixedTickClock _clock;
        private ArmyFormation _formation;
        private float2 _armyCenter;
        private int _countStep;
        private GameSpeed _speed = GameSpeed.X1;
        private bool _paused = true;
        private bool _fightStarted;
        private bool _finaleShown;

        private InputAction _pauseKey;
        private InputAction _speedKey;
        private InputAction _cancelKey;

        public KineticStandLoop(KineticStandConfig config, KineticStandHud hud, KineticScene scene)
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

            int capacity = _config.MaxCount;
            float arenaRadius = ArenaRadiusFor(capacity);
            _sim = new KineticSim(capacity, _config.ToCrowdParams(SimTime.TickDuration), _config.ToKinds(), _config.ToStats(), _config.ToPhysics(),
                _config.ToRules(arenaRadius));
            _arena = new KineticArena(_config, _config, capacity, arenaRadius);
            _camera = new KineticCameraRig(_config, _scene, _arena.Juice);
            _camera.ApplyWorld(arenaRadius);
            _cast = new KineticCastInput();
            _order = new KineticOrderInput();
            _cast.SetMode((CastMode)_config.DefaultCastModeIndex);
            _clock = new FixedTickClock(SimTime.TickRate, _config.MaxTicksPerFrameAtX1);

            BindInput();

            _hud.Build(_countSteps, SkillSlots(), CastModeNames);
            _hud.CountStepRequested += OnCountStepRequested;
            _hud.SpeedRequested += OnSpeedRequested;
            _hud.PauseToggled += TogglePause;
            _hud.ImmortalToggled += ToggleImmortal;
            _hud.RespawnRequested += Respawn;
            _hud.CastModeRequested += OnCastModeRequested;

            _countStep = _config.StartCountStep;
            _sim.Immortal = _config.StartImmortal;
            Respawn();
        }

        public void Tick()
        {
            double delta = Time.unscaledDeltaTime;
            bool live = _fightStarted && !_paused;
            Mouse mouse = Mouse.current;
            bool overHud = mouse != null && _hud.IsPointerOverHud(mouse.position.ReadValue());
            _cast.Read(_sim, live, _scene.Camera, overHud);
            _order.Read(_sim, live, _scene.Camera, overHud, (float)delta);
            float time = _arena.Juice.Advance((float)delta, HealthShare(_sim.Hero));
            int ticks = _paused ? 0 : _clock.Advance(delta * time, _speed);

            _stopwatch.Restart();
            if (ticks > 0)
            {
                _sim.Step(ticks);
                _arena.Absorb(_sim);
            }

            double simMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            float alpha = _paused ? 1f : _clock.Alpha;
            float gameDelta = _paused ? 0f : (float)delta * _speed.TickMultiplier() * time;
            _stopwatch.Restart();
            float2? cursor = KineticCastInput.TryCursorOnGround(_scene.Camera, out float2 point) ? point : (float2?)null;
            _arena.Draw(_sim, alpha, (float)delta, gameDelta, live ? _cast : null, cursor, _order.Click);
            ShowSkills();
            double renderMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            // Камера свободная, как в игре (ГД-решение 2026-11-24/2): кадр «один против армии» стоит, ведёт её игрок.
            KineticHero hero = _sim.Hero;
            ShowFinale(hero);
            _camera.Tick((float)delta, math.lerp(float2.zero, _armyCenter, 0.5f), true, _hud.PanelShare);

            _hud.ShowVitals(hero.Shield, _sim.Rules.HeroMaxShield, hero.Hp, _sim.Rules.HeroMaxHp, hero.Mana, _sim.Rules.HeroMaxMana);
            if (!hero.Alive) _hud.ShowBanner("The hero fell", "RESPAWN", "AGAIN");
            else if (_fightStarted && _sim.Crowd.Count == 0) _hud.ShowBanner("The army is broken");

            if (_stats.AddFrame(delta, ticks, simMilliseconds, renderMilliseconds))
                _hud.ShowStats(_stats, _sim.Crowd.Count, _sim.Kills, _sim.Shots.Length, _arena.Debris, _clock.DroppedTicks);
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
                _hud.CastModeRequested -= OnCastModeRequested;
            }

            _pauseKey?.Dispose();
            _speedKey?.Dispose();
            _cancelKey?.Dispose();
            _cast?.Dispose();
            _order?.Dispose();
            _camera?.Dispose();
            _arena?.Dispose();
            _sim?.Dispose();
        }

        /// <summary>Финал боя на стенде — тот же, что в игре (ГД-решение 2026-11-27/1): раз за прогон.</summary>
        private void ShowFinale(in KineticHero hero)
        {
            if (!_fightStarted || _finaleShown) return;

            bool fell = !hero.Alive;
            if (!fell && _sim.Crowd.Count > 0) return;

            _finaleShown = true;
            _arena.Finale(_sim, !fell);
        }

        /// <summary>Доля живого запаса героя — щит и HP вместе: по ней пульсируют края экрана.</summary>
        private float HealthShare(in KineticHero hero)
        {
            if (!hero.Alive) return 0f;

            return (hero.Hp + hero.Shield) / math.max(1e-3f, _sim.Rules.HeroMaxHp + _sim.Rules.HeroMaxShield);
        }

        /// <summary>Радиус арены, в которую встаёт самая большая армия стенда, с запасом на отброс.</summary>
        private float ArenaRadiusFor(int count)
        {
            CrowdAgent[] army = _formation.Deploy(_config.ToRanks(count), float2.zero, new float2(0f, 1f)).Agents;
            float extent = 0f;
            foreach (CrowdAgent agent in army) extent = math.max(extent, math.length(agent.Position));
            return extent + 20f;
        }

        private void BindInput()
        {
            _pauseKey = new InputAction("Pause", InputActionType.Button, "<Keyboard>/space");
            _pauseKey.performed += _ => TogglePause();
            _pauseKey.Enable();

            _speedKey = new InputAction("Speed", InputActionType.Button, "<Keyboard>/tab");
            _speedKey.performed += _ => OnSpeedRequested((GameSpeed)(((int)_speed + 1) % Enum.GetValues(typeof(GameSpeed)).Length));
            _speedKey.Enable();

            _cancelKey = new InputAction("CastCancel", InputActionType.Button, "<Keyboard>/escape");
            _cancelKey.started += _ => _cast.CancelArmed();
            _cancelKey.Enable();
        }

        private void OnCastModeRequested(int mode)
        {
            _cast.SetMode((CastMode)mode);
            ShowSelection();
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
            ArmyLayout layout = _formation.Deploy(_config.ToRanks(count), float2.zero, facing);
            CrowdAgent[] army = layout.Agents;
            _sim.Deploy(layout, float2.zero, facing, _config.Seed);

            float2 sum = float2.zero;
            float width = 0f;
            foreach (CrowdAgent agent in army)
            {
                sum += agent.Position;
                width = math.max(width, math.abs(agent.Position.x));
            }

            _armyCenter = army.Length > 0 ? sum / army.Length : float2.zero;
            _camera.Frame(width * 2f, math.length(_armyCenter) * 2f, _hud.PanelShare);

            _paused = true;
            _fightStarted = false;
            _finaleShown = false;
            _clock.Reset();
            _cast.Reset();
            _order.Reset();
            _arena.Clear();
            _hud.ShowBanner($"One against {count:N0}", "SPACE", "FIGHT");
            ShowSelection();
        }

        private void ShowSelection() => _hud.ShowSelection(_countStep, _speed, _paused, _sim.Immortal, (int)_cast.Mode);
    }
}
