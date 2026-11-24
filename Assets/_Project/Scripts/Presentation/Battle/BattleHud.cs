using System;
using System.Collections.Generic;
using System.Globalization;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// HUD боя кинетика по странице «6 GUI боя»: уровень слева сверху, «1 против N» с золотом попытки по центру, темп
    /// и меню справа; полосы щита, HP и маны слева снизу, рядом клетки навыков <c>1–4</c> над <c>Q E R F</c>.
    /// </summary>
    /// <remarks>
    /// Раскладка — ГД-решения 2026-11-23/29, /30, /32, /33: щит толще всех, HP тонкая, мана средняя; клетки 72 px;
    /// <c>Q E R F</c> — слоты будущих навыков (ГД-решение 2026-11-23/19). Собирается из компонентов фазы 9
    /// (<see cref="ResourceBar"/>, <see cref="SkillCell"/>, <see cref="ArmyCounter"/>), цвета — переменные темы Beam.
    /// Закрытый деревом навык — пустая клетка с клавишей (ГД-решение 2026-11-24/1). Перерисовывает только то, что
    /// изменилось: HUD обновляется каждый кадр.
    /// </remarks>
    public sealed class BattleHud
    {
        private const string HiddenClass = "battle-hidden";

        /// <summary>Иконки навыков по слотам: кулак, вихрь, поток, телекинез.</summary>
        private static readonly IconShape[] SkillIcons = { IconShape.Square, IconShape.Star, IconShape.Circle, IconShape.Hexagon };

        private static readonly string[] SkillKeys = { "1", "2", "3", "4" };
        private static readonly string[] FutureKeys = { "Q", "E", "R", "F" };

        private readonly BattleText _text;
        private readonly List<BeamButton> _speedButtons = new List<BeamButton>();
        private readonly SkillCell[] _skills = new SkillCell[SkillKeys.Length];
        private readonly bool[] _skillOpen = new bool[SkillKeys.Length];

        private VisualElement _root;
        private Label _level;
        private ArmyCounter _army;
        private BeamButton _pause;
        private BeamButton _menu;
        private Label _menuLabel;
        private ResourceBar _shield;
        private ResourceBar _health;
        private ResourceBar _mana;
        private VisualElement _banner;
        private Label _bannerTitle;
        private Label _bannerAction;

        private int _levelNumber = -1;
        private bool _proving;
        private int _armyLeft = -1;
        private long _gold = -1;
        private int _bannerArmy = -1;

        public BattleHud(BattleText text)
        {
            _text = text;
        }

        /// <summary>Игрок выбрал скорость игры.</summary>
        public event Action<GameSpeed> SpeedRequested;

        /// <summary>Игрок нажал паузу.</summary>
        public event Action PauseToggled;

        /// <summary>Игрок открыл меню паузы кнопкой.</summary>
        public event Action MenuRequested;

        /// <summary>Корень HUD: над ним встают цифры боя.</summary>
        public VisualElement Root => _root;

        /// <summary>Строит HUD в <paramref name="parent"/>; спрятан до первого боя.</summary>
        public void Build(VisualElement parent)
        {
            _root = new VisualElement { name = "battle-screen", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("screen");
            _root.AddToClassList("meta-layer");
            _root.AddToClassList(HiddenClass);
            parent.Add(_root);

            BuildTop(_root);
            BuildBottom(_root);
            BuildBanner(_root);

            var version = new VersionTag();
            _root.Add(version);
            Refresh();
        }

        public void SetVisible(bool visible) => _root.EnableInClassList(HiddenClass, !visible);

        /// <summary>Перечитывает тексты: язык сменился.</summary>
        public void Refresh()
        {
            _pause.Text = _text.Get(BattleText.Pause);
            _menuLabel.text = _text.Get(BattleText.Menu);
            _bannerAction.text = _text.Get(BattleText.Fight);
            _levelNumber = -1;
            _armyLeft = -1;
            _gold = -1;
            _bannerArmy = -1;
        }

        /// <summary>Номер уровня или полигон.</summary>
        public void ShowLevel(int number, bool provingGround)
        {
            if (number == _levelNumber && provingGround == _proving) return;

            _levelNumber = number;
            _proving = provingGround;
            _level.text = provingGround ? _text.Get(BattleText.ProvingGround) : _text.Format(BattleText.Level, number);
        }

        /// <summary>«1 против N», где N — сколько армии ещё стоит, и золото попытки под ним.</summary>
        public void ShowArmy(int left, double gold)
        {
            if (left != _armyLeft)
            {
                _armyLeft = left;
                _army.SetHeadline(_text.Format(BattleText.Army, left.ToString("N0", CultureInfo.InvariantCulture)));
            }

            long whole = (long)Math.Floor(gold);
            if (whole != _gold)
            {
                _gold = whole;
                _army.SetCaption(_text.Format(BattleText.Gold, whole.ToString("N0", CultureInfo.InvariantCulture)));
            }
        }

        /// <summary>Щит, HP и мана героя.</summary>
        public void ShowVitals(float shield, float maxShield, float hp, float maxHp, float mana, float maxMana)
        {
            _shield.SetValue(shield, maxShield);
            _health.SetValue(hp, maxHp);
            _mana.SetValue(mana, maxMana);
            _shield.SetLabel($"{Mathf.CeilToInt(Mathf.Max(0f, shield))}");
        }

        /// <summary>
        /// Клетка навыка: открыт ли деревом, доля оставшегося отката 0..1, действует ли сейчас, взведён ли, хватает ли
        /// маны.
        /// </summary>
        public void ShowSkill(int slot, bool open, float cooldownShare, bool active, bool armed, bool starved)
        {
            SkillCell cell = _skills[slot];
            if (open != _skillOpen[slot])
            {
                _skillOpen[slot] = open;
                cell.SetSkill(open ? SkillIcons[slot] : (IconShape?)null);
            }

            cell.SetCooldown(open ? cooldownShare : 0f);
            cell.EnableInClassList("skill-cell--ready", open && cooldownShare <= 0f);
            cell.SetStarved(open && starved);
            cell.EnableInClassList("skill-cell--armed", open && armed);
            cell.EnableInClassList("skill-cell--active", open && active);
        }

        /// <summary>Подсвечивает скорость и паузу.</summary>
        public void ShowTempo(GameSpeed speed, bool paused)
        {
            for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].SetSelected(!paused && i == (int)speed);
            _pause.SetSelected(paused);
        }

        /// <summary>Баннер «один против армии» до старта боя; <paramref name="army"/> меньше нуля прячет его.</summary>
        public void ShowBanner(int army)
        {
            _banner.style.display = army < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (army < 0 || army == _bannerArmy) return;

            _bannerArmy = army;
            _bannerTitle.text = _text.Format(BattleText.Start, army.ToString("N0", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Лежит ли точка экрана на кнопке или клетке HUD: клик ЛКМ по ней не выпускает навык в классическом режиме.
        /// Координаты — экранные, с нулём внизу, как у Input System.
        /// </summary>
        public bool IsPointerOverHud(Vector2 screen)
        {
            IPanel panel = _root?.panel;
            if (panel == null || _root.ClassListContains(HiddenClass)) return false;

            Vector2 local = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            VisualElement picked = panel.Pick(local);
            return picked != null && _root.Contains(picked) && picked != _root;
        }

        private void BuildTop(VisualElement root)
        {
            _level = new Label { name = "battle-level", pickingMode = PickingMode.Ignore };
            _level.AddToClassList("beam-title");
            _level.AddToClassList("battle-level");
            root.Add(_level);

            var armyRow = new VisualElement { name = "battle-army", pickingMode = PickingMode.Ignore };
            armyRow.AddToClassList("battle-army");
            _army = new ArmyCounter();
            armyRow.Add(_army);
            root.Add(armyRow);

            var tempo = new VisualElement { name = "battle-tempo", pickingMode = PickingMode.Ignore };
            tempo.AddToClassList("battle-tempo");
            root.Add(tempo);
            foreach (GameSpeed speed in (GameSpeed[])Enum.GetValues(typeof(GameSpeed)))
            {
                GameSpeed captured = speed;
                var button = new BeamButton { name = $"speed-{speed}", Text = $"×{speed.TickMultiplier()}" };
                button.Clicked += () => SpeedRequested?.Invoke(captured);
                tempo.Add(button);
                _speedButtons.Add(button);
            }

            _pause = new BeamButton { name = "pause" };
            _pause.Clicked += () => PauseToggled?.Invoke();
            tempo.Add(_pause);

            _menu = new BeamButton { name = "menu" };
            _menu.AddToClassList("battle-tempo__menu");
            _menu.Clicked += () => MenuRequested?.Invoke();
            _menuLabel = _menu.Q<Label>("label");
            var key = new Label { text = "ESC", pickingMode = PickingMode.Ignore };
            key.AddToClassList("beam-hotkey__key");
            _menu.style.flexDirection = FlexDirection.Row;
            _menu.style.alignItems = Align.Center;
            _menu.Add(key);
            tempo.Add(_menu);
        }

        private void BuildBottom(VisualElement root)
        {
            var bottom = new VisualElement { name = "battle-bottom", pickingMode = PickingMode.Ignore };
            bottom.AddToClassList("battle-bottom");
            root.Add(bottom);

            var bars = new VisualElement { name = "battle-bars", pickingMode = PickingMode.Ignore };
            bars.AddToClassList("battle-bars");
            _shield = new ResourceBar { name = "shield", Kind = ResourceKind.Shield };
            _health = new ResourceBar { name = "health", Kind = ResourceKind.Health };
            _mana = new ResourceBar { name = "mana", Kind = ResourceKind.Mana };
            bars.Add(_shield);
            bars.Add(_health);
            bars.Add(_mana);
            bottom.Add(bars);

            var skills = new VisualElement { name = "battle-skills", pickingMode = PickingMode.Ignore };
            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.AddToClassList("battle-skills__row");
            var future = new VisualElement { pickingMode = PickingMode.Ignore };
            future.AddToClassList("battle-skills__row");
            future.AddToClassList("battle-skills__row--future");
            for (int i = 0; i < SkillKeys.Length; i++)
            {
                _skills[i] = new SkillCell { name = $"skill-{i + 1}", Key = SkillKeys[i] };
                _skills[i].SetSkill(null);
                top.Add(_skills[i]);
            }

            foreach (string futureKey in FutureKeys)
            {
                var cell = new SkillCell { name = $"skill-{futureKey.ToLowerInvariant()}", Key = futureKey };
                cell.SetSkill(null);
                cell.EnableInClassList("skill-cell--ready", false);
                future.Add(cell);
            }

            skills.Add(top);
            skills.Add(future);
            bottom.Add(skills);
        }

        private void BuildBanner(VisualElement root)
        {
            _banner = new VisualElement { name = "battle-banner", pickingMode = PickingMode.Ignore };
            _banner.AddToClassList("battle-banner");
            _bannerTitle = new Label { name = "title", pickingMode = PickingMode.Ignore };
            _bannerTitle.AddToClassList("battle-banner__title");
            _banner.Add(_bannerTitle);

            var hint = new VisualElement { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("battle-banner__hint");
            hint.AddToClassList("beam-hotkey");
            var key = new Label { text = "SPACE", pickingMode = PickingMode.Ignore };
            key.AddToClassList("beam-hotkey__key");
            _bannerAction = new Label { pickingMode = PickingMode.Ignore };
            _bannerAction.AddToClassList("beam-hotkey__label");
            hint.Add(key);
            hint.Add(_bannerAction);
            _banner.Add(hint);
            root.Add(_banner);
        }
    }
}
