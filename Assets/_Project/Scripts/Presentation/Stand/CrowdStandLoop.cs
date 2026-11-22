using System;
using System.Diagnostics;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Crowd;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;
using UnityEngine;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Stand
{
    /// <summary>
    /// Такт стенда массовки: часы → тики сима → отрисовка с интерполяцией → замер на панель.
    /// </summary>
    /// <remarks>
    /// Скорость игры доходит до сима только числом тиков от <see cref="FixedTickClock"/>; длина тика не меняется
    /// никогда. Время берётся немасштабированное: скорость игры — наша ступень, а не <c>Time.timeScale</c>.
    /// </remarks>
    public sealed class CrowdStandLoop : IStartable, ITickable, IDisposable
    {
        private const double StatsWindowSeconds = 0.5;

        private readonly CrowdStandConfig _config;
        private readonly CrowdStandHud _hud;
        private readonly FrameStats _stats = new FrameStats(StatsWindowSeconds);
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private int[] _countSteps;
        private CrowdSim _sim;
        private CrowdRenderer _renderer;
        private FixedTickClock _clock;
        private int _countStep;
        private GameSpeed _speed = GameSpeed.X1;

        public CrowdStandLoop(CrowdStandConfig config, CrowdStandHud hud)
        {
            _config = config;
            _hud = hud;
        }

        public void Start()
        {
            _config.Validate();
            _countSteps = _config.CountSteps;

            CrowdParams parameters = _config.ToParams(SimTime.TickDuration);
            CrowdKind kind = _config.ToKind();
            CrowdSpawnRing ring = _config.SpawnRing;
            int capacity = _config.MaxCount;

            float cellSize = kind.BodyRadius * 2f;
            float arenaRadius = ring.OuterRadius(capacity) + cellSize * 2f;
            var layout = SpatialGridLayout.Centered(float2.zero, arenaRadius, cellSize);

            _sim = new CrowdSim(capacity, parameters, new[] { kind }, layout);
            _renderer = new CrowdRenderer(
                new[] { new CrowdShape(_config.ShapeMesh, _config.ShapeMaterial, new float3(_config.ShapeSize)) },
                capacity,
                _config.TintVariation,
                _config.Seed,
                new Bounds(Vector3.zero, new Vector3(arenaRadius * 2f, 10f, arenaRadius * 2f)));
            _clock = new FixedTickClock(SimTime.TickRate, _config.MaxTicksPerFrameAtX1);

            _hud.Build(_countSteps);
            _hud.CountStepRequested += OnCountStepRequested;
            _hud.SpeedRequested += OnSpeedRequested;
            _hud.RespawnRequested += Respawn;

            _countStep = _config.StartCountStep;
            Respawn();
        }

        public void Tick()
        {
            double delta = Time.unscaledDeltaTime;
            int ticks = _clock.Advance(delta, _speed);

            _stopwatch.Restart();
            _sim.Step(ticks);
            double simMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            _stopwatch.Restart();
            _renderer.Render(_sim.Previous, _sim.Current, _sim.Count, _clock.Alpha);
            double renderMilliseconds = _stopwatch.Elapsed.TotalMilliseconds;

            if (_stats.AddFrame(delta, ticks, simMilliseconds, renderMilliseconds))
                _hud.ShowStats(_stats, _sim.Count, _clock.DroppedTicks);
        }

        public void Dispose()
        {
            if (_hud != null)
            {
                _hud.CountStepRequested -= OnCountStepRequested;
                _hud.SpeedRequested -= OnSpeedRequested;
                _hud.RespawnRequested -= Respawn;
            }

            _renderer?.Dispose();
            _sim?.Dispose();
        }

        private void OnCountStepRequested(int step)
        {
            _countStep = step;
            Respawn();
        }

        private void OnSpeedRequested(GameSpeed speed)
        {
            _speed = speed;
            _hud.ShowSelection(_countStep, _speed);
        }

        private void Respawn()
        {
            _sim.Respawn(_countSteps[_countStep], _config.SpawnRing, _config.Seed);
            _clock.Reset();
            _hud.ShowSelection(_countStep, _speed);
        }
    }
}
