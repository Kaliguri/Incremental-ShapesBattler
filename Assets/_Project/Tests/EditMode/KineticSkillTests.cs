using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Kinetic
{
    /// <summary>Контракты базовых активок кинетика (ГД-решение 2026-11-26/1).</summary>
    public sealed partial class KineticSimTests
    {
        /// <summary>
        /// Числа активок для тестов: стартовые числа конфига стенда, Торнадо и отбитые — как в прежних тестах. Мана —
        /// ноль: её проверяет свой тест, остальным она бы только мешала.
        /// </summary>
        private static KineticSkillRules TestSkills() => new KineticSkillRules
        {
            ChargeSeconds = 1f,
            FistCooldown = 4f, FistMana = 0f, FistRange = 24f, FistSpeed = 11f, FistWidth = 4f, FistLength = 2f, FistHeight = 1.5f,
            FistDamage = 8f, FistImpulse = 18f, FistLift = 8f, FistChargeBoost = 2f,
            VortexCooldown = 9f, VortexMana = 0f, VortexDuration = 5f, VortexMaxRange = 18f, VortexRadius = 6f, VortexCoreRadius = 1.2f,
            VortexTopRadius = 5f, VortexHeight = 12f, VortexSwirlSpeed = 9f, VortexPullSpeed = 4f, VortexRiseSpeed = 5f,
            VortexEjectSpeed = 12f, VortexEjectMinShare = 0.25f,
            DestructionCooldown = 10f, DestructionMana = 0f, DestructionDuration = 0.5f, DestructionRadius = 5f,
            NegationCooldown = 12f, NegationMana = 0f, NegationRadius = 12f, NegationPullMin = 2f, NegationPullMax = 7f, NegationPullRamp = 2f,
            NegationMaxHold = 3f, NegationWindow = 2f, NegationCastTime = 0.25f, NegationPushSpeed = 30f, NegationDamage = 4f,
            NegationImpulse = 16f, NegationLift = 5f, NegationHoverRadius = 1.4f,
            DashCooldown = 6f, DashMana = 0f, DashMinDistance = 4f, DashMaxDistance = 12f, DashSpeed = 28f, DashWidth = 1.6f,
            DashDamage = 10f, DashImpulse = 12f, DashLift = 4f,
            ImpaleCooldown = 7f, ImpaleMana = 0f, ImpaleCastTime = 0.25f, ImpaleAngle = 60f, ImpaleRange = 10f, ImpaleMinHeight = 0.5f,
            ImpaleDamage = 18f, ImpaleHang = 2f,
            CollapseCooldown = 12f, CollapseMana = 0f, CollapseSize = 6f, CollapseMaxRange = 18f, CollapseSlowSeconds = 1f,
            CollapseSlow = 0.6f, CollapseSlowDamage = 3f, CollapseCrushSeconds = 0.5f, CollapseCrush = 0.98f, CollapseCrushDamage = 8f,
            CollapseSlamSpeed = 18f,
            ShiftCooldown = 10f, ShiftMana = 0f, ShiftDuration = 3f, ShiftRadius = 5f, ShiftMaxRange = 18f, ShiftSpeed = 5f,
            SlashCooldown = 10f, SlashMana = 0f, SlashBlock = 0.5f, SlashHold = 2f, SlashAngle = 120f, SlashRange = 14f, SlashSpeed = 22f,
            SlashDamage = 10f, SlashDamagePerTaken = 0.5f, SlashImpulse = 10f, SlashImpulsePerTaken = 0.2f, SlashMaxImpulse = 50f, SlashLift = 4f,
            BulletCooldown = 9f, BulletMana = 0f, BulletGrabRadius = 2f, BulletMaxRange = 18f, BulletHover = 3f, BulletSpeed = 22f,
            BulletRange = 22f, BulletHalfWidth = 1f, BulletDamage = 15f, BulletDamagePerBody = 5f, BulletImpulse = 14f, BulletSideImpulse = 8f,
            StasisCooldown = 14f, StasisMana = 0f, StasisDuration = 2f, StasisRadius = 4f, StasisMaxRange = 18f, StasisMultiplier = 2f,
            ReturnSpeed = 18f, ReturnRange = 40f, ReturnDamageMultiplier = 3f, ReturnImpulse = 5f,
        };

        /// <summary>Правила без удара героя: урон врагам приходит только от проверяемой активки.</summary>
        private static KineticRules Quiet()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            rules.HeroMaxMana = 1000f;
            return rules;
        }

        [Test]
        public void FullChargeSendsTheFistFurtherThanATap()
        {
            using KineticSim sim = MakeSim(4, Quiet());
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(60f, 60f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            Assert.IsTrue(sim.TryCast(KineticSkill.EnergyFist, new float2(0f, 10f), 1f));
            sim.Step();
            Assert.That(sim.Waves[0].Range, Is.EqualTo(TestSkills().FistRange * TestSkills().FistChargeBoost).Within(1e-3f));
        }

        [Test]
        public void DashCarriesTheHeroAndKnocksBodiesAside()
        {
            using KineticSim sim = MakeSim(8, Quiet());
            var line = new[]
            {
                new CrowdAgent { Position = new float2(0.3f, 3f), Kind = Melee },
                new CrowdAgent { Position = new float2(-0.3f, 5f), Kind = Melee },
            };
            sim.Deploy(line, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            Assert.IsTrue(sim.TryCast(KineticSkill.EnergyDash, new float2(0f, 20f)));
            sim.Step(SimTime.TickRate);

            Assert.That(sim.Hero.Position.y, Is.EqualTo(TestSkills().DashMinDistance).Within(0.3f), "a tap dashes the short distance");
            Assert.That(sim.Enemies[0].Hp, Is.LessThan(30f));
            Assert.That(sim.Crowd.Current[0].Position.x, Is.GreaterThan(0.6f), "the body on the right is thrown to the right");
        }

        [Test]
        public void ImpaleHangsOnlyBodiesInTheAir()
        {
            using KineticSim sim = MakeSim(8, Quiet());
            var bodies = new[]
            {
                new CrowdAgent { Position = new float2(0f, 4f), Kind = Melee },
                new CrowdAgent { Position = new float2(1f, 4f), Kind = Melee, Height = 3f, Pose = CrowdPose.Airborne },
            };
            sim.Deploy(bodies, float2.zero, new float2(0f, 1f), 3u);

            Assert.IsTrue(sim.TryCast(KineticSkill.Impale, new float2(0f, 10f)));
            sim.Step((int)math.ceil(TestSkills().ImpaleCastTime * SimTime.TickRate) + 2);
            float height = sim.Crowd.Current[1].Height;
            sim.Step(SimTime.TickRate);

            Assert.That(sim.Enemies[1].Hp, Is.LessThan(30f), "the body in the air is pierced");
            Assert.That(sim.Crowd.Current[1].Height, Is.EqualTo(height).Within(0.05f), "and hangs where it was");
            Assert.AreEqual(30f, sim.Enemies[0].Hp, "the ground is not touched without the Undercut ascension");
        }

        [Test]
        public void CollapseSlowsThenSlamsTheAirborneDown()
        {
            using KineticSim sim = MakeSim(8, Quiet());
            var bodies = new[]
            {
                new CrowdAgent { Position = new float2(0f, 12f), Kind = Melee },
                new CrowdAgent { Position = new float2(1f, 12f), Kind = Melee, Height = 4f, Pose = CrowdPose.Airborne, VerticalSpeed = 6f },
            };
            sim.Deploy(bodies, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;
            sim.Step();

            Assert.IsTrue(sim.TryCast(KineticSkill.Collapse, new float2(0.5f, 12f)));
            sim.Step(SimTime.TickRate / 2);
            float slowWalk = 12f - sim.Crowd.Current[0].Position.y;

            Assert.That(sim.Enemies[0].Hp, Is.LessThan(30f), "the first stage deals its minimal damage");
            Assert.That(slowWalk, Is.LessThan(3f * 0.5f * 0.6f), "the walker covers well under its free path");

            sim.Step(SimTime.TickRate * 2);
            Assert.That(sim.Crowd.Current[1].Height, Is.EqualTo(0f), "the second stage throws the flyer down");
        }

        [Test]
        public void ShiftCarriesBodiesAlongTheVector()
        {
            using KineticSim sim = MakeSim(8, Quiet());
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 12f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            // Вектор от героя: строй, идущий на героя, несёт назад.
            Assert.IsTrue(sim.TryCast(KineticSkill.Shift, new float2(0f, 20f), 0f, new float2(0f, 12f)));
            sim.Step(SimTime.TickRate);

            Assert.That(sim.Crowd.Current[0].Position.y, Is.GreaterThan(12f), "the flow beats the walk towards the hero");
        }

        [Test]
        public void SlashBlocksHalfAndTheWaveGrowsWithTheDamageTaken()
        {
            KineticRules rules = Quiet();
            rules.HeroMaxShield = 1000f;
            rules.ShieldRegen = 0f;
            using KineticSim sim = MakeSim(8, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            Assert.IsTrue(sim.TryBeginHold(KineticSkill.VengefulSlash, new float2(0f, 5f)));
            sim.Step(SimTime.TickRate * 2);
            float taken = sim.SlashTaken;
            Assert.That(taken, Is.GreaterThan(0f), "the melee enemy hit the guard");
            Assert.That(rules.HeroMaxShield - sim.Hero.Shield, Is.EqualTo(taken * 0.5f).Within(0.01f), "the guard blocks half");

            sim.Step(SimTime.TickRate);
            Assert.IsFalse(sim.SlashGuard, "the guard lets go on its own after two seconds");
            Assert.That(sim.Enemies.Length > 0 && (sim.Crowd.Count == 0 || sim.Enemies[0].Hp < 30f), "the crescent hit the enemy in front");
        }

        [Test]
        public void BulletGrabsAndThrowsTheHeapThroughTheLine()
        {
            using KineticSim sim = MakeSim(16, Quiet());
            var bodies = new CrowdAgent[4];
            bodies[0] = new CrowdAgent { Position = new float2(0f, 8f), Kind = Melee };
            for (int i = 1; i < bodies.Length; i++) bodies[i] = new CrowdAgent { Position = new float2(0f, 8f + i * 3f), Kind = Melee };
            sim.Deploy(bodies, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;
            sim.Step();

            Assert.IsTrue(sim.TryCast(KineticSkill.TelekineticBullet, new float2(0f, 8f)));
            sim.Step(3);
            Assert.IsTrue(sim.BulletHolding);
            Assert.IsTrue(sim.Enemies[0].Held, "the grabbed body hangs and does not attack");

            Assert.IsTrue(sim.TryCast(KineticSkill.TelekineticBullet, new float2(0f, 30f)), "the second press throws");
            sim.Step(SimTime.TickRate);

            int hit = 0;
            for (int i = 0; i < sim.Crowd.Count; i++)
            {
                if (sim.Enemies[i].Hp < 30f) hit++;
            }

            Assert.That(hit + sim.Kills, Is.GreaterThanOrEqualTo(2), "the heap pierces the bodies on its line");
        }

        [Test]
        public void StasisStoresHitsDoubledAndReleasesThemAtOnce()
        {
            using KineticSim sim = MakeSim(8, Quiet());
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 6f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;
            sim.Step();
            float2 frozenAt = sim.Crowd.Current[0].Position;

            Assert.IsTrue(sim.TryCast(KineticSkill.Stasis, frozenAt));
            sim.Step(2);
            Assert.IsTrue(sim.TryCast(KineticSkill.EnergyFist, new float2(0f, 20f)));
            sim.Step(SimTime.TickRate);
            Assert.AreEqual(30f, sim.Enemies[0].Hp, "frozen, the body stores the fist instead of taking it");
            Assert.That(math.distance(frozenAt, sim.Crowd.Current[0].Position), Is.LessThan(0.05f), "and does not fly yet");

            Assert.IsTrue(sim.TryCast(KineticSkill.Stasis, float2.zero), "the second press releases early");
            sim.Step(2);
            Assert.That(30f - sim.Enemies[0].Hp, Is.EqualTo(TestSkills().FistDamage * TestSkills().StasisMultiplier).Within(1e-3f),
                "the stored fist lands doubled at once");
            Assert.That(sim.Crowd.Current[0].Position.y, Is.GreaterThan(frozenAt.y + 0.1f), "and the stored push throws the body");
        }

        [Test]
        public void HeldCrowdBodyKeepsItsKicksForLater()
        {
            using KineticSim sim = MakeSim(4, Quiet());
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(20f, 20f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);
            CrowdSim crowd = sim.Crowd;

            crowd.Hold(0);
            crowd.AddVelocity(0, new float2(5f, 0f), 0f);
            float2 before = crowd.Current[0].Position;
            crowd.Step();
            Assert.AreEqual(before, crowd.Current[0].Position, "a held body does not move");
            Assert.That(crowd.Current[0].Velocity.x, Is.EqualTo(5f).Within(1e-4f), "the kick waits in its velocity");

            crowd.Step();
            Assert.That(crowd.Current[0].Position.x, Is.GreaterThan(before.x), "released, it flies with the kept kick");
        }
    }
}
