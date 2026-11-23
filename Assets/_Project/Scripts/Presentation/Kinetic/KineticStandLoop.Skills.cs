using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShapesBattler.Presentation.Kinetic
{
    public sealed partial class KineticStandLoop
    {
        /// <summary>Сколько кубиков в воронке торнадо.</summary>
        private const int VortexCubes = 220;

        private static readonly SkillSlotView[] SkillSlots =
        {
            new SkillSlotView("Wind Fist", "1 / Q"),
            new SkillSlotView("Vortex", "2 / W"),
            new SkillSlotView("Wind Flow", "3 / E"),
            new SkillSlotView("Telekinesis", "4 / R"),
        };

        private static readonly string[][] SkillKeys =
        {
            new[] { "<Keyboard>/1", "<Keyboard>/q" },
            new[] { "<Keyboard>/2", "<Keyboard>/w" },
            new[] { "<Keyboard>/3", "<Keyboard>/e" },
            new[] { "<Keyboard>/4", "<Keyboard>/r" },
        };

        private readonly InputAction[] _skillKeys = new InputAction[KineticSkillRules.Count];
        private readonly bool[] _skillPressed = new bool[KineticSkillRules.Count];
        private float _vortexSpin;

        private void StartSkills()
        {
            for (int i = 0; i < _skillKeys.Length; i++)
            {
                int slot = i;
                var action = new InputAction($"Skill{i + 1}", InputActionType.Button);
                foreach (string key in SkillKeys[i]) action.AddBinding(key);
                action.performed += _ => _skillPressed[slot] = true;
                action.Enable();
                _skillKeys[i] = action;
            }
        }

        /// <summary>Нажатия хоткеев → касты в точку под курсором. До старта боя и на паузе навыки не работают.</summary>
        private void ReadSkillInput()
        {
            bool live = _fightStarted && !_paused;
            float2 aim = _sim.Hero.Position + _sim.Hero.Facing * 4f;
            if (live && TryCursorOnGround(out float2 cursor)) aim = cursor;

            for (int i = 0; i < _skillPressed.Length; i++)
            {
                if (!_skillPressed[i]) continue;

                _skillPressed[i] = false;
                if (live) _sim.TryCast((KineticSkill)i, aim);
            }
        }

        /// <summary>
        /// Эффекты навыков из фигур (ГД-решение 2026-11-23/10, вариант «А»): волна Кулака ветра — полупрозрачный
        /// круг, вихрь — куча крутящихся кубиков, Поток ветра — кольцо-стенка вокруг героя, Телекинез — кольцо,
        /// расходящееся от героя. Плюс откаты на панели.
        /// </summary>
        private void ShowSkills(float alpha, float realDt)
        {
            KineticTheme theme = _config.Theme;
            KineticSkillRules rules = _sim.Rules.Skills;
            float gameDt = _paused ? 0f : realDt * _speed.TickMultiplier();
            _vortexSpin += gameDt;


            NativeArray<WindWave> waves = _sim.Waves;
            for (int i = 0; i < waves.Length; i++)
            {
                WindWave wave = waves[i];
                // Кулак ветра — полупрозрачный брусок, едущий вперёд (ГД-решение 2026-11-23/18): светлое тело, яркое
                // ребро спереди и рваный хвост из кубиков позади.
                float2 center = math.lerp(wave.PreviousCenter, wave.Center, alpha);
                float fade = 1f - 0.6f * wave.Travelled / wave.Range;
                var dir = new Vector3(wave.Direction.x, 0f, wave.Direction.y);
                Quaternion facing = Quaternion.LookRotation(dir);
                var body = new Vector3(center.x, wave.Height * 0.5f, center.y);
                var size = new Vector3(wave.HalfWidth * 2f, wave.Height, wave.HalfLength * 2f);
                _view.FxBoxes.Add(Matrix4x4.TRS(body, facing, size), KineticView.WithAlpha(theme.Hero, 0.28f * fade));
                _view.FxBoxes.Add(Matrix4x4.TRS(body + dir * wave.HalfLength, facing, new Vector3(size.x, size.y, 0.12f)),
                    KineticView.WithAlpha(theme.HeroAccent, 0.75f * fade));
                _view.Discs.Add(Matrix4x4.TRS(new Vector3(center.x, 0.03f, center.y), facing, new Vector3(size.x * 1.1f, 1f, size.z * 1.4f)),
                    KineticView.WithAlpha(theme.Hero, 0.12f * fade));
                for (int k = 0; k < 14; k++)
                {
                    uint hash = math.hash(new uint3(wave.Id, (uint)k, (uint)(wave.Travelled * 4f)));
                    float side = ((hash & 0xFFFF) / 65535f - 0.5f) * size.x;
                    float behind = (((hash >> 16) & 0xFF) / 255f) * size.z * 1.8f + size.z * 0.5f;
                    float up = (((hash >> 24) & 0xFF) / 255f) * size.y;
                    Vector3 right = facing * Vector3.right;
                    Vector3 at = new Vector3(center.x, 0f, center.y) + right * side - dir * behind + Vector3.up * up;
                    _view.Cubes.Add(Matrix4x4.TRS(at, facing, Vector3.one * (0.08f + 0.08f * fade)), k % 2 == 0 ? theme.HeroAccent : theme.Hero);
                }
            }

            NativeArray<Vortex> vortices = _sim.Vortices;
            for (int v = 0; v < vortices.Length; v++) ShowVortex(vortices[v], rules, theme);

            if (_sim.FlowLeft > 0f)
            {
                float2 hero = math.lerp(_sim.Hero.PreviousPosition, _sim.Hero.Position, alpha);
                float flicker = 0.85f + 0.15f * math.sin(_vortexSpin * 18f);
                float diameter = rules.FlowRadius * 2f;
                var at = new Vector3(hero.x, 0.05f, hero.y);
                _view.Discs.Add(Matrix4x4.TRS(at, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.18f));
                _view.Rings.Add(Matrix4x4.TRS(at, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.HeroAccent, 0.9f * flicker));

                // Стенка потока — два яруса кубиков, бегущих вокруг героя на высоте снарядов: видно всё время, пока
                // поток держится.
                for (int i = 0; i < 64; i++)
                {
                    float tier = i % 2;
                    float angle = i * (math.PI * 2f / 64f) + _vortexSpin * (1.6f + tier * 0.6f);
                    math.sincos(angle, out float sin, out float cos);
                    var cube = new Vector3(hero.x + cos * rules.FlowRadius, 0.3f + tier * 0.45f + 0.08f * math.sin(angle * 3f), hero.y + sin * rules.FlowRadius);
                    _view.Cubes.Add(Matrix4x4.TRS(cube, Quaternion.Euler(0f, -math.degrees(angle), 45f), Vector3.one * 0.2f), tier > 0f ? theme.Hero : theme.HeroAccent);
                }
            }

            if (_sim.PulseRadius >= 0f)
            {
                // Сфера Телекинеза — расходящийся круг: полупрозрачная заливка и яркий фронт, который гаснет к краю.
                float radius = math.lerp(_sim.PulsePreviousRadius, _sim.PulseRadius, alpha);
                float t = math.saturate(radius / rules.TelekinesisRadius);
                var at = new Vector3(_sim.PulseCenter.x, 0.03f, _sim.PulseCenter.y);
                var size = new Vector3(radius * 2f, 1f, radius * 2f);
                _view.Discs.Add(Matrix4x4.TRS(at, Quaternion.identity, size), KineticView.WithAlpha(theme.HeroAccent, 0.12f * (1f - t)));
                _view.Rings.Add(Matrix4x4.TRS(at + Vector3.up * 0.01f, Quaternion.identity, size), KineticView.WithAlpha(theme.HeroAccent, 0.9f * (1f - t) + 0.1f));
            }

            for (int i = 0; i < KineticSkillRules.Count; i++)
            {
                var skill = (KineticSkill)i;
                float left = _sim.CooldownLeft(skill);
                bool active = (skill == KineticSkill.WindFlow && _sim.FlowLeft > 0f) || (skill == KineticSkill.Vortex && vortices.Length > 0);
                _hud.ShowSkill(i, left / rules.CooldownOf(skill), left, active);
            }
        }

        /// <summary>
        /// Вихрь — торнадо из кубиков (ГД-решения 2026-11-23/10, /15): каждый кубик бежит своей спиралью вверх по
        /// воронке, узкой у земли и широкой к верхушке, и на верху растворяется. Параметры кубика зависят только от
        /// его номера, поэтому воронка не дёргается от кадра к кадру.
        /// </summary>
        private void ShowVortex(Vortex vortex, KineticSkillRules rules, KineticTheme theme)
        {
            float life = math.saturate(vortex.Elapsed / rules.VortexDuration);
            float grow = math.saturate(vortex.Elapsed / 0.4f) * (1f - math.saturate((life - 0.88f) / 0.12f));
            var ground = new Vector3(vortex.Center.x, 0.04f, vortex.Center.y);
            float diameter = rules.VortexRadius * 2f;
            _view.Rings.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.45f * grow));
            _view.Discs.Add(Matrix4x4.TRS(ground, Quaternion.identity, new Vector3(diameter, 1f, diameter)), KineticView.WithAlpha(theme.Hero, 0.08f * grow));

            for (int i = 0; i < VortexCubes; i++)
            {
                uint hash = math.hash(new uint2((uint)i, 77u));
                float share = (hash & 0xFFFF) / 65535f;
                float phase = ((hash >> 16) & 0xFFFF) / 65535f;
                float rise = math.frac(phase + _vortexSpin * (0.1f + 0.08f * share));
                float height = rise * rules.VortexHeight * grow;
                float wall = math.lerp(rules.VortexCoreRadius, rules.VortexTopRadius, rise) * (0.85f + 0.3f * share);
                float angle = phase * math.PI * 2f + _vortexSpin * rules.VortexSwirlSpeed * 0.4f / math.max(0.5f, wall);
                math.sincos(angle, out float sin, out float cos);
                var at = new Vector3(vortex.Center.x + cos * wall, height, vortex.Center.y + sin * wall);
                float fade = 1f - math.saturate((rise - 0.85f) / 0.15f);
                float size = (0.1f + 0.2f * rise + 0.08f * share) * grow * fade;
                Color color = i % 3 == 0 ? theme.Hero : theme.HeroAccent;
                _view.Cubes.Add(Matrix4x4.TRS(at, Quaternion.Euler(angle * 60f, angle * 90f, 0f), Vector3.one * size), color);
            }
        }

        private void ResetSkillView()
        {
            for (int i = 0; i < _skillPressed.Length; i++) _skillPressed[i] = false;
        }

        private void DisposeSkills()
        {
            foreach (InputAction action in _skillKeys) action?.Dispose();
        }
    }
}
