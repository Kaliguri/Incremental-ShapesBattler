using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>Клавиша хоткей-бара экранов меты.</summary>
    public enum HotkeyKey
    {
        Escape = 0,
        Enter = 1,
        Q = 2,
        E = 3,
        Space = 4,
    }

    /// <summary>
    /// Хоткеи экранов меты: одна клавиша — одно <see cref="InputAction"/>, нажатие уходит верхнему открытому бару.
    /// </summary>
    /// <remarks>
    /// Экраны лежат стопкой (меню → настройки → диалог), и один Esc не должен закрыть сразу два слоя: поэтому
    /// клавиши живут здесь в одном экземпляре, а бары только встают в стопку и уходят из неё вместе со своим
    /// экраном. Бой хоткеев меты не слышит: в бою открытых баров нет.
    /// </remarks>
    public sealed class HotkeyRouter : IDisposable
    {
        private static readonly HotkeyKey[] Keys = (HotkeyKey[])Enum.GetValues(typeof(HotkeyKey));

        private readonly List<HotkeyBar> _stack = new List<HotkeyBar>();
        private readonly List<InputAction> _actions = new List<InputAction>();

        public HotkeyRouter()
        {
            foreach (HotkeyKey key in Keys)
            {
                var action = new InputAction($"Meta{key}", InputActionType.Button);
                foreach (string binding in Bindings(key)) action.AddBinding(binding);
                HotkeyKey captured = key;
                action.performed += _ => Route(captured);
                action.Enable();
                _actions.Add(action);
            }
        }

        /// <summary>Подпись клавиши на чипе.</summary>
        public static string Caption(HotkeyKey key)
        {
            switch (key)
            {
                case HotkeyKey.Escape: return "ESC";
                case HotkeyKey.Enter: return "ENTER";
                case HotkeyKey.Q: return "Q";
                case HotkeyKey.E: return "E";
                case HotkeyKey.Space: return "SPACE";
                default: throw new ArgumentOutOfRangeException(nameof(key), key, "No caption for this key.");
            }
        }

        /// <summary>Кладёт бар наверх стопки; уже лежащий — поднимает.</summary>
        public void Push(HotkeyBar bar)
        {
            _stack.Remove(bar);
            _stack.Add(bar);
        }

        /// <summary>Убирает бар из стопки, где бы он ни лежал.</summary>
        public void Remove(HotkeyBar bar) => _stack.Remove(bar);

        public void Dispose()
        {
            foreach (InputAction action in _actions) action.Dispose();
            _actions.Clear();
        }

        private void Route(HotkeyKey key)
        {
            if (_stack.Count == 0) return;

            _stack[_stack.Count - 1].Press(key);
        }

        private static IEnumerable<string> Bindings(HotkeyKey key)
        {
            switch (key)
            {
                case HotkeyKey.Escape:
                    yield return "<Keyboard>/escape";
                    break;
                case HotkeyKey.Enter:
                    yield return "<Keyboard>/enter";
                    yield return "<Keyboard>/numpadEnter";
                    break;
                case HotkeyKey.Q:
                    yield return "<Keyboard>/q";
                    break;
                case HotkeyKey.E:
                    yield return "<Keyboard>/e";
                    break;
                case HotkeyKey.Space:
                    yield return "<Keyboard>/space";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(key), key, "No binding for this key.");
            }
        }
    }

    /// <summary>
    /// Нижний хоткей-бар экрана: чипы «клавиша + действие»; чип нажимается и мышью.
    /// </summary>
    public sealed class HotkeyBar
    {
        private readonly HotkeyRouter _router;
        private readonly VisualElement _container;
        private readonly List<Binding> _bindings = new List<Binding>();
        private readonly List<Chip> _chips = new List<Chip>();

        /// <param name="router">Общая стопка хоткеев.</param>
        /// <param name="container">Элемент с классом <c>beam-hotkeys</c>, в который встают чипы.</param>
        public HotkeyBar(HotkeyRouter router, VisualElement container)
        {
            _router = router ?? throw new ArgumentNullException(nameof(router));
            _container = container ?? throw new ArgumentNullException(nameof(container));
        }

        /// <summary>Чип одной клавиши; клик по чипу — то же действие.</summary>
        public HotkeyBar Add(HotkeyKey key, Action action)
        {
            Chip chip = MakeChip(action, key);
            _bindings.Add(new Binding(key, action, chip));
            return this;
        }

        /// <summary>Чип пары клавиш под одной подписью: «Q E — вкладки»; клик по чипу — действие второй клавиши.</summary>
        public HotkeyBar AddPair(HotkeyKey first, Action firstAction, HotkeyKey second, Action secondAction)
        {
            Chip chip = MakeChip(secondAction, first, second);
            _bindings.Add(new Binding(first, firstAction, chip));
            _bindings.Add(new Binding(second, secondAction, chip));
            return this;
        }

        /// <summary>Подписи чипов по порядку добавления (уже в нужном регистре).</summary>
        public void SetLabels(params string[] labels)
        {
            if (labels.Length != _chips.Count) throw new ArgumentException($"Expected {_chips.Count} hotkey labels, got {labels.Length}.", nameof(labels));

            for (int i = 0; i < _chips.Count; i++) _chips[i].Label.text = labels[i];
        }

        /// <summary>Прячет или показывает чип клавиши; спрятанный чип и не срабатывает.</summary>
        public void SetAvailable(HotkeyKey key, bool available)
        {
            foreach (Binding binding in _bindings)
            {
                if (binding.Key != key) continue;

                binding.Chip.Available = available;
                binding.Chip.Root.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>Бар слушает клавиши, пока его экран открыт.</summary>
        public void SetActive(bool active)
        {
            if (active) _router.Push(this);
            else _router.Remove(this);
        }

        internal void Press(HotkeyKey key)
        {
            foreach (Binding binding in _bindings)
            {
                if (binding.Key != key || !binding.Chip.Available) continue;

                binding.Action();
                return;
            }
        }

        private Chip MakeChip(Action clickAction, params HotkeyKey[] keys)
        {
            var root = new VisualElement();
            root.AddToClassList("beam-hotkey");
            foreach (HotkeyKey key in keys)
            {
                var caption = new Label(HotkeyRouter.Caption(key));
                caption.AddToClassList("beam-hotkey__key");
                caption.pickingMode = PickingMode.Ignore;
                root.Add(caption);
            }

            var label = new Label();
            label.AddToClassList("beam-hotkey__label");
            label.pickingMode = PickingMode.Ignore;
            root.Add(label);

            var chip = new Chip(root, label);
            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (chip.Available) clickAction();
            });
            _container.Add(root);
            _chips.Add(chip);
            return chip;
        }

        private sealed class Chip
        {
            public Chip(VisualElement root, Label label)
            {
                Root = root;
                Label = label;
            }

            public VisualElement Root { get; }
            public Label Label { get; }
            public bool Available { get; set; } = true;
        }

        private readonly struct Binding
        {
            public Binding(HotkeyKey key, Action action, Chip chip)
            {
                Key = key;
                Action = action;
                Chip = chip;
            }

            public HotkeyKey Key { get; }
            public Action Action { get; }
            public Chip Chip { get; }
        }
    }
}
