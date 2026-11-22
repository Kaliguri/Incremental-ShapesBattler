using System;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Stand
{
    /// <summary>
    /// Корень DI сцены стенда массовки: конфиг, панель и такт стенда.
    /// </summary>
    public sealed class CrowdStandLifetimeScope : LifetimeScope
    {
        [Tooltip("Конфиг стенда: числа толпы, сетка и материал фигуры.")]
        [SerializeField] private CrowdStandConfig _config;

        [Tooltip("Документ UI Toolkit, на котором строится панель стенда.")]
        [SerializeField] private UIDocument _hudDocument;

        [Tooltip("Стили панели стенда.")]
        [SerializeField] private StyleSheet _hudStyle;

        protected override void Configure(IContainerBuilder builder)
        {
            if (_config == null) throw new InvalidOperationException($"{name}: crowd stand config is not assigned.");
            if (_hudDocument == null) throw new InvalidOperationException($"{name}: HUD document is not assigned.");
            if (_hudStyle == null) throw new InvalidOperationException($"{name}: HUD style sheet is not assigned.");

            builder.RegisterInstance(_config);
            builder.RegisterComponent(_hudDocument);
            builder.RegisterInstance(_hudStyle);
            builder.Register<CrowdStandHud>(Lifetime.Singleton);
            builder.RegisterEntryPoint<CrowdStandLoop>();
        }
    }
}
