using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Слот сохранения: карточка-кнопка с картинкой, сводкой и «Delete» внутри снизу; у пустого слота на том же месте —
    /// подсказка «New game», поэтому высота у всех карточек одна.
    /// </summary>
    /// <remarks>
    /// Карточка сама — кнопка: клик играет или начинает новую игру (ГД-решение 2026-11-23/30). «Delete» внутри карточки
    /// и одна высота — /36, страница «9 Слоты v2» вайрфреймов. Клик по «Delete» не доходит до карточки:
    /// <see cref="BeamPressable"/> гасит всплытие клика. Картинка — картинка-алерт, пока своей нет (/35).
    /// </remarks>
    [UxmlElement]
    public partial class SaveSlotCard : BeamPressable
    {
        private readonly BeamImage _image;
        private readonly Label _title;
        private readonly VisualElement _lines;
        private readonly BeamButton _delete;
        private readonly Label _newGame;

        public SaveSlotCard()
        {
            AddToClassList("save-slot");
            var media = new VisualElement { name = "media", pickingMode = PickingMode.Ignore };
            media.AddToClassList("save-slot__media");
            _image = new BeamImage { name = "image" };
            _image.AddToClassList("beam-tile__image");
            media.Add(_image);
            var shade = new VisualElement { name = "shade", pickingMode = PickingMode.Ignore };
            shade.AddToClassList("beam-tile__shade");
            media.Add(shade);
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("save-slot__title");
            media.Add(_title);
            Add(media);

            _lines = new VisualElement { name = "lines", pickingMode = PickingMode.Ignore };
            _lines.AddToClassList("save-slot__lines");
            Add(_lines);

            var action = new VisualElement { name = "action", pickingMode = PickingMode.Ignore };
            action.AddToClassList("save-slot__action");
            _delete = new BeamButton { name = "delete", Variant = ButtonVariant.Danger };
            _delete.AddToClassList("save-slot__delete");
            action.Add(_delete);
            _newGame = new Label { name = "new-game", pickingMode = PickingMode.Ignore };
            _newGame.AddToClassList("save-slot__new-game");
            action.Add(_newGame);
            Add(action);
            SetEmpty(true);
        }

        /// <summary>Карточка: нажатие играет или начинает новую игру.</summary>
        public BeamPressable Card => this;

        /// <summary>Кнопка удаления; у пустого слота спрятана.</summary>
        public BeamButton Delete => _delete;

        /// <summary>Пуст ли слот.</summary>
        public bool Empty { get; private set; }

        /// <summary>Заголовок слота (уже в нужном регистре).</summary>
        public void SetTitle(string title) => _title.text = title;

        /// <summary>Подписи действий внизу карточки (уже в нужном регистре).</summary>
        public void SetActionLabels(string delete, string newGame)
        {
            _delete.Text = delete;
            _newGame.text = newGame;
        }

        /// <summary>Пустой слот: без картинки, вместо «Delete» — подсказка «New game».</summary>
        public void SetEmpty(bool empty)
        {
            Empty = empty;
            EnableInClassList("save-slot--empty", empty);
            _image.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _delete.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _delete.Available = !empty;
            _newGame.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Строки сводки сверху вниз; у пустого слота — подсказка.</summary>
        public void SetLines(IReadOnlyList<string> lines)
        {
            _lines.Clear();
            foreach (string line in lines)
            {
                var label = new Label(line) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("save-slot__line");
                _lines.Add(label);
            }
        }
    }
}
