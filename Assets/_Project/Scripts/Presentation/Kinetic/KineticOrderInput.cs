using System;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Последний ПКМ для показа: где, сколько секунд назад и принял ли его герой.</summary>
    public readonly struct OrderClick
    {
        public OrderClick(float2 point, float age, bool accepted)
        {
            Point = point;
            Age = age;
            Accepted = accepted;
        }

        public float2 Point { get; }

        /// <summary>Секунд реального времени с клика.</summary>
        public float Age { get; }

        /// <summary>Принят ли приказ; нет — он был на откате и клик пропал.</summary>
        public bool Accepted { get; }
    }

    /// <summary>ПКМ по арене → приказ героя: идти в точку или к врагу под курсором. Общий у стенда и игры.</summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-25/4–/6. Откат держит сим (<see cref="KineticSim.TryOrder"/>), а не ввод: ему
    /// подчинится и ИИ ленивого режима. Клик на откате пропадает, а не ждёт в очереди: отложенный приказ сработал бы
    /// через секунды в другой обстановке. Пропавший клик показывается отказом на земле — <see cref="Click"/>.
    /// </remarks>
    public sealed class KineticOrderInput : IDisposable
    {
        /// <summary>Сколько секунд показ держит отметку клика.</summary>
        public const float ClickShowSeconds = 0.4f;

        private readonly InputAction _order;
        private bool _pressed;
        private OrderClick? _click;

        public KineticOrderInput()
        {
            _order = new InputAction("Order", InputActionType.Button, "<Mouse>/rightButton");
            _order.started += _ => _pressed = true;
            _order.Enable();
        }

        /// <summary>Отметка последнего клика, пока показ её держит; иначе пусто.</summary>
        public OrderClick? Click => _click;

        /// <summary>Забывает клики, пришедшие до этого кадра: новый бой не стартует с чужим приказом.</summary>
        public void Reset()
        {
            _pressed = false;
            _click = null;
        }

        /// <summary>
        /// Разбирает клик кадра. Пока бой не идёт (<paramref name="live"/> ложно) и над HUD
        /// (<paramref name="pointerOverHud"/>) ПКМ не приказывает. <paramref name="realDt"/> старит отметку клика.
        /// </summary>
        public void Read(KineticSim sim, bool live, Camera camera, bool pointerOverHud, float realDt)
        {
            if (_click.HasValue)
            {
                OrderClick click = _click.Value;
                float age = click.Age + realDt;
                _click = age < ClickShowSeconds ? new OrderClick(click.Point, age, click.Accepted) : (OrderClick?)null;
            }

            bool pressed = _pressed;
            _pressed = false;
            if (!pressed || !live || pointerOverHud || !KineticCastInput.TryCursorOnGround(camera, out float2 point)) return;

            _click = new OrderClick(point, 0f, sim.TryOrder(point));
        }

        public void Dispose() => _order?.Dispose();
    }
}
