using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Balance
{
    /// <summary>
    /// Как бот прожимает навыки: простая и глупая политика, которой игрок с головой не уступит.
    /// </summary>
    /// <remarks>
    /// Навыки прожимает игрок (ГД-решения 2026-11-23/6, /12), поэтому ритм без них бот бы занижал. Политика нарочно
    /// без хитростей: кулак и вихрь — в ближайшего врага, поток и телекинез — когда рядом летит много вражеских
    /// снарядов. Решение раз в <see cref="TicksPerDecision"/> тиков — человеческая реакция, а не покадровый ИИ.
    /// </remarks>
    public static class BotPilot
    {
        /// <summary>Тиков между решениями: 6 при 30 Гц — пять раз в секунду.</summary>
        public const int TicksPerDecision = 6;

        /// <summary>Сколько вражеских снарядов в радиусе потока — повод его включить.</summary>
        private const int FlowShots = 3;

        /// <summary>Сколько вражеских снарядов в радиусе сферы — повод выпустить телекинез.</summary>
        private const int TelekinesisShots = 6;

        /// <summary>Жмёт всё, что готово и уместно.</summary>
        public static void Cast(KineticSim sim)
        {
            KineticHero hero = sim.Hero;
            if (!hero.Alive) return;

            int nearest = Nearest(sim.Crowd, hero.Position);
            if (nearest >= 0)
            {
                float2 target = sim.Crowd.Current[nearest].Position;
                sim.TryCast(KineticSkill.WindFist, target);
                if (math.distance(target, hero.Position) <= sim.Rules.Skills.VortexMaxRange) sim.TryCast(KineticSkill.Vortex, target);
            }

            KineticSkillRules skills = sim.Rules.Skills;
            if (HostileShotsWithin(sim.Shots, hero.Position, skills.FlowRadius * 1.5f) >= FlowShots) sim.TryCast(KineticSkill.WindFlow, hero.Position);
            if (HostileShotsWithin(sim.Shots, hero.Position, skills.TelekinesisRadius * 0.5f) >= TelekinesisShots) sim.TryCast(KineticSkill.Telekinesis, hero.Position);
        }

        private static int Nearest(CrowdSim crowd, float2 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            NativeArray<CrowdAgent> agents = crowd.Current;
            for (int i = 0; i < crowd.Count; i++)
            {
                float distance = math.distancesq(agents[i].Position, point);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private static int HostileShotsWithin(NativeArray<KineticShot> shots, float2 point, float radius)
        {
            int count = 0;
            float reach = radius * radius;
            for (int i = 0; i < shots.Length; i++)
            {
                if (shots[i].Hostile && math.distancesq(shots[i].Position, point) <= reach) count++;
            }

            return count;
        }
    }
}
