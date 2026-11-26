using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>
    /// Как выглядит вид толпы: тип (фигура и габарит) и ступень (цвет). Вид — тип × число ступеней + ступень.
    /// </summary>
    /// <remarks>
    /// Шов между показом кинетика и его конфигами: стенд держит свои ступени, игра — свои четыре (ГД-решение
    /// 2026-11-24/1), а толпу, трупы и осколки рисует один и тот же показ.
    /// </remarks>
    public interface IKineticArmyLook
    {
        /// <summary>Сколько типов врагов.</summary>
        int TypeCount { get; }

        /// <summary>Сколько ступеней.</summary>
        int TierCount { get; }

        /// <summary>Тип врага вида.</summary>
        KineticEnemyType TypeOf(int kind);

        /// <summary>Ступень вида.</summary>
        int TierOf(int kind);

        /// <summary>Цвет ступени.</summary>
        Color TierColor(int tier);

        /// <summary>Во сколько раз фигура ступени крупнее младшей: ранг = цвет + размер (ГД-решение 2026-11-26/2).</summary>
        float TierSize(int tier);
    }
}
