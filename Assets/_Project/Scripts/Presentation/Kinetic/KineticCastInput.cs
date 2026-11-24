using System;
using ShapesBattler.Meta.Save;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Хоткеи навыков <c>1–4</c> → касты в точку под курсором по выбранному режиму выпуска. Общий у стенда и игры.
    /// </summary>
    /// <remarks>
    /// Режимы — ГД-решение 2026-11-23/19: по отпусканию клавиши (основной), по нажатию и классика «клавиша, затем ЛКМ»;
    /// цель — по курсору (ГД-решение 2026-11-23/12). Режим берётся из настроек (<see cref="CastMode"/>): одно и то же
    /// перечисление у стенда, игры и файла настроек.
    ///
    /// Esc здесь не слушается: у стенда он отменяет взведённый навык, а в игре сначала отменяет, а потом открывает
    /// паузу — решает владелец клавиши через <see cref="CancelArmed"/>.
    /// </remarks>
    public sealed class KineticCastInput : IDisposable
    {
        /// <summary>Куда бьёт навык, если курсор смотрит мимо земли: на столько метров перед героем.</summary>
        private const float FallbackAim = 4f;

        private readonly InputAction[] _keys = new InputAction[KineticSkillRules.Count];
        private readonly bool[] _down = new bool[KineticSkillRules.Count];
        private readonly bool[] _up = new bool[KineticSkillRules.Count];
        private readonly InputAction _confirm;
        private bool _confirmPressed;

        public KineticCastInput()
        {
            for (int i = 0; i < _keys.Length; i++)
            {
                int slot = i;
                var action = new InputAction($"Skill{i + 1}", InputActionType.Button, $"<Keyboard>/{i + 1}");
                action.started += _ => _down[slot] = true;
                action.canceled += _ => _up[slot] = true;
                action.Enable();
                _keys[i] = action;
            }

            _confirm = new InputAction("CastConfirm", InputActionType.Button, "<Mouse>/leftButton");
            _confirm.started += _ => _confirmPressed = true;
            _confirm.Enable();
        }

        /// <summary>Режим выпуска.</summary>
        public CastMode Mode { get; private set; }

        /// <summary>Взведённый навык (держится клавиша или ждёт ЛКМ); −1 — нет.</summary>
        public int Armed { get; private set; } = -1;

        /// <summary>Меняет режим; взведённый навык сбрасывается.</summary>
        public void SetMode(CastMode mode)
        {
            Mode = mode;
            Armed = -1;
        }

        /// <summary>Снимает взведённый навык. Возвращает, был ли он: тогда Esc ничего больше не делает.</summary>
        public bool CancelArmed()
        {
            bool had = Armed >= 0;
            Armed = -1;
            return had;
        }

        /// <summary>Забывает нажатия, пришедшие до этого кадра: новый бой не стартует с чужим кастом.</summary>
        public void Reset()
        {
            Armed = -1;
            _confirmPressed = false;
            for (int i = 0; i < _down.Length; i++) _down[i] = _up[i] = false;
        }

        /// <summary>
        /// Разбирает нажатия кадра. Пока бой не идёт (<paramref name="live"/> ложно), навыки не работают и взведённый
        /// сбрасывается. <paramref name="pointerOverHud"/> — ЛКМ по HUD не выпускает классический каст.
        /// </summary>
        public void Read(KineticSim sim, bool live, Camera camera, bool pointerOverHud)
        {
            float2 aim = sim.Hero.Position + sim.Hero.Facing * FallbackAim;
            if (live && TryCursorOnGround(camera, out float2 cursor)) aim = cursor;

            for (int i = 0; i < _keys.Length; i++)
            {
                bool down = _down[i];
                bool up = _up[i];
                _down[i] = _up[i] = false;
                if (!live) continue;

                switch (Mode)
                {
                    case CastMode.OnPress:
                        if (down) sim.TryCast((KineticSkill)i, aim);
                        break;

                    case CastMode.OnRelease:
                        if (down) Armed = i;
                        if (up && Armed == i)
                        {
                            sim.TryCast((KineticSkill)i, aim);
                            Armed = -1;
                        }

                        break;

                    case CastMode.KeyThenClick:
                        if (down) Armed = Armed == i ? -1 : i;
                        break;
                }
            }

            bool confirm = _confirmPressed;
            _confirmPressed = false;
            if (!live)
            {
                Armed = -1;
                return;
            }

            if (Mode == CastMode.KeyThenClick && confirm && Armed >= 0 && !pointerOverHud)
            {
                sim.TryCast((KineticSkill)Armed, aim);
                Armed = -1;
            }
        }

        /// <summary>Точка арены под курсором; ложь, если курсор смотрит мимо земли.</summary>
        public static bool TryCursorOnGround(Camera camera, out float2 point)
        {
            point = float2.zero;
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;

            Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if (ray.direction.y > -1e-4f) return false;

            float distance = -ray.origin.y / ray.direction.y;
            Vector3 hit = ray.origin + ray.direction * distance;
            point = new float2(hit.x, hit.z);
            return true;
        }

        public void Dispose()
        {
            foreach (InputAction action in _keys) action?.Dispose();
            _confirm?.Dispose();
        }
    }
}
