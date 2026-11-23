using System;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Диалог подтверждения на языке Beam поверх всех экранов: заголовок, текст, «отмена» и «подтвердить».
    /// </summary>
    /// <remarks>
    /// Вид — реф <c>beam-13-exit-dialog</c>, раскладка — <c>UI/Beam/Dialog.uxml</c>. Пока его зовёт только выход из
    /// игры: необратимое действие одним нажатием Esc в меню не делается.
    /// </remarks>
    public sealed class ConfirmDialog
    {
        private readonly MetaText _text;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;

        private VisualElement _root;
        private Label _title;
        private Label _body;
        private Button _cancel;
        private Button _confirm;
        private HotkeyBar _bar;
        private Action _onConfirm;
        private string _titleKey;
        private string _bodyKey;

        public ConfirmDialog(MetaText text, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Dialog, parent, "dialog-screen");
            _root.AddToClassList(Ui.Hidden);
            _title = UiKit.Find<Label>(_root, "dialog-title");
            _body = UiKit.Find<Label>(_root, "dialog-body");
            _cancel = UiKit.Find<Button>(_root, "dialog-cancel");
            _cancel.RegisterCallback<ClickEvent>(_ => Close());
            _confirm = UiKit.Find<Button>(_root, "dialog-confirm");
            _confirm.RegisterCallback<ClickEvent>(_ => Confirm());
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "dialog-hotkeys"))
                .Add(HotkeyKey.Escape, Close)
                .Add(HotkeyKey.Enter, Confirm);
        }

        /// <summary>Показывает вопрос; <paramref name="onConfirm"/> вызывается после закрытия по «подтвердить».</summary>
        public void Show(string titleKey, string bodyKey, Action onConfirm)
        {
            _titleKey = titleKey;
            _bodyKey = bodyKey;
            _onConfirm = onConfirm ?? throw new ArgumentNullException(nameof(onConfirm));
            Refresh();
            Ui.SetVisible(_root, true);
            _bar.SetActive(true);
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _cancel.text = BeamStyle.Caps(_text.Get(MetaText.DialogCancel));
            _confirm.text = BeamStyle.Caps(_text.Get(MetaText.DialogConfirm));
            _bar.SetLabels(_cancel.text, _confirm.text);
            if (_titleKey == null) return;

            _title.text = BeamStyle.Caps(_text.Get(_titleKey));
            _body.text = _text.Get(_bodyKey);
        }

        private void Close()
        {
            Ui.SetVisible(_root, false);
            _bar.SetActive(false);
            _onConfirm = null;
        }

        private void Confirm()
        {
            Action confirmed = _onConfirm;
            Close();
            confirmed?.Invoke();
        }
    }
}
