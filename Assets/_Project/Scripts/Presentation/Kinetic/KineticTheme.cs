using System;
using UnityEngine;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Цвета мира боя кинетика: земля, герой, ступени врагов, снаряды и эффекты. Одна тема — один ассет: тёмную и
    /// светлую переключают подменой ассета, а не правкой кода.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-23/7 (тёмная тема основная), /8 (четыре ступени HP разными цветами, читаемыми на
    /// тёмном) и /10 (цвета героя, врагов и эффектов настраиваемые). Эффекты — фигуры без свечения (вариант «А»
    /// мокапа <c>gdd/70-gamefeel-art/mockups/look-v1.html</c>), поэтому читаемость героя держат цвет и силуэт, а
    /// не Bloom.
    /// </remarks>
    [CreateAssetMenu(fileName = "KineticTheme", menuName = "ShapesBattler/Dev/Kinetic Theme")]
    public sealed class KineticTheme : ScriptableObject
    {
        [Header("World")]
        [Tooltip("Цвет фона камеры за краем арены.")]
        [SerializeField] private Color _background = new Color(0.169f, 0.165f, 0.157f);

        [Tooltip("Цвет земли арены.")]
        [SerializeField] private Color _ground = new Color(0.169f, 0.165f, 0.157f);

        [Tooltip("Цвет теней на фигурах: тонирует, а не гасит в чёрный.")]
        [SerializeField] private Color _shadowTint = new Color(0.32f, 0.3f, 0.38f);

        [Tooltip("Цвет рассеянного света сцены.")]
        [SerializeField] private Color _ambient = new Color(0.36f, 0.35f, 0.4f);

        [Header("Hero")]
        [Tooltip("Основной цвет героя: тело, его удары и эффекты навыков.")]
        [SerializeField] private Color _hero = new Color(0.239f, 0.561f, 0.91f);

        [Tooltip("Второй цвет эффектов героя: светлые акценты.")]
        [SerializeField] private Color _heroAccent = new Color(0.957f, 0.945f, 0.918f);

        [Header("Enemies")]
        [Tooltip("Цвет каждой ступени HP врагов, от младшей к старшей. По умолчанию — палитра «heat» мокапа look-v1.")]
        [SerializeField] private Color[] _tiers =
        {
            new Color(0.898f, 0.282f, 0.302f),
            new Color(0.949f, 0.529f, 0.227f),
            new Color(0.941f, 0.769f, 0.259f),
            new Color(0.694f, 0.357f, 0.878f),
        };

        [Tooltip("Цвет вражеских снарядов.")]
        [SerializeField] private Color _enemyShot = new Color(1f, 0.42f, 0.3f);

        [Tooltip("Цвет метки верха — точки на верхней грани врага: на эту грань он переворачивается, чтобы встать. Тёмная: читается, но не бросается.")]
        [SerializeField] private Color _marker = new Color(0.16f, 0.15f, 0.14f);

        [Tooltip("Цвет трупов: к нему тело блёкнет, пока тает.")]
        [SerializeField] private Color _corpse = new Color(0.3f, 0.27f, 0.25f);

        public Color Background => _background;
        public Color Ground => _ground;
        public Color ShadowTint => _shadowTint;
        public Color Ambient => _ambient;
        public Color Hero => _hero;
        public Color HeroAccent => _heroAccent;
        public Color EnemyShot => _enemyShot;
        public Color Corpse => _corpse;
        public Color Marker => _marker;

        /// <summary>Сколько ступеней задано.</summary>
        public int TierCount => _tiers?.Length ?? 0;

        /// <summary>Цвет ступени HP.</summary>
        public Color Tier(int tier) => _tiers[tier];

        /// <summary>Бросает, если тема собрана неверно.</summary>
        public void Validate(int tiersNeeded)
        {
            if (TierCount < tiersNeeded)
                throw new InvalidOperationException($"{name}: theme has {TierCount} tier colors, {tiersNeeded} needed.");
        }
    }
}
