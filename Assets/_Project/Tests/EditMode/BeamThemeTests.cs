using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace ShapesBattler.Tests
{
    /// <summary>
    /// Темы UI держат один набор переменных: светлая тема определяет всё, что тёмная, и наоборот, а стили экранов
    /// ссылаются только на определённые переменные. Иначе смена темы молча оставит элемент без цвета.
    /// </summary>
    public sealed class BeamThemeTests
    {
        private const string Folder = "Assets/_Project/UI/Beam";
        private static readonly Regex Declaration = new Regex(@"(--[a-z0-9-]+)\s*:", RegexOptions.Compiled);
        private static readonly Regex Usage = new Regex(@"var\((--[a-z0-9-]+)\)", RegexOptions.Compiled);

        [Test]
        public void DarkAndLightThemesDeclareTheSameVariables()
        {
            string theme = File.ReadAllText(Path.Combine(Folder, "Theme.uss"));
            HashSet<string> dark = Declared(Block(theme, ".theme-dark"));
            HashSet<string> light = Declared(Block(theme, ".theme-light"));

            Assert.That(dark, Is.Not.Empty, "The dark theme declares no variables.");
            Assert.That(light, Is.EquivalentTo(dark), "Light and dark themes must declare the same variables.");
        }

        [Test]
        public void ScreenStylesUseOnlyThemeVariables()
        {
            HashSet<string> declared = Declared(Block(File.ReadAllText(Path.Combine(Folder, "Theme.uss")), ".theme-dark"));
            foreach (string path in Directory.GetFiles(Folder, "*.uss"))
            {
                string text = File.ReadAllText(path);
                // Свои свойства элементов (--icon-color) объявляются в самих стилях и тоже законны.
                var local = Declared(text);
                foreach (Match match in Usage.Matches(text))
                {
                    string variable = match.Groups[1].Value;
                    Assert.That(declared.Contains(variable) || local.Contains(variable), Is.True,
                        $"{Path.GetFileName(path)} uses {variable}, which no theme declares.");
                }
            }
        }

        private static string Block(string text, string selector)
        {
            int start = text.IndexOf(selector + " {", System.StringComparison.Ordinal);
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
