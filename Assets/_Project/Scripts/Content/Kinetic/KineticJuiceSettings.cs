using System;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Числа веса ударов боя кинетика: тряска камеры, хит-стоп, вспышка краёв экрана, замедление финала, свечение кадра.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-27/1: тряска и хит-стоп только на тяжёлом (ранение героя, Обрушить, Разрушение,
    /// Разрез мщения, разбитый щит, массовые смерти), чтобы на толпе в тысячи тел кадр не дрожал постоянно.
    /// «Травма» — запас тряски 0..1: удары её копят, время гасит, а сдвиг камеры растёт как её квадрат — мелкие удары
    /// почти не видны, крупные бьют заметно.
    /// </remarks>
    [Serializable]
    public sealed class KineticJuiceSettings
    {
        [Header("Shake")]
        [Tooltip("Сдвиг камеры при травме 1, доля расстояния камеры до якоря: тряска одинаково видна на любом зуме.")]
        [SerializeField] private float _shakeShare = 0.012f;

        [Tooltip("Сколько травмы гаснет за секунду реального времени.")]
        [SerializeField] private float _traumaDecay = 1.6f;

        [Tooltip("Частота дрожи камеры, Гц.")]
        [SerializeField] private float _shakeFrequency = 22f;

        [Tooltip("Травма от удара по герою (снаряд или тело).")]
        [SerializeField] private float _heroHitTrauma = 0.3f;

        [Tooltip("Травма от тяжёлого навыка: Обрушить, Разрушение, Разрез мщения.")]
        [SerializeField] private float _heavyTrauma = 0.55f;

        [Tooltip("Травма от разбитого щита врага.")]
        [SerializeField] private float _shieldTrauma = 0.15f;

        [Tooltip("Сколько смертей за кадр считается массовой смертью.")]
        [SerializeField] private int _massKill = 25;

        [Tooltip("Травма от массовой смерти.")]
        [SerializeField] private float _massKillTrauma = 0.25f;

        [Header("Hit-stop")]
        [Tooltip("Стоп-кадр тяжёлого навыка, с реального времени: сим не шагает, эффекты стоят.")]
        [SerializeField] private float _heavyStop = 0.07f;

        [Tooltip("Стоп-кадр разбитого щита, с.")]
        [SerializeField] private float _shieldStop = 0.04f;

        [Tooltip("Сколько секунд после стоп-кадра новый не начинается: щиты бьются пачками, и цепочка стопов съела бы темп.")]
        [SerializeField] private float _stopCooldown = 0.5f;

        [Header("Screen edge")]
        [Tooltip("Сила вспышки краёв экрана при ударе по герою, 0..1.")]
        [SerializeField] private float _hitEdge = 0.45f;

        [Tooltip("Ниже этой доли HP края экрана пульсируют постоянно.")]
        [Range(0f, 1f)] [SerializeField] private float _lowHpShare = 0.35f;

        [Tooltip("Сколько силы вспышки краёв гаснет за секунду.")]
        [SerializeField] private float _edgeDecay = 2.5f;

        [Header("Finale")]
        [Tooltip("Темп времени в замедлении финала: доля обычного.")]
        [Range(0.05f, 1f)] [SerializeField] private float _finaleTimeScale = 0.25f;

        [Tooltip("Сколько секунд реального времени длится замедление финала, прежде чем темп вернётся.")]
        [SerializeField] private float _finaleSeconds = 1.2f;

        [Header("Post")]
        [Tooltip("Сила Bloom боя: светится только то, что ярче единицы, — золото героя в варианте со свечением.")]
        [SerializeField] private float _bloomIntensity = 1.1f;

        [Tooltip("Порог Bloom.")]
        [SerializeField] private float _bloomThreshold = 1f;

        public float ShakeShare => _shakeShare;
        public float TraumaDecay => _traumaDecay;
        public float ShakeFrequency => _shakeFrequency;
        public float HeroHitTrauma => _heroHitTrauma;
        public float HeavyTrauma => _heavyTrauma;
        public float ShieldTrauma => _shieldTrauma;
        public int MassKill => _massKill;
        public float MassKillTrauma => _massKillTrauma;
        public float HeavyStop => _heavyStop;
        public float ShieldStop => _shieldStop;
        public float StopCooldown => _stopCooldown;
        public float HitEdge => _hitEdge;
        public float LowHpShare => _lowHpShare;
        public float EdgeDecay => _edgeDecay;
        public float FinaleTimeScale => _finaleTimeScale;
        public float FinaleSeconds => _finaleSeconds;
        public float BloomIntensity => _bloomIntensity;
        public float BloomThreshold => _bloomThreshold;

        /// <summary>Бросает, если числа сломаны.</summary>
        public void Validate()
        {
            if (!(_shakeShare >= 0f) || !(_traumaDecay > 0f) || !(_shakeFrequency > 0f))
                throw new InvalidOperationException("Juice: broken shake settings.");
            if (_massKill <= 0) throw new InvalidOperationException("Juice: mass kill must be positive.");
            if (!(_heavyStop >= 0f) || !(_shieldStop >= 0f) || !(_stopCooldown >= 0f))
                throw new InvalidOperationException("Juice: broken hit-stop settings.");
            if (!(_edgeDecay > 0f)) throw new InvalidOperationException("Juice: edge decay must be positive.");
            if (!(_finaleSeconds > 0f)) throw new InvalidOperationException("Juice: finale must last.");
            if (!(_bloomIntensity >= 0f) || !(_bloomThreshold >= 0f)) throw new InvalidOperationException("Juice: broken bloom.");
        }
    }
}
