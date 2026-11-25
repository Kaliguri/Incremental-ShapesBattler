using System;
using System.Collections.Generic;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Stand;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>Что HUD показывает о навыке: имя, клавиши и откат.</summary>
    public readonly struct SkillSlotView
    {
        public SkillSlotView(string name, string keys)
        {
            Name = name;
            Keys = keys;
        }

        public string Name { get; }
        public string Keys { get; }
    }

    /// <summary>
    /// Панель стенда кинетика на UI Toolkit: размер армии, скорость и пауза, бессмертие, респаун, замер, HP героя и
    /// бар навыков с откатами.
    /// </summary>
    /// <remarks>
    /// Язык — U2 «скелет Beam» мокапа <c>gdd/70-gamefeel-art/mockups/look-v1.html</c> (ГД-решения 2026-11-23/4, /10):
    /// заголовок на заливке акцентом, строки тонкой линией, капс с разрядкой, хоткей-бар с ключами на заливке; шрифт
    /// мокапа — Bahnschrift SemiCondensed из системы, цвета — переменные мокапа в USS.
    ///
    /// Стенд — инструмент разработки, а не игровой экран: подписи не идут через лок-ключи, как и у стенда массовки.
    /// Кнопки слушают <see cref="ClickEvent"/>, а не <c>Button.clicked</c>: такое нажатие воспроизводится из
    /// редактора.
    /// </remarks>
    public sealed class KineticStandHud
    {
        private const string ActiveClass = "stand-button--active";

        private readonly UIDocument _document;
        private readonly StyleSheet _styleSheet;
        private readonly List<Button> _countButtons = new List<Button>();
        private readonly List<Button> _speedButtons = new List<Button>();
        private readonly List<VisualElement> _skillFills = new List<VisualElement>();
        private readonly List<Label> _skillTimes = new List<Label>();
        private readonly List<VisualElement> _skillSlots = new List<VisualElement>();
        private Button _pause;
        private Button _immortal;
        private Label _stats;
        private VisualElement _panel;
        private VisualElement _banner;
        private Label _bannerTitle;
        private VisualElement _bannerHint;
        private readonly List<Button> _castModeButtons = new List<Button>();
        private readonly VisualElement[] _vitalFills = new VisualElement[3];
        private readonly Label[] _vitalTexts = new Label[3];

        public KineticStandHud(UIDocument document, StyleSheet styleSheet)
        {
            _document = document;
            _styleSheet = styleSheet;
        }

        /// <summary>Выбрана ступень размера армии; аргумент — индекс ступени.</summary>
        public event Action<int> CountStepRequested;

        /// <summary>Выбрана скорость игры.</summary>
        public event Action<GameSpeed> SpeedRequested;

        /// <summary>Нажата пауза или старт боя.</summary>
        public event Action PauseToggled;

        /// <summary>Переключено бессмертие героя.</summary>
        public event Action ImmortalToggled;

        /// <summary>Попросили расставить армию и героя заново.</summary>
        public event Action RespawnRequested;

        /// <summary>Выбран режим выпуска навыков; аргумент — индекс в списке режимов.</summary>
        public event Action<int> CastModeRequested;

        /// <summary>Строит панель. Зовётся на старте сцены, когда у документа уже есть корень.</summary>
        public void Build(IReadOnlyList<int> countSteps, IReadOnlyList<SkillSlotView> skills, IReadOnlyList<string> castModes,
            IReadOnlyList<string> futureKeys)
        {
            VisualElement root = _document.rootVisualElement;
            if (root == null) throw new InvalidOperationException("UIDocument has no root yet: build the HUD after OnEnable.");

            root.styleSheets.Add(_styleSheet);
            ApplyMockupFont(root);

            var panel = new VisualElement { name = "stand-panel" };
            panel.AddToClassList("stand-panel");
            root.Add(panel);
            _panel = panel;

            panel.Add(MakeLabel("KINETIC STAND", "stand-title"));

            panel.Add(MakeLabel("ARMY", "stand-caption"));
            VisualElement countRow = MakeRow(panel);
            for (int i = 0; i < countSteps.Count; i++)
            {
                int step = i;
                Button button = MakeButton(countRow, $"count-{countSteps[i]}", FormatCount(countSteps[i]));
                button.RegisterCallback<ClickEvent>(_ => CountStepRequested?.Invoke(step));
                _countButtons.Add(button);
            }

            panel.Add(MakeLabel("GAME SPEED", "stand-caption"));
            VisualElement speedRow = MakeRow(panel);
            foreach (GameSpeed speed in (GameSpeed[])Enum.GetValues(typeof(GameSpeed)))
            {
                GameSpeed captured = speed;
                Button button = MakeButton(speedRow, $"speed-{speed}", $"×{speed.TickMultiplier()}");
                button.RegisterCallback<ClickEvent>(_ => SpeedRequested?.Invoke(captured));
                _speedButtons.Add(button);
            }

            _pause = MakeButton(speedRow, "pause", "PAUSE");
            _pause.RegisterCallback<ClickEvent>(_ => PauseToggled?.Invoke());

            panel.Add(MakeLabel("HERO", "stand-caption"));
            VisualElement heroRow = MakeRow(panel);
            _immortal = MakeButton(heroRow, "immortal", "IMMORTAL");
            _immortal.RegisterCallback<ClickEvent>(_ => ImmortalToggled?.Invoke());
            Button respawn = MakeButton(heroRow, "respawn", "RESPAWN");
            respawn.RegisterCallback<ClickEvent>(_ => RespawnRequested?.Invoke());

            panel.Add(MakeLabel("CAST", "stand-caption"));
            VisualElement castRow = MakeRow(panel);
            for (int i = 0; i < castModes.Count; i++)
            {
                int mode = i;
                Button button = MakeButton(castRow, $"cast-{i}", castModes[i]);
                button.RegisterCallback<ClickEvent>(_ => CastModeRequested?.Invoke(mode));
                _castModeButtons.Add(button);
            }

            _stats = MakeLabel("measuring...", "stand-stats");
            _stats.name = "stats";
            panel.Add(_stats);

            VisualElement hot = MakeRow(panel);
            hot.AddToClassList("kinetic-hot");
            AddHotkey(hot, "SPACE", "FIGHT");
            AddHotkey(hot, "TAB", "SPEED");
            AddHotkey(hot, "1-4", "SKILLS");
            AddHotkey(hot, "WASD", "CAMERA");
            AddHotkey(hot, "RMB", "MOVE");
            AddHotkey(hot, "MMB", "ORBIT");
            AddHotkey(hot, "WHEEL", "ZOOM");

            _banner = new VisualElement { name = "banner" };
            _banner.AddToClassList("kinetic-banner");
            _bannerTitle = MakeLabel(string.Empty, "kinetic-banner__title");
            _banner.Add(_bannerTitle);
            _bannerHint = MakeRow(_banner);
            _bannerHint.AddToClassList("kinetic-banner__hint");
            root.Add(_banner);

            var bottom = new VisualElement { name = "bottom-bar" };
            bottom.AddToClassList("kinetic-bottom");
            root.Add(bottom);

            // Полосы героя левее навыков (ГД-решение 2026-11-23/19): щит — основное HP, под ним HP — крайний резерв,
            // ниже мана.
            var vitals = new VisualElement { name = "vitals" };
            vitals.AddToClassList("kinetic-vitals");
            bottom.Add(vitals);
            string[] vitalClasses = { "kinetic-vital--shield", "kinetic-vital--hp", "kinetic-vital--mana" };
            for (int i = 0; i < vitalClasses.Length; i++)
            {
                var vital = new VisualElement();
                vital.AddToClassList("kinetic-vital");
                vital.AddToClassList(vitalClasses[i]);
                _vitalFills[i] = new VisualElement();
                _vitalFills[i].AddToClassList("kinetic-vital__fill");
                vital.Add(_vitalFills[i]);
                _vitalTexts[i] = MakeLabel(string.Empty, "kinetic-vital__text");
                vital.Add(_vitalTexts[i]);
                vitals.Add(vital);
            }

            var bar = new VisualElement { name = "skill-bar" };
            bar.AddToClassList("kinetic-skills");
            bottom.Add(bar);
            foreach (SkillSlotView skill in skills)
            {
                var slot = new VisualElement();
                slot.AddToClassList("kinetic-skill");
                slot.Add(MakeLabel(skill.Keys, "kinetic-skill__keys"));
                slot.Add(MakeLabel(skill.Name.ToUpperInvariant(), "kinetic-skill__name"));
                var track = new VisualElement();
                track.AddToClassList("kinetic-skill__track");
                var fill = new VisualElement();
                fill.AddToClassList("kinetic-skill__cooldown");
                track.Add(fill);
                slot.Add(track);
                Label time = MakeLabel(string.Empty, "kinetic-skill__time");
                slot.Add(time);
                bar.Add(slot);
                _skillSlots.Add(slot);
                _skillFills.Add(fill);
                _skillTimes.Add(time);
            }

            // Пустые слоты под будущие навыки (ГД-решение 2026-11-23/19).
            foreach (string key in futureKeys)
            {
                var slot = new VisualElement();
                slot.AddToClassList("kinetic-skill");
                slot.AddToClassList("kinetic-skill--empty");
                slot.Add(MakeLabel(key, "kinetic-skill__keys"));
                slot.Add(MakeLabel("—", "kinetic-skill__name"));
                bar.Add(slot);
            }
        }

        /// <summary>
        /// Лежит ли точка экрана на панели или баре: клик ЛКМ по кнопке не должен выпускать навык в классическом
        /// режиме. Координаты — экранные, с нулём внизу, как у Input System.
        /// </summary>
        public bool IsPointerOverHud(Vector2 screen)
        {
            IPanel panel = _document.rootVisualElement.panel;
            if (panel == null) return false;

            Vector2 local = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            VisualElement picked = panel.Pick(local);
            return picked != null && picked != _document.rootVisualElement;
        }

        /// <summary>Какую долю ширины экрана слева закрывает панель, 0..1: камера держит кадр правее неё.</summary>
        public float PanelShare
        {
            get
            {
                float total = _document.rootVisualElement.resolvedStyle.width;
                float panel = _panel.resolvedStyle.width;
                return total > 1f && panel > 0f ? Mathf.Clamp01(panel / total) : 0f;
            }
        }

        /// <summary>Подсвечивает выбранные ступени и переключатели.</summary>
        public void ShowSelection(int countStep, GameSpeed speed, bool paused, bool immortal, int castMode)
        {
            for (int i = 0; i < _castModeButtons.Count; i++) _castModeButtons[i].EnableInClassList(ActiveClass, i == castMode);
            for (int i = 0; i < _countButtons.Count; i++) _countButtons[i].EnableInClassList(ActiveClass, i == countStep);
            for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].EnableInClassList(ActiveClass, !paused && i == (int)speed);
            _pause.EnableInClassList(ActiveClass, paused);
            _immortal.EnableInClassList(ActiveClass, immortal);
        }

        /// <summary>
        /// Крупная надпись по центру сверху и, если задана, подсказка-хоткей под ней; пустая строка прячет всё.
        /// </summary>
        public void ShowBanner(string text, string key = null, string action = null)
        {
            _bannerTitle.text = text?.ToUpperInvariant();
            _bannerHint.Clear();
            if (!string.IsNullOrEmpty(key)) AddHotkey(_bannerHint, key, action);
            _banner.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Щит, HP и мана героя.</summary>
        public void ShowVitals(float shield, float maxShield, float hp, float maxHp, float mana, float maxMana)
        {
            ShowVital(0, "SHIELD", shield, maxShield);
            ShowVital(1, "HP", hp, maxHp);
            ShowVital(2, "MANA", mana, maxMana);
        }

        private void ShowVital(int index, string name, float value, float max)
        {
            float share = max > 0f ? Mathf.Clamp01(value / max) : 0f;
            _vitalFills[index].style.width = Length.Percent(share * 100f);
            _vitalTexts[index].text = $"{name}   {Mathf.CeilToInt(Mathf.Max(0f, value))} / {max:0}";
        }

        /// <summary>Откат навыка: доля оставшегося, 0..1, и секунды; активный навык подсвечен.</summary>
        public void ShowSkill(int slot, float cooldownShare, float secondsLeft, bool active, bool armed, bool noMana)
        {
            _skillSlots[slot].EnableInClassList("kinetic-skill--armed", armed);
            _skillSlots[slot].EnableInClassList("kinetic-skill--nomana", noMana);
            _skillFills[slot].style.width = Length.Percent((1f - Mathf.Clamp01(cooldownShare)) * 100f);
            _skillSlots[slot].EnableInClassList("kinetic-skill--ready", cooldownShare <= 0f);
            _skillTimes[slot].text = secondsLeft > 0.05f ? secondsLeft.ToString("0.0") : string.Empty;
            _skillSlots[slot].EnableInClassList("kinetic-skill--active", active);
        }

        /// <summary>Выводит замер.</summary>
        public void ShowStats(FrameStats stats, int enemies, int kills, int shots, (int corpses, int shards) debris, long droppedTicks)
        {
            _stats.text =
                $"FPS  {stats.Fps:0}   ({stats.FrameMilliseconds:0.0} ms)\n" +
                $"Enemies  {enemies:N0}   kills {kills:N0}\n" +
                $"Shots in flight  {shots:N0}\n" +
                $"Corpses  {debris.corpses:N0}   shards {debris.shards:N0}\n" +
                $"Sim tick  {stats.SimMillisecondsPerTick:0.00} ms   × {stats.TicksPerSecond:0}/s\n" +
                $"Render prep  {stats.RenderMilliseconds:0.00} ms\n" +
                $"Dropped ticks  {droppedTicks}";
        }

        /// <summary>
        /// Шрифт мокапа — Bahnschrift SemiCondensed из Windows, подключённый с диска системы, а не копией в проект.
        /// Его нет — стенд остаётся на шрифте по умолчанию и говорит об этом в консоли: это внешняя для игры среда.
        /// </summary>
        private static void ApplyMockupFont(VisualElement root)
        {
            foreach (string style in new[] { "SemiBold SemiCondensed", "SemiCondensed", "Regular" })
            {
                FontAsset font = FontAsset.CreateFontAsset("Bahnschrift", style);
                if (font == null) continue;
                root.style.unityFontDefinition = FontDefinition.FromSDFFont(font);
                return;
            }

            Debug.LogWarning("Kinetic stand: system font Bahnschrift is not found, the HUD stays on the default font.");
        }

        private static void AddHotkey(VisualElement parent, string key, string action)
        {
            var hotkey = new VisualElement();
            hotkey.AddToClassList("kinetic-hotkey");
            hotkey.Add(MakeLabel(key, "kinetic-hotkey__key"));
            if (!string.IsNullOrEmpty(action)) hotkey.Add(MakeLabel(action, "kinetic-hotkey__action"));
            parent.Add(hotkey);
        }

        private static string FormatCount(int count) => count % 1000 == 0 ? $"{count / 1000}k" : count.ToString();

        private static Label MakeLabel(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        private static VisualElement MakeRow(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("stand-row");
            parent.Add(row);
            return row;
        }

        private static Button MakeButton(VisualElement parent, string name, string text)
        {
            var button = new Button { name = name, text = text };
            button.AddToClassList("stand-button");
            parent.Add(button);
            return button;
        }
    }
}
