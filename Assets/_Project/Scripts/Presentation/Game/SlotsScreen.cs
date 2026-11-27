using System;
using System.Collections.Generic;
using System.Globalization;
using ShapesBattler.Meta;
using ShapesBattler.Meta.Save;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Выбор сохранения: три слота-карточки со сводкой, «Удалить» под непустыми, удаление через подтверждение.
    /// </summary>
    /// <remarks>
    /// Вид — страница «5 Слоты» вайрфреймов, правила — ГД-решения 2026-11-23/27 и /30: клик по карточке играет или
    /// начинает новую игру, кнопок «Играть» и «Новая игра» нет. Сводка читается с диска при каждом показе экрана:
    /// слот мог поменяться в другой вкладке жизни игры — после боя, после удаления.
    /// </remarks>
    public sealed class SlotsScreen
    {
        private readonly MetaText _text;
        private readonly SaveSlots _slots;
        private readonly Progression _progression;
        private readonly ConfirmDialog _dialog;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly SaveSlotCard[] _cards = new SaveSlotCard[SaveSlots.Count];
        private readonly UiCascade _cascade = new UiCascade();
        private readonly BeamNavigation _navigation = new BeamNavigation();

        private VisualElement _root;
        private BeamTitle _title;
        private BeamBackButton _back;
        private HotkeyBar _bar;

        public SlotsScreen(MetaText text, SaveSlots slots, Progression progression, ConfirmDialog dialog, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _slots = slots;
            _progression = progression;
            _dialog = dialog;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        /// <summary>Игрок выбрал слот; аргумент — индекс 0..2. Пустой слот — новая игра в нём.</summary>
        public event Action<int> SlotChosen;

        /// <summary>Назад, в главное меню.</summary>
        public event Action BackRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Slots, parent, "slots-screen");
            _root.AddToClassList(Ui.Hidden);
            _title = UiKit.Find<BeamTitle>(_root, "slots-title");
            _back = UiKit.Find<BeamBackButton>(_root, "slots-back");
            _back.Clicked += () => BackRequested?.Invoke();

            for (int i = 0; i < _cards.Length; i++)
            {
                int index = i;
                SaveSlotCard card = UiKit.Find<SaveSlotCard>(_root, $"slot-{i}");
                card.Card.Clicked += () => SlotChosen?.Invoke(index);
                card.Delete.Clicked += () => AskDelete(index);
                _navigation.Add(card.Card);
                _cards[i] = card;
            }

            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "slots-hotkeys"))
                .Bind(HotkeyKey.Escape, _back)
                .Add(HotkeyKey.Enter, _navigation.PressSelected)
                .Add(HotkeyKey.Delete, DeleteSelected)
                .AddNavigation(_navigation, false);
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            bool appearing = visible && _root.ClassListContains(Ui.Hidden);
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (!visible) return;

            Refresh();
            if (_navigation.Selected == null) _navigation.Select(_cards[0].Card);

            // Вход в слоты — карточки всплывают по очереди (ГД-решение 2026-11-27/1).
            if (!appearing) return;

            var order = new List<VisualElement>();
            foreach (SaveSlotCard card in _cards) order.Add(card.Card);
            _cascade.Play(order);
        }

        /// <summary>Пересобирает текст и сводки слотов с диска.</summary>
        public void Refresh()
        {
            _title.text = Caps(MetaText.SlotsTitle);
            _back.Text = Caps(MetaText.Back);
            for (int i = 0; i < _cards.Length; i++) RefreshCard(i);
            _bar.SetLabels(_text.Get(MetaText.HotkeySelect), _text.Get(MetaText.SlotsDelete), _text.Get(MetaText.HotkeyNavigate));
        }

        private void RefreshCard(int index)
        {
            SaveSlotCard card = _cards[index];
            card.SetTitle(BeamStyle.Caps(_text.Format(MetaText.SlotsSlot, index + 1)));
            card.SetActionLabels(Caps(MetaText.SlotsDelete), Caps(MetaText.MenuNewGame));

            SaveLoad<ProfileData> peek = _slots.Store(index).Peek();
            if (peek.Status == SaveLoadStatus.TooNew)
            {
                // Сейв новее игры: слот занят, но не читается. Карточка выключена, удалить его можно.
                card.SetEmpty(false);
                card.Card.Available = false;
                card.SetLines(new[] { _text.Get(MetaText.SaveTooNew) });
                return;
            }

            card.Card.Available = true;
            ProfileData data = peek.Value;
            card.SetEmpty(data == null);
            if (data == null)
            {
                card.SetLines(new[] { _text.Get(MetaText.SlotsEmptyHint) });
                return;
            }

            var lines = new List<string>
            {
                _text.Format(MetaText.SlotsLevel, _progression.FarthestLevel(data), _progression.Levels[_progression.Levels.Count - 1].Number),
                _text.Format(MetaText.Gold, MetaText.GoldAmount(data.Gold)),
                _text.Format(MetaText.SlotsTree, Math.Round(_progression.TreeShare(data) * 100f)),
                _text.Format(MetaText.SlotsPlayed, _text.Duration(data.PlayedSeconds)),
            };
            if (data.LastPlayedUtc > DateTime.MinValue)
            {
                string date = data.LastPlayedUtc.ToLocalTime().ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                lines.Add(_text.Format(MetaText.SlotsLastPlayed, date));
            }

            card.SetLines(lines);
        }

        private void DeleteSelected()
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                if (_navigation.Selected == _cards[i].Card) _cards[i].Delete.Press();
            }
        }

        private void AskDelete(int index)
        {
            _dialog.Show(MetaText.DialogDeleteTitle, MetaText.DialogDeleteBody, () =>
            {
                _slots.Store(index).Delete();
                Refresh();
            }, index + 1);
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));
    }
}
