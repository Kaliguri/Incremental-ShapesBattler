using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Crowd
{
    public sealed class CrowdSeparationTests
    {
        private const float BodyRadius = 0.32f;
        private const float Contact = BodyRadius * 2f;

        [Test]
        public void OverlappingPairIsPushedApartToContactDistance()
        {
            using var sim = MakeSim(2, moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-0.1f, 0f) },
                new CrowdAgent { Position = new float2(0.1f, 0f) },
            });

            sim.Step(60);

            float distance = math.distance(sim.Current[0].Position, sim.Current[1].Position);
            Assert.That(distance, Is.EqualTo(Contact).Within(0.01f));
            Assert.That(sim.Current[0].Position.x + sim.Current[1].Position.x, Is.EqualTo(0f).Within(1e-4f),
                "the push is symmetric: the pair's midpoint must not drift");
        }

        [Test]
        public void CoincidentPairSeparatesInOppositeDirections()
        {
            using var sim = MakeSim(2, moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(3f, 3f) },
                new CrowdAgent { Position = new float2(3f, 3f) },
            });

            sim.Step(60);

            Assert.That(math.distance(sim.Current[0].Position, sim.Current[1].Position), Is.EqualTo(Contact).Within(0.01f));
            float2 midpoint = (sim.Current[0].Position + sim.Current[1].Position) * 0.5f;
            Assert.That(math.distance(midpoint, new float2(3f, 3f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void DistantAgentsDoNotInteract()
        {
            using var sim = MakeSim(2, moveSpeed: 0f);
            sim.SetAgents(new[]
            {
                new CrowdAgent { Position = new float2(-2f, 0f) },
                new CrowdAgent { Position = new float2(2f, 0f) },
            });

            sim.Step(10);

            Assert.AreEqual(new float2(-2f, 0f), sim.Current[0].Position);
            Assert.AreEqual(new float2(2f, 0f), sim.Current[1].Position);
        }

        [Test]
        public void CrowdMarchingToTheCentreStaysMostlyUnpacked()
        {
            const int count = 2000;
            using var sim = MakeSim(count, moveSpeed: 4f);
            sim.Respawn(count, new CrowdSpawnRing(float2.zero, 12f, 0.9f), 5u);

            sim.Step(SimTime.TickRate * 20);

            // Позиционное расталкивание не гарантирует ноль перекрытий под постоянным напором к центру, но
            // толпа не должна схлопнуться: глубоко вложенных пар (ближе половины контакта) почти нет.
            float2[] positions = new float2[count];
            for (int i = 0; i < count; i++) positions[i] = sim.Current[i].Position;

            int deepOverlaps = 0;
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    if (math.distance(positions[i], positions[j]) < Contact * 0.5f) deepOverlaps++;
                }
            }

            Assert.That(deepOverlaps, Is.LessThan(count / 100), $"{deepOverlaps} deeply overlapping pairs");
        }

        [Test]
        public void SameSeedGivesTheSameCrowd()
        {
            const int count = 1500;
            using var first = MakeSim(count, moveSpeed: 4f);
            using var second = MakeSim(count, moveSpeed: 4f);
            var ring = new CrowdSpawnRing(float2.zero, 10f, 0.9f);
            first.Respawn(count, ring, 42u);
            second.Respawn(count, ring, 42u);

            first.Step(90);
            for (int i = 0; i < 90; i++) second.Step();

            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(first.Current[i].Position, second.Current[i].Position, $"agent {i} diverged");
                Assert.AreEqual(first.Current[i].Heading, second.Current[i].Heading, $"agent {i} heading diverged");
            }
        }

        [Test]
        public void PreviousHoldsTheStateBeforeTheLastTick()
        {
            using var sim = MakeSim(1, moveSpeed: 3f);
            sim.SetAgents(new[] { new CrowdAgent { Position = new float2(10f, 0f) } });

            sim.Step(2);
            float2 beforeLast = sim.Previous[0].Position;
            float2 last = sim.Current[0].Position;

            float step = 3f * SimTime.TickDuration;
            Assert.That(beforeLast.x, Is.EqualTo(10f - step).Within(1e-4f));
            Assert.That(last.x, Is.EqualTo(10f - 2f * step).Within(1e-4f));
        }

        private static CrowdSim MakeSim(int capacity, float moveSpeed)
        {
            var parameters = new CrowdParams
            {
                TickDuration = SimTime.TickDuration,
                Goal = float2.zero,
                MoveSpeed = moveSpeed,
                StopRadius = 1f,
                SlowDistance = 2f,
                BodyRadius = BodyRadius,
                SeparationStiffness = 0.5f,
                MaxPushPerTick = 0.25f,
                MaxNeighbors = 24,
                TurnRate = math.radians(540f),
            };

            return new CrowdSim(capacity, parameters, SpatialGridLayout.Centered(float2.zero, 40f, Contact));
        }
    }
}
