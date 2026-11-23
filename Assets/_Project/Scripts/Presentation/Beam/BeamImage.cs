using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Слот картинки Beam: показывает назначенную текстуру, а пока её нет — картинку-алерт «что-то забыли».
    /// </summary>
    /// <remarks>
    /// Картинка-алерт — ГД-решение 2026-11-23/35: она стоит везде, где своя картинка не назначена, и ставится
    /// автоматически. Поэтому она живёт в USS (<c>.beam-image</c> в <c>Beam.uss</c>, файл <c>Art/UI/MissingImage.jpg</c>), а
    /// назначенная текстура ложится поверх неё инлайн-стилем: снял текстуру — вернулся алерт.
    /// </remarks>
    [UxmlElement]
    public partial class BeamImage : VisualElement
    {
        public BeamImage()
        {
            AddToClassList("beam-image");
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Назначенная картинка; <c>null</c> — картинка-алерт.</summary>
        public void SetImage(Texture2D texture)
        {
            if (texture == null) style.backgroundImage = StyleKeyword.Null;
            else style.backgroundImage = new StyleBackground(texture);
        }
    }
}
