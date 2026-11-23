using ShapesBattler.Meta.Save;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Палитра и капс языка Beam: то, что применяется к корню документа одним вызовом.</summary>
    /// <remarks>
    /// Палитра — два класса на корне: режим (<c>theme-dark</c> / <c>theme-light</c>) и акцент (<c>accent-azure</c> и
    /// др., ГД-решение 2026-11-23/34), цвета — <c>UI/Beam/Theme.uss</c>.
    /// Шрифт — Exo 2 из проекта (ГД-решение 2026-11-23/35), подключён в USS слоя меты (<c>Screens.uss</c>). Капс — в коде: UI Toolkit не умеет <c>text-transform</c>.
    /// </remarks>
    public static class BeamStyle
    {
        /// <summary>Корневой класс языка: цвет текста и кегль по умолчанию.</summary>
        public const string RootClass = "beam-root";

        private const string DarkClass = "theme-dark";
        private const string LightClass = "theme-light";

        private static readonly UiAccent[] Accents = (UiAccent[])System.Enum.GetValues(typeof(UiAccent));

        /// <summary>Ставит режим и акцент классами на корень.</summary>
        public static void ApplyTheme(VisualElement root, UiTheme theme, UiAccent accent)
        {
            root.AddToClassList(RootClass);
            root.EnableInClassList(DarkClass, theme == UiTheme.Dark);
            root.EnableInClassList(LightClass, theme == UiTheme.Light);
            foreach (UiAccent each in Accents) root.EnableInClassList(AccentClass(each), each == accent);
        }

        /// <summary>Класс акцента в <c>Theme.uss</c>.</summary>
        public static string AccentClass(UiAccent accent)
        {
            switch (accent)
            {
                case UiAccent.Azure: return "accent-azure";
                case UiAccent.Amber: return "accent-amber";
                case UiAccent.Jade: return "accent-jade";
                case UiAccent.Amethyst: return "accent-amethyst";
                default: throw new System.ArgumentOutOfRangeException(nameof(accent), accent, "No class for this accent.");
            }
        }

        /// <summary>Строка в верхнем регистре: инвариантные правила верно поднимают и латиницу, и кириллицу.</summary>
        public static string Caps(string text) => string.IsNullOrEmpty(text) ? string.Empty : text.ToUpperInvariant();
    }
}
