using System;
using ShapesBattler.Content;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Постобработка боя кинетика: Bloom под золото героя, вспышка краёв экрана при ранении и выцветание кадра на
    /// поражении. Один глобальный Volume, собранный в коде, — общий у стенда и игры.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-27/1. Volume собирается здесь, а не лежит в сцене: стенд и игра получают одинаковый
    /// кадр без правки двух сцен, а вспышку и выцветание показ двигает каждый кадр. Приоритет выше сценового профиля,
    /// поэтому числа Bloom боя живут в одном месте — настройках веса ударов.
    /// </remarks>
    public sealed class KineticPost : IDisposable
    {
        private const float Priority = 50f;

        /// <summary>Сила виньетки при вспышке 1.</summary>
        private const float EdgeIntensity = 0.42f;

        /// <summary>Насыщенность выцветшего кадра, −100..0.</summary>
        private const float FadedSaturation = -85f;

        private readonly GameObject _host;
        private readonly VolumeProfile _profile;
        private readonly Vignette _vignette;
        private readonly ColorAdjustments _colors;

        public KineticPost(Camera camera, KineticJuiceSettings settings, Color edgeColor)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));

            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "KineticPost";
            Bloom bloom = _profile.Add<Bloom>(true);
            bloom.intensity.Override(settings.BloomIntensity);
            bloom.threshold.Override(settings.BloomThreshold);
            bloom.scatter.Override(0.65f);

            _vignette = _profile.Add<Vignette>(true);
            _vignette.color.Override(edgeColor);
            _vignette.intensity.Override(0f);
            _vignette.smoothness.Override(0.55f);

            _colors = _profile.Add<ColorAdjustments>(true);
            _colors.saturation.Override(0f);

            _host = new GameObject("KineticPost");
            var volume = _host.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = Priority;
            volume.sharedProfile = _profile;
        }

        /// <summary>Ставит вспышку краёв <paramref name="edge"/> и выцветание <paramref name="fade"/>, оба 0..1.</summary>
        public void Show(float edge, float fade)
        {
            _vignette.intensity.value = edge * EdgeIntensity;
            _colors.saturation.value = fade * FadedSaturation;
        }

        public void Dispose()
        {
            if (_host != null) Object.Destroy(_host);
            if (_profile != null) Object.Destroy(_profile);
        }
    }
}
