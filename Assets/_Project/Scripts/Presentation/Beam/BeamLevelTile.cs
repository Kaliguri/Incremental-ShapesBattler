using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Плитка уровня: квадрат с номером; текущий залит акцентом, пройденный подписан акцентом, закрытый блеклый и не
    /// нажимается.
    /// </summary>
    /// <remarks>
    /// Уровень в хабе выбирается плиткой, как в карточке уровней прежнего главного меню (ГД-решение 2026-11-23/37).
    /// </remarks>
    [UxmlElement]
    public partial class BeamLevelTile : BeamPressable
    {
        private readonly Label _number;

        public BeamLevelTile()
        {
            AddToClassList("beam-level");
            _number = new Label { name = "number", pickingMode = PickingMode.Ignore };
            _number.AddToClassList("beam-level__number");
            Add(_number);
        }

        /// <summary>Номер уровня на плитке.</summary>
        public void SetNumber(int number) => _number.text = number.ToString();

        /// <summary>Отмечает плитку текущей.</summary>
        public void SetCurrent(bool current) => EnableInClassList("beam-level--current", current);

        /// <summary>Отмечает плитку пройденной.</summary>
        public void SetDone(bool done) => EnableInClassList("beam-level--done", done);
    }
}
