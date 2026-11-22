using System;
using System.IO;

namespace ShapesBattler.Meta.Save
{
    /// <summary>
    /// Где игра держит данные на диске: <c>LocalLow/Alebardium/ShapesBattler/</c>.
    /// </summary>
    /// <remarks>
    /// Не <c>Application.persistentDataPath</c>: он растёт из названия продукта, а оно рабочее и сменится, унеся
    /// сейвы игроков. Кодовые имена здесь не меняются никогда. <see cref="Saves"/> — прогресс (кандидат в облако),
    /// <see cref="Local"/> — данные этого компьютера (разрешение экрана в облако ехать не должно).
    /// </remarks>
    public static class GameDataPath
    {
        /// <summary>Кодовое имя студии в пути. Не менять.</summary>
        public const string Studio = "Alebardium";

        /// <summary>Кодовое имя игры в пути. Не менять.</summary>
        public const string Game = "ShapesBattler";

        /// <summary>Корень данных игры.</summary>
        public static string Root
        {
            get
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                DirectoryInfo appData = Directory.GetParent(localAppData);
                if (appData == null) throw new InvalidOperationException($"LocalAppData '{localAppData}' has no parent folder.");
                return Path.Combine(appData.FullName, "LocalLow", Studio, Game);
            }
        }

        /// <summary>Прогресс игрока.</summary>
        public static string Saves => Path.Combine(Root, "Saves");

        /// <summary>Данные этого компьютера.</summary>
        public static string Local => Path.Combine(Root, "Local");
    }
}
