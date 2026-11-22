using NUnit.Framework;
using ShapesBattler.Core.Timing;

namespace ShapesBattler.Tests.Timing
{
    public sealed class FixedTickClockTests
    {
        [TestCase(GameSpeed.X1, 30)]
        [TestCase(GameSpeed.X2, 60)]
        [TestCase(GameSpeed.X3, 90)]
        public void SpeedMultipliesTicksNotTickLength(GameSpeed speed, int expectedTicks)
        {
            var clock = new FixedTickClock(30, 8);
            int ticks = 0;

            for (int frame = 0; frame < 60; frame++) ticks += clock.Advance(1.0 / 60.0, speed);

            Assert.That(ticks, Is.InRange(expectedTicks - 1, expectedTicks));
            Assert.That(clock.TickDuration, Is.EqualTo(1.0 / 30.0));
            Assert.Zero(clock.DroppedTicks);
        }

        [Test]
        public void AlphaIsTheShareOfTheNextTick()
        {
            var clock = new FixedTickClock(30, 8);

            int ticks = clock.Advance(1.5 / 30.0, GameSpeed.X1);

            Assert.AreEqual(1, ticks);
            Assert.That(clock.Alpha, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void LongFrameDropsTicksAboveTheCapAndCountsThem()
        {
            var clock = new FixedTickClock(30, 4);

            int ticks = clock.Advance(1.01, GameSpeed.X2);

            Assert.AreEqual(8, ticks);
            Assert.AreEqual(52, clock.DroppedTicks);
        }
    }
}
