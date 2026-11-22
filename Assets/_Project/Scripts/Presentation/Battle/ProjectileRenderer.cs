using System;
using ShapesBattler.Sim.Battle;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Рисует снаряды инстансингом по вызову на вид: фаерболы — икосаэдры лёгкой дугой, шипы — пирамидки навесом.
    /// </summary>
    /// <remarks>
    /// Сим плоский и ведёт только проекцию снаряда на арену; высоту дуги считает показ из доли полёта. Дуга шипа
    /// растёт с дальностью броска: навес читается и с короткой, и с длинной дистанции (карточка
    /// <c>gdd/70-gamefeel-art/style.md</c>, «снаряды навесом»). Снарядов единицы-сотни, поэтому матрицы строятся на
    /// главном потоке без джоба.
    /// </remarks>
    public sealed class ProjectileRenderer
    {
        private const int MaxPerKind = 1023;

        /// <summary>Высота полёта фаербола над полом, в метрах.</summary>
        private const float FireballHeight = 0.9f;

        /// <summary>Насколько фаербол поднимается в середине пути, в метрах.</summary>
        private const float FireballArc = 0.35f;

        /// <summary>Высота, с которой дальник выпускает шип: верхушка пирамиды, в метрах.</summary>
        private const float SpikeLaunchHeight = 0.75f;

        /// <summary>Высота дуги шипа на нулевой дистанции и её прирост на метр броска.</summary>
        private const float SpikeArcBase = 1.2f;
        private const float SpikeArcPerMeter = 0.2f;

        private readonly Mesh _fireballMesh;
        private readonly Mesh _spikeMesh;
        private readonly Vector3 _fireballSize;
        private readonly Vector3 _spikeSize;
        private readonly Matrix4x4[] _fireballs = new Matrix4x4[MaxPerKind];
        private readonly Matrix4x4[] _spikes = new Matrix4x4[MaxPerKind];
        private readonly RenderParams _fireballParams;
        private readonly RenderParams _spikeParams;

        public ProjectileRenderer(Material fireballMaterial, Material spikeMaterial, float fireballDiameter, Bounds worldBounds)
        {
            if (fireballMaterial == null) throw new ArgumentNullException(nameof(fireballMaterial));
            if (spikeMaterial == null) throw new ArgumentNullException(nameof(spikeMaterial));

            _fireballMesh = ShapeMeshes.Icosahedron("Fireball");
            _spikeMesh = ShapeMeshes.Pyramid(4, "Spike");
            _fireballSize = Vector3.one * fireballDiameter;
            _spikeSize = new Vector3(0.22f, 0.5f, 0.22f);
            _fireballParams = new RenderParams(fireballMaterial) { worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.On };
            _spikeParams = new RenderParams(spikeMaterial) { worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.On };
        }

        /// <summary>Отправляет снаряды на отрисовку в этом кадре на момент <paramref name="alpha"/> между тиками.</summary>
        public void Render(NativeArray<Projectile> projectiles, float alpha)
        {
            alpha = math.saturate(alpha);
            int fireballs = 0;
            int spikes = 0;
            for (int i = 0; i < projectiles.Length; i++)
            {
                Projectile projectile = projectiles[i];
                if (projectile.Kind == ProjectileKind.Fireball)
                {
                    if (fireballs == MaxPerKind) continue;
                    Vector3 position = WorldAt(projectile, alpha);
                    _fireballs[fireballs++] = Matrix4x4.TRS(position, Quaternion.identity, _fireballSize);
                }
                else
                {
                    if (spikes == MaxPerKind) continue;
                    Vector3 position = WorldAt(projectile, alpha);
                    Vector3 ahead = WorldAt(projectile, math.min(alpha + 0.5f, 1.5f));
                    Vector3 velocity = ahead - position;
                    Quaternion rotation = velocity.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, velocity) : Quaternion.identity;
                    _spikes[spikes++] = Matrix4x4.TRS(position, rotation, _spikeSize);
                }
            }

            if (fireballs > 0) Graphics.RenderMeshInstanced(_fireballParams, _fireballMesh, 0, _fireballs, fireballs);
            if (spikes > 0) Graphics.RenderMeshInstanced(_spikeParams, _spikeMesh, 0, _spikes, spikes);
        }

        /// <summary>Мировая позиция снаряда; <paramref name="alpha"/> больше единицы экстраполирует вперёд по тику.</summary>
        private static Vector3 WorldAt(Projectile projectile, float alpha)
        {
            float2 ground = math.lerp(projectile.PreviousGround, projectile.Ground, alpha);
            float progress = math.saturate(math.lerp(projectile.PreviousProgress, projectile.Progress, alpha));

            float height;
            if (projectile.Kind == ProjectileKind.Fireball)
            {
                height = FireballHeight + FireballArc * math.sin(math.PI * progress);
            }
            else
            {
                float distance = math.distance(projectile.Origin, projectile.Target);
                float apex = SpikeArcBase + SpikeArcPerMeter * distance;
                height = SpikeLaunchHeight * (1f - progress) + 4f * apex * progress * (1f - progress);
            }

            return new Vector3(ground.x, height, ground.y);
        }
    }
}
