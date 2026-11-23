using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Карточка новостей по рефу Heat: картинка под затемнением, заголовок и текст сверху, «More details» слева снизу,
    /// точки-страницы справа снизу; страницы листаются сами.
    /// </summary>
    /// <remarks>
    /// Вид — реф <c>heat-01-home</c>, правая верхняя карточка; новости написаны по ГД-решению 2026-11-23/35. Карточка —
    /// нажимаемая: навигация стрелками выбирает её, Enter открывает подробности текущей страницы. Листание —
    /// планировщик UI Toolkit, а не корутина: он живёт вместе с элементом и останавливается, когда тот уходит из панели.
    /// </remarks>
    [UxmlElement]
    public partial class BeamNewsCard : BeamPressable
    {
        private const long PageMilliseconds = 7000;
        private const string DotOnClass = "beam-news__dot--on";

        private readonly BeamImage _image;
        private readonly Label _title;
        private readonly Label _body;
        private readonly BeamButton _details;
        private readonly VisualElement _dots;
        private readonly List<(string Title, string Body)> _pages = new List<(string, string)>();
        private int _page;

        public BeamNewsCard()
        {
            AddToClassList("beam-news");
            _image = new BeamImage { name = "image" };
            _image.AddToClassList("beam-tile__image");
            Add(_image);
            var shade = new VisualElement { name = "shade", pickingMode = PickingMode.Ignore };
            shade.AddToClassList("beam-news__shade");
            Add(shade);

            var top = new VisualElement { name = "top", pickingMode = PickingMode.Ignore };
            top.AddToClassList("beam-news__top");
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("beam-news__title");
            top.Add(_title);
            _body = new Label { name = "body", pickingMode = PickingMode.Ignore };
            _body.AddToClassList("beam-news__body");
            top.Add(_body);
            Add(top);

            var bottom = new VisualElement { name = "bottom", pickingMode = PickingMode.Ignore };
            bottom.AddToClassList("beam-news__bottom");
            _details = new BeamButton { name = "details" };
            _details.AddToClassList("beam-news__details");
            _details.Clicked += () => DetailsRequested?.Invoke(_page);
            bottom.Add(_details);
            _dots = new VisualElement { name = "dots" };
            _dots.AddToClassList("beam-news__dots");
            bottom.Add(_dots);
            Add(bottom);

            Clicked += () => DetailsRequested?.Invoke(_page);
            schedule.Execute(() => ShowPage(_page + 1)).Every(PageMilliseconds);
        }

        /// <summary>Игрок открыл подробности; аргумент — индекс страницы.</summary>
        public event Action<int> DetailsRequested;

        /// <summary>Текущая страница.</summary>
        public int Page => _page;

        /// <summary>Подпись кнопки подробностей (уже в нужном регистре).</summary>
        public void SetDetailsLabel(string label) => _details.Text = label;

        /// <summary>Страницы новостей: заголовок (уже в нужном регистре) и текст.</summary>
        public void SetPages(IReadOnlyList<(string Title, string Body)> pages)
        {
            bool rebuild = pages.Count != _pages.Count;
            _pages.Clear();
            for (int i = 0; i < pages.Count; i++) _pages.Add(pages[i]);
            if (rebuild)
            {
                _dots.Clear();
                for (int i = 0; i < _pages.Count; i++)
                {
                    int index = i;
                    var dot = new VisualElement { name = $"dot-{i}" };
                    dot.AddToClassList("beam-news__dot");
                    dot.RegisterCallback<ClickEvent>(evt =>
                    {
                        evt.StopPropagation();
                        ShowPage(index);
                    });
                    _dots.Add(dot);
                }
            }

            ShowPage(_page);
        }

        /// <summary>Показывает страницу по кругу.</summary>
        public void ShowPage(int index)
        {
            if (_pages.Count == 0) return;

            _page = (index % _pages.Count + _pages.Count) % _pages.Count;
            _title.text = _pages[_page].Title;
            _body.text = _pages[_page].Body;
            for (int i = 0; i < _dots.childCount; i++) _dots[i].EnableInClassList(DotOnClass, i == _page);
        }
    }
}
