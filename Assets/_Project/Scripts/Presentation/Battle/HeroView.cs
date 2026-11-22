using System;
using ShapesBattler.Sim.Battle;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Маг в мире Unity: тело-призма, колпак-конус и светящееся навершие, собранные из процедурных фигур.
    /// </summary>
    /// <remarks>
    /// Маг — один, поэтому он обычный GameObject, а не экземпляр инстансинга (кор «толпа — данные» касается врагов и
    /// снарядов). Вид собран кодом: замысел — карточка <c>gdd/70-gamefeel-art/style.md</c> («тело, колпак-конус,
    /// сфера-навершие»); свечение и круги каста — фаза 5 роадмапа.
    /// </remarks>
    public sealed class HeroView : IDisposable
    {
        private const float TurnSpeedDegrees = 720f;

        private readonly GameObject _root;
        private readonly Material _bodyMaterial;
        private readonly Material _orbMaterial;

        public HeroView(Material shapeMaterial, Color bodyColor, Color orbColor, float bodyRadius)
        {
            if (shapeMaterial == null) throw new ArgumentNullException(nameof(shapeMaterial));

            _bodyMaterial = new Material(shapeMaterial) { name = "Hero Body" };
            _bodyMaterial.SetColor("_BaseColor", bodyColor);
            _orbMaterial = new Material(shapeMaterial) { name = "Hero Orb" };
            _orbMaterial.SetColor("_BaseColor", orbColor);

            float width = bodyRadius * 2f;
            _root = new GameObject("Hero");
            AddPart("Body", ShapeMeshes.Prism(8, "HeroBody"), _bodyMaterial, new Vector3(0f, 0.45f, 0f), new Vector3(width, 0.9f, width));
            AddPart("Hat", ShapeMeshes.Pyramid(12, "HeroHat"), _bodyMaterial, new Vector3(0f, 1.25f, 0f), new Vector3(width * 1.25f, 0.7f, width * 1.25f));
            AddPart("Orb", ShapeMeshes.Icosahedron("HeroOrb"), _orbMaterial, new Vector3(bodyRadius + 0.15f, 1.05f, 0.1f), Vector3.one * 0.28f);
        }

        /// <summary>Ставит мага на момент <paramref name="alpha"/> между тиками.</summary>
        public void Show(HeroState hero, float alpha, float deltaTime)
        {
            float2 position = math.lerp(hero.PreviousPosition, hero.Position, math.saturate(alpha));
            _root.transform.position = new Vector3(position.x, 0f, position.y);

            if (math.lengthsq(hero.Facing) > 1e-6f)
            {
                Quaternion target = Quaternion.LookRotation(new Vector3(hero.Facing.x, 0f, hero.Facing.y));
                _root.transform.rotation = Quaternion.RotateTowards(_root.transform.rotation, target, TurnSpeedDegrees * deltaTime);
            }

            _root.SetActive(hero.Alive);
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root);
            if (_bodyMaterial != null) Object.Destroy(_bodyMaterial);
            if (_orbMaterial != null) Object.Destroy(_orbMaterial);
        }

        private void AddPart(string name, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var part = new GameObject(name);
            part.transform.SetParent(_root.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
