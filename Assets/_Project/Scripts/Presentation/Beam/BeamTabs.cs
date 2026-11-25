using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Вкладки Beam через слэш: «ОБЩИЕ / УПРАВЛЕНИЕ / ЭКРАН», выбранная — акцентом с чертой снизу.</summary>
    /// <remarks>Листаются по кругу: Q и E на хоткей-баре зовут <see cref="Step"/>.</remarks>
    [UxmlElement]
    public partial class BeamTabs : VisualElement
    {
        private const string TabClass = "beam-tab";
        private const string ActiveClass = "beam-tab--active";

        private readonly List<Button> _tabs = new List<Button>();
        private int _index;

        public BeamTabs()
        {
            AddToClassList("beam-tabs");
        }

        /// <summary>Игрок сменил вкладку; аргумент — новый индекс.</summary>
        public event Action<int> TabChanged;

        /// <summary>Индекс выбранной вкладки.</summary>
        public int Index => _index;

        /// <summary>Число вкладок.</summary>
        public int Count => _tabs.Count;

        /// <summary>Подписи вкладок (уже в нужном регистре); число вкладок задаёт первый вызов.</summary>
        public void SetLabels(IReadOnlyList<string> labels)
        {
            if (_tabs.Count == 0) Build(labels.Count);
            if (labels.Count != _tabs.Count) throw new ArgumentException($"Expected {_tabs.Count} tab labels, got {labels.Count}.", nameof(labels));

            for (int i = 0; i < _tabs.Count; i++) _tabs[i].text = labels[i];
        }

        /// <summary>Выбирает вкладку по кругу и сообщает о смене.</summary>
        public void Select(int index)
        {
            if (_tabs.Count == 0) return;

            _index = (index % _tabs.Count + _tabs.Count) % _tabs.Count;
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].EnableInClassList(ActiveClass, i == _index);
            TabChanged?.Invoke(_index);
        }

        /// <summary>Соседняя вкладка: −1 — влево, +1 — вправо.</summary>
        public void Step(int direction) => Select(_index + direction);

        private void Build(int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    var slash = new Label("/");
                    slash.AddToClassList("beam-tab-slash");
                    Add(slash);
                }

                int index = i;
                var tab = new Button { name = $"tab-{i}" };
                tab.AddToClassList(TabClass);
                tab.RegisterCallback<ClickEvent>(_ => Select(index));
                PressFeedback.Attach(tab);
                Add(tab);
                _tabs.Add(tab);
            }

            _tabs[0].AddToClassList(ActiveClass);
        }
    }
}
