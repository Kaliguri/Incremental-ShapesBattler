using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Плашка соцсетей по рефу Heat: заголовок на заливке акцентом и ряд кнопок-знаков YouTube, X, Discord, Telegram.
    /// </summary>
    /// <remarks>Вид — реф <c>heat-01-home</c>, правая нижняя плашка; состав — ГД-решение 2026-11-23/35.</remarks>
    [UxmlElement]
    public partial class BeamSocialCard : VisualElement
    {
        /// <summary>Знаки по порядку слева направо.</summary>
        public static readonly Glyph[] Networks = { Glyph.YouTube, Glyph.X, Glyph.Discord, Glyph.Telegram };

        private readonly Label _title;
        private readonly List<IconButton> _buttons = new List<IconButton>();

        public BeamSocialCard()
        {
            AddToClassList("beam-social");
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("beam-social__title");
            Add(_title);
            var row = new VisualElement { name = "row" };
            row.AddToClassList("beam-social__row");
            foreach (Glyph network in Networks)
            {
                Glyph captured = network;
                var button = new IconButton(network) { name = network.ToString().ToLowerInvariant() };
                button.Clicked += () => NetworkRequested?.Invoke(captured);
                row.Add(button);
                _buttons.Add(button);
            }

            Add(row);
        }

        /// <summary>Игрок нажал знак соцсети.</summary>
        public event Action<Glyph> NetworkRequested;

        /// <summary>Кнопки-знаки: экран кладёт их в навигацию стрелками.</summary>
        public IReadOnlyList<BeamPressable> Buttons => _buttons;

        /// <summary>Заголовок плашки (уже в нужном регистре).</summary>
        public void SetTitle(string title) => _title.text = title;

        private sealed class IconButton : BeamPressable
        {
            public IconButton(Glyph glyph)
            {
                AddToClassList("beam-social__button");
                var icon = new BeamGlyph { Glyph = glyph };
                icon.AddToClassList("beam-social__icon");
                Add(icon);
            }
        }
    }
}
