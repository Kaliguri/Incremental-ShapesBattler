using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Beam
{
    /// <summary>
    /// Карточка новостей — патчноут текстом: заголовок, пункты и точки-страницы; страницы листаются сами.
    /// </summary>
    /// <remarks>
    /// Новости — текст без кнопки и ссылки (ГД-решение 2026-11-23/36), раскладка — страница «8 Меню v2» вайрфреймов. Листание —
    /// планировщик UI Toolkit, а не корутина: он живёт вместе с элементом. Клик по точке открывает её страницу.
    /// </remarks>
    [UxmlElement]
    public partial class BeamNewsCard : VisualElement
    {
        private const long PageMilliseconds = 8000;
        private const string DotOnClass = "beam-news__dot--on";

        private readonly Label _title;
        private readonly Label _body;
        private readonly VisualElement _dots;
        private readonly List<(string Title, string Body)> _pages = new List<(string, string)>();
        private int _page;

        public BeamNewsCard()
        {
            AddToClassList("beam-news");
            _title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _title.AddToClassList("beam-news__title");
            Add(_title);
            _body = new Label { name = "body", pickingMode = PickingMode.Ignore };
            _body.AddToClassList("beam-news__body");
            Add(_body);
            _dots = new VisualElement { name = "dots" };
            _dots.AddToClassList("beam-news__dots");
            Add(_dots);
            schedule.Execute(() => ShowPage(_page + 1)).Every(PageMilliseconds);
        }

        /// <summary>Текущая страница.</summary>
        public int Page => _page;

        /// <summary>Страницы патчноута: заголовок (уже в нужном регистре) и текст пунктами.</summary>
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
                    dot.RegisterCallback<ClickEvent>(_ => ShowPage(index));
                    PressFeedback.Attach(dot);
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
