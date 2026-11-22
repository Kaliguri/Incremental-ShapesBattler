using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Crowd;
using ShapesBattler.Sim.Battle;
using Unity.Mathematics;
using UnityEngine;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Такт боя: часы → тики сима → отрисовка толпы, снарядов и мага с интерполяцией → HUD. Попытку начинает
    /// машина режимов и отдаёт ей готовый снимок силы мага.
    /// </summary>
    /// <remarks>
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; пауза — ноль тиков, часы
    /// стоят. Время берётся немасштабированное: скорость игры — наша ступень, а не <c>Time.timeScale</c>.
    ///
    /// Бой не знает о дереве (кор «толпа — данные»): <see cref="BeginAttempt"/> получает уже собранный
    /// <see cref="HeroLoadout"/>. Исход попытки уходит наружу событием <see cref="AttemptEnded"/> один раз; после
    /// него арена замирает на последнем кадре, пока не начнётся следующая попытка.
    ///
    /// HUD питается снимком состояния прямо отсюда: показ и HUD — один слой. Шов MessagePipe для VFX и звука
    /// (пачка событий боя за кадр) появится вместе с первым подписчиком, в фазе 5 роадмапа.
    /// </remarks>
    public sealed class BattleLoop : ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;

        private readonly BattleConfig _config;
        private readonly BattleHud _hud;
        private readonly List<Material> _ownedMaterials = new List<Material>();

        private BattleSim _sim;
        private CrowdRenderer _crowdRenderer;
        private ProjectileRenderer _projectileRenderer;
        private HeroView _heroView;
        private FixedTickClock _clock;
        private LevelDefinition _level;
        private HeroLoadout _loadout;
        private GameSpeed _speed = GameSpeed.X1;
        private bool _paused;
        private bool _running;
        private uint _attempt;
        private double _statsElapsed;
        private int _statsFrames;

        public BattleLoop(BattleConfig config, BattleHud hud)
        {
            _config = config;
            _hud = hud;
        }

        /// <summary>Попытка кончилась победой или смертью; аргументы — исход и золото за убийства.</summary>
        public event Action<BattleOutcome, double> AttemptEnded;

        /// <summary>Замер за окно в полсекунды: FPS, врагов на арене, счётчики попытки — для dev-панели.</summary>
        public event Action<double, int, BattleReport> StatsMeasured;

        /// <summary>Уровень текущей или последней попытки.</summary>
        public LevelDefinition Level => _level;

        /// <summary>Золото за убийства в текущей попытке.</summary>
        public double KillGold => _sim.Total.Gold;

        /// <summary>Попытка идёт: исхода ещё нет.</summary>
        public bool Running => _running;

        /// <summary>Готовит сим и показ; бой не идёт до <see cref="BeginAttempt"/>.</summary>
        public void Initialize()
        {
            _config.Validate();

            _sim = new BattleSim(
                _config.Capacity,
                _config.ToCrowdParams(SimTime.TickDuration),
                _config.ToKinds(),
                _config.ToEnemyStats(),
                _config.ToRules());

            float boundsSide = _config.ArenaRadius * 4f;
            var bounds = new Bounds(Vector3.zero, new Vector3(boundsSide, 20f, boundsSide));
            _crowdRenderer = new CrowdRenderer(BuildEnemyShapes(), _config.Capacity, _config.TintVariation, _config.Seed, bounds);
            _projectileRenderer = new ProjectileRenderer(
                OwnedMaterial("Fireball", _config.FireballColor),
                OwnedMaterial("Spike", _config.SpikeColor),
                _config.ToRules().FireballRadius * 2f,
                bounds);
            _heroView = new HeroView(_config.ShapeMaterial, _config.HeroColor, _config.FireballColor, _config.BaseLoadout.BodyRadius);
            _clock = new FixedTickClock(SimTime.TickRate, _config.MaxTicksPerFrameAtX1);

            _hud.SpeedRequested += OnSpeedRequested;
            _hud.PauseToggled += OnPauseToggled;
            _hud.ShowTempo(_speed, _paused);
        }

        /// <summary>Начинает попытку на уровне с готовым снимком силы мага.</summary>
        public void BeginAttempt(LevelDefinition level, HeroLoadout loadout)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (_sim == null) throw new InvalidOperationException("Initialize the battle loop before starting an attempt.");

            _level = level;
            _loadout = loadout;
            _attempt++;
            _sim.Begin(level.ToPlan(_config.Enemies), loadout, _config.Seed + _attempt);
            _clock.Reset();
            _paused = false;
            _running = true;
            _hud.ShowTempo(_speed, _paused);
        }

        /// <summary>Переигрывает текущий уровень с тем же снимком (dev-панель).</summary>
        public void Restart()
        {
            if (_level == null) return;
            BeginAttempt(_level, _loadout);
        }

        /// <summary>Обрывает попытку без исхода: выход из боя решает машина режимов.</summary>
        public void Abort() => _running = false;

        public void Tick()
        {
            if (_sim == null || _level == null) return;

            double delta = Time.unscaledDeltaTime;
            if (_running && !_paused) _sim.Step(_clock.Advance(delta, _speed));
            float alpha = _clock.Alpha;

            _crowdRenderer.Render(_sim.Crowd.Previous, _sim.Crowd.Current, _sim.Crowd.Count, alpha);
            _projectileRenderer.Render(_sim.Projectiles, alpha);
            _heroView.Show(_sim.Heroes[0], alpha, Time.unscaledDeltaTime);

            HeroState hero = _sim.Heroes[0];
            _hud.ShowState(new BattleHudState
            {
                LevelNumber = _sim.Level.Number,
                ProvingGround = _level.DevOnly,
                WavesSpawned = _sim.WavesSpawned,
                WaveCount = _sim.Level.Waves.Length,
                Hp = hero.Hp,
                MaxHp = _sim.Loadout.MaxHp,
                Gold = _sim.Total.Gold,
            });

            if (_running && _sim.Outcome != BattleOutcome.None)
            {
                _running = false;
                AttemptEnded?.Invoke(_sim.Outcome, _sim.Total.Gold);
            }

            _statsElapsed += delta;
            _statsFrames++;
            if (_statsElapsed >= StatsWindowSeconds)
            {
                StatsMeasured?.Invoke(_statsFrames / _statsElapsed, _sim.Crowd.Count, _sim.Total);
                _statsElapsed = 0;
                _statsFrames = 0;
            }
        }

        public void Dispose()
        {
            if (_hud != null)
            {
                _hud.SpeedRequested -= OnSpeedRequested;
                _hud.PauseToggled -= OnPauseToggled;
            }

            _heroView?.Dispose();
            _crowdRenderer?.Dispose();
            _sim?.Dispose();
            foreach (Material material in _ownedMaterials)
            {
                if (material != null) UnityEngine.Object.Destroy(material);
            }
        }

        private CrowdShape[] BuildEnemyShapes()
        {
            var shapes = new CrowdShape[_config.Enemies.Count];
            for (int i = 0; i < shapes.Length; i++)
            {
                EnemyDefinition enemy = _config.Enemies[i];
                shapes[i] = new CrowdShape(ShapeMeshes.ForEnemy(enemy.Shape), _config.ShapeMaterial, (float3)enemy.Size);
            }

            return shapes;
        }

        private Material OwnedMaterial(string name, Color color)
        {
            var material = new Material(_config.ShapeMaterial) { name = name };
            material.SetColor("_BaseColor", color);
            _ownedMaterials.Add(material);
            return material;
        }

        private void OnSpeedRequested(GameSpeed speed)
        {
            _speed = speed;
            _hud.ShowTempo(_speed, _paused);
        }

        private void OnPauseToggled()
        {
            _paused = !_paused;
            _hud.ShowTempo(_speed, _paused);
        }
    }
}
