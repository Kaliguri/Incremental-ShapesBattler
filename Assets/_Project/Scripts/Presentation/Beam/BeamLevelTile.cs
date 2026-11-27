using LitMotion;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Плитка уровня: квадрат с номером; текущий залит акцентом, пройденный подписан акцентом, закрытый блеклый и не
    /// нажимается.
    /// </summary>
    /// <remarks>
    /// Уровень в хабе выбирается плиткой, как в карточке уровней прежнего главного меню (ГД-решение 2026-11-23/37).
    /// Текущая плитка «дышит» — медленно набухает и опадает (ГД-решение 2026-11-27/1); твин живёт, пока плитка на
    /// панели.
    /// </remarks>
    [UxmlElement]
    public partial class BeamLevelTile : BeamPressable
    {
        private readonly Label _number;
        private MotionHandle _breath;

        public BeamLevelTile()
        {
            AddToClassList("beam-level");
            _number = new Label { name = "number", pickingMode = PickingMode.Ignore };
            _number.AddToClassList("beam-level__number");
            Add(_number);
            RegisterCallback<DetachFromPanelEvent>(_ => StopBreath());
        }

        /// <summary>Номер уровня на плитке.</summary>
        public void SetNumber(int number) => _number.text = number.ToString();

        /// <summary>Отмечает плитку текущей.</summary>
        public void SetCurrent(bool current)
        {
            EnableInClassList("beam-level--current", current);
            if (!current)
            {
                StopBreath();
                return;
            }

            if (_breath.IsActive()) return;

            _breath = LMotion.Create(1f, 1.07f, 0.9f)
                .WithEase(Ease.InOutSine)
                .WithLoops(-1, LoopType.Yoyo)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .Bind(s => style.scale = new Scale(new Vector3(s, s, 1f)));
        }

        private void StopBreath()
        {
            if (_breath.IsActive()) _breath.Cancel();
            style.scale = StyleKeyword.Null;
        }

        /// <summary>Отмечает плитку пройденной.</summary>
        public void SetDone(bool done) => EnableInClassList("beam-level--done", done);
    }
}
