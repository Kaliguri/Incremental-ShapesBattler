namespace ShapesBattler.Meta.Save
{
    /// <summary>Тема интерфейса. Значение уходит в файл настроек: члены только дописываются в конец.</summary>
    /// <remarks>
    /// Тёмная — основная, светлая — вторая (ГД-решение 2026-11-23/7). Поверх режима ставится акцент <see cref="UiAccent"/>
    /// (ГД-решение 2026-11-23/34).
    /// </remarks>
    public enum UiTheme
    {
        Dark = 0,
        Light = 1,
    }
}
