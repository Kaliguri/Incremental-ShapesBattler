using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;

namespace ShapesBattler.Tests
{
    /// <summary>
    /// Палитры UI держат один набор переменных: оба режима определяют одно и то же, каждый акцент определён в обоих
    /// режимах одним набором, а стили экранов ссылаются только на определённые переменные. Иначе смена режима или
    /// акцента молча оставит элемент без цвета.
    /// </summary>
    public sealed class BeamThemeTests
    {
        private const string Folder = "Assets/_Project/UI/Beam";
        private static readonly string[] Modes = { ".theme-dark", ".theme-light" };
        private static readonly Regex Declaration = new Regex(@"(--[a-z0-9-]+)\s*:", RegexOptions.Compiled);
        private static readonly Regex Usage = new Regex(@"var\((--[a-z0-9-]+)\)", RegexOptions.Compiled);

        [Test]
        public void DarkAndLightThemesDeclareTheSameVariables()
        {
            string theme = ThemeText();
            HashSet<string> dark = Declared(Block(theme, ".theme-dark"));
            HashSet<string> light = Declared(Block(theme, ".theme-light"));

            Assert.That(dark, Is.Not.Empty, "The dark theme declares no variables.");
            Assert.That(light, Is.EquivalentTo(dark), "Light and dark themes must declare the same variables.");
        }

        [Test]
        public void EveryAccentIsDefinedForBothModesWithTheSameVariables()
        {
            string theme = ThemeText();
            HashSet<string> reference = null;
            foreach (UiAccent accent in (UiAccent[])Enum.GetValues(typeof(UiAccent)))
            {
                foreach (string mode in Modes)
                {
                    HashSet<string> declared = Declared(Block(theme, mode + "." + BeamStyle.AccentClass(accent)));
                    Assert.That(declared, Is.Not.Empty, $"{mode} + {accent} declares no variables.");
                    reference ??= declared;
                    Assert.That(declared, Is.EquivalentTo(reference), $"{mode} + {accent} must declare the same variables as every other accent.");
                }
            }
        }

        [Test]
        public void ScreenStylesUseOnlyThemeVariables()
        {
            string theme = ThemeText();
            HashSet<string> declared = Declared(Block(theme, ".theme-dark"));
            declared.UnionWith(Declared(Block(theme, ".theme-dark." + BeamStyle.AccentClass(UiAccent.Azure))));
            foreach (string path in Directory.GetFiles(Folder, "*.uss"))
            {
                string text = File.ReadAllText(path);
                // Свои свойства элементов (--icon-color) объявляются в самих стилях и тоже законны.
                HashSet<string> local = Declared(text);
                foreach (Match match in Usage.Matches(text))
                {
                    string variable = match.Groups[1].Value;
                    Assert.That(declared.Contains(variable) || local.Contains(variable), Is.True,
                        $"{Path.GetFileName(path)} uses {variable}, which no theme declares.");
                }
            }
        }

        private static string ThemeText() => File.ReadAllText(Path.Combine(Folder, "Theme.uss"));

        private static string Block(string text, string selector)
        {
            int start = text.IndexOf(selector + " {", StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0), $"Theme.uss has no '{selector}' block.");
            int end = text.IndexOf('}', start);
            return text.Substring(start, end - start);
        }

        private static HashSet<string> Declared(string text)
        {
            var names = new HashSet<string>();
            foreach (Match match in Declaration.Matches(text)) names.Add(match.Groups[1].Value);
            return names;
        }
    }
}
