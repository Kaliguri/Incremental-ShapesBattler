using System;
using System.Collections.Generic;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Главное меню плитками: «Продолжить» с инфой последнего слота, «Новая игра», настройки, выход, обратная связь,
    /// новости-патчноут, вишлист и соцсети, строка о беде с сейвом и хоткей-бар слева снизу.
    /// </summary>
    /// <remarks>
    /// Раскладка — страницы «1a» и «1b» вайрфреймов, правила — ГД-решения 2026-11-23/27, /29, /33, вид — реф Heat
    /// (/35), правки — /36. Когда продолжать нечего, «Продолжить» и «Новая игра» меняются высотами (класс <c>menu-screen--no-save</c>),
    /// а не местами, и «Продолжить» остаётся видна выключенной. Ссылки — <see cref="UiKit.Links"/>; пустая прячет
    /// плитку. Сбой чтения настроек или слота пришёл извне игры (диск), поэтому он виден игроку строкой под логотипом.
    /// </remarks>
    public sealed class MenuScreen
    {
        private const string NoSaveClass = "menu-screen--no-save";

        private static readonly (string Title, string Body)[] NewsKeys =
        {
            (MetaText.News1Title, MetaText.News1Body),
            (MetaText.News2Title, MetaText.News2Body),
            (MetaText.News3Title, MetaText.News3Body),
        };

        private readonly MetaText _text;
        private readonly SaveSlots _saveSlots;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly BeamNavigation _navigation = new BeamNavigation();
        private readonly List<(string, string)> _newsPages = new List<(string, string)>();
        private readonly UiCascade _cascade = new UiCascade();

        private VisualElement _root;
        private Label _logo;
        private Label _tagline;
        private Label _notice;
        private BeamTile _continue;
        private BeamTile _newGame;
        private BeamTile _settings;
        private BeamTile _quit;
        private BeamTile _feedback;
        private BeamNewsCard _news;
        private BeamTile _wishlist;
        private BeamSocialCard _social;
        private HotkeyBar _bar;
        private int _lastSlot = -1;
        private SaveLoadStatus _profileStatus;
        private SaveLoadStatus _settingsStatus;

        public MenuScreen(MetaText text, SaveSlots saveSlots, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _saveSlots = saveSlots;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>«Продолжить»: войти в слот с самым свежим входом; аргумент — индекс слота.</summary>
        public event Action<int> ContinueRequested;

        /// <summary>«Новая игра»: к выбору слота.</summary>
        public event Action NewGameRequested;

        public event Action SettingsRequested;
        public event Action QuitRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Menu, parent, "menu-screen");
            _root.AddToClassList(Ui.Hidden);

            _logo = UiKit.Find<Label>(_root, "menu-logo");
            _tagline = UiKit.Find<Label>(_root, "menu-tagline");
            _notice = UiKit.Find<Label>(_root, "menu-notice");
            _continue = Tile("menu-continue", () =>
            {
                if (_lastSlot >= 0) ContinueRequested?.Invoke(_lastSlot);
            });
            _newGame = Tile("menu-new-game", () => NewGameRequested?.Invoke());
            _settings = Tile("menu-settings", () => SettingsRequested?.Invoke());
            _quit = Tile("menu-quit", () => QuitRequested?.Invoke());
            _feedback = LinkTile("menu-feedback", _kit.Links.Feedback);

            _news = UiKit.Find<BeamNewsCard>(_root, "menu-news");
            _wishlist = LinkTile("menu-wishlist", _kit.Links.Wishlist);

            _social = UiKit.Find<BeamSocialCard>(_root, "menu-social");
            _social.NetworkRequested += network => Open(_kit.Links.For(network));
            foreach (BeamPressable button in _social.Buttons) _navigation.Add(button);

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "menu-hotkeys"))
                .AddNavigation(_navigation, false)
                .Add(HotkeyKey.Enter, _navigation.PressSelected)
                .Bind(HotkeyKey.Escape, _quit);
            Refresh();
        }

        /// <summary>Запоминает, чем кончилось чтение сейвов, чтобы показать беду игроку.</summary>
        public void ShowSaveStatus(SaveLoadStatus profile, SaveLoadStatus settings)
        {
            _profileStatus = profile;
            _settingsStatus = settings;
            RefreshNotice();
        }

        public void SetVisible(bool visible)
        {
            bool appearing = visible && _root.ClassListContains(Ui.Hidden);
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (!visible) return;

            RefreshSlot();
            _navigation.Select(_lastSlot >= 0 ? _continue : _newGame);

            // Вход в меню — плитки всплывают каскадом (ГД-решение 2026-11-27/1).
            if (appearing) _cascade.Play(new VisualElement[] { _continue, _newGame, _settings, _quit, _feedback, _news, _wishlist, _social });
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _logo.text = BeamStyle.Caps(_text.Get(MetaText.MenuTitle));
            _tagline.text = _text.Get(MetaText.MenuTagline);
            _newGame.Title = Caps(MetaText.MenuNewGame);
            _settings.Title = Caps(MetaText.MenuSettings);
            _quit.Title = Caps(MetaText.MenuQuit);
            _feedback.Title = Caps(MetaText.MenuFeedback);
            _wishlist.Title = Caps(MetaText.MenuWishlist);
            _wishlist.Caption = _text.Get(MetaText.MenuWishlistCaption);
            _social.SetTitle(Caps(MetaText.MenuSocial));

            _newsPages.Clear();
            foreach ((string title, string body) in NewsKeys) _newsPages.Add((Caps(title), _text.Get(body)));
            _news.SetPages(_newsPages);

            _bar.SetLabels(_text.Get(MetaText.HotkeyNavigate), _text.Get(MetaText.HotkeySelect));
            RefreshSlot();
            RefreshNotice();
        }

        /// <summary>Инфа последнего слота на «Продолжить» и высоты двух левых плиток.</summary>
        private void RefreshSlot()
        {
            _lastSlot = _saveSlots.LastPlayed();
            bool hasSave = _lastSlot >= 0;
            _root.EnableInClassList(NoSaveClass, !hasSave);
            _continue.Available = hasSave;
            _continue.Title = Caps(MetaText.MenuContinue);
            _continue.Caption = string.Empty;
            if (!hasSave) return;

            ProfileData data = _saveSlots.Store(_lastSlot).Peek().Value;
            if (data == null) return;

            _continue.Caption = _text.Format(MetaText.MenuContinueCaption,
                _lastSlot + 1, _progression.FarthestLevel(data), _text.Duration(data.PlayedSeconds));
        }

        private BeamTile Tile(string elementName, Action action)
        {
            BeamTile tile = UiKit.Find<BeamTile>(_root, elementName);
            tile.Clicked += action;
            _navigation.Add(tile);
            return tile;
        }

        /// <summary>Плитка-ссылка: пустая ссылка в конфиге прячет плитку, место в сетке остаётся (ГД-решение 2026-11-23/33).</summary>
        private BeamTile LinkTile(string elementName, string url)
        {
            BeamTile tile = Tile(elementName, () => Open(url));
            bool hasLink = !string.IsNullOrWhiteSpace(url);
            tile.style.visibility = hasLink ? Visibility.Visible : Visibility.Hidden;
            tile.Available = hasLink;
            return tile;
        }

        private static void Open(string url)
        {
            if (!string.IsNullOrWhiteSpace(url)) Application.OpenURL(url);
        }

        private void RefreshNotice()
        {
            string notice = NoticeKey(_profileStatus) ?? NoticeKey(_settingsStatus);
            _notice.text = notice == null ? string.Empty : _text.Get(notice);
            Ui.SetVisible(_notice, notice != null);
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));

        /// <summary>Ключ строки о беде с сейвом; <c>null</c> — беды нет.</summary>
        public static string NoticeKey(SaveLoadStatus status)
        {
            switch (status)
            {
                case SaveLoadStatus.RestoredFromBackup: return MetaText.SaveRestored;
                case SaveLoadStatus.Corrupted: return MetaText.SaveCorrupted;
                case SaveLoadStatus.TooNew: return MetaText.SaveTooNew;
                default: return null;
            }
        }
    }
}
