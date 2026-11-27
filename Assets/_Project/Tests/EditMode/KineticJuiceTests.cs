using NUnit.Framework;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Kinetic;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using UnityEngine;

namespace ShapesBattler.Tests.EditMode
{
    /// <summary>
    /// Вес ударов боя (ГД-решение 2026-11-27/1): стоп-кадр только на тяжёлом и не цепочкой, выключатели настроек
    /// действительно выключают, финал замедляет и возвращает темп.
    /// </summary>
    public sealed class KineticJuiceTests
    {
        private const float Frame = 1f / 60f;

        [Test]
        public void HeavySkill_FreezesTimeForAMoment_ThenTimeRunsAgain()
        {
            var settings = new KineticJuiceSettings();
            var juice = new KineticJuice(settings);
            Absorb(juice, KineticEventKind.CollapseCrush);

            Assert.That(juice.Advance(Frame, 1f), Is.Zero, "a heavy skill must start a hit-stop");
            Assert.That(Run(juice, settings.HeavyStop + Frame), Is.EqualTo(1f), "the hit-stop must end on its own");
        }

        [Test]
        public void HitStops_DoNotChain_WithinTheCooldown()
        {
            var settings = new KineticJuiceSettings();
            var juice = new KineticJuice(settings);
            Absorb(juice, KineticEventKind.ShieldBroken);
            Run(juice, settings.ShieldStop + Frame);

            Absorb(juice, KineticEventKind.ShieldBroken);
            Assert.That(juice.Advance(Frame, 1f), Is.EqualTo(1f), "a second broken shield right away must not stop the battle again");
        }

        [Test]
        public void LightEvents_NeverStopTime()
        {
            var juice = new KineticJuice(new KineticJuiceSettings());
            Absorb(juice, KineticEventKind.Punch);
            Absorb(juice, KineticEventKind.HeroHit);

            Assert.That(juice.Advance(Frame, 1f), Is.EqualTo(1f));
        }

        [Test]
        public void SettingsToggles_SwitchOffStopShakeAndFlashes()
        {
            var juice = new KineticJuice(new KineticJuiceSettings())
            {
                HitStopEnabled = false,
                ShakeEnabled = false,
                FlashesEnabled = false,
            };
            Absorb(juice, KineticEventKind.Destruction);
            Absorb(juice, KineticEventKind.HeroHit);

            Assert.That(juice.Advance(Frame, 0.1f), Is.EqualTo(1f), "hit-stop is off");
            Assert.That(juice.ShakeOffset(60f), Is.EqualTo(Vector2.zero), "shake is off");
            Assert.That(juice.Edge, Is.Zero, "flashes are off, low health included");
        }

        [Test]
        public void Finale_SlowsTime_AndReturnsToFullSpeed()
        {
            var settings = new KineticJuiceSettings();
            var juice = new KineticJuice(settings);
            juice.Finale(victory: true);

            Assert.That(juice.Advance(Frame, 1f), Is.LessThan(0.5f));
            Assert.That(Run(juice, settings.FinaleSeconds + Frame), Is.EqualTo(1f));
            Assert.That(juice.Fade, Is.Zero, "a victory must not fade the frame");
        }

        private static void Absorb(KineticJuice juice, KineticEventKind kind)
        {
            var events = new NativeArray<KineticEvent>(1, Allocator.Temp);
            events[0] = new KineticEvent { Kind = kind, EnemyKind = -1 };
            juice.Absorb(events);
            events.Dispose();
        }

        /// <summary>Шагает вес кадрами на <paramref name="seconds"/> и возвращает множитель последнего кадра.</summary>
        private static float Run(KineticJuice juice, float seconds)
        {
            float time = 1f;
            for (float t = 0f; t < seconds; t += Frame) time = juice.Advance(Frame, 1f);
            return time;
        }
    }
}
