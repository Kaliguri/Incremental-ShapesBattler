namespace ShapesBattler.Meta.Save
{
    /// <summary>Акцентный цвет интерфейса. Значение уходит в файл настроек: члены только дописываются в конец.</summary>
    /// <remarks>
    /// Акцент — основной цвет UI поверх режима <see cref="UiTheme"/>: каждый из четырёх определён и для тёмного, и для
    /// светлого режима (ГД-решение 2026-11-23/34). Лазурь — прежний акцент мокапа <c>look-v1</c>.
    /// </remarks>
    public enum UiAccent
    {
        Azure = 0,
        Amber = 1,
        Jade = 2,
        Amethyst = 3,
    }
}
