using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Battle;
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
        [Tooltip("Конфиг боя: враги, уровни, сила голого мага, арена и материалы.")]
        [SerializeField] private BattleConfig _config;

        [Tooltip("Дерево прокачки и плата за попытку.")]
        [SerializeField] private ProgressionConfig _progression;

        [Tooltip("Документ UI Toolkit, на котором строятся все экраны.")]
        [SerializeField] private UIDocument _hudDocument;

        [Tooltip("Стили экранов: бой, общие кнопки dev-панели (CrowdStandHud.uss), мета.")]
        [SerializeField] private StyleSheet[] _hudStyles = Array.Empty<StyleSheet>();

        protected override void Configure(IContainerBuilder builder)
        {
            if (_config == null) throw new InvalidOperationException($"{name}: battle config is not assigned.");
            if (_progression == null) throw new InvalidOperationException($"{name}: progression config is not assigned.");
            if (_hudDocument == null) throw new InvalidOperationException($"{name}: UI document is not assigned.");
            if (_hudStyles == null || _hudStyles.Length == 0) throw new InvalidOperationException($"{name}: UI style sheets are not assigned.");
            foreach (StyleSheet sheet in _hudStyles)
            {
                if (sheet == null) throw new InvalidOperationException($"{name}: a UI style sheet slot is empty.");
            }

            builder.RegisterInstance(_config);
            builder.RegisterInstance(_progression);
            builder.RegisterComponent(_hudDocument);
            builder.RegisterInstance<IReadOnlyList<StyleSheet>>(_hudStyles);

            builder.RegisterInstance(new ProfileStore(GameDataPath.Saves, Application.version));
            builder.RegisterInstance(new SettingsStore(GameDataPath.Local, Application.version));
            builder.Register<ProfileState>(Lifetime.Singleton);
            builder.Register<Progression>(Lifetime.Singleton);
            builder.Register<SettingsApplier>(Lifetime.Singleton);

            builder.Register<BattleText>(Lifetime.Singleton);
            builder.Register<MetaText>(Lifetime.Singleton);
            builder.Register<BattleHud>(Lifetime.Singleton);
            builder.Register<MenuScreen>(Lifetime.Singleton);
            builder.Register<SettingsScreen>(Lifetime.Singleton);
            builder.Register<TreeScreen>(Lifetime.Singleton);
            builder.Register<ResultsScreen>(Lifetime.Singleton);
            builder.Register<DevPanel>(Lifetime.Singleton);
            builder.RegisterEntryPoint<BattleLoop>().AsSelf();
            builder.RegisterEntryPoint<GameModeMachine>();
        }
    }
}
