using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Соцсеть на плашке «Follow us».</summary>
    public enum SocialNetwork
    {
        YouTube = 0,
        X = 1,
        Discord = 2,
        Telegram = 3,
    }

    /// <summary>
    /// Плашка соцсетей: стекло в рамке, заголовок-тег акцентом и ряд квадратных кнопок с иконками YouTube, X, Discord,
    /// Telegram.
    /// </summary>
    /// <remarks>
    /// Вид — вариант S1 со страницы «8 Меню v2» вайрфреймов (ГД-решение 2026-11-23/36). Иконки — официальные силуэты
    /// Simple Icons (CC0, <c>Art/UI/Social</c>), белые PNG; цвет даёт USS тинтом, поэтому они перекрашиваются палитрой.
    /// </remarks>
    [UxmlElement]
    public partial class BeamSocialCard : VisualElement
    {
        /// <summary>Соцсети по порядку слева направо.</summary>
        public static readonly SocialNetwork[] Networks =
        {
            SocialNetwork.YouTube, SocialNetwork.X, SocialNetwork.Discord, SocialNetwork.Telegram,
        };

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
            foreach (SocialNetwork network in Networks)
            {
                SocialNetwork captured = network;
                var button = new IconButton(network) { name = network.ToString().ToLowerInvariant() };
                button.Clicked += () => NetworkRequested?.Invoke(captured);
                row.Add(button);
                _buttons.Add(button);
            }

            Add(row);
        }

        /// <summary>Игрок нажал иконку соцсети.</summary>
        public event Action<SocialNetwork> NetworkRequested;

        /// <summary>Кнопки-иконки: экран кладёт их в навигацию стрелками.</summary>
        public IReadOnlyList<BeamPressable> Buttons => _buttons;

        /// <summary>Заголовок плашки (уже в нужном регистре).</summary>
        public void SetTitle(string title) => _title.text = title;

        private sealed class IconButton : BeamPressable
        {
            public IconButton(SocialNetwork network)
            {
                AddToClassList("beam-social__button");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("beam-social__icon");
                icon.AddToClassList("beam-social__icon--" + network.ToString().ToLowerInvariant());
                Add(icon);
            }
        }
    }
}
