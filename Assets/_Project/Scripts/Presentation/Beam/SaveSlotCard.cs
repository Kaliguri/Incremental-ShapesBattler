using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Слот сохранения: карточка-кнопка с картинкой и сводкой, под ней «Удалить».
    /// </summary>
    /// <remarks>
    /// Карточка сама — кнопка: клик играет или начинает новую игру; кнопок «Играть» и «Новая игра» нет. У пустого слота
    /// кнопки удаления нет (ГД-решение 2026-11-23/30, страница «5 Слоты» вайрфреймов). Картинка — картинка-алерт, пока своей нет (/35).
    /// </remarks>
    [UxmlElement]
    public partial class SaveSlotCard : VisualElement
    {
        private readonly SlotCard _card;
        private readonly BeamButton _delete;

        public SaveSlotCard()
        {
            AddToClassList("save-slot");
            _card = new SlotCard { name = "card" };
            Add(_card);
            _delete = new BeamButton { name = "delete", Variant = ButtonVariant.Danger };
            _delete.AddToClassList("save-slot__delete");
            Add(_delete);
            SetEmpty(true);
        }

        /// <summary>Карточка: нажатие играет или начинает новую игру.</summary>
        public BeamPressable Card => _card;

        /// <summary>Кнопка удаления; у пустого слота спрятана.</summary>
        public BeamButton Delete => _delete;

        /// <summary>Пуст ли слот.</summary>
        public bool Empty { get; private set; }

        /// <summary>Заголовок слота (уже в нужном регистре).</summary>
        public void SetTitle(string title) => _card.Title.text = title;

        /// <summary>Пустой слот: подпись вместо сводки, без картинки и без «Удалить».</summary>
        public void SetEmpty(bool empty)
        {
            Empty = empty;
            EnableInClassList("save-slot--empty", empty);
            _card.Image.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _delete.style.visibility = empty ? Visibility.Hidden : Visibility.Visible;
            _delete.Available = !empty;
        }

        /// <summary>Строки сводки сверху вниз; у пустого слота — одна строка-подсказка.</summary>
        public void SetLines(IReadOnlyList<string> lines)
        {
            _card.Lines.Clear();
            foreach (string line in lines)
            {
                var label = new Label(line) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("save-slot__line");
                _card.Lines.Add(label);
            }
        }

        private sealed class SlotCard : BeamPressable
        {
            public SlotCard()
            {
                AddToClassList("save-slot__card");
                var media = new VisualElement { name = "media", pickingMode = PickingMode.Ignore };
                media.AddToClassList("save-slot__media");
                Image = new BeamImage { name = "image" };
                Image.AddToClassList("beam-tile__image");
                media.Add(Image);
                var shade = new VisualElement { name = "shade", pickingMode = PickingMode.Ignore };
                shade.AddToClassList("beam-tile__shade");
                media.Add(shade);
                Title = new Label { name = "title", pickingMode = PickingMode.Ignore };
                Title.AddToClassList("save-slot__title");
                media.Add(Title);
                Add(media);
                Lines = new VisualElement { name = "lines", pickingMode = PickingMode.Ignore };
                Lines.AddToClassList("save-slot__lines");
                Add(Lines);
            }

            public BeamImage Image { get; }
            public Label Title { get; }
            public VisualElement Lines { get; }
        }
    }
}
