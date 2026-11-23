using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Ползунок Beam 0..1 с числом в процентах справа.</summary>
    [UxmlElement]
    public partial class BeamSlider : VisualElement
    {
        private readonly Slider _slider;
        private readonly Label _value;

        public BeamSlider()
        {
            AddToClassList("beam-slider");
            _slider = new Slider(0f, 1f) { name = "slider" };
            Add(_slider);
            _value = new Label { name = "value" };
            _value.AddToClassList("beam-slider__value");
            Add(_value);
            _slider.RegisterValueChangedCallback(change =>
            {
                _value.text = Percent(change.newValue);
                ValueChanged?.Invoke(change.newValue);
            });
            SetValueWithoutNotify(0f);
        }

        /// <summary>Игрок сдвинул ползунок; аргумент — новое значение 0..1.</summary>
        public event Action<float> ValueChanged;

        /// <summary>Текущее значение 0..1.</summary>
        public float Value => _slider.value;

        /// <summary>Ставит значение без события: экран отражает сохранённое.</summary>
        public void SetValueWithoutNotify(float value)
        {
            float clamped = Mathf.Clamp01(value);
            _slider.SetValueWithoutNotify(clamped);
            _value.text = Percent(clamped);
        }

        private static string Percent(float share) => Mathf.RoundToInt(share * 100f) + "%";
    }
}
