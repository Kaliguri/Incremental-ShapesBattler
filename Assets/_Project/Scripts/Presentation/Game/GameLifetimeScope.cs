using System;
using System.Collections.Generic;
using MessagePipe;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Battle;
using ShapesBattler.Presentation.Beam;
using ShapesBattler.Presentation.Kinetic;
using ShapesBattler.Presentation.Vfx;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Корень DI игровой сцены: конфиги, сейв, мета, экраны, такт боя и машина режимов.
    /// </summary>
    /// <remarks>
    /// Имена сериализованных полей пережили переименование класса из <c>BattleLifetimeScope</c>: сцена держит их
    /// значения по имени поля, и смена имени молча обнулила бы ссылку.
    /// </remarks>
    public sealed class GameLifetimeScope : LifetimeScope
    {
        [Tooltip("Конфиг боя: ощущение со стенда, ступени, уровни, сила голого героя.")]
        [SerializeField] private BattleConfig _config;

        [Tooltip("Дерево прокачки и плата за попытку.")]
        [SerializeField] private ProgressionConfig _progression;

        [Tooltip("Числа всплывающих цифр боя.")]
        [SerializeField] private VfxConfig _vfx;

        [Tooltip("Камера, которая рисует сцену: через неё цифры боя встают над миром.")]
        [SerializeField] private Camera _mainCamera;

        [Tooltip("Follow виртуальной камеры боя: его смещение — зум и поворот камеры кинетика.")]
        [SerializeField] private CinemachineFollow _cameraFollow;

        [Tooltip("Якорь, за которым идёт виртуальная камера: бой ведёт его за героем.")]
        [SerializeField] private Transform _cameraAnchor;

        [Tooltip("Пол арены: цвет и размер задаёт бой по теме и арене.")]
        [SerializeField] private Renderer _floor;

        [Tooltip("Документ UI Toolkit, на котором строятся все экраны.")]
        [SerializeField] private UIDocument _hudDocument;

        [Tooltip("Стили HUD боя и общих кнопок dev-панели (BattleHud.uss, CrowdStandHud.uss); стили меты — в UI kit.")]
        [SerializeField] private StyleSheet[] _hudStyles = Array.Empty<StyleSheet>();

        [Tooltip("Набор UI на языке Beam: темы, компоненты и раскладки экранов меты.")]
        [SerializeField] private UiKit _uiKit;

        protected override void Configure(IContainerBuilder builder)
        {
            if (_config == null) throw new InvalidOperationException($"{name}: battle config is not assigned.");
            if (_progression == null) throw new InvalidOperationException($"{name}: progression config is not assigned.");
            if (_vfx == null) throw new InvalidOperationException($"{name}: VFX config is not assigned.");
            if (_mainCamera == null) throw new InvalidOperationException($"{name}: main camera is not assigned.");
            if (_cameraFollow == null) throw new InvalidOperationException($"{name}: battle camera follow is not assigned.");
            if (_cameraAnchor == null) throw new InvalidOperationException($"{name}: battle camera anchor is not assigned.");
            if (_floor == null) throw new InvalidOperationException($"{name}: arena floor is not assigned.");
            if (_hudDocument == null) throw new InvalidOperationException($"{name}: UI document is not assigned.");
            if (_uiKit == null) throw new InvalidOperationException($"{name}: UI kit is not assigned.");
            _uiKit.ValidateStyles();
            if (_hudStyles == null || _hudStyles.Length == 0) throw new InvalidOperationException($"{name}: UI style sheets are not assigned.");
            foreach (StyleSheet sheet in _hudStyles)
            {
                if (sheet == null) throw new InvalidOperationException($"{name}: a UI style sheet slot is empty.");
            }

            builder.RegisterInstance(_config);
            builder.RegisterInstance(_progression);
            builder.RegisterInstance(_vfx);
            builder.RegisterInstance(_mainCamera);
            builder.RegisterInstance(_uiKit);
            builder.RegisterComponent(_hudDocument);

            MessagePipeOptions pipe = builder.RegisterMessagePipe();
            builder.RegisterMessageBroker<KineticEventsBatch>(pipe);
            builder.Register<FloatingNumbers>(Lifetime.Singleton);
            builder.RegisterInstance(new KineticScene(_mainCamera, _cameraFollow, _cameraAnchor, _floor));
            builder.RegisterInstance<IReadOnlyList<StyleSheet>>(_hudStyles);

            var saveSlots = new SaveSlots(GameDataPath.Saves, Application.version);
            builder.RegisterInstance(saveSlots);
            builder.RegisterInstance(new SettingsStore(GameDataPath.Local, Application.version));
            builder.Register<ProfileState>(Lifetime.Singleton);
            // До выбора слота прогресс смотрит в слот 1, но не читает и не пишет его: машина режимов открывает слот
            // (Progression.OpenSlot) раньше любого шага, который пишет сейв.
            builder.Register(resolver => new Progression(
                resolver.Resolve<BattleConfig>(),
                resolver.Resolve<ProgressionConfig>(),
                resolver.Resolve<ProfileState>(),
                saveSlots.Store(0)), Lifetime.Singleton);
            builder.Register<SettingsApplier>(Lifetime.Singleton);

            builder.Register<BattleText>(Lifetime.Singleton);
            builder.Register<MetaText>(Lifetime.Singleton);
            builder.Register<BattleHud>(Lifetime.Singleton);
            builder.Register<MenuScreen>(Lifetime.Singleton);
            builder.Register<SettingsScreen>(Lifetime.Singleton);
            // Точка входа: WASD по холсту дерева читается в такте (ITickable).
            builder.RegisterEntryPoint<TreeScreen>().AsSelf();
            builder.Register<ResultsScreen>(Lifetime.Singleton);
            builder.Register<SlotsScreen>(Lifetime.Singleton);
            builder.Register<HubScreen>(Lifetime.Singleton);
            builder.Register<PauseScreen>(Lifetime.Singleton);
            builder.Register<HotkeyRouter>(Lifetime.Singleton);
            builder.Register<ConfirmDialog>(Lifetime.Singleton);
            builder.Register<DevPanel>(Lifetime.Singleton);
            builder.RegisterEntryPoint<BattleLoop>().AsSelf();
            builder.RegisterEntryPoint<GameModeMachine>();
        }
    }
}
