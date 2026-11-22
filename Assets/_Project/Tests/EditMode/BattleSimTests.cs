using NUnit.Framework;
using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Battle;
using ShapesBattler.Sim.Crowd;
using Unity.Mathematics;

namespace ShapesBattler.Tests.Battle
{
    public sealed class BattleSimTests
    {
        private const int Melee = 0;
        private const int Ranged = 1;
        private const float HeroRadius = 0.4f;

        [Test]
        public void KillingTheOnlyEnemyWinsAndPaysItsGold()
        {
            using BattleSim sim = MakeSim();
            sim.Begin(Level(goldMultiplier: 1.5f, Wave(melee: 1)), Hero(), 7u);

            RunSeconds(sim, 30f);

            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome);
            Assert.AreEqual(1, sim.Total.Kills);
            Assert.That(sim.Total.Gold, Is.EqualTo(1.5).Within(1e-6));
            Assert.AreEqual(0, sim.Crowd.Count);
        }

        [Test]
        public void AllWavesMustBeClearedForVictory()
        {
            using BattleSim sim = MakeSim();
            sim.Begin(Level(1f, Wave(melee: 2), Wave(melee: 3)), Hero(), 7u);

            RunSeconds(sim, 60f);

            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome);
            Assert.AreEqual(2, sim.WavesSpawned);
            Assert.AreEqual(5, sim.Total.Kills);
        }

        [Test]
        public void AHarmlessStandingMageDiesToMelee()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.MoveSpeed = 0f;
            sim.Begin(Level(1f, Wave(melee: 3)), hero, 7u);

            RunSeconds(sim, 60f);

            Assert.AreEqual(BattleOutcome.Defeat, sim.Outcome);
            Assert.That(sim.Heroes[0].Hp, Is.LessThanOrEqualTo(0f));
        }

        [Test]
        public void KitingMageOutrunsASlowerMeleeForAWhile()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            sim.Begin(Level(1f, Wave(melee: 1)), hero, 7u);

            RunSeconds(sim, 8f);

            Assert.AreEqual(0f, sim.Total.DamageTaken, "the mage is faster than the melee and kites away");
            Assert.That(math.length(sim.Heroes[0].Position), Is.GreaterThan(0.5f), "the mage moved off the centre");
        }

        [Test]
        public void TrackingSpikeHitsAMageWhoNeverDodges()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.DodgeChance = 0f;
            sim.Begin(Level(1f, Wave(ranged: 1)), hero, 7u);

            RunSeconds(sim, 12f);

            Assert.That(sim.Total.SpikesThrown, Is.GreaterThan(1));
            Assert.AreEqual(0, sim.Total.Dodges);
            Assert.That(sim.Total.DamageTaken, Is.GreaterThan(0f), "a kiting mage still eats tracking spikes");
        }

        [Test]
        public void SureDodgeEscapesEverySpikeAndCountersWhenUpgraded()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.DodgeChance = 1f;
            hero.CounterShot = true;
            sim.Begin(Level(1f, Wave(ranged: 1)), hero, 7u);

            RunSeconds(sim, 12f);

            Assert.That(sim.Total.SpikesThrown, Is.GreaterThan(1));
            Assert.AreEqual(0f, sim.Total.DamageTaken);
            Assert.That(sim.Total.Dodges, Is.GreaterThan(0));
            Assert.AreEqual(sim.Total.Dodges, sim.Total.CounterShots);
        }

        [Test]
        public void CounterShotKillsTheThrowerEvenWithoutNormalCasts()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballCooldown = 1000f;
            hero.DodgeChance = 1f;
            hero.CounterShot = true;
            sim.Begin(Level(1f, Wave(ranged: 1)), hero, 7u);

            RunSeconds(sim, 30f);

            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome);
        }

        [Test]
        public void SameSeedPlaysTheSameBattle()
        {
            using BattleSim first = MakeSim();
            using BattleSim second = MakeSim();
            LevelPlan level = Level(1f, Wave(melee: 6, ranged: 2), Wave(melee: 6, ranged: 2));
            first.Begin(level, Hero(), 99u);
            second.Begin(level, Hero(), 99u);

            RunSeconds(first, 20f);
            for (int i = 0; i < SimTime.TickRate * 20; i++) second.Step();

            Assert.AreEqual(first.Heroes[0].Position, second.Heroes[0].Position);
            Assert.AreEqual(first.Heroes[0].Hp, second.Heroes[0].Hp);
            Assert.AreEqual(first.Total.Kills, second.Total.Kills);
            Assert.AreEqual(first.Crowd.Count, second.Crowd.Count);
        }

        [Test]
        public void EveryKillOfAStepComesOutAsAnEventOfThatStep()
        {
            // Кор «толпа — данные»: события наружу пачкой за шаг. Показ и звук верят, что пачка полная.
            using BattleSim sim = MakeSim();
            sim.Begin(Level(1f, Wave(melee: 8, ranged: 2)), Hero(), 9u);

            int killEvents = 0;
            for (int step = 0; step < 60 * 3 && sim.Outcome == BattleOutcome.None; step++)
            {
                sim.Step(10);
                foreach (BattleEvent e in sim.Events)
                {
                    if (e.Kind == BattleEventKind.Kill) killEvents++;
                }
            }

            Assert.That(sim.Total.Kills, Is.GreaterThan(0));
            Assert.AreEqual(sim.Total.Kills, killEvents);
        }

        [Test]
        public void PierceNeedsFewerFireballsForTheSameWave()
        {
            LevelPlan level = Level(1f, Wave(melee: 14));
            using BattleSim plain = MakeSim();
            using BattleSim piercing = MakeSim();
            HeroLoadout pierce = Hero();
            pierce.FireballPierce = 2;
            plain.Begin(level, Hero(), 11u);
            piercing.Begin(level, pierce, 11u);

            RunSeconds(plain, 90f);
            RunSeconds(piercing, 90f);

            Assert.AreEqual(BattleOutcome.Victory, piercing.Outcome);
            Assert.That(piercing.Total.FireballsCast, Is.LessThan(plain.Total.FireballsCast));
        }

        [Test]
        public void MultishotCastsAFullVolleyEachTime()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballCount = 3;
            sim.Begin(Level(1f, Wave(melee: 10)), hero, 5u);

            RunSeconds(sim, 6f);

            Assert.That(sim.Total.FireballsCast, Is.GreaterThan(0));
            Assert.AreEqual(0, sim.Total.FireballsCast % 3, "a volley is always three fireballs");
        }

        [Test]
        public void ExplosionSplashesTheCrowdAroundTheHit()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.ExplosionRadius = 2f;
            sim.Begin(Level(1f, Wave(melee: 12)), hero, 5u);

            RunSeconds(sim, 15f);

            Assert.That(sim.Total.ExplosionDamage, Is.GreaterThan(0f));
        }

        [Test]
        public void ConeAloneKillsTheCrowdThatReachesTheMage()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.MaxHp = 1000f;
            hero.ConeEnabled = true;
            hero.ConeDamage = 2f;
            hero.ConeRange = 4f;
            hero.ConeAngle = 90f;
            hero.ConeCooldown = 1f;
            sim.Begin(Level(1f, Wave(melee: 6)), hero, 5u);

            RunSeconds(sim, 60f);

            Assert.That(sim.Total.ConeCasts, Is.GreaterThan(0));
            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome);
        }

        [Test]
        public void HailAloneKillsByLobbedArrows()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.MaxHp = 1000f;
            hero.HailEnabled = true;
            hero.HailArrows = 5;
            hero.HailDamage = 2f;
            hero.HailCooldown = 1f;
            sim.Begin(Level(1f, Wave(melee: 4)), hero, 5u);

            RunSeconds(sim, 60f);

            Assert.That(sim.Total.HailVolleys, Is.GreaterThan(0));
            Assert.AreEqual(BattleOutcome.Victory, sim.Outcome);
        }

        [Test]
        public void RegenOuthealsASlowContactDrain()
        {
            using BattleSim sim = MakeSim();
            HeroLoadout hero = Hero();
            hero.FireballDamage = 0f;
            hero.MoveSpeed = 0f;
            hero.HpRegen = 2f;
            sim.Begin(Level(1f, Wave(melee: 1)), hero, 5u);

            RunSeconds(sim, 40f);

            Assert.AreEqual(BattleOutcome.None, sim.Outcome, "one melee hits for 1 per second, regen heals 2");
            Assert.That(sim.Heroes[0].Hp, Is.GreaterThan(0f));
        }

        private static void RunSeconds(BattleSim sim, float seconds) => sim.Step((int)(seconds * SimTime.TickRate));

        private static BattleSim MakeSim()
        {
            var crowd = new CrowdParams
            {
                TickDuration = SimTime.TickDuration,
                SlowDistance = 1f,
                SeparationStiffness = 0.5f,
                MaxPushPerTick = 0.25f,
                MaxNeighbors = 24,
                TurnRate = math.radians(540f),
            };

            var kinds = new[]
            {
                new CrowdKind { MoveSpeed = 3f, BodyRadius = 0.32f, StopDistance = HeroRadius + 0.32f },
                new CrowdKind { MoveSpeed = 2.5f, BodyRadius = 0.32f, StopDistance = 8f, RetreatDistance = 6f },
            };

            var enemies = new[]
            {
                new EnemyStats { MaxHp = 3f, Damage = 1f, AttackInterval = 1f, AttackRange = HeroRadius + 0.32f + 0.3f, GoldReward = 1f },
                new EnemyStats
                {
                    MaxHp = 2f, Damage = 1f, AttackInterval = 2.5f, AttackRange = 9f, AttackMode = EnemyAttackMode.Lobbed,
                    ProjectileFlightTime = 1f, GoldReward = 2f,
                },
            };

            var rules = new BattleRules
            {
                ArenaRadius = 20f,
                WallMargin = 4f,
                ThreatRadius = 5f,
                FullKitePressure = 0.5f,
                DashDuration = 0.15f,
                DodgeLeadTime = 0.2f,
                FireballRadius = 0.3f,
                SpikeRadius = 0.4f,
                ExplosionDamageShare = 0.5f,
                HailRange = 14f,
                HailFlightTime = 0.8f,
                HailScatter = 0.6f,
                ArrowRadius = 0.5f,
                SpawnArcDegrees = 90f,
                SpawnSpacing = 0.9f,
                FirstWaveDelay = 0.5f,
            };

            return new BattleSim(256, crowd, kinds, enemies, rules);
        }

        private static HeroLoadout Hero()
        {
            return new HeroLoadout
            {
                MaxHp = 10f,
                MoveSpeed = 4.5f,
                BodyRadius = HeroRadius,
                FireballDamage = 1f,
                FireballCooldown = 1f,
                FireballSpeed = 14f,
                FireballRange = 12f,
                DodgeChance = 0f,
                DashDistance = 2f,
                GoldMultiplier = 1f,
                FireballCount = 1,
            };
        }

        private static WavePlan Wave(int melee = 0, int ranged = 0) => new WavePlan(new[] { melee, ranged }, 15f);

        private static LevelPlan Level(float goldMultiplier, params WavePlan[] waves) => new LevelPlan(1, 1f, goldMultiplier, waves);
    }
}
