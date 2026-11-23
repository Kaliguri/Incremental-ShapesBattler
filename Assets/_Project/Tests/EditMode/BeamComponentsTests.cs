using NUnit.Framework;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Tests
{
    /// <summary>
    /// Поведение компонентов Beam, на которое опираются экраны: выключенное не нажимается, вкладки листаются по
    /// кругу, пустой слот без «Удалить», строка бонуса тултипа видна только с данными, полосы и кулдаун держат долю.
    /// </summary>
    public sealed class BeamComponentsTests
    {
        [Test]
        public void UnavailablePressableIgnoresPress()
        {
            var tile = new BeamTile();
            int clicks = 0;
            tile.Clicked += () => clicks++;

            tile.Press();
            tile.Available = false;
            tile.Press();

            Assert.That(clicks, Is.EqualTo(1));
            Assert.That(tile.ClassListContains(BeamPressable.DisabledClass), Is.True);
        }

        [Test]
        public void TabsWrapAroundBothWays()
        {
            var tabs = new BeamTabs();
            tabs.SetLabels(new[] { "A", "B", "C", "D" });

            tabs.Step(-1);
            Assert.That(tabs.Index, Is.EqualTo(3));
            tabs.Step(1);
            Assert.That(tabs.Index, Is.EqualTo(0));
        }

        [Test]
        public void EmptySlotHasNoDeleteButton()
        {
            var slot = new SaveSlotCard();
            int deletes = 0;
            slot.Delete.Clicked += () => deletes++;

            slot.SetEmpty(true);
            slot.Delete.Press();
            Assert.That(deletes, Is.Zero, "An empty slot has nothing to delete.");

            slot.SetEmpty(false);
            slot.Delete.Press();
            Assert.That(deletes, Is.EqualTo(1));
        }

        [Test]
        public void TooltipBonusLineShowsOnlyWithData()
        {
            var tooltip = new BeamTooltip();
            VisualElement bonus = tooltip.Q("bonus");

            tooltip.SetBonus(string.Empty, false);
            Assert.That(bonus.style.display.value, Is.EqualTo(DisplayStyle.None));

            tooltip.SetBonus("+10% damage", true);
            Assert.That(bonus.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(tooltip.Q("star").ClassListContains("beam-tooltip__star--on"), Is.True);
        }

        [Test]
        public void ResourceBarAndSkillCellClampTheirShares()
        {
            var bar = new ResourceBar { Kind = ResourceKind.Mana };
            bar.SetValue(150f, 100f);
            Assert.That(bar.Share, Is.EqualTo(1f));
            bar.SetValue(5f, 0f);
            Assert.That(bar.Share, Is.Zero, "A zero maximum is an empty bar, not a division by zero.");
            Assert.That(bar.ClassListContains("resource-bar--mana"), Is.True);

            var cell = new SkillCell();
            cell.SetCooldown(-1f);
            Assert.That(cell.Cooldown, Is.Zero);
            Assert.That(cell.ClassListContains("skill-cell--ready"), Is.True);
        }
    }
}
