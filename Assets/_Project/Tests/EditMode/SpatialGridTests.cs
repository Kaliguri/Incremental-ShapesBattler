using System.Collections.Generic;
using NUnit.Framework;
using ShapesBattler.Sim.Crowd;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Crowd
{
    public sealed class SpatialGridTests
    {
        private const float CellSize = 0.64f;

        [Test]
        public void EveryAgentLandsExactlyOnceInItsOwnCell()
        {
            var layout = SpatialGridLayout.Centered(float2.zero, 20f, CellSize);
            using var agents = RandomAgents(3000, 18f, 7u);
            using var grid = new SpatialGrid(layout, agents.Length);

            grid.ScheduleBuild(agents, agents.Length, default).Complete();

            var seen = new int[agents.Length];
            for (int cell = 0; cell < layout.CellCount; cell++)
            {
                int start = grid.CellStart[cell];
                int end = grid.CellStart[cell + 1];
                Assert.LessOrEqual(start, end, $"cell {cell} has a negative range");

                for (int k = start; k < end; k++)
                {
                    int agent = grid.SortedAgents[k];
                    seen[agent]++;
                    Assert.AreEqual(cell, layout.CellIndex(layout.CellCoord(agents[agent].Position)), $"agent {agent} sits in a foreign cell");
                    if (k > start) Assert.Less(grid.SortedAgents[k - 1], agent, "agents inside a cell must be ascending");
                }
            }

            Assert.AreEqual(agents.Length, grid.CellStart[layout.CellCount], "the sentinel must equal the agent count");
            CollectionAssert.AreEqual(Enumerable(agents.Length, 1), seen, "every agent must be listed exactly once");
        }

        [Test]
        public void NeighbourLookupMatchesBruteForce()
        {
            var layout = SpatialGridLayout.Centered(float2.zero, 10f, CellSize);
            using var agents = RandomAgents(1500, 9f, 11u);
            using var grid = new SpatialGrid(layout, agents.Length);
            grid.ScheduleBuild(agents, agents.Length, default).Complete();

            var found = new List<int>();
            for (int probe = 0; probe < agents.Length; probe += 37)
            {
                float2 position = agents[probe].Position;
                grid.CollectNeighbors(agents, position, CellSize, found);
                found.Sort();

                var expected = new List<int>();
                for (int i = 0; i < agents.Length; i++)
                {
                    if (math.distancesq(agents[i].Position, position) < CellSize * CellSize) expected.Add(i);
                }

                CollectionAssert.AreEqual(expected, found, $"neighbours of agent {probe}");
            }
        }

        [Test]
        public void AgentsOutsideTheGridAreClampedIntoEdgeCells()
        {
            var layout = SpatialGridLayout.Centered(float2.zero, 2f, CellSize);

            int2 far = layout.CellCoord(new float2(500f, -500f));

            Assert.AreEqual(new int2(layout.Dimensions.x - 1, 0), far);
        }

        [Test]
        public void PartialCountIgnoresTheTailOfTheBuffer()
        {
            var layout = SpatialGridLayout.Centered(float2.zero, 5f, CellSize);
            using var agents = RandomAgents(100, 4f, 3u);
            using var grid = new SpatialGrid(layout, agents.Length);

            grid.ScheduleBuild(agents, 40, default).Complete();

            Assert.AreEqual(40, grid.CellStart[layout.CellCount]);
            for (int k = 0; k < 40; k++) Assert.Less(grid.SortedAgents[k], 40);
        }

        private static NativeArray<CrowdAgent> RandomAgents(int count, float radius, uint seed)
        {
            var random = new Random(seed);
            var agents = new NativeArray<CrowdAgent>(count, Allocator.Persistent);
            for (int i = 0; i < count; i++)
            {
                agents[i] = new CrowdAgent { Position = random.NextFloat2(new float2(-radius), new float2(radius)) };
            }

            return agents;
        }

        private static int[] Enumerable(int length, int value)
        {
            var result = new int[length];
            for (int i = 0; i < length; i++) result[i] = value;
            return result;
        }
    }
}
