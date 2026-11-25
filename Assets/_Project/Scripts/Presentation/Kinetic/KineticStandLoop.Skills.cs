using ShapesBattler.Sim.Kinetic;

namespace ShapesBattler.Presentation.Kinetic
{
    public sealed partial class KineticStandLoop
    {
        /// <summary>Подписи режимов выпуска на панели, по порядку <see cref="Meta.Save.CastMode"/>.</summary>
        private static readonly string[] CastModeNames = { "ON RELEASE", "ON PRESS", "KEY + LMB" };

        /// <summary>Двенадцать слотов бара (ГД-решение 2026-11-26/1): пустой слот — с прочерком.</summary>
        private static SkillSlotView[] SkillSlots()
        {
            var slots = new SkillSlotView[KineticSlots.Count];
            for (int i = 0; i < slots.Length; i++)
            {
                string name = KineticSlots.TryGetSkill(i, out KineticSkill skill) ? KineticSlots.NameOf(skill) : null;
                slots[i] = new SkillSlotView(name, KineticSlots.Keys[i]);
            }

            return slots;
        }

        /// <summary>Откаты, активность и нехватка маны навыков — на бар панели.</summary>
        private void ShowSkills()
        {
            KineticSkillRules rules = _sim.Rules.Skills;
            for (int slot = 0; slot < KineticSlots.Count; slot++)
            {
                if (!KineticSlots.TryGetSkill(slot, out KineticSkill skill)) continue;

                float left = _sim.CooldownLeft(skill);
                _hud.ShowSkill(slot, left / rules.CooldownOf(skill), left, _sim.IsActive(skill), _cast.Armed == slot, _sim.Hero.Mana < rules.ManaOf(skill));
            }
        }
    }
}
