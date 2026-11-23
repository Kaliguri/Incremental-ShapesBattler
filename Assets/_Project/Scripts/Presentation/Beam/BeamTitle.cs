using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Заголовок экрана Beam: капс с разрядкой на заливке акцентом.</summary>
    [UxmlElement]
    public partial class BeamTitle : Label
    {
        public BeamTitle()
        {
            AddToClassList("beam-title");
        }
    }
}
