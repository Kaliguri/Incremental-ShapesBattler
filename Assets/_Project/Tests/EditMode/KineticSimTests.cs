using System.Collections.Generic;
using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Kinetic
{
    public sealed class KineticSimTests
    {
        private const int Melee = 0;
        private const int Ranged = 1;

        [Test]
        public void ArmyStandsInFormationOnOneSideOfTheHero()
        {
            ArmyFormation formation = Formation();
            var ranks = new[]
            {
                new ArmyRank { Kind = Melee, Count = 700 },
                new ArmyRank { Kind = Ranged, Count = 300, BackLine = true },
            };

            CrowdAgent[] army = formation.Deploy(ranks, float2.zero, new float2(0f, 1f));

            Assert.AreEqual(1000, army.Length);
            float meleeFarthest = 0f, rangedNearest = float.MaxValue;
            var cells = new HashSet<int2>();
            foreach (CrowdAgent agent in army)
            {
                Assert.That(agent.Position.y, Is.GreaterThanOrEqualTo(formation.FrontDistance - 1e-3f),
                    "the whole army stands in front of the hero, not around him");
                Assert.IsTrue(cells.Add((int2)math.round(agent.Position * 100f)), "two soldiers on one spot");
                if (agent.Kind == Melee) meleeFarthest = math.max(meleeFarthest, agent.Position.y);
                else rangedNearest = math.min(rangedNearest, agent.Position.y);
            }

            Assert.That(rangedNearest, Is.GreaterThan(meleeFarthest), "the ranged line stands behind the regiments");
        }

        [Test]
        public void ClearingTheArmyWinsAndPaysGoldByLevelAndLoadout()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 1000f;
            using KineticSim sim = MakeSim(8, rules);
            KineticLoadout loadout = KineticLoadout.Open(rules);
            loadout.GoldMultiplier = 2f;
            sim.Deploy(Line(Melee, 2, 1.5f), float2.zero, new float2(0f, 1f), loadout, new KineticLevelScale { Hp = 1f, Gold = 3f }, 3u);

            sim.Step(SimTime.TickRate * 10);

            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome, "the whole army is down");
            Assert.AreEqual(2 * 1d * 3d * 2d, sim.Gold, 1e-6, "kill gold = kind gold x level x loadout");
            float elapsed = sim.Elapsed;
            sim.Step(10);
            Assert.AreEqual(elapsed, sim.Elapsed, "after the outcome the battle stands still");
        }

        [Test]
        public void FallenHeroLosesTheAttempt()
        {
            KineticRules rules = Rules();
            rules.HeroMaxHp = 1f;
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            sim.Step(SimTime.TickRate * 4);

            Assert.AreEqual(BattleOutcome.Defeat, sim.Outcome);
        }

        [Test]
        public void LockedSkillIsNotCast()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(4, rules);
            KineticLoadout loadout = KineticLoadout.Open(rules);
            loadout.Skills = KineticSkillSet.WindFist;
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(40f, 40f), Kind = Melee } }, float2.zero, new float2(0f, 1f), loadout,
                KineticLevelScale.One, 3u);

            Assert.IsFalse(sim.TryCast(KineticSkill.Vortex, new float2(3f, 3f)), "the tree has not opened the vortex yet");
            Assert.IsTrue(sim.TryCast(KineticSkill.WindFist, new float2(3f, 3f)), "the wind fist is given from the start");
        }

        [Test]
        public void LevelScaleRaisesEnemyHp()
        {
            using KineticSim sim = MakeSim(4);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(40f, 40f), Kind = Melee } }, float2.zero, new float2(0f, 1f),
                KineticLoadout.Open(Rules()), new KineticLevelScale { Hp = 2f, Gold = 1f }, 3u);

            Assert.AreEqual(60f, sim.Enemies[0].Hp, 1e-4f);
        }

        [Test]
        public void LoadoutForAnotherArenaIsRejected()
        {
            using KineticSim sim = MakeSim(4);
            KineticRules other = Rules();
            other.ArenaRadius = 40f;

            Assert.Throws<System.ArgumentException>(() => sim.Deploy(new CrowdAgent[0], float2.zero, new float2(0f, 1f),
                KineticLoadout.Open(other), KineticLevelScale.One, 3u));
        }

        [Test]
        public void HeroWalksIntoTheArmyAndPunchesItDown()
        {
            using KineticSim sim = MakeSim(64);
            sim.Deploy(Line(Melee, 20, 6f), float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            sim.Step(SimTime.TickRate * 20);

            Assert.That(sim.Kills, Is.GreaterThan(10), "the hero goes to the nearest and kills with punches");
        }

        [Test]
        public void PunchThrowsTheBodyBack()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0.01f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1.1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            float farthest = 0f;
            for (int i = 0; i < 10; i++)
            {
                sim.Step();
                farthest = math.max(farthest, sim.Crowd.Current[0].Position.y);
            }

            Assert.That(farthest, Is.GreaterThan(1.5f), "a punch is a projectile with knockback");
        }

        [Test]
        public void MeleeShootsAShortShotAfterTheTelegraph()
        {
            // Удар героя сбивает замах (это отдельный тест), поэтому здесь герой не бьёт.
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);
            sim.Immortal = true;

            bool telegraphed = false;
            bool shot = false;
            for (int i = 0; i < SimTime.TickRate * 3 && !shot; i++)
            {
                sim.Step();
                if (sim.Enemies[0].Telegraph > 0f) telegraphed = true;
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind != KineticEventKind.EnemyShot) continue;
                    Assert.IsTrue(telegraphed, "the shot comes only after the squash");
                    shot = true;
                }
            }

            Assert.IsTrue(shot, "the melee enemy attacks with a projectile, not with its body");
        }

        [Test]
        public void CertainDodgeLetsEveryShotMiss()
        {
            KineticRules rules = Rules();
            rules.DodgeChance = 1f;
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(16, rules);
            sim.Deploy(new[]
            {
                new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee },
                new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged },
            }, float2.zero, new float2(0f, 1f), 3u);

            int dodges = 0;
            for (int i = 0; i < SimTime.TickRate * 6; i++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Dodge) dodges++;
                }
            }

            Assert.That(dodges, Is.GreaterThan(2), "dodge is rolled on every shot, short and lobbed");
            Assert.AreEqual(rules.HeroMaxHp, sim.Hero.Hp, "a dodged shot deals nothing");
        }

        [Test]
        public void KnockedEnemyLosesItsWindUp()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            for (int i = 0; i < SimTime.TickRate * 3 && sim.Enemies[0].Telegraph <= 0f; i++) sim.Step();
            Assert.That(sim.Enemies[0].Telegraph, Is.GreaterThan(0f), "the enemy started its wind-up");

            sim.Crowd.AddVelocity(0, float2.zero, 8f);
            sim.Step();

            Assert.AreEqual(CrowdPose.Airborne, sim.Crowd.Current[0].Pose);
            Assert.AreEqual(0f, sim.Enemies[0].Telegraph, "knocking the shooter off its feet before the shot cancels it");
        }

        [Test]
        public void FallFromHeightDealsCappedKineticDamageOnce()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(4f, 0f), Kind = Melee } }, new float2(-50f, 0f), new float2(1f, 0f), 3u);

            float before = sim.Enemies[0].Hp;
            sim.Crowd.AddVelocity(0, float2.zero, 30f);
            sim.Step(SimTime.TickRate * 4);

            Assert.That(before - sim.Enemies[0].Hp, Is.EqualTo(rules.KineticDamageCap).Within(1e-3f),
                "a high fall hits for the cap, and only once");
        }

        [Test]
        public void SameSeedGivesTheSameBattle()
        {
            (int, float) Run()
            {
                using KineticSim sim = MakeSim(256);
                var ranks = new[]
                {
                    new ArmyRank { Kind = Melee, Count = 150 },
                    new ArmyRank { Kind = Ranged, Count = 50, BackLine = true },
                };
                sim.Deploy(Formation().Deploy(ranks, float2.zero, new float2(0f, 1f)), float2.zero, new float2(0f, 1f), 9u);
                sim.Step(SimTime.TickRate * 10);
                return (sim.Kills, sim.Hero.Hp);
            }

            Assert.AreEqual(Run(), Run());
        }

        [Test]
        public void WindFistPushesEveryoneOnItsPathOnce()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(16, rules);
            var line = new CrowdAgent[5];
            for (int i = 0; i < line.Length; i++) line[i] = new CrowdAgent { Position = new float2(-4f, 2f + i * 1.5f), Kind = Melee };
            sim.Deploy(line, new float2(-4f, 0f), new float2(0f, 1f), 3u);
            sim.Immortal = true;

            Assert.IsTrue(sim.TryCast(KineticSkill.WindFist, new float2(-4f, 20f)));
            Assert.IsFalse(sim.TryCast(KineticSkill.WindFist, new float2(-4f, 20f)), "one cast per press");
            sim.Step(SimTime.TickRate);

            int pushed = 0;
            for (int i = 0; i < sim.Crowd.Count; i++)
            {
                if (sim.Crowd.Current[i].Position.y > 2f + 4 * 1.5f + 0.5f || sim.Enemies[i].Hp < 30f) pushed++;
            }

            Assert.That(pushed, Is.GreaterThanOrEqualTo(4), "the wave hits everyone on its path");
            Assert.That(sim.CooldownLeft(KineticSkill.WindFist), Is.GreaterThan(0f));
        }

        [Test]
        public void VortexThrowsBodiesUpAndTheFallHurts()
        {
            using KineticSim sim = MakeSim(64);
            var crowd = new CrowdAgent[30];
            for (int i = 0; i < crowd.Length; i++)
                crowd[i] = new CrowdAgent { Position = new float2(10f + (i % 6) * 0.7f, 10f + (i / 6) * 0.7f), Kind = Melee };
            sim.Deploy(crowd, float2.zero, new float2(1f, 1f), 3u);
            sim.Immortal = true;

            Assert.IsTrue(sim.TryCast(KineticSkill.Vortex, new float2(11.7f, 11.4f)));
            float peak = 0f;
            for (int t = 0; t < SimTime.TickRate * 3; t++)
            {
                sim.Step();
                for (int i = 0; i < sim.Crowd.Count; i++) peak = math.max(peak, sim.Crowd.Current[i].Height);
            }

            int hurt = 0;
            for (int i = 0; i < sim.Crowd.Count; i++)
            {
                if (sim.Enemies[i].Hp < 30f) hurt++;
            }

            Assert.That(peak, Is.GreaterThan(1f), "the vortex lifts bodies");
            Assert.That(hurt + sim.Kills, Is.GreaterThan(5), "damage of the vortex is the fall, through kinetics");
        }

        [Test]
        public void WindFlowMirrorsIncomingShots()
        {
            using KineticSim sim = MakeSim(4);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);

            Assert.IsTrue(sim.TryCast(KineticSkill.WindFlow, float2.zero));
            int reflected = 0;
            for (int t = 0; t < SimTime.TickRate * 4; t++)
            {
                sim.Step();
                foreach (KineticEvent e in sim.Events)
                {
                    if (e.Kind == KineticEventKind.Reflect) reflected++;
                }
            }

            Assert.That(reflected, Is.GreaterThan(0));
            Assert.AreEqual(Rules().HeroMaxHp, sim.Hero.Hp, "a mirrored shot does not reach the hero");
        }

        [Test]
        public void TelekinesisSpherePushesShotsOnItsWayAwayFromTheHero()
        {
            KineticRules rules = Rules();
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;

            for (int t = 0; t < SimTime.TickRate * 4 && (sim.Shots.Length == 0 || sim.Shots[0].Elapsed < 0.45f); t++) sim.Step();
            Assert.That(sim.Shots.Length, Is.GreaterThan(0), "the ranged enemy has a lob in the air");

            Assert.IsTrue(sim.TryCast(KineticSkill.Telekinesis, float2.zero));
            for (int t = 0; t < SimTime.TickRate && sim.Shots.Length > 0 && sim.Shots[0].Hostile; t++) sim.Step();

            Assert.That(sim.Shots.Length, Is.GreaterThan(0));
            KineticShot shot = sim.Shots[0];
            Assert.IsFalse(shot.Hostile, "the sphere front pushed the shot and made it the hero's");
            Assert.That(math.dot(shot.Velocity, shot.Position - sim.Hero.Position), Is.GreaterThan(0f), "it flies away from the hero");
            Assert.AreEqual(ShotShape.Arrow, shot.Shape, "a pushed shot keeps its shape");
        }

        [Test]
        public void ArrowFliesAtTheSameShotSpeedAsAStraightShot()
        {
            using KineticSim sim = MakeSim(4);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;

            for (int t = 0; t < SimTime.TickRate * 4 && sim.Shots.Length == 0; t++) sim.Step();
            Assert.That(sim.Shots.Length, Is.GreaterThan(0));

            KineticShot arrow = sim.Shots[0];
            float distance = math.distance(arrow.Origin, arrow.Target);
            Assert.That(distance / arrow.Duration, Is.EqualTo(sim.Stats[Ranged].ShotSpeed).Within(0.01f),
                "a lob flies as long as its distance takes at the shot speed, not for a fixed time");
        }

        [Test]
        public void ShieldTakesTheHitBeforeHealthAndAlwaysRecharges()
        {
            KineticRules rules = Rules();
            rules.HeroMaxShield = 40f;
            rules.ShieldRegen = 20f;
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            float lowest = rules.HeroMaxShield;
            for (int t = 0; t < SimTime.TickRate * 4; t++)
            {
                sim.Step();
                lowest = math.min(lowest, sim.Hero.Shield);
            }

            Assert.AreEqual(rules.HeroMaxHp, sim.Hero.Hp, "while the shield holds, health is untouched");
            Assert.That(lowest, Is.LessThan(rules.HeroMaxShield), "the shield took the hits");

            sim.Deploy(new[] { new CrowdAgent { Position = new float2(60f, 60f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);
            sim.Step();
            Assert.AreEqual(rules.HeroMaxShield, sim.Hero.Shield, "a fresh deploy starts with a full shield");
        }

        [Test]
        public void SkillNeedsManaAndSpendsIt()
        {
            KineticRules rules = Rules();
            rules.HeroMaxMana = 30f;
            rules.ManaRegen = 0f;
            KineticSkillRules skills = rules.Skills;
            skills.FlowMana = 20f;
            rules.Skills = skills;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(60f, 60f), Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            Assert.IsTrue(sim.TryCast(KineticSkill.WindFlow, float2.zero));
            sim.Step();
            Assert.That(sim.Hero.Mana, Is.EqualTo(10f).Within(1e-3f), "the cast spent its mana");

            sim.Step(SimTime.TickRate * 11);
            Assert.IsFalse(sim.TryCast(KineticSkill.WindFlow, float2.zero), "off cooldown, but not enough mana");
        }

        [Test]
        public void WindFlowHoldsForItsWholeDuration()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(40f, 40f), Kind = Melee } }, float2.zero, new float2(1f, 1f), 3u);

            Assert.IsTrue(sim.TryCast(KineticSkill.WindFlow, float2.zero));
            sim.Step((int)(SimTime.TickRate * (rules.Skills.FlowDuration - 0.2f)));
            Assert.That(sim.FlowLeft, Is.GreaterThan(0f), "the flow is still up near the end of its duration");

            sim.Step(SimTime.TickRate);
            Assert.AreEqual(0f, sim.FlowLeft, "and is gone after it");
        }

        [Test]
        public void TenThousandArmyTickStaysWithinTheFrameBudget()
        {
            const int count = 10000;
            using KineticSim sim = MakeSim(count, WideArena());
            var ranks = new[]
            {
                new ArmyRank { Kind = Melee, Count = 7500 },
                new ArmyRank { Kind = Ranged, Count = 2500, BackLine = true },
            };
            sim.Deploy(Formation().Deploy(ranks, float2.zero, new float2(0f, 1f)), float2.zero, new float2(0f, 1f), 5u);
            sim.Immortal = true;

            // Разогрев: Burst-компиляция и первая сборка сетки не входят в замер.
            sim.Step(SimTime.TickRate);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            const int ticks = SimTime.TickRate * 15;
            int maxShots = 0;
            for (int i = 0; i < ticks; i++)
            {
                if (i % (SimTime.TickRate * 3) == 0) sim.TryCast(KineticSkill.WindFist, new float2(0f, 20f));
                if (i % (SimTime.TickRate * 5) == 0) sim.TryCast(KineticSkill.Vortex, sim.Hero.Position + new float2(0f, 6f));
                sim.Step();
                maxShots = math.max(maxShots, sim.Shots.Length);
            }

            double perTick = clock.Elapsed.TotalMilliseconds / ticks;
            UnityEngine.Debug.Log($"[KineticPerf] 10k army: {perTick:0.00} ms per tick, kills {sim.Kills}, peak shots {maxShots}");

            // Три тика за кадр на ×3 при 60 FPS — меньше трети бюджета кадра на сим.
            Assert.That(perTick, Is.LessThan(5d), "the kinetic sim must hold 10 000 enemies at 30 Hz");
        }

        private static KineticRules WideArena()
        {
            KineticRules rules = Rules();
            rules.ArenaRadius = 140f;
            return rules;
        }

        [Test]
        public void TornadoLiftsBodiesUpItsFunnelAndThrowsThemAtDifferentHeights()
        {
            KineticRules rules = Rules();
            using KineticSim sim = MakeSim(64, rules);
            var crowd = new CrowdAgent[36];
            for (int i = 0; i < crowd.Length; i++)
                crowd[i] = new CrowdAgent { Position = new float2(10f + (i % 6) * 0.7f, 10f + (i / 6) * 0.7f), Kind = Melee };
            sim.Deploy(crowd, float2.zero, new float2(1f, 1f), 3u);
            sim.Immortal = true;

            var peaks = new Dictionary<uint, float>();
            Assert.IsTrue(sim.TryCast(KineticSkill.Vortex, new float2(11.75f, 11.75f)));
            for (int t = 0; t < SimTime.TickRate * 4; t++)
            {
                sim.Step();
                for (int i = 0; i < sim.Crowd.Count; i++)
                {
                    uint id = sim.Enemies[i].Id;
                    peaks[id] = math.max(peaks.TryGetValue(id, out float peak) ? peak : 0f, sim.Crowd.Current[i].Height);
                }
            }

            int low = 0, high = 0;
            foreach (float peak in peaks.Values)
            {
                if (peak > 1f && peak < rules.Skills.VortexHeight * 0.55f) low++;
                if (peak >= rules.Skills.VortexHeight * 0.75f) high++;
            }

            Assert.That(low, Is.GreaterThan(0), "some bodies are thrown out early, low on the funnel");
            Assert.That(high, Is.GreaterThan(0), "some ride the funnel up to its top");
        }

        [Test]
        public void TornadoCatchesShotsAndThrowsThemOutAsTheHeros()
        {
            KineticRules rules = Rules();
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;

            Assert.IsTrue(sim.TryCast(KineticSkill.Vortex, new float2(0f, -3f)));
            bool caught = false, flung = false;
            for (int t = 0; t < SimTime.TickRate * 5 && !flung; t++)
            {
                sim.Step();
                foreach (KineticShot shot in sim.Shots)
                {
                    caught |= shot.TornadoId != 0;
                    flung |= shot.Kind == ShotKind.Flung;
                }
            }

            Assert.IsTrue(caught, "an enemy lob flying through the tornado is caught by its funnel");
            Assert.IsTrue(flung, "the funnel throws it out as the hero's shot");
        }

        [Test]
        public void WindFistKnocksEnemyShotsBack()
        {
            KineticRules rules = Rules();
            rules.HeroSpeed = 0.01f;
            using KineticSim sim = MakeSim(4, rules);
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, -8f), Kind = Ranged } }, float2.zero, new float2(0f, -1f), 3u);
            sim.Immortal = true;

            for (int t = 0; t < SimTime.TickRate * 4 && (sim.Shots.Length == 0 || sim.Shots[0].Elapsed < 0.6f); t++) sim.Step();
            Assert.That(sim.Shots.Length, Is.GreaterThan(0));

            Assert.IsTrue(sim.TryCast(KineticSkill.WindFist, new float2(0f, -8f)));
            sim.Step(4);

            Assert.IsFalse(sim.Shots.Length > 0 && sim.Shots[0].Hostile, "the wave knocks the shot away and it becomes the hero's");
        }

        [Test]
        public void KnockedBodyTumblesAndRecoversItsPoseBeforeActing()
        {
            KineticRules rules = Rules();
            rules.PunchDamage = 0f;
            rules.PunchImpulse = 0f;
            rules.PunchLift = 0f;
            using KineticSim sim = MakeSim(4, rules);
            const float home = 0.7f;
            sim.Deploy(new[] { new CrowdAgent { Position = new float2(0f, 1f), Heading = home, Kind = Melee } }, float2.zero, new float2(0f, 1f), 3u);

            sim.Crowd.AddVelocity(0, new float2(6f, 0f), 9f);
            bool tumbled = false, recovered = false;
            for (int t = 0; t < SimTime.TickRate * 4; t++)
            {
                sim.Step();
                CrowdAgent body = sim.Crowd.Current[0];
                if (body.Pose == CrowdPose.Airborne && math.abs(body.Tumble) > 0.5f) tumbled = true;
                if (body.Pose == CrowdPose.Recovering)
                {
                    recovered = true;
                    Assert.AreEqual(0f, sim.Enemies[0].Telegraph, "a recovering body does not wind up a shot");
                }

                if (recovered && body.Pose == CrowdPose.Standing)
                {
                    Assert.That(body.Heading, Is.EqualTo(home).Within(1e-4f), "it stands back in its home pose");
                    Assert.AreEqual(0f, body.Tumble);
                    break;
                }
            }

            Assert.IsTrue(tumbled, "a thrown body tumbles in the air");
            Assert.IsTrue(recovered, "after landing it spends time on recovery");
        }

        private static CrowdAgent[] Line(int kind, int count, float distance)
        {
            var agents = new CrowdAgent[count];
            for (int i = 0; i < count; i++)
                agents[i] = new CrowdAgent { Position = new float2((i - count * 0.5f) * 0.9f, distance), Kind = kind };
            return agents;
        }

        private static ArmyFormation Formation() => new ArmyFormation
        {
            Spacing = 0.9f,
            FrontDistance = 10f,
            RegimentGap = 2f,
            BackLineGap = 3f,
            Aspect = 3f,
        };

        private static KineticRules Rules() => new KineticRules
        {
            ArenaRadius = 80f,
            HeroRadius = 0.45f,
            HeroSpeed = 5f,
            HeroMaxHp = 300f,
            DodgeChance = 0f,
            PunchInterval = 0.3f,
            PunchReach = 1.2f,
            PunchSpeed = 24f,
            PunchRange = 2.2f,
            PunchRadius = 0.28f,
            PunchDamage = 12f,
            PunchImpulse = 6f,
            PunchLift = 2f,
            KineticMinSpeed = 3f,
            KineticDamagePerSpeed = 2f,
            KineticDamageCap = 15f,
            ShotRadius = 0.15f,
            ShotHeight = 0.35f,
            LobRadius = 0.6f,
            LobArc = 0.2f,
            Skills = new KineticSkillRules
            {
                FistCooldown = 4f, FistRange = 24f, FistSpeed = 11f, FistWidth = 4f, FistLength = 2f, FistHeight = 1.5f,
                FistDamage = 8f, FistImpulse = 18f, FistLift = 8f,
                VortexCooldown = 9f, VortexDuration = 5f, VortexMaxRange = 18f, VortexRadius = 6f, VortexCoreRadius = 1.2f,
                VortexTopRadius = 5f, VortexHeight = 12f, VortexSwirlSpeed = 9f, VortexPullSpeed = 4f, VortexRiseSpeed = 5f,
                VortexEjectSpeed = 12f, VortexEjectMinShare = 0.25f,
                FlowCooldown = 10f, FlowDuration = 4f, FlowRadius = 2.6f,
                ReturnSpeed = 18f, ReturnRange = 40f, ReturnDamageMultiplier = 3f, ReturnImpulse = 5f,
                TelekinesisCooldown = 12f, TelekinesisRadius = 18f, TelekinesisSpeed = 24f,
            },
        };

        private static KineticSim MakeSim(int capacity) => MakeSim(capacity, Rules());

        private static KineticSim MakeSim(int capacity, KineticRules rules)
        {
            var kinds = new[]
            {
                new CrowdKind { MoveSpeed = 3f, BodyRadius = 0.32f, StopDistance = 0.8f },
                new CrowdKind { MoveSpeed = 2.8f, BodyRadius = 0.32f, StopDistance = 8f, RetreatDistance = 6f },
            };
            var stats = new[]
            {
                new KineticEnemyStats
                {
                    MaxHp = 30f, Mass = 1f, Attack = KineticAttack.ShortShot, AttackRange = 1.6f, AttackInterval = 1.2f,
                    TelegraphSeconds = 0.3f, ShotDamage = 3f, ShotSpeed = 12f, ShotRange = 2.2f, Gold = 1f,
                },
                new KineticEnemyStats
                {
                    MaxHp = 30f, Mass = 1f, Attack = KineticAttack.Lob, AttackRange = 9f, AttackInterval = 1.5f,
                    TelegraphSeconds = 0.3f, ShotDamage = 5f, ShotSpeed = 8f, Gold = 2f,
                },
            };
            var crowd = new CrowdParams
            {
                TickDuration = SimTime.TickDuration,
                SlowDistance = 1.5f,
                SeparationStiffness = 0.5f,
                MaxPushPerTick = 0.12f,
                MaxNeighbors = 16,
                TurnRate = math.radians(540f),
            };
            var physics = new CrowdPhysics
            {
                Enabled = true,
                Gravity = 30f,
                GroundFriction = 16f,
                KnockdownSpeed = 4f,
                DownedSeconds = 1.2f,
                StaggerSpeed = 2f,
                DominoMinSpeed = 4f,
                DominoTransfer = 0.55f,
                DominoLift = 0.35f,
                DominoLoss = 0.3f,
                HitHeight = 0.6f,
                MaxSpeed = 30f,
                RestSpeed = 0.5f,
                RecoverSeconds = 0.8f,
                TumbleRate = 0.9f,
                SpinRate = 0.6f,
            };
            return new KineticSim(capacity, crowd, kinds, stats, physics, rules);
        }
    }
}
