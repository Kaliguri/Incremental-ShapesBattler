using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Kinetic
{
    /// <summary>Щитоносцы, кава, ассасины и ныряльщики поверх отрядов (ГД-решение 2026-11-26/4).</summary>
    public sealed partial class KineticSimTests
    {
        private const int ShieldBearer = 2;
        private const int Cavalry = 3;
        private const int Assassin = 4;
        private const int Diver = 5;

        [Test]
        public void ShieldTakesFrontHitsUntilItBreaks()
        {
            KineticRules rules = Rules();
            rules.PunchImpulse = 0.01f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(4, rules);

            // Смотрит в +Z — на героя: удары героя приходят в передний угол.
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -1.3f), Kind = ShieldBearer } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;

            bool broken = false;
            for (int t = 0; t < SimTime.TickRate * 3 && !broken; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.ShieldBroken) broken = true;
                }

                if (!broken && sim.Crowd.Count > 0) Assert.AreEqual(30f, sim.Enemies[0].Hp, 1e-4f, "while the shield holds, front hits never reach the body");
            }

            Assert.IsTrue(broken, "enough hits wear the shield down");
            sim.Step(SimTime.TickRate);
            Assert.That(sim.Crowd.Count == 0 || sim.Enemies[0].Hp < 30f, "with the shield gone the body takes damage");
        }

        [Test]
        public void CavalryArmorCutsFrontHitsInHalf()
        {
            Assert.AreEqual(6f, FirstPunchDamage(Cavalry, heading: 0f), 1e-3f, "a hit into the front angle loses half");
            Assert.AreEqual(12f, FirstPunchDamage(Cavalry, heading: math.PI), 1e-3f, "a hit from behind lands in full");
        }

        [Test]
        public void CavalryFlanksInAnArcThenRamsThroughTheHero()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            rules.DodgeChance = 1f;
            using KineticSim sim = MakeSim(8, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Cavalry, Count = 4, SquadSize = 4 } }, float2.zero, new float2(0f, 1f));
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            float2 start = sim.Squads[0].Anchor;
            float startAngle = math.atan2(start.y, start.x);
            float chargeAngle = float.NaN;
            int rams = 0;
            for (int t = 0; t < SimTime.TickRate * 20 && rams == 0; t++)
            {
                sim.Step();
                KineticSquad squad = sim.Squads[0];
                if (float.IsNaN(chargeAngle) && squad.VolleyClock >= 0f) chargeAngle = math.atan2(squad.Anchor.y, squad.Anchor.x);
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Rammed) rams++;
                }
            }

            Assert.IsFalse(float.IsNaN(chargeAngle), "the squad got to a flank and started a charge");
            float swing = math.abs(math.atan2(math.sin(chargeAngle - startAngle), math.cos(chargeAngle - startAngle)));
            Assert.That(math.degrees(swing), Is.GreaterThan(50f), "the charge comes from the flank, not head-on");
            Assert.That(rams, Is.GreaterThan(0), "the charge hits the hero with bodies, and dodge does not stop bodies");
            Assert.That(sim.Hero.Hp + sim.Hero.Shield, Is.LessThan(rules.HeroMaxHp + rules.HeroMaxShield), "the ram deals damage");
        }

        [Test]
        public void AssassinsAreUntouchableInShadowsThenBlinkThroughTheHero()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(8, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Assassin, Count = 2, SquadSize = 2 } }, float2.zero, new float2(0f, 1f));
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            bool revealed = false;
            int rams = 0;
            for (int t = 0; t < SimTime.TickRate * 15 && rams == 0; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Revealed) revealed = true;
                    if (e.Kind == KineticEventKind.Rammed) rams++;
                }

                if (!revealed)
                {
                    Assert.IsTrue(sim.Enemies[0].Hidden, "far from the hero the squad stays in the shadows");
                    Assert.AreEqual(0f, math.length(sim.Hero.Position), 1e-4f, "the hero cannot sense a squad in the shadows, so he does not walk to it");
                }
            }

            Assert.IsTrue(revealed, "close to the hero the squad steps out of the shadows");
            Assert.IsFalse(sim.Enemies[0].Hidden);
            Assert.That(rams, Is.GreaterThan(0), "revealed assassins blink through the hero");
        }

        [Test]
        public void DiverHoldsItsHeightThenDivesAndDiesWithoutShakingTheFlock()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            rules.DodgeChance = 1f;
            using KineticSim sim = MakeSim(8, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Diver, Count = 2, SquadSize = 2 } }, float2.zero, new float2(0f, 1f));
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            float highest = 0f;
            int rams = 0;
            for (int t = 0; t < SimTime.TickRate * 15 && rams == 0; t++)
            {
                sim.Step();
                for (int i = 0; i < sim.Crowd.Count; i++) highest = math.max(highest, sim.Crowd.Current[i].Height);
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Rammed) rams++;
                }
            }

            Assert.That(highest, Is.GreaterThan(3.5f), "the flock climbs to its height");
            Assert.That(rams, Is.GreaterThan(0), "the dive hits the hero from above");
            sim.Step();
            Assert.AreEqual(1, sim.Kills, "the diver dies in its own dive and counts as killed");
            Assert.AreEqual(60f, sim.Squads[0].Morale, 1e-3f, "a diver lost in its own dive does not shake the flock");
        }

        [Test]
        public void HeroPunchReachesAFlyerAtItsHeight()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 8f), Kind = Diver } }, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            // Герой идёт к летуну, пока тот набирает высоту; бьёт раньше, чем тот успеет нырнуть.
            KineticEvent? kill = null;
            for (int t = 0; t < SimTime.TickRate * 6 && kill == null; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Kill) kill = e;
                }
            }

            Assert.IsTrue(kill.HasValue, "the flyer dies");
            Assert.AreEqual(KineticHit.Punch, kill.Value.Hit, "the hero's punch killed it, not its own dive");
            Assert.That(kill.Value.Height, Is.GreaterThan(rules.ShotHeight * 3f), "range is a radius: the punch reaches a flyer above head height");
        }

        /// <summary>Урон первого удара героя по одиночке вида <paramref name="kind"/>, стоящему курсом <paramref name="heading"/>.</summary>
        private static float FirstPunchDamage(int kind, float heading)
        {
            KineticRules rules = Rules();
            rules.PunchImpulse = 0.01f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -1.3f), Kind = kind, Heading = heading } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;
            for (int t = 0; t < SimTime.TickRate; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.ShotHit) return 30f - sim.Enemies[0].Hp;
                }
            }

            Assert.Fail("the hero never hit");
            return 0f;
        }
    }
}
