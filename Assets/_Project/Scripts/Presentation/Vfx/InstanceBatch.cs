using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// Пачка экземпляров одной сетки одним материалом: копит матрицы и цвета за кадр и рисует их кусками по 1023 —
    /// столько берёт <see cref="Graphics.RenderMeshInstanced{T}(in RenderParams, Mesh, int, T[], int, int)"/> за вызов.
    /// </summary>
    internal sealed class InstanceBatch
    {
        private const int ChunkSize = 1023;
        private static readonly int InstanceColorId = Shader.PropertyToID("_InstanceColor");

        private readonly List<Matrix4x4[]> _matrices = new List<Matrix4x4[]>();
        private readonly List<Vector4[]> _colors = new List<Vector4[]>();
        private readonly List<MaterialPropertyBlock> _blocks = new List<MaterialPropertyBlock>();
        private RenderParams _params;
        private int _count;

        public InstanceBatch(Mesh mesh, Material material, bool castShadows, Bounds worldBounds)
        {
            Mesh = mesh != null ? mesh : throw new ArgumentNullException(nameof(mesh));
            if (material == null) throw new ArgumentNullException(nameof(material));
            _params = new RenderParams(material)
            {
                worldBounds = worldBounds,
                shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = castShadows,
            };
        }

        /// <summary>Сетка пачки; сектор конуса меняет её при смене угла.</summary>
        public Mesh Mesh { get; set; }

        public void Add(in Matrix4x4 matrix, Color color)
        {
            int chunk = _count / ChunkSize;
            if (chunk == _matrices.Count)
            {
                _matrices.Add(new Matrix4x4[ChunkSize]);
                _colors.Add(new Vector4[ChunkSize]);
                _blocks.Add(new MaterialPropertyBlock());
            }

            int slot = _count % ChunkSize;
            _matrices[chunk][slot] = matrix;
            _colors[chunk][slot] = color;
            _count++;
        }

        /// <summary>Рисует накопленное и очищает пачку.</summary>
        public void Draw()
        {
            for (int chunk = 0, start = 0; start < _count; chunk++, start += ChunkSize)
            {
                int length = Math.Min(ChunkSize, _count - start);
                _blocks[chunk].SetVectorArray(InstanceColorId, _colors[chunk]);
                _params.matProps = _blocks[chunk];
                Graphics.RenderMeshInstanced(_params, Mesh, 0, _matrices[chunk], length);
            }

            _count = 0;
        }
    }
}
