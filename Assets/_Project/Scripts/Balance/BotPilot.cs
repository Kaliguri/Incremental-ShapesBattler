using ShapesBattler.Core.Timing;
using ShapesBattler.Sim.Crowd;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;

namespace ShapesBattler.Balance
{
    /// <summary>
    /// Как бот прожимает активки: простая и глупая политика, которой игрок с головой не уступит.
    /// </summary>
    /// <remarks>
    /// Навыки прожимает игрок (ГД-решения 2026-11-23/6, /12), поэтому ритм без них бот бы занижал. Политика нарочно
    /// без хитростей: удары и зоны — в ближайшего врага, оборона — когда рядом летит много вражеских снарядов, зарядку
    /// не копит (тап). Удержания и вторые ступени бот ведёт по состоянию сима, своей памяти у него нет. Решение раз в
    /// <see cref="TicksPerDecision"/> тиков — человеческая реакция, а не покадровый ИИ.
    /// </remarks>
    public static class BotPilot
    {
        /// <summary>Тиков между решениями: 6 при 30 Гц — пять раз в секунду.</summary>
        public const int TicksPerDecision = 6;

        /// <summary>Сколько вражеских снарядов в радиусе разрушения — повод его включить.</summary>
        private const int DestructionShots = 3;

        /// <summary>Сколько вражеских снарядов в радиусе волны — повод тянуть их к себе.</summary>
        private const int NegationShots = 6;

        /// <summary>Сколько секунд бот держит притяжение Волны и блок Разреза.</summary>
        private const float HoldSeconds = 1f;

        /// <summary>Жмёт всё, что готово и уместно. Окна рекаста ведёт игровым временем своего шага: кадров у бота нет.</summary>
        public static void Cast(KineticSim sim)
        {
            sim.PassRealTime(TicksPerDecision * SimTime.TickDuration);
            KineticHero hero = sim.Hero;
            if (!hero.Alive) return;

            KineticSkillRules skills = sim.Rules.Skills;
            int nearest = Nearest(sim.Crowd, hero.Position);
            float2 target = nearest >= 0 ? sim.Crowd.Current[nearest].Position : hero.Position + hero.Facing;
            sim.SetAim(target);

            if (sim.Negation == NegationStage.Pulling && sim.NegationHeld >= HoldSeconds) sim.EndHold(KineticSkill.NegationWave);
            if (sim.Negation == NegationStage.Window) sim.TryCast(KineticSkill.NegationWave, target);
            if (sim.SlashGuard && sim.SlashHeld >= HoldSeconds) sim.EndHold(KineticSkill.VengefulSlash);
            if (sim.BulletHolding) sim.TryCast(KineticSkill.TelekineticBullet, hero.Position + math.normalizesafe(target - hero.Position) * skills.BulletRange);

            if (nearest >= 0)
            {
                float distance = math.distance(target, hero.Position);
                sim.TryCast(KineticSkill.EnergyFist, target);
                if (distance <= skills.VortexMaxRange) sim.TryCast(KineticSkill.Tornado, target);
                if (distance <= skills.ImpaleRange) sim.TryCast(KineticSkill.Impale, target);
                if (distance <= skills.CollapseMaxRange) sim.TryCast(KineticSkill.Collapse, target);
                if (distance <= skills.StasisMaxRange) sim.TryCast(KineticSkill.Stasis, target);
                if (distance <= skills.BulletMaxRange && !sim.BulletHolding) sim.TryCast(KineticSkill.TelekineticBullet, target);
                if (distance <= skills.DashMaxDistance) sim.TryCast(KineticSkill.EnergyDash, target);

                // Сдвиг — течение от героя: строй, идущий на него, вязнет.
                if (distance <= skills.ShiftMaxRange) sim.TryCast(KineticSkill.Shift, target + math.normalizesafe(target - hero.Position), 0f, target);
            }

            int near = HostileShotsWithin(sim.Shots, hero.Position, skills.DestructionRadius * 1.5f);
            if (near >= DestructionShots) sim.TryCast(KineticSkill.Destruction, hero.Position);
            if (near >= DestructionShots && sim.CooldownLeft(KineticSkill.Destruction) > 0f) sim.TryBeginHold(KineticSkill.VengefulSlash, target);
            if (HostileShotsWithin(sim.Shots, hero.Position, skills.NegationRadius) >= NegationShots) sim.TryBeginHold(KineticSkill.NegationWave, target);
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
