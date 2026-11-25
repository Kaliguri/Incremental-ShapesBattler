using ShapesBattler.Sim.Kinetic;
using ShapesBattler.Presentation.Kinetic;
using System;
using System.Globalization;
using ShapesBattler.Core.Timing;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Battle
{
    /// <summary>
    /// HUD боя кинетика: уровень и «Enemy живые / всего» слева сверху; полосы щита, HP и маны и клетки навыков
    /// <c>1–4</c> над <c>Q E R F</c> слева снизу, под ними хоткей-бар старта и паузы, темпа и меню.
    /// </summary>
    /// <remarks>
    /// Раскладка — страница «6 GUI боя» (ГД-решения 2026-11-23/30, /32, /33) с правкой 2026-11-24/3: плашки «1 против N»
    /// и баннера старта нет, управление — хоткей-баром слева снизу, как на остальных экранах (`/36`), темп — одним
    /// чипом. Щит толще всех, HP тонкая, мана средняя; клетки 72 px; <c>Q E R F</c> — слоты будущих навыков
    /// (ГД-решение 2026-11-23/19); закрытый деревом навык — пустая клетка с клавишей (ГД-решение 2026-11-24/1).
    ///
    /// Чипы бара — те же классы, что у <see cref="HotkeyBar"/>, но клавиши слушает такт боя, а не роутер меты: пробел и
    /// <c>Tab</c> работают только в бою. Перерисовывает только то, что изменилось: HUD обновляется каждый кадр.
    /// </remarks>
    public sealed class BattleHud
    {
        private const string HiddenClass = "battle-hidden";

        /// <summary>
        /// Иконки активок по <see cref="KineticSkill"/>: кулак, торнадо, разрушение, волна, рывок, пронзание, обрушить,
        /// сдвиг, разрез, пуля, стазис. Фигур меньше, чем активок, — повторы ждут своих иконок.
        /// </summary>
        private static readonly IconShape[] SkillIcons =
        {
            IconShape.Square, IconShape.Star, IconShape.Circle, IconShape.Hexagon, IconShape.Triangle, IconShape.Cross,
            IconShape.Diamond, IconShape.Triangle, IconShape.Cross, IconShape.Diamond, IconShape.Hexagon,
        };

        /// <summary>Ряды клеток: <c>1–5</c>, <c>Q E R F</c>, <c>Z X C</c> (ГД-решение 2026-11-26/1).</summary>
        private static readonly int[] RowStarts = { 0, 5, 9, KineticSlots.Count };

        private readonly BattleText _text;
        private readonly SkillCell[] _skills = new SkillCell[KineticSlots.Count];
        private readonly bool[] _skillOpen = new bool[KineticSlots.Count];

        private VisualElement _root;
        private Label _level;
        private Label _enemies;
        private Label _startLabel;
        private Label _speedLabel;
        private Label _menuLabel;
        private ResourceBar _shield;
        private ResourceBar _health;
        private ResourceBar _mana;

        private int _levelNumber = -1;
        private bool _proving;
        private int _alive = -1;
        private int _total = -1;
        private GameSpeed _speed;
        private TempoState _tempo = (TempoState)(-1);

        public BattleHud(BattleText text)
        {
            _text = text;
        }

        /// <summary>Чем сейчас станет пробел: начать бой, поставить паузу или снять её.</summary>
        public enum TempoState
        {
            Waiting = 0,
            Running = 1,
            Paused = 2,
        }

        /// <summary>Игрок кликнул чип старта и паузы.</summary>
        public event Action PauseToggled;

        /// <summary>Игрок кликнул чип темпа: следующая скорость по кругу.</summary>
        public event Action SpeedCycled;

        /// <summary>Игрок открыл меню паузы чипом.</summary>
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
            _root.Add(new VersionTag());
            Refresh();
        }

        public void SetVisible(bool visible) => _root.EnableInClassList(HiddenClass, !visible);

        /// <summary>Перечитывает тексты: язык сменился.</summary>
        public void Refresh()
        {
            _menuLabel.text = _text.Get(BattleText.Menu);
            _levelNumber = -1;
            _alive = -1;
            _tempo = (TempoState)(-1);
        }

        /// <summary>Номер уровня или полигон.</summary>
        public void ShowLevel(int number, bool provingGround)
        {
            if (number == _levelNumber && provingGround == _proving) return;

            _levelNumber = number;
            _proving = provingGround;
            _level.text = provingGround ? _text.Get(BattleText.ProvingGround) : _text.Format(BattleText.Level, number);
        }

        /// <summary>«Enemy живые / всего».</summary>
        public void ShowEnemies(int alive, int total)
        {
            if (alive == _alive && total == _total) return;

            _alive = alive;
            _total = total;
            _enemies.text = _text.Format(BattleText.Enemies, alive.ToString("N0", CultureInfo.InvariantCulture), total.ToString("N0", CultureInfo.InvariantCulture));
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
                cell.SetSkill(open && KineticSlots.TryGetSkill(slot, out KineticSkill skill) ? SkillIcons[(int)skill] : (IconShape?)null);
            }

            cell.SetCooldown(open ? cooldownShare : 0f);
            cell.EnableInClassList("skill-cell--ready", open && cooldownShare <= 0f);
            cell.SetStarved(open && starved);
            cell.EnableInClassList("skill-cell--armed", open && armed);
            cell.EnableInClassList("skill-cell--active", open && active);
        }

        /// <summary>Подписи чипов старта и паузы и темпа: что сделает пробел и какая скорость сейчас.</summary>
        public void ShowTempo(GameSpeed speed, TempoState state)
        {
            if (speed == _speed && state == _tempo) return;

            _speed = speed;
            _tempo = state;
            _speedLabel.text = _text.Format(BattleText.Speed, speed.TickMultiplier());
            string key = state == TempoState.Waiting ? BattleText.Fight : state == TempoState.Running ? BattleText.Pause : BattleText.Resume;
            _startLabel.text = _text.Get(key);
        }

        /// <summary>
        /// Лежит ли точка экрана на чипе или клетке HUD: клик ЛКМ по ней не выпускает навык в классическом режиме.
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
            var top = new VisualElement { name = "battle-top", pickingMode = PickingMode.Ignore };
            top.AddToClassList("battle-top");
            _level = new Label { name = "battle-level", pickingMode = PickingMode.Ignore };
            _level.AddToClassList("beam-title");
            top.Add(_level);
            _enemies = new Label { name = "battle-enemies", pickingMode = PickingMode.Ignore };
            _enemies.AddToClassList("battle-enemies");
            top.Add(_enemies);
            root.Add(top);
        }

        private void BuildBottom(VisualElement root)
        {
            var bottom = new VisualElement { name = "battle-bottom", pickingMode = PickingMode.Ignore };
            bottom.AddToClassList("battle-bottom");
            root.Add(bottom);

            var fight = new VisualElement { name = "battle-fight", pickingMode = PickingMode.Ignore };
            fight.AddToClassList("battle-fight");
            bottom.Add(fight);

            var bars = new VisualElement { name = "battle-bars", pickingMode = PickingMode.Ignore };
            bars.AddToClassList("battle-bars");
            _shield = new ResourceBar { name = "shield", Kind = ResourceKind.Shield };
            _health = new ResourceBar { name = "health", Kind = ResourceKind.Health };
            _mana = new ResourceBar { name = "mana", Kind = ResourceKind.Mana };
            bars.Add(_shield);
            bars.Add(_health);
            bars.Add(_mana);
            fight.Add(bars);

            var skills = new VisualElement { name = "battle-skills", pickingMode = PickingMode.Ignore };
            for (int row = 0; row + 1 < RowStarts.Length; row++)
            {
                var line = new VisualElement { pickingMode = PickingMode.Ignore };
                line.AddToClassList("battle-skills__row");
                if (row + 2 == RowStarts.Length) line.AddToClassList("battle-skills__row--future");
                for (int slot = RowStarts[row]; slot < RowStarts[row + 1]; slot++)
                {
                    string key = KineticSlots.Keys[slot];
                    _skills[slot] = new SkillCell { name = $"skill-{key.ToLowerInvariant()}", Key = key };
                    _skills[slot].SetSkill(null);
                    _skills[slot].EnableInClassList("skill-cell--ready", false);
                    line.Add(_skills[slot]);
                }

                skills.Add(line);
            }

            fight.Add(skills);

            var keys = new VisualElement { name = "battle-hotkeys", pickingMode = PickingMode.Ignore };
            keys.AddToClassList("beam-hotkeys");
            bottom.Add(keys);
            _startLabel = Chip(keys, "SPACE", () => PauseToggled?.Invoke());
            _speedLabel = Chip(keys, "TAB", () => SpeedCycled?.Invoke());
            _menuLabel = Chip(keys, "ESC", () => MenuRequested?.Invoke());
        }

        /// <summary>Чип хоткея в языке хоткей-бара меты: клавиша в плашке и подпись; клик делает то же, что клавиша.</summary>
        private static Label Chip(VisualElement bar, string key, Action click)
        {
            var chip = new VisualElement();
            chip.AddToClassList("beam-hotkey");
            var caption = new Label(key) { pickingMode = PickingMode.Ignore };
            caption.AddToClassList("beam-hotkey__key");
            chip.Add(caption);
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("beam-hotkey__label");
            chip.Add(label);
            chip.RegisterCallback<ClickEvent>(_ => click());
            PressFeedback.Attach(chip);
            bar.Add(chip);
            return label;
        }
    }
}
