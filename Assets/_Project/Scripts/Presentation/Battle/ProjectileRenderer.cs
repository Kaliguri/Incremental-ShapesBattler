using System;
using ShapesBattler.Presentation.Vfx;
using ShapesBattler.Sim.Battle;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Рисует снаряды инстансингом по вызову на вид: фаерболы — икосаэдры лёгкой дугой, шипы — пирамидки навесом,
    /// стрелы града — светящиеся иглы, уходящие в небо и падающие отвесно.
    /// </summary>
    /// <remarks>
    /// Сим плоский и ведёт только проекцию снаряда на арену; высоту дуги считает показ из доли полёта (числа —
    /// <see cref="VfxConfig"/>). Дуга шипа растёт с дальностью броска: навес читается и с короткой, и с длинной
    /// дистанции (карточка <c>gdd/70-gamefeel-art/style.md</c>, «снаряды навесом»). Снарядов единицы-сотни, поэтому
    /// матрицы строятся на главном потоке без джоба.
    /// </remarks>
    public sealed class ProjectileRenderer
    {
        private const int MaxPerKind = 1023;

        private readonly VfxConfig _config;
        private readonly Mesh _fireballMesh;
        private readonly Mesh _spikeMesh;
        private readonly Mesh _arrowMesh;
        private readonly Vector3 _fireballSize;
        private readonly Vector3 _spikeSize;
        private readonly Matrix4x4[] _fireballs = new Matrix4x4[MaxPerKind];
        private readonly Matrix4x4[] _spikes = new Matrix4x4[MaxPerKind];
        private readonly Matrix4x4[] _arrows = new Matrix4x4[MaxPerKind];
        private readonly RenderParams _fireballParams;
        private readonly RenderParams _spikeParams;
        private readonly RenderParams _arrowParams;

        public ProjectileRenderer(VfxConfig config, Material fireballMaterial, Material spikeMaterial, Material arrowMaterial, float fireballDiameter, Bounds worldBounds)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            if (fireballMaterial == null) throw new ArgumentNullException(nameof(fireballMaterial));
            if (spikeMaterial == null) throw new ArgumentNullException(nameof(spikeMaterial));
            if (arrowMaterial == null) throw new ArgumentNullException(nameof(arrowMaterial));

            _fireballMesh = ShapeMeshes.Icosahedron("Fireball");
            _spikeMesh = ShapeMeshes.Pyramid(4, "Spike");
            _arrowMesh = ShapeMeshes.Pyramid(3, "Arrow");
            _fireballSize = Vector3.one * fireballDiameter;
            _spikeSize = new Vector3(0.22f, 0.5f, 0.22f);
            _fireballParams = new RenderParams(fireballMaterial) { worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.On };
            _spikeParams = new RenderParams(spikeMaterial) { worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.On };
            _arrowParams = new RenderParams(arrowMaterial) { worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.Off };
        }

        /// <summary>Отправляет снаряды на отрисовку в этом кадре на момент <paramref name="alpha"/> между тиками.</summary>
        public void Render(NativeArray<Projectile> projectiles, float alpha)
        {
            alpha = math.saturate(alpha);
            int fireballs = 0;
            int spikes = 0;
            int arrows = 0;
            for (int i = 0; i < projectiles.Length; i++)
            {
                Projectile projectile = projectiles[i];
                Vector3 position = WorldAt(projectile, alpha);
                switch (projectile.Kind)
                {
                    case ProjectileKind.Fireball:
                        if (fireballs < MaxPerKind) _fireballs[fireballs++] = Matrix4x4.TRS(position, Quaternion.identity, _fireballSize);
                        break;
                    case ProjectileKind.Spike:
                        if (spikes < MaxPerKind) _spikes[spikes++] = Matrix4x4.TRS(position, Heading(projectile, position, alpha), _spikeSize);
                        break;
                    default:
                        if (arrows < MaxPerKind) _arrows[arrows++] = Matrix4x4.TRS(position, Heading(projectile, position, alpha), _config.ArrowSize);
                        break;
                }
            }

            if (fireballs > 0) Graphics.RenderMeshInstanced(_fireballParams, _fireballMesh, 0, _fireballs, fireballs);
            if (spikes > 0) Graphics.RenderMeshInstanced(_spikeParams, _spikeMesh, 0, _spikes, spikes);
            if (arrows > 0) Graphics.RenderMeshInstanced(_arrowParams, _arrowMesh, 0, _arrows, arrows);
        }

        /// <summary>Мировая позиция снаряда; <paramref name="alpha"/> больше единицы экстраполирует вперёд по тику.</summary>
        public Vector3 WorldAt(Projectile projectile, float alpha)
        {
            float2 ground = math.lerp(projectile.PreviousGround, projectile.Ground, alpha);
            float progress = math.saturate(math.lerp(projectile.PreviousProgress, projectile.Progress, alpha));

            float height;
            switch (projectile.Kind)
            {
                case ProjectileKind.Fireball:
                    height = _config.FireballHeight + _config.FireballArc * math.sin(math.PI * progress);
                    break;
                case ProjectileKind.Spike:
                    float distance = math.distance(projectile.Origin, projectile.Target);
                    float apex = _config.SpikeArcBase + _config.SpikeArcPerMeter * distance;
                    height = _config.SpikeLaunchHeight * (1f - progress) + 4f * apex * progress * (1f - progress);
                    break;
                default:
                    height = _config.FireballHeight * (1f - progress) + 4f * _config.ArrowApex * progress * (1f - progress);
                    break;
            }

            return new Vector3(ground.x, height, ground.y);
        }

        /// <summary>Носом по ходу полёта: навесной снаряд клюёт к земле на спуске.</summary>
        private Quaternion Heading(Projectile projectile, Vector3 position, float alpha)
        {
            Vector3 ahead = WorldAt(projectile, math.min(alpha + 0.5f, 1.5f));
            Vector3 velocity = ahead - position;
            return velocity.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, velocity) : Quaternion.identity;
        }
    }
}
