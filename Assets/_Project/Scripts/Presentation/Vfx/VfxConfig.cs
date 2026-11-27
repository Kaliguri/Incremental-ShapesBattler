using System;
using UnityEngine;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// Числа всплывающих цифр боя: окно и клетка слияния, жизнь, подъём, потолок. Ничего отсюда не влияет на исход боя.
    /// </summary>
    /// <remarks>
    /// Замысел — карточка <c>gdd/70-gamefeel-art/style.md</c>: «цифры агрегируются и ограничиваются числом за кадр».
    /// VFX мага (свечение, разлёт на кубики, камера по уровню) ушли вместе с магом в фазе 8: эффекты кинетика — фигуры
    /// из фигур (ГД-решения 2026-11-23/10, 2026-11-27/1), их числа живут в теме и конфиге стенда.
    /// </remarks>
    [CreateAssetMenu(fileName = "VfxConfig", menuName = "ShapesBattler/Vfx Config")]
    public sealed class VfxConfig : ScriptableObject
    {
        [Header("Numbers")]
        [Tooltip("За сколько секунд копится золото в одну цифру.")]
        [SerializeField] private float _numberWindow = 0.25f;

        [Tooltip("Сторона клетки арены, золото которой сливается в одну цифру, в метрах.")]
        [SerializeField] private float _numberCell = 3f;

        [Tooltip("Сколько секунд цифра всплывает и гаснет.")]
        [SerializeField] private float _numberLife = 0.9f;

        [Tooltip("На сколько метров цифра поднимается за жизнь.")]
        [SerializeField] private float _numberRise = 1.2f;

        [Tooltip("Наибольшее число цифр на экране разом.")]
        [SerializeField] private int _maxNumbers = 40;

        [Tooltip("Сколько смертей за кадр встаёт над точкой гибели метками «×N» (ГД-решение 2026-11-27/1).")]
        [SerializeField] private int _multiKill = 12;

        public float NumberWindow => _numberWindow;
        public float NumberCell => _numberCell;
        public float NumberLife => _numberLife;
        public float NumberRise => _numberRise;
        public int MaxNumbers => _maxNumbers;
        public int MultiKill => _multiKill;

        /// <summary>Бросает, если из чисел не собираются цифры.</summary>
        public void Validate()
        {
            if (_multiKill <= 1) throw new InvalidOperationException($"{name}: multi-kill threshold must be above one.");
            if (_maxNumbers <= 0) throw new InvalidOperationException($"{name}: number cap must be positive.");
            if (!(_numberLife > 0f && _numberWindow > 0f && _numberCell > 0f)) throw new InvalidOperationException($"{name}: number window, cell and life must be positive.");
        }
    }
}
