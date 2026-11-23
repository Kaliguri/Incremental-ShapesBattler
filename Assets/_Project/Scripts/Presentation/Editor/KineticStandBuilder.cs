using System;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Kinetic;
using ShapesBattler.Sim.Kinetic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Editor
{
    /// <summary>
    /// Собирает стенд кинетика целиком: материалы, тему, конфиг и сцену. Повторный запуск пересобирает сцену и
    /// материалы, но не трогает уже настроенные конфиг и тему — их числа крутит Макс в инспекторе.
    /// </summary>
    /// <remarks>
    /// Сцена собирается кодом, а не руками в редакторе: так её можно воспроизвести из batchmode
    /// (<c>-executeMethod ShapesBattler.Presentation.Editor.KineticStandBuilder.Build</c>) и правка раскладки — это
    /// правка кода, видимая в диффе. Стартовые числа армии — замысел карточки <c>gdd/20-combat/combat.md</c>:
    /// мили-куб, толстый шестигранник впереди полков, дальник-пирамида шеренгой позади; четыре ступени HP.
    /// </remarks>
    public static class KineticStandBuilder
    {
        private const string Root = "Assets/_Project";
        private const string ScenePath = Root + "/Scenes/KineticStand.unity";
        private const string ConfigPath = Root + "/Config/KineticStandConfig.asset";
        private const string ThemePath = Root + "/Config/KineticThemeDark.asset";
        private const string ShapeMaterialPath = Root + "/Materials/KineticShape.mat";
        private const string FxMaterialPath = Root + "/Materials/KineticFx.mat";
        private const string FloorMaterialPath = Root + "/Materials/ArenaFloor.mat";
        private const string HudStylePath = Root + "/UI/KineticStandHud.uss";
        private const string PanelSettingsPath = Root + "/UI/StandPanelSettings.asset";

        [MenuItem("Alebardium/Stands/Build Kinetic Stand")]
        public static void Build()
        {
            AssetDatabase.Refresh();

            Material shape = BuildMaterial(ShapeMaterialPath, "ShapesBattler/FlatShape");
            Material fx = BuildMaterial(FxMaterialPath, "ShapesBattler/FlatFx");
            KineticTheme theme = LoadOrCreate<KineticTheme>(ThemePath, out _);
            KineticStandConfig config = LoadOrCreate<KineticStandConfig>(ConfigPath, out bool fresh);
            WireConfig(config, theme, shape, fx, fresh);
            AssetDatabase.SaveAssets();

            BuildScene();
            Debug.Log($"Kinetic stand built: {ScenePath}");
        }

        private static Material BuildMaterial(string path, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader '{shaderName}' is not imported.");

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.enableInstancing = true;
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (created)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void WireConfig(KineticStandConfig config, KineticTheme theme, Material shape, Material fx, bool fresh)
        {
            var so = new SerializedObject(config);
            so.FindProperty("_theme").objectReferenceValue = theme;
            so.FindProperty("_shapeMaterial").objectReferenceValue = shape;
            so.FindProperty("_fxMaterial").objectReferenceValue = fx;

            if (fresh)
            {
                SerializedProperty types = so.FindProperty("_types");
                types.arraySize = 3;
                // Шаг — половина первого прогона, атаки — видимые снаряды с дистанции (ГД-решение 2026-11-23/14).
                Type(types.GetArrayElementAtIndex(0), "Melee", EnemyShape.Cube, new Vector2(0.55f, 0.55f), 0.32f, 1.6f, 2.4f, 0f, 1f, 10f,
                    KineticAttack.ShortShot, 3f, 1.4f, 0.35f, 3f, 6f, 3.5f, 1.1f, 0.6f, false, 1);
                Type(types.GetArrayElementAtIndex(1), "Brute", EnemyShape.HexPrism, new Vector2(0.85f, 0.75f), 0.45f, 1.1f, 2.6f, 0f, 3f, 50f,
                    KineticAttack.ShortShot, 3.2f, 1.9f, 0.5f, 6f, 5f, 3.8f, 1.1f, 0.15f, false, 0);
                Type(types.GetArrayElementAtIndex(2), "Ranged", EnemyShape.Pyramid, new Vector2(0.6f, 0.6f), 0.32f, 1.4f, 11f, 9f, 0.8f, 8f,
                    KineticAttack.Lob, 12f, 3f, 0.5f, 5f, 6f, 3.5f, 1.4f, 0.25f, true, 2);

                SerializedProperty tiers = so.FindProperty("_tiers");
                // Пока одна ступень и один цвет у всех (ГД-решение 2026-11-23/14).
                float[] multipliers = { 1f };
                float[] shares = { 1f };
                tiers.arraySize = multipliers.Length;
                for (int i = 0; i < multipliers.Length; i++)
                {
                    SerializedProperty tier = tiers.GetArrayElementAtIndex(i);
                    tier.FindPropertyRelative("_hpMultiplier").floatValue = multipliers[i];
                    tier.FindPropertyRelative("_share").floatValue = shares[i];
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
        }

        private static void Type(SerializedProperty type, string name, EnemyShape shape, Vector2 size, float bodyRadius, float moveSpeed,
            float stopDistance, float retreatDistance, float mass, float hp, KineticAttack attack, float attackRange, float attackInterval,
            float telegraph, float shotDamage, float shotSpeed, float shotRange, float lobFlightTime, float share, bool backLine, int frontOrder)
        {
            type.FindPropertyRelative("_name").stringValue = name;
            type.FindPropertyRelative("_shape").enumValueIndex = (int)shape;
            type.FindPropertyRelative("_size").vector2Value = size;
            type.FindPropertyRelative("_bodyRadius").floatValue = bodyRadius;
            type.FindPropertyRelative("_moveSpeed").floatValue = moveSpeed;
            type.FindPropertyRelative("_stopDistance").floatValue = stopDistance;
            type.FindPropertyRelative("_retreatDistance").floatValue = retreatDistance;
            type.FindPropertyRelative("_mass").floatValue = mass;
            type.FindPropertyRelative("_hp").floatValue = hp;
            type.FindPropertyRelative("_attack").enumValueIndex = (int)attack;
            type.FindPropertyRelative("_attackRange").floatValue = attackRange;
            type.FindPropertyRelative("_attackInterval").floatValue = attackInterval;
            type.FindPropertyRelative("_telegraph").floatValue = telegraph;
            type.FindPropertyRelative("_shotDamage").floatValue = shotDamage;
            type.FindPropertyRelative("_shotSpeed").floatValue = shotSpeed;
            type.FindPropertyRelative("_shotRange").floatValue = shotRange;
            type.FindPropertyRelative("_lobFlightTime").floatValue = lobFlightTime;
            type.FindPropertyRelative("_share").floatValue = share;
            type.FindPropertyRelative("_backLine").boolValue = backLine;
            type.FindPropertyRelative("_frontOrder").intValue = frontOrder;
        }

        private static void BuildScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Новая сцена выгружает неиспользуемое: созданный в памяти конфиг становится «мёртвой» ссылкой, и
            // поле сцены сохранилось бы пустым. Поэтому конфиг перечитывается с диска уже после неё.
            var config = AssetDatabase.LoadAssetAtPath<KineticStandConfig>(ConfigPath);
            if (config == null) throw new InvalidOperationException($"Missing asset: {ConfigPath}");

            var anchor = new GameObject("Camera Anchor");

            var mainCamera = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = mainCamera.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = config.Theme.Background;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 1000f;
            mainCamera.AddComponent<CinemachineBrain>();

            var standCamera = new GameObject("Stand Camera");
            Vector3 offset = config.CameraOffset;
            standCamera.transform.SetPositionAndRotation(offset,
                Quaternion.Euler(Mathf.Atan2(offset.y, -offset.z) * Mathf.Rad2Deg, 0f, 0f));
            var cinemachine = standCamera.AddComponent<CinemachineCamera>();
            cinemachine.Target.TrackingTarget = anchor.transform;
            cinemachine.Lens.FieldOfView = 40f;
            cinemachine.Lens.NearClipPlane = 0.5f;
            cinemachine.Lens.FarClipPlane = 1000f;
            var follow = standCamera.AddComponent<CinemachineFollow>();
            follow.FollowOffset = offset;
            follow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            follow.TrackerSettings.PositionDamping = Vector3.zero;

            var sun = new GameObject("Sun");
            sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
            var floorRenderer = floor.GetComponent<MeshRenderer>();
            floorRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
            floorRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var hud = new GameObject("Stand HUD");
            var document = hud.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);

            var scopeObject = new GameObject("Kinetic Stand Scope");
            scopeObject.SetActive(false);
            var scope = scopeObject.AddComponent<KineticStandLifetimeScope>();
            var so = new SerializedObject(scope);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_hudDocument").objectReferenceValue = document;
            so.FindProperty("_hudStyle").objectReferenceValue = AssetDatabase.LoadAssetAtPath<StyleSheet>(HudStylePath);
            so.FindProperty("_camera").objectReferenceValue = camera;
            so.FindProperty("_cameraFollow").objectReferenceValue = follow;
            so.FindProperty("_cameraAnchor").objectReferenceValue = anchor.transform;
            so.FindProperty("_floor").objectReferenceValue = floorRenderer;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (scope == null || new SerializedObject(scope).FindProperty("_config").objectReferenceValue == null)
                throw new InvalidOperationException("The stand scope lost its config reference.");
            scopeObject.SetActive(true);

            foreach (string path in new[] { FloorMaterialPath, HudStylePath, PanelSettingsPath })
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) == null) throw new InvalidOperationException($"Missing asset: {path}");
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }
}
