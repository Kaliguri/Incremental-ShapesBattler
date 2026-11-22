using System;
using ShapesBattler.Sim.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShapesBattler.Presentation.Crowd
{
    /// <summary>
    /// Рисует толпу одного типа фигуры GPU-инстансингом: матрицы экземпляров строит Burst-джоб, а кадр уходит
    /// в <see cref="Graphics.RenderMeshInstanced{T}(RenderParams, Mesh, int, NativeArray{T}, int, int)"/>.
    /// </summary>
    /// <remarks>
    /// Показ интерполирует между двумя последними тиками сима (<see cref="CrowdSim.Previous"/> →
    /// <see cref="CrowdSim.Current"/>) по доле <c>alpha</c> от часов: сим идёт на 30 Гц, а движение в кадре гладкое
    /// на любой частоте экрана. Сам сим о рендере не знает.
    ///
    /// Цвет экземпляра — оттенок поверх цвета материала, который приходит массивом <see cref="MaterialPropertyBlock"/>.
    /// Массив свойства шейдера не длиннее 1023 элементов, поэтому толпа уходит отрезками по <see cref="ChunkSize"/>:
    /// это один и тот же вызов API на отрезок, разбивку на GPU-батчи под размер constant buffer Unity делает сама.
    /// Матрицы при этом не копируются — отрезок задаётся началом и длиной в общем массиве.
    /// </remarks>
    public sealed class CrowdRenderer : IDisposable
    {
        /// <summary>Предел длины массива свойства в <see cref="MaterialPropertyBlock"/>.</summary>
        public const int ChunkSize = 1023;

        private static readonly int InstanceColorId = Shader.PropertyToID("_InstanceColor");

        private readonly Mesh _mesh;
        private readonly float _shapeSize;
        private readonly float _tintVariation;
        private readonly uint _tintSeed;
        private readonly MaterialPropertyBlock[] _chunkBlocks;
        private readonly Vector4[] _tintScratch = new Vector4[ChunkSize];

        private NativeArray<float4x4> _matrices;
        private RenderParams _renderParams;
        private int _tintedCount = -1;

        /// <param name="mesh">Сетка фигуры.</param>
        /// <param name="material">Материал с включённым инстансингом.</param>
        /// <param name="capacity">Сколько экземпляров рендерер вмещает.</param>
        /// <param name="shapeSize">Сторона фигуры в метрах.</param>
        /// <param name="tintVariation">Разброс яркости экземпляров вокруг цвета материала, 0..1.</param>
        /// <param name="tintSeed">Сид разброса: тот же сид — те же оттенки у тех же индексов.</param>
        /// <param name="worldBounds">Границы, в которых толпа может оказаться: по ним Unity отсекает весь вызов целиком.</param>
        public CrowdRenderer(Mesh mesh, Material material, int capacity, float shapeSize, float tintVariation, uint tintSeed, Bounds worldBounds)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (!material.enableInstancing)
                throw new ArgumentException($"Material '{material.name}' must have GPU instancing enabled.", nameof(material));
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");

            _mesh = mesh;
            _shapeSize = shapeSize;
            _tintVariation = tintVariation;
            _tintSeed = tintSeed;
            _matrices = new NativeArray<float4x4>(capacity, Allocator.Persistent);

            _chunkBlocks = new MaterialPropertyBlock[(capacity + ChunkSize - 1) / ChunkSize];
            for (int i = 0; i < _chunkBlocks.Length; i++) _chunkBlocks[i] = new MaterialPropertyBlock();

            _renderParams = new RenderParams(material)
            {
                worldBounds = worldBounds,
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
            };
        }

        /// <summary>
        /// Строит матрицы для первых <paramref name="count"/> фигур на момент между тиками и отправляет их на отрисовку
        /// в этом кадре.
        /// </summary>
        /// <param name="alpha">Доля пути от <paramref name="previous"/> к <paramref name="current"/>, 0..1.</param>
        public void Render(NativeArray<CrowdAgent> previous, NativeArray<CrowdAgent> current, int count, float alpha)
        {
            if (count < 0 || count > _matrices.Length) throw new ArgumentOutOfRangeException(nameof(count), count, null);
            if (count == 0) return;

            new InstanceMatrixJob
            {
                Previous = previous,
                Current = current,
                Alpha = math.saturate(alpha),
                HalfSize = _shapeSize * 0.5f,
                Size = _shapeSize,
                Matrices = _matrices,
            }.Schedule(count, 256).Complete();

            if (count != _tintedCount) RefreshTints(count);

            NativeArray<Matrix4x4> instances = _matrices.Reinterpret<Matrix4x4>();
            for (int chunk = 0, start = 0; start < count; chunk++, start += ChunkSize)
            {
                _renderParams.matProps = _chunkBlocks[chunk];
                Graphics.RenderMeshInstanced(_renderParams, _mesh, 0, instances, math.min(ChunkSize, count - start), start);
            }
        }

        public void Dispose()
        {
            if (_matrices.IsCreated) _matrices.Dispose();
        }

        /// <summary>
        /// Оттенки зависят только от индекса и сида, поэтому пересчитываются лишь при смене числа фигур.
        /// </summary>
        private void RefreshTints(int count)
        {
            for (int chunk = 0, start = 0; start < count; chunk++, start += ChunkSize)
            {
                int length = math.min(ChunkSize, count - start);
                for (int i = 0; i < ChunkSize; i++)
                {
                    float shade = 1f;
                    if (i < length)
                    {
                        uint hash = math.hash(new uint2((uint)(start + i), _tintSeed));
                        shade += _tintVariation * ((hash & 0xFFFF) / 65535f * 2f - 1f);
                    }

                    _tintScratch[i] = new Vector4(shade, shade, shade, 1f);
                }

                _chunkBlocks[chunk].SetVectorArray(InstanceColorId, _tintScratch);
            }

            _tintedCount = count;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct InstanceMatrixJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CrowdAgent> Previous;
            [ReadOnly] public NativeArray<CrowdAgent> Current;
            public float Alpha;
            public float HalfSize;
            public float Size;
            [WriteOnly] public NativeArray<float4x4> Matrices;

            public void Execute(int index)
            {
                CrowdAgent from = Previous[index];
                CrowdAgent to = Current[index];

                float2 position = math.lerp(from.Position, to.Position, Alpha);
                float turn = to.Heading - from.Heading;
                turn = math.atan2(math.sin(turn), math.cos(turn));
                float heading = from.Heading + turn * Alpha;

                Matrices[index] = float4x4.TRS(
                    new float3(position.x, HalfSize, position.y),
                    quaternion.RotateY(heading),
                    new float3(Size));
            }
        }
    }
}
