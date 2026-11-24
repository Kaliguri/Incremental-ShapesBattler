using ShapesBattler.Sim.Kinetic;

namespace ShapesBattler.Presentation.Kinetic
{
    public sealed partial class KineticStandLoop
    {
        private static readonly SkillSlotView[] SkillSlots =
        {
            new SkillSlotView("Wind Fist", "1"),
            new SkillSlotView("Vortex", "2"),
            new SkillSlotView("Wind Flow", "3"),
            new SkillSlotView("Telekinesis", "4"),
        };

        /// <summary>Слоты под будущие навыки: на баре есть, кнопки пока ничего не делают (ГД-решение 2026-11-23/19).</summary>
        private static readonly string[] FutureKeys = { "Q", "E", "R", "F" };

        /// <summary>Подписи режимов выпуска на панели, по порядку <see cref="Meta.Save.CastMode"/>.</summary>
        private static readonly string[] CastModeNames = { "ON RELEASE", "ON PRESS", "KEY + LMB" };

        /// <summary>Откаты, активность и нехватка маны навыков — на бар панели.</summary>
        private void ShowSkills()
        {
            KineticSkillRules rules = _sim.Rules.Skills;
            for (int i = 0; i < KineticSkillRules.Count; i++)
            {
                var skill = (KineticSkill)i;
                float left = _sim.CooldownLeft(skill);
                bool active = (skill == KineticSkill.WindFlow && _sim.FlowLeft > 0f) || (skill == KineticSkill.Vortex && _sim.Vortices.Length > 0);
                _hud.ShowSkill(i, left / rules.CooldownOf(skill), left, active, _cast.Armed == i, _sim.Hero.Mana < rules.ManaOf(skill));
            }
        }
    }
}
