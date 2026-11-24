using UnityEditor;

namespace ShapesBattler.Presentation.Editor
{
    /// <summary>
    /// Одинаковый импорт для библиотеки глифов game-icons.net: белый глиф на прозрачном, мипы для мелкого показа.
    /// </summary>
    /// <remarks>
    /// Глиф рисуется в плитке дерева (~40 px) и в окне редактора дерева, поэтому 512 px исходника режутся до 256, а мипы
    /// убирают зубцы при уменьшении. Правило висит на папке, а не на каждом .meta: новая иконка, брошенная в папку,
    /// импортируется так же без ручной настройки. Лицензия и авторы — <c>LICENSE-game-icons.md</c> в той же папке.
    /// </remarks>
    public sealed class GameIconImport : AssetPostprocessor
    {
        /// <summary>Папка библиотеки глифов.</summary>
        public const string Folder = "Assets/_Project/Art/UI/GameIcons/";

        private const int MaxSize = 256;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder, System.StringComparison.Ordinal)) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            importer.maxTextureSize = MaxSize;
        }
    }
}
