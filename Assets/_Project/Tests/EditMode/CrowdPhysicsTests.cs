using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Crowd
{
    public sealed class CrowdPhysicsTests
    {
        private const float BodyRadius = 0.32f;
        private const float Contact = BodyRadius * 2f;

        [Test]
        public void PhysicsWithoutImpulsesMarchesExactlyLikeTheOldStep()
        {
            const int count = 1500;
            using var plain = MakeSim(count, CrowdPhysics.None, moveSpeed: 4f);
            using var physical = MakeSim(count, Physics(), moveSpeed: 4f);
            var ring = new CrowdSpawnRing(float2.zero, 10f, 0.9f);
            plain.Respawn(count, ring, 7u);
            physical.Respawn(count, ring, 7u);

            plain.Step(SimTime.TickRate * 5);
            physical.Step(SimTime.TickRate * 5);

            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(plain.Current[i].Position, physical.Current[i].Position, $"agent {i} drifted");
                Assert.AreEqual(plain.Current[i].Heading, physical.Current[i].Heading, $"agent {i} turned differently");
            }
        }

        [Test]
        public void LaunchedBodyFliesLandsOnceAndGetsBackUp()
        {
            CrowdPhysics physics = Physics();
            using var sim = MakeSim(1, physics, moveSpeed: 0f);
            sim.SetAgents(new[] { new CrowdAgent { Position = float2.zero } });

            const float launch = 6f;
            sim.AddVelocity(0, new float2(3f, 0f), launch);

            int impacts = 0;
            float impact = 0f;
            float peak = 0f;
            int landedTick = -1;
            for (int tick = 0; tick < SimTime.TickRate * 3; tick++)
            {
                sim.Step();
                CrowdAgent body = sim.Current[0];
                peak = math.max(peak, body.Height);
                if (body.Impact > 0f)
                {
                    impacts++;
                    impact = body.Impact;
                    landedTick = tick;
                    Assert.AreEqual(CrowdPose.Downed, body.Pose, "a hard landing knocks the body down");
                }
            }

            Assert.AreEqual(1, impacts, "kinetic impact comes once per flight");
            Assert.That(impact, Is.EqualTo(launch).Within(1f), "it lands about as fast as it was thrown up");
            Assert.That(peak, Is.EqualTo(launch * launch / (2f * physics.Gravity)).Within(0.15f));
            Assert.That(landedTick * SimTime.TickDuration, Is.EqualTo(2f * launch / physics.Gravity).Within(0.1f));
            Assert.AreEqual(CrowdPose.Standing, sim.Current[0].Pose, "the body gets up after lying down");
            Assert.AreEqual(0f, sim.Current[0].Height);
            Assert.That(sim.Current[0].Position.x, Is.GreaterThan(1f), "the horizontal part of the throw carried it");
        }

        [Test]
        public void FlyingBodyKnocksDownTheOneItRunsInto()
        {
            using var sim = MakeSim(2, Physics(), moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-0.6f, 0f), Velocity = new float2(10f, 0f) },
                new CrowdAgent { Position = float2.zero },
            });

            sim.Step();

            CrowdAgent flier = sim.Current[0];
            CrowdAgent struck = sim.Current[1];
            Assert.That(struck.Velocity.x, Is.GreaterThan(3f), "the struck body is thrown along the hit");
            Assert.AreEqual(CrowdPose.Airborne, struck.Pose, "domino lifts the struck body");
            Assert.That(struck.Impact, Is.GreaterThan(0f), "being hit is a kinetic impact");
            Assert.That(flier.Velocity.x, Is.LessThan(10f), "the flier loses speed on the body it hit");
            Assert.AreEqual(0f, flier.Impact, "the one who hits takes no kinetic damage from it");
        }

        [Test]
        public void StruckBodyTakesOnlyTheStrongestHitOfTheTick()
        {
            CrowdPhysics physics = Physics();
            using var sim = MakeSim(3, physics, moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-0.6f, 0f), Velocity = new float2(10f, 0f) },
                new CrowdAgent { Position = new float2(0.6f, 0f), Velocity = new float2(-6f, 0f) },
                new CrowdAgent { Position = float2.zero },
            });

            sim.Step();

            CrowdAgent struck = sim.Current[2];
            float expected = 10f * physics.DominoTransfer;
            float friction = physics.GroundFriction * SimTime.TickDuration;
            Assert.That(struck.Velocity.x, Is.EqualTo(expected).Within(friction + 1e-3f),
                "one transfer per tick: the strong hit counts, the weak one from the other side is not added");
            Assert.That(struck.Impact, Is.EqualTo(10f).Within(1e-3f));
        }

        [Test]
        public void KineticImpactComesOncePerEpisodeEvenWhenHitAgainInFlight()
        {
            using var sim = MakeSim(3, Physics(), moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-0.6f, 0f), Velocity = new float2(12f, 0f) },
                new CrowdAgent { Position = float2.zero },
                new CrowdAgent { Position = new float2(-3f, 0f), Velocity = new float2(20f, 0f) },
            });

            int impacts = 0;
            for (int tick = 0; tick < SimTime.TickRate; tick++)
            {
                sim.Step();
                if (sim.Current[1].Impact > 0f) impacts++;
            }

            Assert.AreEqual(1, impacts, "a body hit twice before it stands still again takes kinetic damage once");
        }

        [Test]
        public void PushIsSoftenedByTheMassOfTheKind()
        {
            var light = Kind(0f);
            var heavy = Kind(0f);
            using var sim = new CrowdSim(2, Params(), new[] { light, heavy }, Layout(), Physics(), new[] { 1f, 4f });
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-5f, 0f), Kind = 0 },
                new CrowdAgent { Position = new float2(5f, 0f), Kind = 1 },
            });

            // Вертикаль отрывает обоих от земли: в полёте нет трения, и скорость читается чистой.
            sim.Push(0, new float2(8f, 0f), 8f);
            sim.Push(1, new float2(8f, 0f), 8f);
            sim.Step();

            Assert.That(sim.Current[0].Velocity.x, Is.EqualTo(4f * sim.Current[1].Velocity.x).Within(1e-3f),
                "four times the mass flies four times slower");
        }

        [Test]
        public void ImpulsesArePickedUpByOneTickOnly()
        {
            using var sim = MakeSim(1, Physics(), moveSpeed: 0f);
            sim.SetAgents(new[] { new CrowdAgent { Position = float2.zero } });

            sim.AddVelocity(0, new float2(5f, 0f), 0f);
            sim.Step(3);
            float afterChain = sim.Current[0].Velocity.x;
            sim.Step();

            Assert.That(afterChain, Is.LessThan(5f), "a chain of ticks applies the kick once");
            Assert.That(sim.Current[0].Velocity.x, Is.LessThan(afterChain), "the next step does not reapply it");
        }

        [Test]
        public void SamePhysicsSetupGivesTheSameResult()
        {
            float2[] Run()
            {
                const int count = 800;
                using var sim = MakeSim(count, Physics(), moveSpeed: 4f);
                sim.Respawn(count, new CrowdSpawnRing(float2.zero, 6f, 0.9f), 11u);
                for (int i = 0; i < count; i += 7) sim.AddVelocity(i, new float2(0f, -9f), 5f);

                sim.Step(SimTime.TickRate * 3);
                var positions = new float2[count];
                for (int i = 0; i < count; i++) positions[i] = sim.Current[i].Position;
                return positions;
            }

            CollectionAssert.AreEqual(Run(), Run());
        }

        private static CrowdPhysics Physics() => new CrowdPhysics
        {
            Enabled = true,
            Gravity = 30f,
            GroundFriction = 18f,
            KnockdownSpeed = 4f,
            DownedSeconds = 1f,
            StaggerSpeed = 2f,
            DominoMinSpeed = 4f,
            DominoTransfer = 0.6f,
            DominoLift = 0.3f,
            DominoLoss = 0.25f,
            HitHeight = 0.6f,
            MaxSpeed = 30f,
            RestSpeed = 0.5f,
        };

        private static CrowdParams Params() => new CrowdParams
        {
            TickDuration = SimTime.TickDuration,
            Goal = float2.zero,
            SlowDistance = 2f,
            SeparationStiffness = 0.5f,
            MaxPushPerTick = 0.1f,
            MaxNeighbors = 16,
            TurnRate = math.radians(540f),
        };

        private static CrowdKind Kind(float moveSpeed) =>
            new CrowdKind { MoveSpeed = moveSpeed, BodyRadius = BodyRadius, StopDistance = 1f, RetreatDistance = 0f };

        private static SpatialGridLayout Layout() => SpatialGridLayout.Centered(float2.zero, 40f, Contact);

        private static CrowdSim MakeSim(int capacity, CrowdPhysics physics, float moveSpeed) =>
            new CrowdSim(capacity, Params(), new[] { Kind(moveSpeed) }, Layout(), physics, physics.Enabled ? new[] { 1f } : null);
    }
}
