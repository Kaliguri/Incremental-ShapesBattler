namespace ShapesBattler.Content
{
    /// <summary>Фигура, которой рисуется враг. Значения уходят в конфиги: только дописываются в конец.</summary>
    public enum EnemyShape
    {
        Cube = 0,
        HexPrism = 1,
        Pyramid = 2,

        /// <summary>Клин — трёхгранная призма остриём вперёд: кава.</summary>
        Wedge = 3,

        /// <summary>Ромб — четырёхгранная бипирамида: ассасин.</summary>
        Diamond = 4,

        /// <summary>Дротик — пирамида остриём вниз: ныряльщик.</summary>
        Dart = 5,
    }
}
