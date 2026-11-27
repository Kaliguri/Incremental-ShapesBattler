using System;
using System.Collections.Generic;
using MessagePipe;
using System.Globalization;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// Всплывающие цифры золота за убийства и урона по герою, слитые по клеткам арены и окнам времени.
    /// </summary>
    /// <remarks>
    /// Карточка <c>gdd/70-gamefeel-art/style.md</c>: «цифры агрегируются и ограничиваются числом за кадр». Золото всех
    /// убийств в одной клетке арены за окно <see cref="VfxConfig.NumberWindow"/> встаёт одной цифрой «+N» там, где
    /// погибли враги; урон по герою — одной красной «−N» над ним. Цифры — метки UI Toolkit из пула, позиция берётся
    /// из мира через камеру. Время цифр — время боя, как у VFX. Массовая смерть за кадр — не меньше
    /// <see cref="VfxConfig.MultiKill"/> — встаёт крупной меткой «×N» над серединой погибших (ГД-решение 2026-11-27/1).
    /// </remarks>
    public sealed class FloatingNumbers : IDisposable
    {
        private readonly VfxConfig _config;
        private readonly Dictionary<int2, Pile> _gold = new Dictionary<int2, Pile>();
        private readonly List<Number> _live = new List<Number>();
        private readonly Stack<Label> _pool = new Stack<Label>();

        private VisualElement _layer;
        private Camera _camera;
        private float _window;
        private float _heroDamage;
        private float2 _heroPosition;
        private int _multiCount;
        private float2 _multiPosition;

        private readonly IDisposable _subscription;

        public FloatingNumbers(VfxConfig config, ISubscriber<KineticEventsBatch> events)
        {
            _config = config;
            _subscription = events.Subscribe(batch => OnEvents(batch.Events));
        }

        public void Dispose() => _subscription.Dispose();

        /// <summary>Слой меток поверх арены; прячется вместе с экраном боя.</summary>
        public void Build(VisualElement parent, Camera camera)
        {
            _camera = camera;
            _layer = new VisualElement { name = "floating-numbers", pickingMode = PickingMode.Ignore };
            _layer.AddToClassList("screen");
            parent.Add(_layer);
        }

        /// <summary>Гасит все цифры: новая попытка.</summary>
        public void Clear()
        {
            foreach (Number number in _live) Release(number.Label);
            _live.Clear();
            _gold.Clear();
            _heroDamage = 0f;
            _window = 0f;
            _multiCount = 0;
        }

        /// <summary>Копит золото и урон кадра в клетки окна.</summary>
        private void OnEvents(NativeArray<KineticEvent> events)
        {
            int kills = 0;
            float2 sum = float2.zero;
            for (int i = 0; i < events.Length; i++)
            {
                KineticEvent e = events[i];
                if (e.Kind == KineticEventKind.Kill)
                {
                    var cell = (int2)math.floor(e.Position / _config.NumberCell);
                    _gold.TryGetValue(cell, out Pile pile);
                    pile.Sum += e.Gold;
                    pile.Position += e.Position;
                    pile.Count++;
                    _gold[cell] = pile;
                    kills++;
                    sum += e.Position;
                }
                else if (e.Kind == KineticEventKind.HeroHit)
                {
                    _heroDamage += e.Value;
                    _heroPosition = e.Position;
                }
            }

            if (kills >= _config.MultiKill && kills > _multiCount)
            {
                _multiCount = kills;
                _multiPosition = sum / kills;
            }
        }

        /// <summary>Сливает окно в цифры и двигает живые на <paramref name="dt"/> секунд боевого времени.</summary>
        public void Tick(float dt)
        {
            if (_layer == null || dt <= 0f) return;

            _window += dt;
            if (_multiCount > 0)
            {
                Spawn(_multiPosition, 1.6f, "×" + _multiCount.ToString(CultureInfo.InvariantCulture), "floating-number--multi");
                _multiCount = 0;
            }

            if (_window >= _config.NumberWindow)
            {
                _window = 0f;
                foreach (KeyValuePair<int2, Pile> pair in _gold)
                    Spawn(pair.Value.Position / pair.Value.Count, 0.8f, "+" + Amount(pair.Value.Sum), "floating-number--gold");
                _gold.Clear();

                if (_heroDamage > 0f) Spawn(_heroPosition, 2f, "−" + Amount(_heroDamage), "floating-number--hurt");
                _heroDamage = 0f;
            }

            for (int i = _live.Count - 1; i >= 0; i--)
            {
                Number number = _live[i];
                number.Age += dt;
                float t = number.Age / _config.NumberLife;
                if (t >= 1f)
                {
                    Release(number.Label);
                    _live.RemoveAt(i);
                    continue;
                }

                _live[i] = number;
                Place(number, t);
            }
        }

        private void Spawn(float2 position, float height, string text, string className)
        {
            if (_live.Count >= _config.MaxNumbers) return;

            Label label = _pool.Count > 0 ? _pool.Pop() : MakeLabel();
            label.text = text;
            label.EnableInClassList("floating-number--gold", className == "floating-number--gold");
            label.EnableInClassList("floating-number--hurt", className == "floating-number--hurt");
            label.EnableInClassList("floating-number--multi", className == "floating-number--multi");
            label.style.display = DisplayStyle.Flex;
            var number = new Number { Label = label, World = new Vector3(position.x, height, position.y) };
            _live.Add(number);
            Place(number, 0f);
        }

        private void Place(Number number, float t)
        {
            Vector3 world = number.World + Vector3.up * (_config.NumberRise * t);
            Vector2 panel = RuntimePanelUtils.CameraTransformWorldToPanel(_layer.panel, world, _camera);
            number.Label.style.left = panel.x;
            number.Label.style.top = panel.y;
            number.Label.style.opacity = 1f - t * t;
        }

        private Label MakeLabel()
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("floating-number");
            _layer.Add(label);
            return label;
        }

        private void Release(Label label)
        {
            label.style.display = DisplayStyle.None;
            _pool.Push(label);
        }

        private static string Amount(float value) => (value >= 10f ? Mathf.Round(value) : Mathf.Round(value * 10f) / 10f).ToString("0.#", CultureInfo.InvariantCulture);

        private struct Pile
        {
            public float Sum;
            public float2 Position;
            public int Count;
        }

        private struct Number
        {
            public Label Label;
            public Vector3 World;
            public float Age;
        }
    }
}
