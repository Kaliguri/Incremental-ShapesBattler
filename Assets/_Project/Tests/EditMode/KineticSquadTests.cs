using System.Collections.Generic;
using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Kinetic
{
    /// <summary>Отряды, залпы, мораль и упреждение (ГД-решение 2026-11-26/2).</summary>
    public sealed partial class KineticSimTests
    {
        [Test]
        public void ArmyStandsInHomogeneousSquadBlocks()
        {
            var ranks = new[]
            {
                new ArmyRank { Kind = Melee, Count = 50, SquadSize = 12 },
                new ArmyRank { Kind = Ranged, Count = 20, BackLine = true, SquadSize = 8 },
            };

            ArmyLayout layout = Formation().Deploy(ranks, float2.zero, new float2(0f, 1f));

            Assert.AreEqual(70, layout.Agents.Length);
            Assert.AreEqual(5 + 3, layout.Squads.Length, "every kind splits into squads of about its squad size");
            var covered = new HashSet<int>();
            foreach (SquadPlan squad in layout.Squads)
            {
                Assert.That(squad.Count, Is.LessThanOrEqualTo(squad.Kind == Melee ? 12 : 8));
                for (int i = squad.Start; i < squad.Start + squad.Count; i++)
                {
                    Assert.IsTrue(covered.Add(i), "a soldier stands in one squad only");
                    Assert.AreEqual(squad.Kind, layout.Agents[i].Kind, "a squad is one type and one rank");
                }
            }

            Assert.AreEqual(70, covered.Count, "every soldier is in a squad");
        }

        [Test]
        public void NoMoreThanKVolleysAtOnce()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            rules.Squads.MaxVolleys = 2;
            using KineticSim sim = MakeSim(16, rules);
            var ring = new CrowdAgent[8];
            for (int i = 0; i < ring.Length; i++)
            {
                math.sincos(i * math.PI * 2f / ring.Length, out float sin, out float cos);
                ring[i] = new CrowdAgent { Position = new float2(cos, sin) * 7f, Kind = Ranged };
            }

            sim.Deploy(ring, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            int shots = 0;
            for (int t = 0; t < SimTime.TickRate * 8; t++)
            {
                sim.Step();
                int running = 0;
                foreach (KineticSquad squad in sim.Squads)
                {
                    if (squad.VolleyClock >= 0f) running++;
                }

                Assert.That(running, Is.LessThanOrEqualTo(2), "the army never fires more than K volleys at once");
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.EnemyShot) shots++;
                }
            }

            Assert.That(shots, Is.GreaterThan(8), "squads in range still fire, taking turns");
        }

        [Test]
        public void SquadFiresOneVolleyWithinTheSpread()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(16, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Ranged, Count = 8, SquadSize = 8 } }, float2.zero, new float2(0f, 1f));
            for (int i = 0; i < layout.Agents.Length; i++) layout.Agents[i].Position -= new float2(0f, 3f);
            layout.Squads[0].Anchor -= new float2(0f, 3f);
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            var ticks = new List<int>();
            for (int t = 0; t < SimTime.TickRate * 4 && ticks.Count < 8; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.EnemyShot) ticks.Add(t);
                }
            }

            Assert.AreEqual(8, ticks.Count, "every soldier of the squad fires in the volley");
            float spread = (ticks[ticks.Count - 1] - ticks[0]) * SimTime.TickDuration;
            Assert.That(spread, Is.LessThanOrEqualTo(rules.Squads.VolleySpread + SimTime.TickDuration * 1.5f),
                "a volley is one burst shifted by up to the spread, not a rain");
        }

        [Test]
        public void LobLeadsAWalkingHeroAndDoesNotHome()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 2f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;
            Assert.IsTrue(sim.TryOrder(new float2(15f, 0f)));

            float heroAtLaunch = 0f;
            for (int t = 0; t < SimTime.TickRate * 4 && sim.Shots.Length == 0; t++)
            {
                sim.Step();
                heroAtLaunch = sim.Hero.Position.x;
            }

            Assert.That(sim.Shots.Length, Is.GreaterThan(0), "the archer fired");
            float2 target = sim.Shots[0].Target;
            Assert.That(target.x - heroAtLaunch, Is.GreaterThan(1f), "the lob aims where the hero is going, not where he stands");

            sim.Step(5);
            Assert.That(sim.Shots.Length, Is.GreaterThan(0));
            Assert.AreEqual(target, sim.Shots[0].Target, "a shot in the air does not follow the hero");
        }

        [Test]
        public void LeadStopsAtTheOrderPoint()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            rules.HeroSpeed = 1.5f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;
            const float stop = 2.2f;
            Assert.IsTrue(sim.TryOrder(new float2(stop, 0f)));

            // Выстрел должен прийти, пока приказ ещё идёт: иначе упреждению нечего ограничивать.
            float heroAtLaunch = 0f;
            for (int t = 0; t < SimTime.TickRate * 4 && sim.Shots.Length == 0; t++)
            {
                sim.Step();
                heroAtLaunch = sim.Hero.Position.x;
            }

            Assert.That(sim.Shots.Length, Is.GreaterThan(0));
            Assert.AreEqual(HeroOrder.Move, sim.Hero.Order, "the archer fired while the hero still walked to the point");
            float unclamped = heroAtLaunch + sim.Hero.WalkVelocity.x * sim.Shots[0].Duration;
            Assert.That(unclamped, Is.GreaterThan(stop), "without the clamp the lead would overshoot the point");
            Assert.That(sim.Shots[0].Target.x, Is.LessThanOrEqualTo(stop + 1e-3f), "the hero stops at the order point, and so does the lead");
        }

        [Test]
        public void BearerDeathCostsTheSquadMorale()
        {
            KineticRules rules = Rules();
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(8, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Melee, Count = 4, SquadSize = 4 } }, float2.zero, new float2(0f, 1f));
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), KineticLoadout.Open(rules), new KineticLevelScale { Hp = 0.1f, Gold = 1f }, 3u);

            uint bearer = sim.Squads[0].BearerId;
            Assert.AreNotEqual(0u, bearer, "a rabble squad carries a simple banner");
            int index = -1;
            for (int i = 0; i < sim.Crowd.Count; i++)
            {
                if (sim.Enemies[i].Id == bearer) index = i;
            }

            sim.Crowd.AddVelocity(index, float2.zero, 30f);
            sim.Step(SimTime.TickRate * 3);

            KineticSquad squad = sim.Squads[0];
            Assert.AreEqual(3, squad.Alive);
            Assert.AreEqual(0u, squad.BearerId);
            Assert.That(squad.Morale, Is.EqualTo(60f - 40f / 4f - 25f).Within(1e-3f), "a quarter of the squad lost and its banner fell");
        }

        [Test]
        public void RoutChainsToNeighboursAndRoutersCountAsKills()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 1000f;
            rules.Squads.RabbleMorale = 10f;
            rules.Squads.BearerMorale = 0f;
            using KineticSim sim = MakeSim(16, rules);
            ArmyLayout layout = Formation().Deploy(new[] { new ArmyRank { Kind = Melee, Count = 8, SquadSize = 4 } }, float2.zero, new float2(0f, 1f));
            sim.Deploy(layout, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            int routs = 0;
            for (int t = 0; t < SimTime.TickRate * 20 && sim.Outcome == BattleOutcome.None; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.SquadRouted) routs++;
                }
            }

            Assert.AreEqual(2, routs, "one squad broke, and its flight broke the neighbour");
            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome, "only routers left — the battle is won");
            Assert.AreEqual(8, sim.Kills, "routers count as killed");
            Assert.AreEqual(8d, sim.Gold, 1e-6, "and pay their gold once");
        }
    }
}
