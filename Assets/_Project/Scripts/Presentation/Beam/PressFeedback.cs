using System;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Состояние «зажато» у нажимаемого элемента: пока левая кнопка нажата и ещё не отпущена, элемент утапливается
    /// (класс <see cref="DownClass"/>), отпущена или курсор ушёл — возвращается.
    /// </summary>
    /// <remarks>
    /// ГД-решение 2026-11-25/1: у всех кнопок Beam есть отклик на нажатие до отпускания. Псевдокласс <c>:active</c> UI
    /// Toolkit ставит только элементам с <c>Clickable</c>, а нажимаемые Beam ловят <c>ClickEvent</c> сами; поэтому
    /// состояние ведёт свой класс, а вид — одно правило в <c>Beam.uss</c> для всех. Плавность даёт USS-переход на классе
    /// <see cref="ClassName"/>, без твина: нажатие — это мгновенный отклик, а не анимация.
    /// </remarks>
    public static class PressFeedback
    {
        /// <summary>Класс элемента с откликом: на нём висит переход.</summary>
        public const string ClassName = "beam-press";

        /// <summary>Класс зажатого элемента.</summary>
        public const string DownClass = "beam-press--down";

        /// <summary>Вешает отклик на элемент; <paramref name="canPress"/> — можно ли нажать сейчас (выключенный не утапливается).</summary>
        public static T Attach<T>(T element, Func<bool> canPress = null) where T : VisualElement
        {
            element.AddToClassList(ClassName);
            element.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0 && (canPress == null || canPress())) element.AddToClassList(DownClass);
            });
            element.RegisterCallback<PointerUpEvent>(_ => element.RemoveFromClassList(DownClass));
            element.RegisterCallback<PointerLeaveEvent>(_ => element.RemoveFromClassList(DownClass));
            element.RegisterCallback<PointerCancelEvent>(_ => element.RemoveFromClassList(DownClass));
            return element;
        }
    }
}
