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
    /// Такт экрана боя: часы → тики сима боя → отрисовка толпы, снарядов и мага с интерполяцией → HUD.
    /// </summary>
    /// <remarks>
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; пауза — ноль тиков, часы
    /// стоят. Время берётся немасштабированное: скорость игры — наша ступень, а не <c>Time.timeScale</c>.
    ///
    /// HUD питается снимком состояния прямо отсюда: показ и HUD — один слой. Шов MessagePipe для VFX и звука
    /// (пачка событий боя за кадр) появится вместе с первым подписчиком, в фазе 5 роадмапа.
    /// </remarks>
    public sealed class BattleLoop : IStartable, ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;

        private readonly BattleConfig _config;
        private readonly BattleHud _hud;
        private readonly List<LevelDefinition> _levels = new List<LevelDefinition>();
        private readonly List<Material> _ownedMaterials = new List<Material>();

        private BattleSim _sim;
        private CrowdRenderer _crowdRenderer;
        private ProjectileRenderer _projectileRenderer;
        private HeroView _heroView;
        private FixedTickClock _clock;
        private int _levelIndex;
        private GameSpeed _speed = GameSpeed.X1;
        private bool _paused;
        private bool _devLoadout;
        private uint _attempt;
        private BattleOutcome _shownOutcome;
        private double _statsElapsed;
        private int _statsFrames;

        public BattleLoop(BattleConfig config, BattleHud hud)
        {
            _config = config;
            _hud = hud;
        }

        public void Start()
        {
            _config.Validate();
            _levels.AddRange(_config.Levels);
            _levels.Add(_config.ProvingGround);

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
            _heroView = new HeroView(_config.ShapeMaterial, _config.HeroColor, _config.FireballColor, _config.Loadout(false).BodyRadius);
            _clock = new FixedTickClock(SimTime.TickRate, _config.MaxTicksPerFrameAtX1);

            var labels = new List<string>();
            foreach (LevelDefinition level in _levels) labels.Add(level.DevOnly ? "Proving" : level.Number.ToString());
            _hud.Build(labels);
            _hud.LevelRequested += OnLevelRequested;
            _hud.SpeedRequested += OnSpeedRequested;
            _hud.PauseToggled += OnPauseToggled;
            _hud.LoadoutRequested += OnLoadoutRequested;
            _hud.RetryRequested += Restart;
            _hud.NextRequested += OnNextRequested;

            Restart();
        }

        public void Tick()
        {
            double delta = Time.unscaledDeltaTime;
            if (!_paused) _sim.Step(_clock.Advance(delta, _speed));
            float alpha = _clock.Alpha;

            _crowdRenderer.Render(_sim.Crowd.Previous, _sim.Crowd.Current, _sim.Crowd.Count, alpha);
            _projectileRenderer.Render(_sim.Projectiles, alpha);
            _heroView.Show(_sim.Heroes[0], alpha, Time.unscaledDeltaTime);

            HeroState hero = _sim.Heroes[0];
            _hud.ShowState(new BattleHudState
            {
                LevelNumber = _sim.Level.Number,
                ProvingGround = _levels[_levelIndex].DevOnly,
                WavesSpawned = _sim.WavesSpawned,
                WaveCount = _sim.Level.Waves.Length,
                Hp = hero.Hp,
                MaxHp = _sim.Loadout.MaxHp,
                Gold = _sim.Total.Gold,
            });

            if (_sim.Outcome != _shownOutcome)
            {
                _shownOutcome = _sim.Outcome;
                _hud.ShowOutcome(_shownOutcome, _sim.Total.Gold, HasNextLevel);
            }

            _statsElapsed += delta;
            _statsFrames++;
            if (_statsElapsed >= StatsWindowSeconds)
            {
                _hud.ShowStats(_statsFrames / _statsElapsed, _sim.Crowd.Count, _sim.Total);
                _statsElapsed = 0;
                _statsFrames = 0;
            }
        }

        public void Dispose()
        {
            if (_hud != null)
            {
                _hud.LevelRequested -= OnLevelRequested;
                _hud.SpeedRequested -= OnSpeedRequested;
                _hud.PauseToggled -= OnPauseToggled;
                _hud.LoadoutRequested -= OnLoadoutRequested;
                _hud.RetryRequested -= Restart;
                _hud.NextRequested -= OnNextRequested;
            }

            _heroView?.Dispose();
            _crowdRenderer?.Dispose();
            _sim?.Dispose();
            foreach (Material material in _ownedMaterials)
            {
                if (material != null) UnityEngine.Object.Destroy(material);
            }
        }

        /// <summary>Следующий игровой уровень есть, если текущий — не последний игровой и не полигон.</summary>
        private bool HasNextLevel => !_levels[_levelIndex].DevOnly && _levelIndex + 1 < _config.Levels.Count;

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

        private void Restart()
        {
            LevelPlan plan = _levels[_levelIndex].ToPlan(_config.Enemies);
            _attempt++;
            _sim.Begin(plan, _config.Loadout(_devLoadout), _config.Seed + _attempt);
            _clock.Reset();
            _shownOutcome = BattleOutcome.None;
            _hud.ShowOutcome(BattleOutcome.None, 0, false);
            _hud.ShowSelection(_levelIndex, _speed, _paused, _devLoadout);
        }

        private void OnLevelRequested(int index)
        {
            _levelIndex = index;
            Restart();
        }

        private void OnNextRequested()
        {
            if (!HasNextLevel) return;
            _levelIndex++;
            Restart();
        }

        private void OnSpeedRequested(GameSpeed speed)
        {
            _speed = speed;
            _hud.ShowSelection(_levelIndex, _speed, _paused, _devLoadout);
        }

        private void OnPauseToggled()
        {
            _paused = !_paused;
            _hud.ShowSelection(_levelIndex, _speed, _paused, _devLoadout);
        }

        private void OnLoadoutRequested(bool dev)
        {
            _devLoadout = dev;
            Restart();
        }
    }
}
