namespace ShapesBattler.Sim.Battle
{
    /// <summary>Чем кончилась попытка.</summary>
    public enum BattleOutcome
    {
        /// <summary>Бой идёт.</summary>
        None = 0,

        /// <summary>Убита вся армия.</summary>
        Victory = 1,

        /// <summary>Герой погиб.</summary>
        Defeat = 2,
    }
}
