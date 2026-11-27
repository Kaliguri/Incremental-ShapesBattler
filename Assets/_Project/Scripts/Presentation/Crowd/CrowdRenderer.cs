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
    /// Как выглядит один тип фигуры толпы: сетка, материал и размер.
    /// </summary>
    public readonly struct CrowdShape
    {
        /// <summary>Сетка с центром в начале координат и габаритом 1×1×1.</summary>
        public readonly Mesh Mesh;

        /// <summary>Материал с включённым GPU-инстансингом.</summary>
        public readonly Material Material;

        /// <summary>Габарит фигуры в метрах по X, Y, Z; фигура стоит на полу, центр поднят на половину высоты.</summary>
        public readonly float3 Size;

        public CrowdShape(Mesh mesh, Material material, float3 size)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (!material.enableInstancing)
                throw new ArgumentException($"Material '{material.name}' must have GPU instancing enabled.", nameof(material));
            if (math.any(size <= 0f)) throw new ArgumentOutOfRangeException(nameof(size), size, "Shape size must be positive.");

            Mesh = mesh;
            Material = material;
            Size = size;
        }
    }

    /// <summary>
    /// Рисует толпу GPU-инстансингом по вызову на тип фигуры: матрицы экземпляров строят Burst-джобы, а кадр уходит
    /// в <see cref="Graphics.RenderMeshInstanced{T}(RenderParams, Mesh, int, NativeArray{T}, int, int)"/>.
    /// </summary>
    /// <remarks>
    /// Показ интерполирует между двумя последними тиками сима (<see cref="CrowdSim.Previous"/> →
    /// <see cref="CrowdSim.Current"/>) по доле <c>alpha</c> от часов: сим идёт на 30 Гц, а движение в кадре гладкое
    /// на любой частоте экрана. Сам сим о рендере не знает.
    ///
    /// Типы в массиве сима перемешаны, а вызову нужен сплошной отрезок матриц, поэтому кадр идёт в два джоба:
    /// последовательный раскладывает фигуры по отрезкам типов (только индексы, дёшево), параллельный пишет матрицу
    /// каждой фигуры прямо в её ячейку отрезка. Копий матриц нет.
    ///
    /// Цвет и деформация экземпляра (присед, бросок, шаг — вершинным шейдером <c>FlatShape</c>, без Animator'ов) приходят
    /// массивами <see cref="MaterialPropertyBlock"/>.
    /// Массив свойства шейдера не длиннее 1023 элементов, поэтому отрезок типа уходит кусками по <see cref="ChunkSize"/>:
    /// это один и тот же вызов API на кусок, разбивку на GPU-батчи под размер constant buffer Unity делает сама.
    /// </remarks>
    public sealed class CrowdRenderer : IDisposable
    {
        /// <summary>Предел длины массива свойства в <see cref="MaterialPropertyBlock"/>.</summary>
        public const int ChunkSize = 1023;

        private static readonly int InstanceColorId = Shader.PropertyToID("_InstanceColor");
        private static readonly int DeformId = Shader.PropertyToID("_Deform");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly CrowdShape[] _shapes;
        private readonly float _tintVariation;
        private readonly uint _tintSeed;
        private readonly MaterialPropertyBlock[][] _chunkBlocks;
        private readonly int[] _tintedCounts;
        private readonly Vector4[] _tintScratch = new Vector4[ChunkSize];
        private readonly RenderParams[] _renderParams;

        private NativeArray<float4x4> _matrices;
        private NativeArray<int> _slots;
        private NativeArray<int> _kindStart;
        private NativeArray<float3> _sizes;
        private NativeArray<float4> _noDeform;
        private NativeArray<float> _noFlash;
        private NativeArray<float4> _colors;
        private NativeArray<float4> _deforms;
        private readonly Vector4[] _deformScratch = new Vector4[ChunkSize];
        private NativeArray<float4x4> _markerMatrices;
        private readonly Mesh _markerMesh;
        private RenderParams _markerParams;
        private NativeArray<float3> _toWhite;
        private NativeArray<float3> _toGrey;

        /// <param name="shapes">Вид каждого типа; индекс совпадает с <see cref="CrowdAgent.Kind"/>.</param>
        /// <param name="capacity">Сколько экземпляров рендерер вмещает.</param>
        /// <param name="tintVariation">Разброс яркости экземпляров вокруг цвета материала, 0..1.</param>
        /// <param name="tintSeed">Сид разброса: тот же сид — те же оттенки у тех же ячеек отрезка.</param>
        /// <param name="worldBounds">Границы, в которых толпа может оказаться: по ним Unity отсекает вызов целиком.</param>
        public CrowdRenderer(CrowdShape[] shapes, int capacity, float tintVariation, uint tintSeed, Bounds worldBounds)
            : this(shapes, capacity, tintVariation, tintSeed, worldBounds, null, null)
        {
        }

        /// <param name="shapes">Вид каждого типа; индекс совпадает с <see cref="CrowdAgent.Kind"/>.</param>
        /// <param name="capacity">Сколько экземпляров рендерер вмещает.</param>
        /// <param name="tintVariation">Разброс яркости экземпляров вокруг цвета материала, 0..1.</param>
        /// <param name="tintSeed">Сид разброса.</param>
        /// <param name="worldBounds">Границы, в которых толпа может оказаться.</param>
        /// <param name="markerMesh">
        /// Сетка метки верха — «точки» на верхней грани каждой фигуры, по которой видно, где у неё верх и на какую
        /// грань она упала; <c>null</c> — без метки.
        /// </param>
        /// <param name="markerMaterial">Материал метки с GPU-инстансингом; обязателен вместе с сеткой.</param>
        public CrowdRenderer(CrowdShape[] shapes, int capacity, float tintVariation, uint tintSeed, Bounds worldBounds, Mesh markerMesh,
            Material markerMaterial)
        {
            if ((markerMesh == null) != (markerMaterial == null))
                throw new ArgumentException("The up marker needs both a mesh and a material.", nameof(markerMaterial));
            if (markerMaterial != null && !markerMaterial.enableInstancing)
                throw new ArgumentException($"Material '{markerMaterial.name}' must have GPU instancing enabled.", nameof(markerMaterial));

            if (shapes == null || shapes.Length == 0) throw new ArgumentException("At least one crowd shape is required.", nameof(shapes));
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");

            _shapes = (CrowdShape[])shapes.Clone();
            _tintVariation = tintVariation;
            _tintSeed = tintSeed;
            _matrices = new NativeArray<float4x4>(capacity, Allocator.Persistent);
            _slots = new NativeArray<int>(capacity, Allocator.Persistent);
            _kindStart = new NativeArray<int>(shapes.Length + 1, Allocator.Persistent);
            _sizes = new NativeArray<float3>(shapes.Length, Allocator.Persistent);
            _noDeform = new NativeArray<float4>(1, Allocator.Persistent);
            _noFlash = new NativeArray<float>(1, Allocator.Persistent);
            _colors = new NativeArray<float4>(capacity, Allocator.Persistent);
            _deforms = new NativeArray<float4>(capacity, Allocator.Persistent);
            _toWhite = new NativeArray<float3>(shapes.Length, Allocator.Persistent);
            _toGrey = new NativeArray<float3>(shapes.Length, Allocator.Persistent);
            _markerMesh = markerMesh;
            _markerMatrices = new NativeArray<float4x4>(markerMesh != null ? capacity : 1, Allocator.Persistent);
            if (markerMaterial != null)
            {
                _markerParams = new RenderParams(markerMaterial)
                {
                    worldBounds = worldBounds,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                };
            }

            int chunksPerKind = (capacity + ChunkSize - 1) / ChunkSize;
            _chunkBlocks = new MaterialPropertyBlock[shapes.Length][];
            _tintedCounts = new int[shapes.Length];
            _renderParams = new RenderParams[shapes.Length];
            for (int kind = 0; kind < shapes.Length; kind++)
            {
                _sizes[kind] = shapes[kind].Size;

                // Оттенок экземпляра умножается на цвет материала; белому соответствует обратный цвет.
                Color baseColor = shapes[kind].Material.HasProperty(BaseColorId) ? shapes[kind].Material.GetColor(BaseColorId) : Color.white;
                _toWhite[kind] = 1f / math.max(new float3(baseColor.r, baseColor.g, baseColor.b), 0.05f);
                float luma = baseColor.r * 0.3f + baseColor.g * 0.59f + baseColor.b * 0.11f;
                _toGrey[kind] = luma * _toWhite[kind];
                _tintedCounts[kind] = -1;
                _chunkBlocks[kind] = new MaterialPropertyBlock[chunksPerKind];
                for (int i = 0; i < chunksPerKind; i++) _chunkBlocks[kind][i] = new MaterialPropertyBlock();

                _renderParams[kind] = new RenderParams(shapes[kind].Material)
                {
                    worldBounds = worldBounds,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                };
            }
        }

        /// <summary>
        /// Строит матрицы для первых <paramref name="count"/> фигур на момент между тиками и отправляет их на отрисовку
        /// в этом кадре.
        /// </summary>
        /// <param name="alpha">Доля пути от <paramref name="previous"/> к <paramref name="current"/>, 0..1.</param>
        public void Render(NativeArray<CrowdAgent> previous, NativeArray<CrowdAgent> current, int count, float alpha) =>
            Render(previous, current, count, alpha, _noDeform, _noFlash, _noFlash, false);

        /// <summary>
        /// То же, что <see cref="Render(NativeArray{CrowdAgent}, NativeArray{CrowdAgent}, int, float)"/>, плюс по тем же
        /// индексам деформация каждой фигуры (x присед, y бросок, z наклон шага, w пружинка шага — см. шейдер
        /// <c>FlatShape</c>), вспышка попадания, 0..1: фигура белеет, и непрозрачность, 0..1: ниже единицы фигура
        /// в тенях — почти прозрачная, со светящимся контуром. Цвета и деформации считаются каждый кадр.
        /// </summary>
        public void Render(NativeArray<CrowdAgent> previous, NativeArray<CrowdAgent> current, int count, float alpha, NativeArray<float4> deform,
            NativeArray<float> flash, NativeArray<float> opacity) =>
            Render(previous, current, count, alpha, deform, flash, opacity, true);

        private void Render(NativeArray<CrowdAgent> previous, NativeArray<CrowdAgent> current, int count, float alpha,
            NativeArray<float4> deform, NativeArray<float> flash, NativeArray<float> opacity, bool hasFlash)
        {
            if (count < 0 || count > _matrices.Length) throw new ArgumentOutOfRangeException(nameof(count), count, null);
            if (count == 0) return;

            JobHandle slots = new KindSlotJob
            {
                Agents = current,
                Count = count,
                KindStart = _kindStart,
                Slots = _slots,
            }.Schedule();

            new InstanceMatrixJob
            {
                Previous = previous,
                Current = current,
                Alpha = math.saturate(alpha),
                Sizes = _sizes,
                Deform = deform,
                HasDeform = hasFlash,
                Slots = _slots,
                Matrices = _matrices,
                MarkerMatrices = _markerMatrices,
                HasMarker = _markerMesh != null,
            }.Schedule(count, 256, slots).Complete();

            if (hasFlash)
            {
                new FlashColorJob
                {
                    Agents = current,
                    Flash = flash,
                    Opacity = opacity,
                    Deform = deform,
                    Slots = _slots,
                    KindStart = _kindStart,
                    ToWhite = _toWhite,
                    ToGrey = _toGrey,
                    TintVariation = _tintVariation,
                    TintSeed = _tintSeed,
                    Colors = _colors,
                    Deforms = _deforms,
                }.Schedule(count, 256).Complete();
            }

            NativeArray<Matrix4x4> instances = _matrices.Reinterpret<Matrix4x4>();
            for (int kind = 0; kind < _shapes.Length; kind++)
            {
                int kindStart = _kindStart[kind];
                int kindCount = _kindStart[kind + 1] - kindStart;
                if (kindCount == 0) continue;
                if (hasFlash) _tintedCounts[kind] = -1;
                else if (kindCount != _tintedCounts[kind]) RefreshTints(kind, kindCount);

                for (int chunk = 0, offset = 0; offset < kindCount; chunk++, offset += ChunkSize)
                {
                    if (hasFlash)
                    {
                        int length = math.min(ChunkSize, kindCount - offset);
                        NativeArray<float4>.Copy(_colors, kindStart + offset, _colorScratch, 0, length);
                        _chunkBlocks[kind][chunk].SetVectorArray(InstanceColorId, CopyColorScratch(length));
                        NativeArray<float4>.Copy(_deforms, kindStart + offset, _colorScratch, 0, length);
                        _chunkBlocks[kind][chunk].SetVectorArray(DeformId, CopyDeformScratch(length));
                    }

                    _renderParams[kind].matProps = _chunkBlocks[kind][chunk];
                    Graphics.RenderMeshInstanced(
                        _renderParams[kind], _shapes[kind].Mesh, 0, instances, math.min(ChunkSize, kindCount - offset), kindStart + offset);
                    if (_markerMesh != null)
                    {
                        Graphics.RenderMeshInstanced(_markerParams, _markerMesh, 0, _markerMatrices.Reinterpret<Matrix4x4>(),
                            math.min(ChunkSize, kindCount - offset), kindStart + offset);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_matrices.IsCreated) _matrices.Dispose();
            if (_slots.IsCreated) _slots.Dispose();
            if (_kindStart.IsCreated) _kindStart.Dispose();
            if (_sizes.IsCreated) _sizes.Dispose();
            if (_noDeform.IsCreated) _noDeform.Dispose();
            if (_noFlash.IsCreated) _noFlash.Dispose();
            if (_colors.IsCreated) _colors.Dispose();
            if (_deforms.IsCreated) _deforms.Dispose();
            if (_toWhite.IsCreated) _toWhite.Dispose();
            if (_toGrey.IsCreated) _toGrey.Dispose();
            if (_markerMatrices.IsCreated) _markerMatrices.Dispose();
        }

        /// <summary>
        /// Оттенки зависят только от ячейки отрезка и сида, поэтому пересчитываются лишь при смене числа фигур типа.
        /// </summary>
        private void RefreshTints(int kind, int count)
        {
            for (int chunk = 0, start = 0; start < count; chunk++, start += ChunkSize)
            {
                int length = math.min(ChunkSize, count - start);
                for (int i = 0; i < ChunkSize; i++)
                {
                    float shade = 1f;
                    if (i < length)
                    {
                        uint hash = math.hash(new uint3((uint)(start + i), (uint)kind, _tintSeed));
                        shade += _tintVariation * ((hash & 0xFFFF) / 65535f * 2f - 1f);
                    }

                    _tintScratch[i] = new Vector4(shade, shade, shade, 1f);
                }

                _chunkBlocks[kind][chunk].SetVectorArray(InstanceColorId, _tintScratch);
            }

            _tintedCounts[kind] = count;
        }

        /// <summary>
        /// Раскладывает фигуры по отрезкам типов сортировкой подсчётом: <c>KindStart[k]</c> — начало отрезка типа k,
        /// <c>Slots[i]</c> — ячейка фигуры i в общем массиве матриц.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        private struct KindSlotJob : IJob
        {
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            public int Count;
            public NativeArray<int> KindStart;
            [WriteOnly] public NativeArray<int> Slots;

            public void Execute()
            {
                int kinds = KindStart.Length - 1;
                for (int k = 0; k <= kinds; k++) KindStart[k] = 0;
                for (int i = 0; i < Count; i++) KindStart[Agents[i].Kind + 1]++;
                for (int k = 1; k <= kinds; k++) KindStart[k] += KindStart[k - 1];

                // Курсор каждого типа идёт по его отрезку; после цикла KindStart[k] снова указывает на начало.
                for (int i = 0; i < Count; i++)
                {
                    int kind = Agents[i].Kind;
                    Slots[i] = KindStart[kind]++;
                }

                for (int k = kinds; k > 0; k--) KindStart[k] = KindStart[k - 1];
                KindStart[0] = 0;
            }
        }

        private readonly float4[] _colorScratch = new float4[ChunkSize];

        /// <summary>Копия куска цветов в массив, который принимает <see cref="MaterialPropertyBlock"/>.</summary>
        private Vector4[] CopyColorScratch(int length)
        {
            for (int i = 0; i < length; i++) _tintScratch[i] = _colorScratch[i];
            for (int i = length; i < ChunkSize; i++) _tintScratch[i] = Vector4.one;
            return _tintScratch;
        }

        /// <summary>Копия куска деформаций в массив, который принимает <see cref="MaterialPropertyBlock"/>.</summary>
        private Vector4[] CopyDeformScratch(int length)
        {
            for (int i = 0; i < length; i++) _deformScratch[i] = _colorScratch[i];
            for (int i = length; i < ChunkSize; i++) _deformScratch[i] = Vector4.zero;
            return _deformScratch;
        }

        /// <summary>
        /// Цвет экземпляра на кадр: тот же разброс яркости, что и у статичных оттенков, плюс вспышка попадания —
        /// сдвиг к белому. Вспышка ниже нуля — фигура блёкнет к серому и темнеет: так выцветает бегущий отряд
        /// (ГД-решение 2026-11-27/1). Деформация раскладывается по тем же ячейкам.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        private struct FlashColorJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            [ReadOnly] public NativeArray<float> Flash;
            [ReadOnly] public NativeArray<float> Opacity;
            [ReadOnly] public NativeArray<float4> Deform;
            [ReadOnly] public NativeArray<int> Slots;
            [ReadOnly] public NativeArray<int> KindStart;
            [ReadOnly] public NativeArray<float3> ToWhite;
            [ReadOnly] public NativeArray<float3> ToGrey;
            public float TintVariation;
            public uint TintSeed;

            [NativeDisableParallelForRestriction]
            [WriteOnly] public NativeArray<float4> Colors;

            [NativeDisableParallelForRestriction]
            [WriteOnly] public NativeArray<float4> Deforms;

            public void Execute(int index)
            {
                int kind = Agents[index].Kind;
                int slot = Slots[index];
                Deforms[slot] = Deform[index];
                uint hash = math.hash(new uint3((uint)(slot - KindStart[kind]), (uint)kind, TintSeed));
                float shade = 1f + TintVariation * ((hash & 0xFFFF) / 65535f * 2f - 1f);
                float flash = Flash[index];
                float3 color = flash >= 0f
                    ? math.lerp(new float3(shade), ToWhite[kind], math.saturate(flash) * 0.85f)
                    : math.lerp(new float3(shade), ToGrey[kind] * 0.6f, math.saturate(-flash));
                Colors[slot] = new float4(color, Opacity[index]);
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct InstanceMatrixJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CrowdAgent> Previous;
            [ReadOnly] public NativeArray<CrowdAgent> Current;
            public float Alpha;
            [ReadOnly] public NativeArray<float3> Sizes;
            [ReadOnly] public NativeArray<float4> Deform;
            public bool HasDeform;
            [ReadOnly] public NativeArray<int> Slots;

            [NativeDisableParallelForRestriction]
            [WriteOnly] public NativeArray<float4x4> Matrices;

            [NativeDisableParallelForRestriction]
            [WriteOnly] public NativeArray<float4x4> MarkerMatrices;
            public bool HasMarker;

            public void Execute(int index)
            {
                CrowdAgent from = Previous[index];
                CrowdAgent to = Current[index];
                float3 size = Sizes[to.Kind];

                float2 position = math.lerp(from.Position, to.Position, Alpha);
                float turn = to.Heading - from.Heading;
                turn = math.atan2(math.sin(turn), math.cos(turn));
                float heading = from.Heading + turn * Alpha;

                // Физика толпы: высота полёта, кувырок в воздухе и лежачая поза. Без физики всё это нули, и матрица
                // та же, что была до неё.
                float height = math.lerp(from.Height, to.Height, Alpha);
                float tilt = math.lerp(from.Tumble, to.Tumble, Alpha);
                float4 deform = HasDeform ? Deform[index] : float4.zero;

                // Лёжа фигура опирается на бок: центр опускается с половины высоты к половине глубины.
                float lying = math.saturate(math.abs(math.sin(tilt)));
                float lift = math.lerp(size.y, size.z, lying) * 0.5f;
                // Кувырок — вокруг горизонтальной оси по ходу удара, поверх курса фигуры. Без кувырка — просто курс.
                quaternion rotation = tilt == 0f
                    ? quaternion.RotateY(heading)
                    : math.mul(math.mul(quaternion.RotateY(to.TumbleYaw), quaternion.RotateX(tilt)), quaternion.RotateY(heading - to.TumbleYaw));

                float4x4 body = float4x4.TRS(new float3(position.x, height + lift, position.y), rotation, size);
                Matrices[Slots[index]] = body;

                // Метка верха — плоская «точка» по центру верхней грани, в долях габарита фигуры: едет с телом
                // и кувыркается вместе с ним. Верх деформированной фигуры — та же формула, что в шейдере FlatShape.
                if (HasMarker)
                {
                    float top = (1f - 0.4f * deform.x) * (1f + 0.35f * deform.y) * (1f - 0.06f * deform.w) - 0.5f;
                    MarkerMatrices[Slots[index]] = math.mul(body,
                        float4x4.TRS(new float3(0f, top, deform.z * 0.1f), quaternion.identity, new float3(0.2f, 0.06f, 0.2f)));
                }
            }
        }
    }
}
