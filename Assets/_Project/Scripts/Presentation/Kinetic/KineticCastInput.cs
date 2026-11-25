using System;
using ShapesBattler.Meta.Save;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Клавиши двенадцати слотов → касты в точку под курсором по форме активки и режиму выпуска. Общий у стенда и игры.
    /// </summary>
    /// <remarks>
    /// Режимы — ГД-решение 2026-11-23/19: по отпусканию клавиши (основной), по нажатию и классика «клавиша, затем ЛКМ»;
    /// цель — по курсору (ГД-решение 2026-11-23/12). Режим касается только мгновенных активок: зарядка, удержание и
    /// вектор (ГД-решение 2026-11-26/1) живут в самой клавише — нажал, держишь, отпустил — в любом режиме. Иначе
    /// «клавиша + ЛКМ» отнимала бы у них то, ради чего они придуманы.
    ///
    /// Зарядка меряется реальным временем, а окно рекаста Волны ведётся им же через <see cref="KineticSim.PassRealTime"/>:
    /// на x2/x3 рука успевает так же.
    ///
    /// Esc здесь не слушается: у стенда он отменяет взведённый навык, а в игре сначала отменяет, а потом открывает
    /// паузу — решает владелец клавиши через <see cref="CancelArmed"/>.
    /// </remarks>
    public sealed class KineticCastInput : IDisposable
    {
        /// <summary>Куда бьёт навык, если курсор смотрит мимо земли: на столько метров перед героем.</summary>
        private const float FallbackAim = 4f;

        private readonly InputAction[] _keys = new InputAction[KineticSlots.Count];
        private readonly bool[] _down = new bool[KineticSlots.Count];
        private readonly bool[] _up = new bool[KineticSlots.Count];
        private readonly float[] _pressedAt = new float[KineticSlots.Count];
        private readonly float2[] _anchor = new float2[KineticSlots.Count];
        private readonly bool[] _holding = new bool[KineticSlots.Count];
        private readonly InputAction _confirm;
        private bool _confirmPressed;
        private int _waitingClick = -1;

        public KineticCastInput()
        {
            for (int i = 0; i < _keys.Length; i++)
            {
                int slot = i;
                var action = new InputAction($"Skill{KineticSlots.Keys[i]}", InputActionType.Button, KineticSlots.Bindings[i]);
                action.started += _ => _down[slot] = true;
                action.canceled += _ => _up[slot] = true;
                action.Enable();
                _keys[i] = action;
                _pressedAt[i] = -1f;
            }

            _confirm = new InputAction("CastConfirm", InputActionType.Button, "<Mouse>/leftButton");
            _confirm.started += _ => _confirmPressed = true;
            _confirm.Enable();
        }

        /// <summary>Режим выпуска.</summary>
        public CastMode Mode { get; private set; }

        /// <summary>Слот, чей прицел рисовать (держится клавиша или ждёт ЛКМ); −1 — нет.</summary>
        public int Armed { get; private set; } = -1;

        /// <summary>Доля зарядки взведённого слота, 0..1; у незаряжаемых — ноль.</summary>
        public float Charge { get; private set; }

        /// <summary>Начало вектора у взведённого Сдвига; null — вектор не тянется.</summary>
        public float2? VectorFrom { get; private set; }

        /// <summary>Меняет режим; взведённый навык сбрасывается.</summary>
        public void SetMode(CastMode mode)
        {
            Mode = mode;
            Armed = -1;
            _waitingClick = -1;
        }

        /// <summary>Снимает взведённый навык. Возвращает, был ли он: тогда Esc ничего больше не делает.</summary>
        public bool CancelArmed()
        {
            bool had = Armed >= 0;
            Armed = -1;
            _waitingClick = -1;
            VectorFrom = null;
            Charge = 0f;
            for (int i = 0; i < _pressedAt.Length; i++) _pressedAt[i] = -1f;
            return had;
        }

        /// <summary>Забывает нажатия, пришедшие до этого кадра: новый бой не стартует с чужим кастом.</summary>
        public void Reset()
        {
            CancelArmed();
            _confirmPressed = false;
            for (int i = 0; i < _down.Length; i++)
            {
                _down[i] = _up[i] = false;
                _holding[i] = false;
            }
        }

        /// <summary>
        /// Разбирает нажатия кадра. Пока бой не идёт (<paramref name="live"/> ложно), навыки не работают, взведённое
        /// сбрасывается, а удержания отпускаются. <paramref name="pointerOverHud"/> — ЛКМ по HUD не выпускает
        /// классический каст.
        /// </summary>
        public void Read(KineticSim sim, bool live, Camera camera, bool pointerOverHud)
        {
            float2 aim = sim.Hero.Position + sim.Hero.Facing * FallbackAim;
            if (live && TryCursorOnGround(camera, out float2 cursor)) aim = cursor;

            float now = Time.unscaledTime;
            if (live)
            {
                sim.SetAim(aim);
                sim.PassRealTime(Time.unscaledDeltaTime);
            }

            for (int slot = 0; slot < _keys.Length; slot++)
            {
                bool down = _down[slot];
                bool up = _up[slot];
                _down[slot] = _up[slot] = false;
                if (!KineticSlots.TryGetSkill(slot, out KineticSkill skill)) continue;

                if (!live)
                {
                    if (_holding[slot]) sim.EndHold(skill);
                    _holding[slot] = false;
                    _pressedAt[slot] = -1f;
                    continue;
                }

                switch (KineticSkillRules.FormOf(skill))
                {
                    case KineticSkillForm.Instant:
                        ReadInstant(sim, slot, skill, aim, down, up);
                        break;

                    case KineticSkillForm.Charge:
                        if (down)
                        {
                            _pressedAt[slot] = now;
                            Armed = slot;
                        }

                        if (up && _pressedAt[slot] >= 0f)
                        {
                            float power = (now - _pressedAt[slot]) / sim.Rules.Skills.ChargeSeconds;
                            sim.TryCast(skill, aim, power);
                            Disarm(slot);
                        }

                        break;

                    case KineticSkillForm.Hold:
                        if (down)
                        {
                            // Волна в окне рекаста не начинает удержание: нажатие уходит во вторую ступень — толчок.
                            _holding[slot] = sim.TryBeginHold(skill, aim);
                            if (!_holding[slot]) sim.TryCast(skill, aim);
                            else Armed = slot;
                        }

                        if (up && _holding[slot])
                        {
                            sim.EndHold(skill);
                            _holding[slot] = false;
                            Disarm(slot);
                        }

                        break;

                    case KineticSkillForm.Vector:
                        if (down)
                        {
                            _pressedAt[slot] = now;
                            _anchor[slot] = aim;
                            Armed = slot;
                        }

                        if (up && _pressedAt[slot] >= 0f)
                        {
                            sim.TryCast(skill, aim, 0f, _anchor[slot]);
                            Disarm(slot);
                        }

                        break;

                    default:
                        throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
                }
            }

            bool confirm = _confirmPressed;
            _confirmPressed = false;
            if (!live)
            {
                CancelArmed();
                return;
            }

            if (Mode == CastMode.KeyThenClick && confirm && _waitingClick >= 0 && !pointerOverHud
                && KineticSlots.TryGetSkill(_waitingClick, out KineticSkill waiting))
            {
                sim.TryCast(waiting, aim);
                Disarm(_waitingClick);
            }

            Charge = 0f;
            VectorFrom = null;
            if (Armed < 0 || !KineticSlots.TryGetSkill(Armed, out KineticSkill armed)) return;

            KineticSkillForm form = KineticSkillRules.FormOf(armed);
            if (form == KineticSkillForm.Charge && _pressedAt[Armed] >= 0f)
                Charge = math.saturate((now - _pressedAt[Armed]) / sim.Rules.Skills.ChargeSeconds);
            else if (form == KineticSkillForm.Vector && _pressedAt[Armed] >= 0f)
                VectorFrom = _anchor[Armed];
        }

        private void ReadInstant(KineticSim sim, int slot, KineticSkill skill, float2 aim, bool down, bool up)
        {
            switch (Mode)
            {
                case CastMode.OnPress:
                    if (down) sim.TryCast(skill, aim);
                    break;

                case CastMode.OnRelease:
                    if (down) Armed = slot;
                    if (up && Armed == slot)
                    {
                        sim.TryCast(skill, aim);
                        Armed = -1;
                    }

                    break;

                case CastMode.KeyThenClick:
                    if (!down) break;

                    _waitingClick = _waitingClick == slot ? -1 : slot;
                    Armed = _waitingClick;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);
            }
        }

        private void Disarm(int slot)
        {
            _pressedAt[slot] = -1f;
            if (_waitingClick == slot) _waitingClick = -1;
            if (Armed == slot) Armed = -1;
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
