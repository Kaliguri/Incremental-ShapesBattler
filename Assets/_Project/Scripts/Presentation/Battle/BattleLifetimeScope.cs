using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// Корень DI сцены боя: конфиг, тексты, HUD и такт боя.
    /// </summary>
    public sealed class BattleLifetimeScope : LifetimeScope
    {
        [Tooltip("Конфиг боя: враги, уровни, сила мага, арена и материалы.")]
        [SerializeField] private BattleConfig _config;

        [Tooltip("Документ UI Toolkit, на котором строится экран боя.")]
        [SerializeField] private UIDocument _hudDocument;

        [Tooltip("Стили экрана боя и общие стили dev-панели (CrowdStandHud.uss).")]
        [SerializeField] private StyleSheet[] _hudStyles = Array.Empty<StyleSheet>();

        protected override void Configure(IContainerBuilder builder)
        {
            if (_config == null) throw new InvalidOperationException($"{name}: battle config is not assigned.");
            if (_hudDocument == null) throw new InvalidOperationException($"{name}: HUD document is not assigned.");
            if (_hudStyles == null || _hudStyles.Length == 0) throw new InvalidOperationException($"{name}: HUD style sheets are not assigned.");
            foreach (StyleSheet sheet in _hudStyles)
            {
                if (sheet == null) throw new InvalidOperationException($"{name}: a HUD style sheet slot is empty.");
            }

            builder.RegisterInstance(_config);
            builder.RegisterComponent(_hudDocument);
            builder.RegisterInstance<IReadOnlyList<StyleSheet>>(_hudStyles);
            builder.Register<BattleText>(Lifetime.Singleton);
            builder.Register<BattleHud>(Lifetime.Singleton);
            builder.RegisterEntryPoint<BattleLoop>();
        }
    }
}
