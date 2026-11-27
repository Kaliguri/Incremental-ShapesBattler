using System;
using System.Collections.Generic;
using LitMotion;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Каскад появления экрана: элементы всплывают снизу и проявляются по очереди. Один на экран — новый запуск
    /// гасит недоигранный, иначе два твина спорили бы за одно свойство.
    /// </summary>
    /// <remarks>
    /// Эффекты UI экранов меты — ГД-решение 2026-11-27/1 (дерево получило свои ещё в 2026-11-25/1). Время — без
    /// масштаба: меню живёт и на паузе боя. Каскад только на входе в экран: перерисовка того же экрана его не играет.
    /// </remarks>
    public sealed class UiCascade
    {
        private const float Seconds = 0.34f;
        private const float Stagger = 0.05f;
        private const float Rise = 22f;

        private readonly List<MotionHandle> _motions = new List<MotionHandle>();

        /// <summary>Проигрывает каскад по элементам в порядке списка; пустые пропускает.</summary>
        public void Play(IReadOnlyList<VisualElement> elements)
        {
            Stop();
            int order = 0;
            foreach (VisualElement element in elements)
            {
                if (element == null) continue;

                Set(element, 0f);
                VisualElement target = element;
                _motions.Add(LMotion.Create(0f, 1f, Seconds)
                    .WithDelay(order++ * Stagger)
                    .WithEase(Ease.OutCubic)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .Bind(t => Set(target, t)));
            }
        }

        /// <summary>Обрывает каскад; элементы встают на место сразу.</summary>
        public void Stop()
        {
            foreach (MotionHandle motion in _motions)
            {
                if (motion.IsActive()) motion.Complete();
            }

            _motions.Clear();
        }

        private static void Set(VisualElement element, float t)
        {
            // В конце инлайн-стиль снимается: иначе непрозрачность 1 перебила бы блеклость выключенной плитки из USS.
            if (t >= 1f)
            {
                element.style.opacity = StyleKeyword.Null;
                element.style.translate = StyleKeyword.Null;
                return;
            }

            element.style.opacity = t;
            element.style.translate = new Translate(0f, Rise * (1f - t));
        }
    }

    /// <summary>
    /// Шторка между экранами меты: экран закрыт ромбами, и они схлопываются от центра к краям, открывая новый экран.
    /// </summary>
    /// <remarks>
    /// ГД-решение 2026-11-27/1, ромб — эмблема игры. Шторка только открывает: экраны меняются мгновенно, как и
    /// раньше, а ромбы прячут сам миг подмены. Так переход не держит ввод и не откладывает смену режима — машине
    /// режимов не нужно ждать анимацию. Шторка не ловит указатель.
    /// </remarks>
    public sealed class ScreenWipe
    {
        private const float Cell = 150f;
        private const float Seconds = 0.26f;
        private const float Spread = 0.22f;

        private readonly List<VisualElement> _rhombs = new List<VisualElement>();
        private readonly List<MotionHandle> _motions = new List<MotionHandle>();
        private VisualElement _layer;

        /// <summary>Кладёт слой шторки поверх <paramref name="parent"/>.</summary>
        public void Build(VisualElement parent)
        {
            _layer = new VisualElement { name = "screen-wipe", pickingMode = PickingMode.Ignore };
            _layer.AddToClassList("screen-wipe");
            parent.Add(_layer);
            Show(_layer, false);
        }

        /// <summary>Открывает экран: ромбы схлопываются от центра.</summary>
        public void Play()
        {
            if (_layer == null) return;

            Rect area = _layer.parent.layout;
            if (float.IsNaN(area.width) || area.width <= 0f) return;

            foreach (MotionHandle motion in _motions)
            {
                if (motion.IsActive()) motion.Cancel();
            }

            _motions.Clear();
            _layer.BringToFront();
            Show(_layer, true);

            int columns = Mathf.CeilToInt(area.width / Cell) + 1;
            int rows = Mathf.CeilToInt(area.height / Cell) + 1;
            while (_rhombs.Count < columns * rows)
            {
                var rhomb = new VisualElement { pickingMode = PickingMode.Ignore };
                rhomb.AddToClassList("screen-wipe__rhomb");
                _layer.Add(rhomb);
                _rhombs.Add(rhomb);
            }

            var center = new Vector2(area.width * 0.5f, area.height * 0.5f);
            float farthest = center.magnitude;
            float size = Cell * 1.45f;
            for (int i = 0; i < _rhombs.Count; i++)
            {
                VisualElement rhomb = _rhombs[i];
                bool used = i < columns * rows;
                Show(rhomb, used);
                if (!used) continue;

                var at = new Vector2(i % columns * Cell, i / columns * Cell);
                rhomb.style.left = at.x - size * 0.5f;
                rhomb.style.top = at.y - size * 0.5f;
                rhomb.style.width = size;
                rhomb.style.height = size;
                rhomb.style.rotate = new Rotate(45f);
                rhomb.style.scale = new Scale(Vector3.one);

                float delay = Vector2.Distance(at, center) / farthest * Spread;
                VisualElement target = rhomb;
                _motions.Add(LMotion.Create(1f, 0f, Seconds)
                    .WithDelay(delay)
                    .WithEase(Ease.InCubic)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .Bind(s => target.style.scale = new Scale(new Vector3(s, s, 1f))));
            }

            _motions.Add(LMotion.Create(0f, 1f, Seconds + Spread)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithOnComplete(() => Show(_layer, false))
                .RunWithoutBinding());
        }

        private static void Show(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

    /// <summary>Мелкие твины UI: счёт до суммы, всплеск ромбиков.</summary>
    public static class UiJuice
    {
        /// <summary>
        /// Число в метке растёт от нуля до <paramref name="to"/> за <paramref name="seconds"/>, замедляясь к концу.
        /// </summary>
        public static MotionHandle CountUp(Label label, double to, float seconds, float delay, Func<double, string> format)
        {
            label.text = format(0d);
            return LMotion.Create(0f, 1f, seconds)
                .WithDelay(delay)
                .WithEase(Ease.OutCubic)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .Bind(t => label.text = format(Math.Round(to * t)));
        }

        /// <summary>
        /// Всплеск ромбиков акцентом из середины <paramref name="origin"/>: разлетаются, крутятся и гаснут. Ромбики живут
        /// в <paramref name="layer"/> и удаляются сами.
        /// </summary>
        public static void Burst(VisualElement layer, VisualElement origin, int count)
        {
            Rect from = origin.worldBound;
            Rect space = layer.worldBound;
            if (float.IsNaN(from.width) || float.IsNaN(space.width)) return;

            var center = new Vector2(from.center.x - space.x, from.center.y - space.y);
            for (int i = 0; i < count; i++)
            {
                var rhomb = new VisualElement { pickingMode = PickingMode.Ignore };
                rhomb.AddToClassList("ui-burst__rhomb");
                layer.Add(rhomb);

                float angle = (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / count;
                float distance = UnityEngine.Random.Range(90f, 190f);
                var to = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.6f) * distance;
                float spin = UnityEngine.Random.Range(-180f, 180f);
                VisualElement target = rhomb;
                LMotion.Create(0f, 1f, UnityEngine.Random.Range(0.6f, 0.9f))
                    .WithEase(Ease.OutCubic)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithOnComplete(() => target.RemoveFromHierarchy())
                    .Bind(t =>
                    {
                        Vector2 at = center + to * t;
                        target.style.left = at.x;
                        target.style.top = at.y;
                        target.style.rotate = new Rotate(45f + spin * t);
                        target.style.opacity = 1f - t * t;
                        float s = 1f - 0.5f * t;
                        target.style.scale = new Scale(new Vector3(s, s, 1f));
                    });
            }
        }
    }
}
