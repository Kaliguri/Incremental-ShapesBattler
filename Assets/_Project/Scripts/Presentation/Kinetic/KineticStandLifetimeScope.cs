using System;
using ShapesBattler.Content;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Корень DI сцены стенда кинетика: конфиг, панель, камера и такт стенда.
    /// </summary>
    public sealed class KineticStandLifetimeScope : LifetimeScope
    {
        [Tooltip("Конфиг стенда: армия, физика, герой, тема.")]
        [SerializeField] private KineticStandConfig _config;

        [Tooltip("Документ UI Toolkit, на котором строится панель стенда.")]
        [SerializeField] private UIDocument _hudDocument;

        [Tooltip("Стили панели стенда.")]
        [SerializeField] private StyleSheet _hudStyle;

        [Tooltip("Камера сцены: в неё смотрит курсор прицела.")]
        [SerializeField] private Camera _camera;

        [Tooltip("Follow виртуальной камеры: её смещение — зум стенда.")]
        [SerializeField] private CinemachineFollow _cameraFollow;

        [Tooltip("Якорь, за которым идёт виртуальная камера: лооп ведёт его за героем.")]
        [SerializeField] private Transform _cameraAnchor;

        [Tooltip("Пол арены: цвет и размер задаёт лооп по теме и армии.")]
        [SerializeField] private Renderer _floor;

        protected override void Configure(IContainerBuilder builder)
        {
            if (_config == null) throw new InvalidOperationException($"{name}: kinetic stand config is not assigned.");
            if (_hudDocument == null) throw new InvalidOperationException($"{name}: HUD document is not assigned.");
            if (_hudStyle == null) throw new InvalidOperationException($"{name}: HUD style sheet is not assigned.");

            builder.RegisterInstance(_config);
            builder.RegisterComponent(_hudDocument);
            builder.RegisterInstance(_hudStyle);
            builder.RegisterInstance(new KineticScene(_camera, _cameraFollow, _cameraAnchor, _floor));
            builder.Register<KineticStandHud>(Lifetime.Singleton);
            builder.RegisterEntryPoint<KineticStandLoop>();
        }
    }
}
