using System;
using MessagePipe;
using ShapesBattler.Content;
using ShapesBattler.Core.Timing;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Kinetic;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Такт боя кинетика в игре: ввод навыков → часы → тики сима → пачка событий → показ арены → камера → HUD.
    /// Попытку начинает машина режимов и отдаёт ей готовый снимок силы героя.
    /// </summary>
    /// <remarks>
    /// Бой — ГД-решения 2026-11-23/2, /6, /12, /13, /19 и 2026-11-24/1: армия уровня стоит строем с первого кадра,
    /// бой ждёт пробела (чип `SPACE Fight` хоткей-бара, ГД-решение 2026-11-24/3); навыки <c>1–4</c> прожимает игрок по курсору в режиме из настроек. Героя
    /// водит ПКМ на откате, без приказа он сам идёт к ближайшим (ГД-решения 2026-11-25/4–/6). Скорость
    /// игры — <c>Tab</c> по кругу и кнопки HUD, пауза — пробел: цифры заняты навыками. Камера свободная: стоит на
    /// кадре «один против армии» и за героем не ходит, ведёт её игрок (ГД-решение 2026-11-24/2).
    ///
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; время берётся
    /// немасштабированное. Бой не знает о дереве (кор «толпа — данные»): <see cref="BeginAttempt"/> получает уже
    /// собранный <see cref="KineticLoadout"/>. Исход уходит наружу событием <see cref="AttemptEnded"/> один раз; после
    /// него арена замирает, а трупы и вспышки доигрывают. Финал (ГД-решение 2026-11-27/1) — замедление, золотая волна
    /// или рассыпавшийся герой — успевает сыграть: исход уходит наружу, когда замедление кончилось.
    ///
    /// Хит-стоп и замедление — множитель времени кадра из <see cref="KineticJuice"/>: часы получают меньше реального
    /// времени, и тиков набирается меньше; скорость игры по-прежнему доходит до сима только числом тиков.
    ///
    /// События боя уходят пачкой за кадр через MessagePipe (<see cref="KineticEventsBatch"/>): цифры подписаны на неё,
    /// звук подпишется так же. Показ арены читает сим напрямую — он того же слоя, что и этот такт.
    /// </remarks>
    public sealed class BattleLoop : ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;

        private readonly BattleConfig _config;
        private readonly BattleHud _hud;
        private readonly FloatingNumbers _numbers;
        private readonly KineticScene _scene;
        private readonly IPublisher<KineticEventsBatch> _events;

        private KineticSim _sim;
        private KineticArena _arena;
        private KineticCameraRig _camera;
        private KineticCastInput _cast;
        private KineticOrderInput _order;
        private FixedTickClock _clock;
        private InputAction _pauseKey;
        private InputAction _speedKey;
        private LevelDefinition _level;
        private KineticLoadout _loadout;
        private float2 _armyCenter;
        private float2 _cameraHome;
        private int _armySize;
        private GameSpeed _speed = GameSpeed.X1;
        private bool _started;
        private bool _paused;
        private bool _held;
        private bool _running;
        private uint _attempt;
        private float _endDelay;
        private BattleOutcome _pendingOutcome;
        private double _statsElapsed;
        private int _statsFrames;

        public BattleLoop(BattleConfig config, BattleHud hud, FloatingNumbers numbers, KineticScene scene, IPublisher<KineticEventsBatch> events)
        {
            _config = config;
            _hud = hud;
            _numbers = numbers;
            _scene = scene;
            _events = events;
        }

        /// <summary>Попытка кончилась победой или смертью; аргументы — исход и золото за убийства.</summary>
        public event Action<BattleOutcome, double> AttemptEnded;

        /// <summary>Замер за окно в полсекунды: FPS, врагов на арене, убийств, снарядов в полёте — для dev-панели.</summary>
        public event Action<double, int, int, int> StatsMeasured;

        /// <summary>Уровень текущей или последней попытки.</summary>
        public LevelDefinition Level => _level;

        /// <summary>Золото за убийства в текущей попытке.</summary>
        public double KillGold => _sim.Gold;

        /// <summary>Попытка идёт: исхода ещё нет.</summary>
        public bool Running => _running;

        /// <summary>Готовит сим и показ; бой не идёт до <see cref="BeginAttempt"/>.</summary>
        public void Initialize()
        {
            _config.Validate();

            int capacity = _config.Capacity;
            float arenaRadius = _config.ArenaRadius;
            _sim = new KineticSim(capacity, _config.ToCrowdParams(SimTime.TickDuration), _config.ToKinds(), _config.ToStats(), _config.ToPhysics(),
                _config.ToRules());
            _arena = new KineticArena(_config.Arena, _config, capacity, arenaRadius);
            _camera = new KineticCameraRig(_config.Arena, _scene, _arena.Juice);
            _camera.ApplyWorld(arenaRadius);
            _cast = new KineticCastInput();
            _order = new KineticOrderInput();
            _clock = new FixedTickClock(SimTime.TickRate, _config.Arena.MaxTicksPerFrameAtX1);

            _hud.SpeedCycled += CycleSpeed;
            _hud.PauseToggled += TogglePause;
            ShowTempo();

            _pauseKey = new InputAction("Pause", InputActionType.Button, "<Keyboard>/space");
            _pauseKey.performed += _ =>
            {
                if (_running && !_held) TogglePause();
            };
            _pauseKey.Enable();

            _speedKey = new InputAction("Speed", InputActionType.Button, "<Keyboard>/tab");
            _speedKey.performed += _ =>
            {
                if (_running && !_held) CycleSpeed();
            };
            _speedKey.Enable();
        }

        /// <summary>Выключатели веса ударов из настроек (ГД-решение 2026-11-27/1).</summary>
        public void SetJuice(bool shake, bool hitStop, bool flashes)
        {
            _arena.Juice.ShakeEnabled = shake;
            _arena.Juice.HitStopEnabled = hitStop;
            _arena.Juice.FlashesEnabled = flashes;
        }

        /// <summary>Режим выпуска навыков из настроек (ГД-решение 2026-11-23/19).</summary>
        public void SetCastMode(CastMode mode) => _cast.SetMode(mode);

        /// <summary>
        /// Начинает попытку: армия уровня встаёт строем, герой — напротив неё; бой ждёт пробела (ГД-решение 2026-11-23/13).
        /// </summary>
        public void BeginAttempt(LevelDefinition level, KineticLoadout loadout)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (_sim == null) throw new InvalidOperationException("Initialize the battle loop before starting an attempt.");

            _level = level;
            _loadout = loadout;
            _attempt++;
            ArmyLayout layout = _config.DeployArmy(level);
            CrowdAgent[] army = layout.Agents;
            _sim.Deploy(layout, float2.zero, BattleConfig.HeroFacing, loadout, level.Scale, _config.Seed + _attempt);
            _armySize = army.Length;

            float2 sum = float2.zero;
            float width = 0f;
            foreach (CrowdAgent agent in army)
            {
                sum += agent.Position;
                width = math.max(width, math.abs(agent.Position.x));
            }

            _armyCenter = army.Length > 0 ? sum / army.Length : float2.zero;
            _cameraHome = math.lerp(float2.zero, _armyCenter, 0.5f);
            _camera.Frame(width * 2f, math.length(_armyCenter) * 2f, 0f);

            _clock.Reset();
            _cast.Reset();
            _order.Reset();
            _started = false;
            _paused = true;
            _held = false;
            _running = true;
            _endDelay = 0f;
            _pendingOutcome = BattleOutcome.None;
            _arena.Clear();
            _numbers.Clear();
            ShowTempo();
            _hud.ShowLevel(level.Number, level.DevOnly);
        }

        /// <summary>Переигрывает текущий уровень с тем же снимком (dev-панель).</summary>
        public void Restart()
        {
            if (_level == null) return;
            BeginAttempt(_level, _loadout);
        }

        /// <summary>
        /// Держит бой, пока открыто меню паузы: сим стоит независимо от паузы пробелом, а клавиши темпа и навыки молчат.
        /// </summary>
        public void SetHeld(bool held) => _held = held;

        /// <summary>Обрывает попытку без исхода: выход из боя решает машина режимов.</summary>
        public void Abort()
        {
            _running = false;
            _pendingOutcome = BattleOutcome.None;
        }

        /// <summary>
        /// Esc в бою сначала снимает взведённый навык классического режима; возвращает, снял ли — тогда пауза не
        /// открывается.
        /// </summary>
        public bool CancelArmedCast() => _cast.CancelArmed();

        public void Tick()
        {
            if (_sim == null || _level == null) return;

            double delta = Time.unscaledDeltaTime;
            bool live = _running && _started && !_paused && !_held;
            Mouse mouse = Mouse.current;
            bool overHud = mouse != null && _hud.IsPointerOverHud(mouse.position.ReadValue());
            _cast.Read(_sim, live, _scene.Camera, overHud);
            _order.Read(_sim, live, _scene.Camera, overHud, (float)delta);

            KineticHero hero = _sim.Hero;
            float time = _arena.Juice.Advance((float)delta, HealthShare(hero));
            int ticks = live ? _clock.Advance(delta * time, _speed) : 0;
            if (ticks > 0)
            {
                _sim.Step(ticks);
                _events.Publish(new KineticEventsBatch(_sim.Events));
                _arena.Absorb(_sim);
            }

            // Трупы, осколки и цифры доигрывают и после исхода, но не на паузе и не за меню.
            bool frozen = _paused || _held || !_started;
            float alpha = live ? _clock.Alpha : 1f;
            float gameDelta = frozen ? 0f : (float)delta * _speed.TickMultiplier() * time;
            float2? cursor = live && KineticCastInput.TryCursorOnGround(_scene.Camera, out float2 point) ? point : (float2?)null;
            _arena.Draw(_sim, alpha, (float)delta, gameDelta, live ? _cast : null, cursor, _order.Click);
            _numbers.Tick(gameDelta);

            // Камера свободная (ГД-решение 2026-11-24/2): кадр «один против армии» стоит, героя она не ведёт — игрок
            // двигает её сам.
            hero = _sim.Hero;
            _camera.Tick((float)delta, _cameraHome, !_held, 0f);

            ShowHud(hero);

            if (_running && _sim.Outcome != BattleOutcome.None)
            {
                _running = false;
                _pendingOutcome = _sim.Outcome;
                _endDelay = _config.Arena.Juice.FinaleSeconds;
                _arena.Finale(_sim, _sim.Outcome == BattleOutcome.Victory);
            }

            if (_pendingOutcome != BattleOutcome.None)
            {
                _endDelay -= (float)delta;
                if (_endDelay <= 0f)
                {
                    BattleOutcome outcome = _pendingOutcome;
                    _pendingOutcome = BattleOutcome.None;
                    AttemptEnded?.Invoke(outcome, _sim.Gold);
                }
            }

            _statsElapsed += delta;
            _statsFrames++;
            if (_statsElapsed >= StatsWindowSeconds)
            {
                StatsMeasured?.Invoke(_statsFrames / _statsElapsed, _sim.Crowd.Count, _sim.Kills, _sim.Shots.Length);
                _statsElapsed = 0;
                _statsFrames = 0;
            }
        }

        public void Dispose()
        {
            if (_hud != null)
            {
                _hud.SpeedCycled -= CycleSpeed;
                _hud.PauseToggled -= TogglePause;
            }

            _pauseKey?.Dispose();
            _speedKey?.Dispose();
            _cast?.Dispose();
            _order?.Dispose();
            _camera?.Dispose();
            _arena?.Dispose();
            _sim?.Dispose();
        }

        /// <summary>Доля живого запаса героя — щит и HP вместе: по ней пульсируют края экрана.</summary>
        private float HealthShare(in KineticHero hero)
        {
            if (!hero.Alive) return 0f;

            KineticRules rules = _sim.Rules;
            return (hero.Hp + hero.Shield) / math.max(1e-3f, rules.HeroMaxHp + rules.HeroMaxShield);
        }

        private void ShowHud(in KineticHero hero)
        {
            KineticRules rules = _sim.Rules;
            _hud.ShowEnemies(_sim.Crowd.Count, _armySize);
            _hud.ShowVitals(hero.Shield, rules.HeroMaxShield, hero.Hp, rules.HeroMaxHp, hero.Mana, rules.HeroMaxMana);
            for (int slot = 0; slot < KineticSlots.Count; slot++)
            {
                if (!KineticSlots.TryGetSkill(slot, out KineticSkill skill)) continue;

                float left = _sim.CooldownLeft(skill);
                _hud.ShowSkill(slot, _sim.Has(skill), left / rules.Skills.CooldownOf(skill), _sim.IsActive(skill), _cast.Armed == slot,
                    hero.Mana < rules.Skills.ManaOf(skill));
            }
        }

        /// <summary>Темп по кругу ×1 → ×2 → ×3 (ГД-решение 2026-11-24/3): <c>Tab</c> или клик по чипу.</summary>
        private void CycleSpeed()
        {
            if (!_running || _held) return;

            _speed = (GameSpeed)(((int)_speed + 1) % Enum.GetValues(typeof(GameSpeed)).Length);
            if (_started) _paused = false;
            ShowTempo();
        }

        /// <summary>Пробел: первый раз начинает бой («один против армии»), дальше ставит и снимает паузу.</summary>
        private void TogglePause()
        {
            if (!_running) return;

            if (!_started)
            {
                _started = true;
                _paused = false;
            }
            else
            {
                _paused = !_paused;
            }

            _clock.Reset();
            ShowTempo();
        }

        private void ShowTempo() =>
            _hud.ShowTempo(_speed, !_started ? BattleHud.TempoState.Waiting : _paused ? BattleHud.TempoState.Paused : BattleHud.TempoState.Running);
    }
}
