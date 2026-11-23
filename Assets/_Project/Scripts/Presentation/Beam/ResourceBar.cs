using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Вид полосы ресурса героя: от него толщина и цвет заливки.</summary>
    public enum ResourceKind
    {
        Shield = 0,
        Health = 1,
        Mana = 2,
    }

    /// <summary>
    /// Полоса ресурса героя для HUD: заливка по доле и подпись поверх.
    /// </summary>
    /// <remarks>
    /// HUD кинетика собирается из неё в фазе 8 (ГД-решение 2026-11-23/33). Толщина по виду — /30: щит толще всех (это
    /// основное HP, /19), HP тонкая, мана средняя. Заливка — ширина в процентах, без анимации: плавность добавит HUD.
    /// </remarks>
    [UxmlElement]
    public partial class ResourceBar : VisualElement
    {
        private readonly VisualElement _fill;
        private readonly Label _label;
        private ResourceKind _kind;

        public ResourceBar()
        {
            AddToClassList("resource-bar");
            _fill = new VisualElement { name = "fill", pickingMode = PickingMode.Ignore };
            _fill.AddToClassList("resource-bar__fill");
            Add(_fill);
            _label = new Label { name = "label", pickingMode = PickingMode.Ignore };
            _label.AddToClassList("resource-bar__label");
            Add(_label);
            Kind = ResourceKind.Shield;
            SetValue(1f, 1f);
        }

        /// <summary>Вид полосы.</summary>
        [UxmlAttribute]
        public ResourceKind Kind
        {
            get => _kind;
            set
            {
                RemoveFromClassList(KindClass(_kind));
                _kind = value;
                AddToClassList(KindClass(_kind));
            }
        }

        /// <summary>Заполненная доля 0..1.</summary>
        public float Share { get; private set; }

        /// <summary>Значение и максимум; нулевой максимум — пустая полоса.</summary>
        public void SetValue(float current, float max)
        {
            Share = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            _fill.style.width = Length.Percent(Share * 100f);
        }

        /// <summary>Подпись поверх полосы (уже в нужном регистре); пустая прячется.</summary>
        public void SetLabel(string text)
        {
            _label.text = text ?? string.Empty;
            _label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static string KindClass(ResourceKind kind) => "resource-bar--" + kind.ToString().ToLowerInvariant();
    }
}
