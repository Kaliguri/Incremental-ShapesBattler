using System;
using ShapesBattler.Sim.Kinetic;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Двенадцать слотов активок на клавишах и раскладка активок по ним. Общая у стенда и игры.
    /// </summary>
    /// <remarks>
    /// Слоты — ГД-решение 2026-11-26/1: <c>1–5</c>, <c>Q E R F</c>, <c>Z X C</c>; <c>W A S D</c> заняты камерой.
    /// Раскладка пока задана здесь: менять её будет экран способностей, тогда она уедет в сейв. Слот <c>C</c> ждёт
    /// Парирования — оно придёт с элитой.
    /// </remarks>
    public static class KineticSlots
    {
        public const int Count = 12;

        /// <summary>Подписи клавиш по слотам.</summary>
        public static readonly string[] Keys = { "1", "2", "3", "4", "5", "Q", "E", "R", "F", "Z", "X", "C" };

        /// <summary>Пути Input System по слотам.</summary>
        public static readonly string[] Bindings =
        {
            "<Keyboard>/1", "<Keyboard>/2", "<Keyboard>/3", "<Keyboard>/4", "<Keyboard>/5",
            "<Keyboard>/q", "<Keyboard>/e", "<Keyboard>/r", "<Keyboard>/f",
            "<Keyboard>/z", "<Keyboard>/x", "<Keyboard>/c",
        };

        /// <summary>Активка в слоте; −1 — слот пуст.</summary>
        private static readonly int[] Layout =
        {
            (int)KineticSkill.EnergyFist,
            (int)KineticSkill.Tornado,
            (int)KineticSkill.Destruction,
            (int)KineticSkill.NegationWave,
            (int)KineticSkill.EnergyDash,
            (int)KineticSkill.Impale,
            (int)KineticSkill.Collapse,
            (int)KineticSkill.Shift,
            (int)KineticSkill.VengefulSlash,
            (int)KineticSkill.TelekineticBullet,
            (int)KineticSkill.Stasis,
            -1,
        };

        /// <summary>Какая активка в слоте; ложь — слот пуст.</summary>
        public static bool TryGetSkill(int slot, out KineticSkill skill)
        {
            if (slot < 0 || slot >= Count) throw new ArgumentOutOfRangeException(nameof(slot), slot, null);

            skill = (KineticSkill)Math.Max(0, Layout[slot]);
            return Layout[slot] >= 0;
        }

        /// <summary>
        /// Узел дерева, который открывает активку: его иконка — иконка активки на HUD (ГД-решение 2026-11-24/4). Узлы
        /// Торнадо, Разрушения и Волны носят прежние id Вихря, Потока ветра и Телекинеза — сейвы не теряют покупки.
        /// </summary>
        public static string UnlockNodeOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist: return "upgrade.fist";
                case KineticSkill.Tornado: return "upgrade.vortex";
                case KineticSkill.Destruction: return "upgrade.flow";
                case KineticSkill.NegationWave: return "upgrade.telekinesis";
                case KineticSkill.EnergyDash: return "upgrade.dash";
                case KineticSkill.Impale: return "upgrade.impale";
                case KineticSkill.Collapse: return "upgrade.collapse";
                case KineticSkill.Shift: return "upgrade.shift";
                case KineticSkill.VengefulSlash: return "upgrade.slash";
                case KineticSkill.TelekineticBullet: return "upgrade.bullet";
                case KineticSkill.Stasis: return "upgrade.stasis";
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }

        /// <summary>Английское имя активки для стенда и dev-подписей; игровой текст — через лок-ключи узлов дерева.</summary>
        public static string NameOf(KineticSkill skill)
        {
            switch (skill)
            {
                case KineticSkill.EnergyFist: return "Energy Fist";
                case KineticSkill.Tornado: return "Tornado";
                case KineticSkill.Destruction: return "Destruction";
                case KineticSkill.NegationWave: return "Negation Wave";
                case KineticSkill.EnergyDash: return "Energy Dash";
                case KineticSkill.Impale: return "Impale";
                case KineticSkill.Collapse: return "Collapse";
                case KineticSkill.Shift: return "Shift";
                case KineticSkill.VengefulSlash: return "Vengeful Slash";
                case KineticSkill.TelekineticBullet: return "TK Bullet";
                case KineticSkill.Stasis: return "Stasis";
                default: throw new ArgumentOutOfRangeException(nameof(skill), skill, null);
            }
        }
    }
}
