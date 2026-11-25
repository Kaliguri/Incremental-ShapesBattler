using System;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Тумблер Beam: две половины «ВЫКЛ / ВКЛ», включённая залита акцентом.</summary>
    [UxmlElement]
    public partial class BeamToggle : VisualElement
    {
        private const string OnClass = "beam-toggle__side--on";

        private readonly Button _off;
        private readonly Button _on;
        private bool _value;

        public BeamToggle()
        {
            AddToClassList("beam-toggle");
            _off = MakeSide("off", false);
            _on = MakeSide("on", true);
            Refresh();
        }

        /// <summary>Игрок переключил; аргумент — новое значение.</summary>
        public event Action<bool> ValueChanged;

        /// <summary>Текущее значение.</summary>
        public bool Value => _value;

        /// <summary>Подписи половин (уже в нужном регистре).</summary>
        public void SetLabels(string off, string on)
        {
            _off.text = off;
            _on.text = on;
        }

        /// <summary>Ставит значение без события: экран отражает сохранённое значение.</summary>
        public void SetValueWithoutNotify(bool value)
        {
            _value = value;
            Refresh();
        }

        private Button MakeSide(string sideName, bool sideValue)
        {
            var side = new Button { name = sideName };
            side.AddToClassList("beam-toggle__side");
            PressFeedback.Attach(side);
            side.RegisterCallback<ClickEvent>(_ =>
            {
                if (_value == sideValue) return;

                SetValueWithoutNotify(sideValue);
                ValueChanged?.Invoke(sideValue);
            });
            Add(side);
            return side;
        }

        private void Refresh()
        {
            _off.EnableInClassList(OnClass, !_value);
            _on.EnableInClassList(OnClass, _value);
        }
    }
}
