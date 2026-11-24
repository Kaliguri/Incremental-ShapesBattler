using System;
using ShapesBattler.Presentation.Beam;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Диалог подтверждения на языке Beam поверх всех экранов: заголовок, текст, «отмена» и «подтвердить».
    /// </summary>
    /// <remarks>
    /// Вид — реф <c>beam-13-exit-dialog</c>, раскладка — <c>UI/Beam/Dialog.uxml</c>. Его зовёт всё необратимое: выход из
    /// игры, удаление слота, конец попытки из паузы (ГД-решения 2026-11-23/31, /32).
    /// </remarks>
    public sealed class ConfirmDialog
    {
        private readonly MetaText _text;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;

        private VisualElement _root;
        private Label _title;
        private Label _body;
        private BeamButton _cancel;
        private BeamButton _confirm;
        private HotkeyBar _bar;
        private Action _onConfirm;
        private string _titleKey;
        private string _bodyKey;
        private object[] _bodyArguments;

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
            _cancel = UiKit.Find<BeamButton>(_root, "dialog-cancel");
            _cancel.Clicked += Close;
            _confirm = UiKit.Find<BeamButton>(_root, "dialog-confirm");
            _confirm.Clicked += Confirm;
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "dialog-hotkeys"))
                .Bind(HotkeyKey.Escape, _cancel)
                .Bind(HotkeyKey.Enter, _confirm);
            // Клавиши вписаны в кнопки (ГД-решение 2026-11-24/3): отдельного бара под ними нет.
            Ui.SetVisible(UiKit.Find<VisualElement>(_root, "dialog-hotkeys"), false);
        }

        /// <summary>
        /// Показывает вопрос; <paramref name="onConfirm"/> вызывается после закрытия по «подтвердить». Аргументы
        /// подставляются в текст вопроса.
        /// </summary>
        public void Show(string titleKey, string bodyKey, Action onConfirm, params object[] bodyArguments)
        {
            _titleKey = titleKey;
            _bodyKey = bodyKey;
            _bodyArguments = bodyArguments;
            _onConfirm = onConfirm ?? throw new ArgumentNullException(nameof(onConfirm));
            Refresh();
            Ui.SetVisible(_root, true);
            _bar.SetActive(true);
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _cancel.Text = BeamStyle.Caps(_text.Get(MetaText.DialogCancel));
            _confirm.Text = BeamStyle.Caps(_text.Get(MetaText.DialogConfirm));
            _bar.SetLabels();
            if (_titleKey == null) return;

            _title.text = BeamStyle.Caps(_text.Get(_titleKey));
            _body.text = _bodyArguments == null || _bodyArguments.Length == 0 ? _text.Get(_bodyKey) : _text.Format(_bodyKey, _bodyArguments);
        }

        /// <summary>Открыт ли диалог.</summary>
        public bool Visible => _root != null && !_root.ClassListContains(Ui.Hidden);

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
