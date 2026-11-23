using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Версия игры у самого края экрана, вне сейф-зоны (ГД-решение 2026-11-23/29).</summary>
    [UxmlElement]
    public partial class VersionTag : Label
    {
        public VersionTag()
        {
            AddToClassList("beam-version");
            pickingMode = PickingMode.Ignore;
            text = "v" + Application.version;
        }
    }
}
