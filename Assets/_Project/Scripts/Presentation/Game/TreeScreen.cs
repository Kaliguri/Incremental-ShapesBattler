using System;
using System.Collections.Generic;
using LitMotion;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Холст дерева прокачки: узлы-плитки с глифом на своих позициях, связи линиями, сверху полоса статистики и
    /// валюты, инфа узла — тултип у курсора, покупка — клик по узлу, снизу хоткеи и «Вернуться».
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/40-progression/upgrade-tree.md</c> §«Холст»: плитка с глифом, связи купленного пути горят
    /// акцентом, корень крупнее — по рефу We March as One (ГД-решение 2026-11-24/4). Читается без наведения (ГД-решения
    /// 2026-11-25/1, /2, рефы <c>refs/skill-trees</c>): четыре состояния плитки — замочек, не по карману, по карману,
    /// вкачано целиком; счётчик «2/5» на плашке над углом; ценник — сумма янтарём или серым. Видны купленные узлы и их
    /// дети, на шаг дальше — замочки (<see cref="Progression.Visibility"/>). Вид — страница «3 Дерево» вайрфреймов:
    /// покупка сразу и без отката, «Вернуться» вместо
    /// «Применить / Отменить» (ГД-решение 2026-11-23/28), верх целиком под статистику (/29), тултип Макса (/30–/32).
    /// Экран — оболочка, состав узлов приходит данными (фаза 8, /25). Из паузы дерево открывается только для
    /// просмотра (/32): клик по узлу ничего не покупает.
    ///
    /// Эффекты покупки (2026-11-25/1) — твины LitMotion на независимом от темпа игры такте: ореол «по карману»
    /// пульсирует, купленная плитка подпрыгивает и пускает кольцо, связь к впервые купленному узлу протекает акцентом от
    /// предка, золото отщёлкивает сумму. Пульс один на весь холст и живёт, пока экран виден.
    ///
    /// WASD двигает холст (ГД-решение 2026-11-25/2): клавиши держатся, поэтому это свой <see cref="InputAction"/> с
    /// опросом в такте, а не хоткей-бар, который ловит одиночные нажатия. Скорость — в пикселях экрана, от зума не
    /// зависит.
    ///
    /// Холст двигается протяжкой с порогом в несколько пикселей: короче — это клик по узлу, длиннее — сдвиг, и клик
    /// по узлу под отпущенной кнопкой гасится. Колесо меняет масштаб вокруг корня.
    ///
    /// «Ромб героя» (ГД-решение 2026-11-25/9): форма и размер плитки — по виду узла (квадрат — стат, ромб — важная
    /// пассивка, крупная клетка — навык, малый круг — возвышение), фигуру несёт подложка плитки, а глиф, счётчик и цена
    /// стоят поверх неё ровно, поэтому ромб не поворачивает подписи. Под связями — контуры стадий: открытые ромбы
    /// сплошные, ближайший закрытый — пунктиром, дальше ничего. Dev-режим «Показать всё» открывает все узлы и контуры
    /// без правки сейва — смотреть итоговый образ дерева (/10).
    /// </remarks>
    public sealed class TreeScreen : ITickable, IDisposable
    {
        /// <summary>Сторона плитки узла на холсте при масштабе 1; окно редактора дерева рисует узлы тем же размером.</summary>
        public const float TileSize = 72f;

        /// <summary>Сторона плитки корня: герой крупнее веток, как на рефе.</summary>
        public const float RootSize = 108f;

        private const string PressedClass = "tree-node--pressed";
        private const float DragThreshold = 6f;
        private const float ContourWidth = 2f;
        private const float ContourDash = 18f;
        private const float ContourGap = 12f;

        // Ромб «целиком» помещается на экран: дерево полной версии в несколько раз шире демо.
        private const float MinZoom = 0.25f;
        private const float MaxZoom = 1.6f;
        private const float OwnedEdgeWidth = 3f;
        private const float IdleEdgeWidth = 2f;
        private const float PulseSeconds = 0.8f;
        private const float PopSeconds = 0.3f;
        private const float RingSeconds = 0.5f;
        private const float EdgeSeconds = 0.35f;
        private const float GoldSeconds = 0.35f;
        private const float KeyPanSpeed = 900f;

        private static readonly string[] StatusClasses =
        {
            "tree-node--soon", "tree-node--locked", "tree-node--affordable", "tree-node--expensive", "tree-node--maxed",
        };

        private static readonly CustomStyleProperty<Color> EdgeOwnedColor = new CustomStyleProperty<Color>("--tree-edge-owned");
        private static readonly CustomStyleProperty<Color> EdgeIdleColor = new CustomStyleProperty<Color>("--tree-edge-idle");
        private static readonly CustomStyleProperty<Color> ContourOpenColor = new CustomStyleProperty<Color>("--tree-contour-open");
        private static readonly CustomStyleProperty<Color> ContourNextColor = new CustomStyleProperty<Color>("--tree-contour-next");

        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly ConfirmDialog _dialog;
        private readonly List<NodeTile> _tiles = new List<NodeTile>();
        private readonly Dictionary<string, float> _edgeGrowth = new Dictionary<string, float>();
        private readonly InputAction _panKeys = new InputAction("TreePan", InputActionType.Value);

        private VisualElement _root;
        private BeamTitle _title;
        private Label _gold;
        private Label _share;
        private Label _affordable;
        private Label _modeLabel;
        private BeamBackButton _back;
        private BeamButton _forget;
        private BeamTooltip _tooltip;
        private HotkeyBar _bar;
        private VisualElement _viewport;
        private VisualElement _content;
        private VisualElement _edges;
        private NodeTile _hovered;
        private bool _readOnly;
        private Vector2 _pan;
        private float _zoom = 1f;
        private float _edgeExtent;
        private Color _edgeOwned = Color.white;
        private Color _edgeIdle = Color.gray;
        private Color _contourOpen = Color.gray;
        private Color _contourNext = Color.white;
        private bool _revealAll;
        private bool _pressed;
        private bool _dragging;
        private bool _swallowClick;
        private Vector2 _pressPosition;
        private Vector2 _pressPan;
        private MotionHandle _pulse;
        private MotionHandle _goldTick;
        private double _goldTarget = double.NaN;
        private double _goldShown;

        public TreeScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys, ConfirmDialog dialog)
        {
            _dialog = dialog;
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
            _panKeys.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
        }

        /// <summary>«Вернуться»: в хаб, а из паузы — обратно в паузу.</summary>
        public event Action BackRequested;

        /// <summary>Открыто ли дерево только для просмотра.</summary>
        public bool ReadOnly => _readOnly;

        /// <summary>Dev-режим «Показать всё»: видны все узлы и контуры всех стадий.</summary>
        public bool RevealAll => _revealAll;

        /// <summary>Сторона плитки узла на холсте при масштабе 1 — по виду узла; окно редактора дерева рисует так же.</summary>
        public static float SizeOf(UpgradeNode node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            return SizeOf(node.Kind, node.IsRoot);
        }

        /// <summary>Сторона плитки по виду узла; корень крупнее всех.</summary>
        public static float SizeOf(UpgradeNodeKind kind, bool isRoot)
        {
            if (isRoot) return RootSize;

            switch (kind)
            {
                case UpgradeNodeKind.Stat:
                    return TileSize;
                case UpgradeNodeKind.Key:
                case UpgradeNodeKind.Breaker:
                    return 84f;
                case UpgradeNodeKind.Skill:
                    return 100f;
                case UpgradeNodeKind.Ascension:
                    return 52f;
                case UpgradeNodeKind.Autocast:
                    return 44f;
                case UpgradeNodeKind.Gigantism:
                    return 96f;
                case UpgradeNodeKind.Seal:
                    return 60f;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "No tile size for this node kind.");
            }
        }

        /// <summary>Dev: открыть или спрятать дерево целиком; сейв не меняется.</summary>
        public void SetRevealAll(bool reveal)
        {
            _revealAll = reveal;
            RefreshState();
        }

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Tree, parent, "tree-screen");
            _root.AddToClassList(Ui.Hidden);

            _title = UiKit.Find<BeamTitle>(_root, "tree-title");
            _gold = UiKit.Find<Label>(_root, "tree-gold");
            _share = UiKit.Find<Label>(_root, "tree-share");
            _affordable = UiKit.Find<Label>(_root, "tree-affordable");
            _modeLabel = UiKit.Find<Label>(_root, "tree-mode");
            _back = UiKit.Find<BeamBackButton>(_root, "tree-back");
            _back.Clicked += () => BackRequested?.Invoke();
            _forget = UiKit.Find<BeamButton>(_root, "tree-forget");
            _forget.Clicked += AskForget;
            _tooltip = UiKit.Find<BeamTooltip>(_root, "tree-tooltip");

            BuildViewport();
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "tree-hotkeys"))
                .AddHint("WASD")
                .Bind(HotkeyKey.R, _forget)
                .Bind(HotkeyKey.Escape, _back);

            _progression.Profile.Changed += RefreshState;
            Refresh();
        }

        /// <summary>WASD: зажатые клавиши ведут холст, пока экран открыт.</summary>
        public void Tick()
        {
            if (!_panKeys.enabled) return;

            Vector2 move = _panKeys.ReadValue<Vector2>();
            if (move == Vector2.zero) return;

            // W — смотреть выше: содержимое уходит вниз (ось y UI Toolkit смотрит вниз).
            _pan += new Vector2(-move.x, move.y) * (KeyPanSpeed * Time.unscaledDeltaTime);
            PlaceContent();
        }

        public void Dispose() => _panKeys.Dispose();

        /// <summary>Только просмотр: из паузы боя дерево не покупает (ГД-решение 2026-11-23/32).</summary>
        public void SetReadOnly(bool readOnly)
        {
            _readOnly = readOnly;
            _root.EnableInClassList("tree-screen--read-only", readOnly);
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            _hovered = null;
            _tooltip.Hide();
            _pulse.TryCancel();
            if (!visible)
            {
                _panKeys.Disable();
                return;
            }

            _panKeys.Enable();
            RefreshState();
            // Ореол «по карману» дышит: один твин на все плитки, а не по твину на плитку.
            _pulse = LMotion.Create(0.3f, 1f, PulseSeconds)
                .WithEase(Ease.InOutSine)
                .WithLoops(-1, LoopType.Yoyo)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .Bind(SetGlow);
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _title.text = Caps(MetaText.TreeTitle);
            _back.Text = Caps(MetaText.TreeBack);
            _forget.Text = Caps(MetaText.TreeForget);
            _modeLabel.text = _readOnly ? Caps(MetaText.TreeReadOnly) : string.Empty;
            _bar.SetLabels(Caps(MetaText.TreeMove));
            RefreshState();
        }

        private void BuildViewport()
        {
            _viewport = UiKit.Find<VisualElement>(_root, "tree-viewport");
            _content = UiKit.Find<VisualElement>(_viewport, "tree-content");
            _content.style.transformOrigin = new TransformOrigin(0f, 0f);

            float spacing = _progression.Tree.CanvasSpacing;
            float extent = 0f;
            foreach (UpgradeNode node in _progression.Tree.Nodes)
                extent = Mathf.Max(extent, Mathf.Abs(node.Position.x) * spacing, Mathf.Abs(node.Position.y) * spacing);
            IReadOnlyList<TreeStage> stages = _progression.Tree.Stages;
            extent = Mathf.Max(extent, ContourRadius(stages[stages.Count - 1]) * spacing);
            _edgeExtent = extent + RootSize;

            _edges = UiKit.Find<VisualElement>(_content, "tree-edges");
            _edges.style.left = -_edgeExtent;
            _edges.style.top = -_edgeExtent;
            _edges.style.width = _edgeExtent * 2f;
            _edges.style.height = _edgeExtent * 2f;
            _edges.generateVisualContent += DrawEdges;
            _edges.RegisterCallback<CustomStyleResolvedEvent>(OnEdgeStyle);

            foreach (UpgradeNode node in _progression.Tree.Nodes)
            {
                var tile = new NodeTile(node);
                float size = SizeOf(node);
                tile.Root.style.left = node.Position.x * spacing - size * 0.5f;
                tile.Root.style.top = node.Position.y * spacing - size * 0.5f;
                tile.Root.style.width = size;
                tile.Root.style.height = size;
                tile.Root.RegisterCallback<ClickEvent>(_ => OnNodeClicked(tile));
                tile.Root.RegisterCallback<PointerEnterEvent>(evt => OnNodeEnter(tile, evt.position));
                tile.Root.RegisterCallback<PointerMoveEvent>(evt => OnNodeMove(tile, evt.position));
                tile.Root.RegisterCallback<PointerLeaveEvent>(_ => OnNodeLeave(tile));
                tile.Root.RegisterCallback<PointerDownEvent>(_ => tile.Root.AddToClassList(PressedClass));
                tile.Root.RegisterCallback<PointerUpEvent>(_ => tile.Root.RemoveFromClassList(PressedClass));
                _content.Add(tile.Root);
                _tiles.Add(tile);
            }

            _viewport.RegisterCallback<GeometryChangedEvent>(_ => PlaceContent());
            _viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _viewport.RegisterCallback<WheelEvent>(OnWheel);
        }

        private void RefreshState()
        {
            if (_root == null) return;

            ShowGold(_progression.Profile.Gold);
            // «Забыть всё» — только в своём дереве и только когда есть что забывать; из паузы кнопки нет (2026-11-25/2).
            Ui.SetVisible(_forget, !_readOnly);
            _forget.Available = !_readOnly && _progression.SpentGold() > 0d;
            _share.text = BeamStyle.Caps(_text.Format(MetaText.SlotsTree, Mathf.RoundToInt(_progression.TreeShare() * 100f)));
            _affordable.text = BeamStyle.Caps(_text.Format(MetaText.TreeAffordable, _progression.AffordableCount()));

            foreach (NodeTile tile in _tiles)
            {
                NodeVisibility visibility = VisibilityOf(tile.Node);
                Ui.SetVisible(tile.Root, visibility != NodeVisibility.Hidden);
                tile.SetSealed(visibility == NodeVisibility.Sealed);
                tile.Root.EnableInClassList("tree-node--selected", tile == _hovered);
                if (visibility != NodeVisibility.Open)
                {
                    for (int i = 0; i < StatusClasses.Length; i++) tile.Root.RemoveFromClassList(StatusClasses[i]);
                    tile.Root.RemoveFromClassList("tree-node--owned");
                    continue;
                }

                NodeInfo info = _progression.Inspect(tile.Node);
                bool owned = info.Level > 0 || tile.Node.IsRoot;
                for (int i = 0; i < StatusClasses.Length; i++) tile.Root.EnableInClassList(StatusClasses[i], i == (int)info.Status);
                tile.Root.EnableInClassList("tree-node--owned", owned);
                tile.Counter.text = tile.Node.MaxLevel > 0 ? $"{info.Level}/{tile.Node.MaxLevel}" : string.Empty;
                // Галочка — только у вкачанного до конца: у частично купленного она читалась как «готово» (2026-11-25/1).
                tile.Check.EnableInClassList(Ui.Hidden, tile.Node.IsRoot || info.Status != NodeStatus.Maxed);
                // Цена следующего уровня висит под каждым узлом, который ещё можно качать: и некупленным, и купленным
                // не до конца, — чтобы «что купить дальше» читалось с холста, без наведения.
                bool priced = info.Status == NodeStatus.Affordable || info.Status == NodeStatus.TooExpensive || info.Status == NodeStatus.Locked;
                tile.Price.EnableInClassList(Ui.Hidden, !priced);
                if (priced) tile.PriceText.text = MetaText.GoldAmount(info.NextCost);
            }

            _edges.MarkDirtyRepaint();
            if (_hovered != null) FillTooltip(_hovered);
        }

        /// <summary>
        /// Тултип узла (ГД-решения 2026-11-23/30–/32, 2026-11-25/1): медиа — только у узла с запланированным мини-симом,
        /// название, «Level 2/5» с делениями, статус, «было → станет», цена «есть / нужно» с монетой, бонус за максимум.
        /// Замочек раскрывает только то, что он заперт.
        /// </summary>
        private void FillTooltip(NodeTile tile)
        {
            UpgradeNode node = tile.Node;
            if (tile.Sealed)
            {
                _tooltip.SetMedia(false, null);
                _tooltip.SetText(Caps(MetaText.TreeLocked), _text.Get(MetaText.TreeNeedsParent));
                _tooltip.SetLevel(string.Empty, 0, 0);
                _tooltip.SetChange(null, null, null);
                _tooltip.SetPrice(null, null, TooltipPrice.Hidden);
                _tooltip.SetBonus(string.Empty, false);
                return;
            }

            NodeInfo info = _progression.Inspect(node);
            _tooltip.SetMedia(node.HasMedia, null);
            _tooltip.SetText(BeamStyle.Caps(_text.NodeName(node)), Status(node, info));
            string level = node.MaxLevel == 0 ? string.Empty : BeamStyle.Caps(_text.Format(MetaText.TreeTooltipLevel, info.Level, node.MaxLevel));
            _tooltip.SetLevel(level, info.Level, node.MaxLevel);
            FillChange(node, info.Level);
            FillPrice(node, info);
            // Бонус за максимальный уровень — данные узла (ГД-решение 2026-11-23/32): звёздочка горит, когда узел прокачан
            // до конца; у узла без бонуса строка спрятана.
            _tooltip.SetBonus(node.HasBonus ? _text.NodeBonus(node) : string.Empty, node.HasBonus && info.Level >= node.MaxLevel);
        }

        private string Status(UpgradeNode node, NodeInfo info)
        {
            switch (info.Status)
            {
                case NodeStatus.ComingSoon:
                    return _text.Get(MetaText.TreeComingSoon);
                case NodeStatus.Locked:
                    return _text.Get(node.ParentRule == ParentRule.MaxLevel ? MetaText.TreeNeedsParentMax : MetaText.TreeNeedsParent);
                default:
                    return string.Empty;
            }
        }

        /// <summary>«+30 дальности → +45 дальности (+15)»: сумма купленных уровней и сумма после следующего.</summary>
        private void FillChange(UpgradeNode node, int level)
        {
            if (node.MaxLevel == 0)
            {
                _tooltip.SetChange(_text.NodeDescriptionFor(node, 0f), null, null);
                return;
            }

            float before = 0f;
            for (int i = 0; i < level && i < node.MaxLevel; i++) before += node.Levels[i].Value;
            if (level >= node.MaxLevel)
            {
                _tooltip.SetChange(_text.NodeDescriptionFor(node, before), null, null);
                return;
            }

            float step = node.Levels[level].Value;
            string after = _text.NodeDescriptionFor(node, before + step);
            if (level == 0) _tooltip.SetChange(null, after, null);
            else _tooltip.SetChange(_text.NodeDescriptionFor(node, before), after, UpgradeFormat.Value(node.Stat, step));
        }

        /// <summary>Цена «есть / нужно» (ГД-решения 2026-11-25/1, /2): янтарём — по карману, серым — не хватает, «Max» — вкачан.</summary>
        private void FillPrice(UpgradeNode node, NodeInfo info)
        {
            string label = Caps(MetaText.TreeTooltipCost);
            switch (info.Status)
            {
                case NodeStatus.ComingSoon:
                    _tooltip.SetPrice(null, null, TooltipPrice.Hidden);
                    break;
                case NodeStatus.Maxed:
                    _tooltip.SetPrice(label, Caps(MetaText.TreeTooltipMax), node.MaxLevel == 0 ? TooltipPrice.Hidden : TooltipPrice.Max);
                    break;
                case NodeStatus.Locked:
                    _tooltip.SetPrice(label, MetaText.GoldAmount(info.NextCost), TooltipPrice.Locked);
                    break;
                default:
                    string value = $"{MetaText.GoldAmount(_progression.Profile.Gold)} / {MetaText.GoldAmount(info.NextCost)}";
                    _tooltip.SetPrice(label, value, info.Status == NodeStatus.Affordable ? TooltipPrice.Affordable : TooltipPrice.Short);
                    break;
            }
        }

        private void OnNodeEnter(NodeTile tile, Vector2 panelPosition)
        {
            if (_dragging) return;

            _hovered = tile;
            FillTooltip(tile);
            _tooltip.ShowAt(_root.WorldToLocal(panelPosition));
            RefreshState();
        }

        private void OnNodeMove(NodeTile tile, Vector2 panelPosition)
        {
            if (_dragging) return;

            // Протяжка кончилась над плиткой: входа уже не будет, поэтому движение курсора само показывает тултип.
            if (_hovered != tile) OnNodeEnter(tile, panelPosition);
            else _tooltip.Follow(_root.WorldToLocal(panelPosition));
        }

        private void OnNodeLeave(NodeTile tile)
        {
            tile.Root.RemoveFromClassList(PressedClass);
            if (_hovered != tile) return;

            _hovered = null;
            _tooltip.Hide();
            RefreshState();
        }

        /// <summary>Клик по узлу — покупка сразу и без отката (ГД-решение 2026-11-23/28); из паузы — ничего.</summary>
        private void OnNodeClicked(NodeTile tile)
        {
            if (_swallowClick)
            {
                _swallowClick = false;
                return;
            }

            if (_dragging || _readOnly) return;

            bool first = _progression.Profile.LevelOf(tile.Node.Id) == 0;
            if (!_progression.TryBuy(tile.Node.Id)) return;

            PlayPurchase(tile, first);
            RefreshState();
        }

        /// <summary>«Забыть всё» через подтверждение: в вопросе — сколько золота вернётся.</summary>
        private void AskForget()
        {
            if (_readOnly) return;

            _dialog.Show(MetaText.DialogForgetTitle, MetaText.DialogForgetBody, Forget, MetaText.GoldAmount(_progression.SpentGold()));
        }

        private void Forget()
        {
            _progression.ForgetAll();
            _edgeGrowth.Clear();
            RefreshState();
        }

        /// <summary>Подскок плитки и кольцо от неё; у впервые купленного узла связь протекает акцентом от предка.</summary>
        private void PlayPurchase(NodeTile tile, bool first)
        {
            tile.Pop.TryCancel();
            tile.Pop = LMotion.Create(1.22f, 1f, PopSeconds)
                .WithEase(Ease.OutBack)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithOnComplete(() => tile.Root.style.scale = StyleKeyword.Null)
                .Bind(v => tile.Root.style.scale = new Scale(new Vector3(v, v, 1f)));

            tile.RingMotion.TryCancel();
            tile.Ring.style.display = DisplayStyle.Flex;
            tile.RingMotion = LMotion.Create(0f, 1f, RingSeconds)
                .WithEase(Ease.OutCubic)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithOnComplete(() => tile.Ring.style.display = DisplayStyle.None)
                .Bind(t =>
                {
                    float scale = 1f + 0.9f * t;
                    tile.Ring.style.scale = new Scale(new Vector3(scale, scale, 1f));
                    tile.Ring.style.opacity = 1f - t;
                });

            if (!first || tile.Node.IsRoot) return;

            string id = tile.Node.Id;
            _edgeGrowth[id] = 0f;
            LMotion.Create(0f, 1f, EdgeSeconds)
                .WithEase(Ease.OutCubic)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithOnComplete(() =>
                {
                    _edgeGrowth.Remove(id);
                    _edges.MarkDirtyRepaint();
                })
                .Bind(t =>
                {
                    _edgeGrowth[id] = t;
                    _edges.MarkDirtyRepaint();
                });
        }

        private void SetGlow(float opacity)
        {
            foreach (NodeTile tile in _tiles) tile.Glow.style.opacity = opacity;
        }

        /// <summary>Золото в полосе статистики: перемена отщёлкивается за доли секунды, скрытый экран ставит сразу.</summary>
        private void ShowGold(double gold)
        {
            if (gold == _goldTarget)
            {
                if (!_goldTick.IsActive()) SetGoldText(gold);
                return;
            }

            double from = double.IsNaN(_goldTarget) ? gold : _goldShown;
            _goldTarget = gold;
            _goldTick.TryCancel();
            if (from == gold || _root.ClassListContains(Ui.Hidden))
            {
                SetGoldText(gold);
                return;
            }

            _goldTick = LMotion.Create(0f, 1f, GoldSeconds)
                .WithEase(Ease.OutCubic)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .Bind(t => SetGoldText(from + (gold - from) * t));
        }

        private void SetGoldText(double gold)
        {
            _goldShown = gold;
            _gold.text = BeamStyle.Caps(_text.Format(MetaText.Gold, MetaText.GoldAmount(gold)));
        }

        private void PlaceContent()
        {
            Rect rect = _viewport.contentRect;
            _content.style.left = rect.width * 0.5f + _pan.x;
            _content.style.top = rect.height * 0.5f + _pan.y;
            _content.style.scale = new Scale(new Vector3(_zoom, _zoom, 1f));
        }

        private NodeVisibility VisibilityOf(UpgradeNode node) => _revealAll ? NodeVisibility.Open : _progression.Visibility(node);

        /// <summary>Контур стадии лежит на полшага снаружи её крайних узлов: плитки не садятся на линию.</summary>
        private static float ContourRadius(TreeStage stage) => stage.Radius + 0.5f;

        private void DrawEdges(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Butt;
            DrawContours(painter);
            // Сначала приглушённые связи, поверх — купленный путь: акцент не перекрывается серым на перекрёстках. Связь,
            // которая ещё протекает, лежит серой целиком, а акцент дорисован до доли пути.
            DrawEdges(painter, false);
            DrawEdges(painter, true);
        }

        /// <summary>Связи к видимым узлам: купленный путь акцентом и толще, остальное приглушено.</summary>
        private void DrawEdges(Painter2D painter, bool owned)
        {
            float spacing = _progression.Tree.CanvasSpacing;
            var offset = new Vector2(_edgeExtent, _edgeExtent);
            painter.strokeColor = owned ? _edgeOwned : _edgeIdle;
            painter.lineWidth = owned ? OwnedEdgeWidth : IdleEdgeWidth;

            foreach (UpgradeNode node in _progression.Tree.Nodes)
            {
                if (node.IsRoot || VisibilityOf(node) == NodeVisibility.Hidden) continue;

                bool bought = _progression.Profile.LevelOf(node.Id) > 0;
                bool growing = _edgeGrowth.TryGetValue(node.Id, out float growth);
                if (owned ? !bought : bought && !growing) continue;

                UpgradeNode parent = _progression.Tree.Get(node.ParentId);
                Vector2 from = parent.Position * spacing + offset;
                Vector2 to = node.Position * spacing + offset;
                if (owned && growing) to = Vector2.Lerp(from, to, growth);
                painter.BeginPath();
                painter.MoveTo(from);
                painter.LineTo(to);
                painter.Stroke();
            }
        }

        /// <summary>
        /// Контуры стадий (ГД-решение 2026-11-25/9): открытые ромбы — сплошной линией, ближайший закрытый — пунктиром,
        /// дальше ничего; в dev-режиме «Показать всё» — все сплошные.
        /// </summary>
        private void DrawContours(Painter2D painter)
        {
            IReadOnlyList<TreeStage> stages = _progression.Tree.Stages;
            int open = _revealAll ? stages.Count : _progression.OpenStageCount();
            float spacing = _progression.Tree.CanvasSpacing;
            var center = new Vector2(_edgeExtent, _edgeExtent);
            painter.lineWidth = ContourWidth;
            for (int i = 0; i < stages.Count && i <= open; i++)
            {
                float r = ContourRadius(stages[i]) * spacing;
                var corners = new[]
                {
                    center + new Vector2(0f, -r), center + new Vector2(r, 0f), center + new Vector2(0f, r), center + new Vector2(-r, 0f),
                };

                bool next = i == open;
                painter.strokeColor = next ? _contourNext : _contourOpen;
                for (int side = 0; side < 4; side++)
                {
                    Vector2 from = corners[side];
                    Vector2 to = corners[(side + 1) % 4];
                    if (next) DashedLine(painter, from, to);
                    else
                    {
                        painter.BeginPath();
                        painter.MoveTo(from);
                        painter.LineTo(to);
                        painter.Stroke();
                    }
                }
            }
        }

        /// <summary>У Painter2D нет пунктира: сторона ромба режется на штрихи вручную.</summary>
        private static void DashedLine(Painter2D painter, Vector2 from, Vector2 to)
        {
            float length = Vector2.Distance(from, to);
            Vector2 dir = (to - from) / length;
            for (float at = 0f; at < length; at += ContourDash + ContourGap)
            {
                painter.BeginPath();
                painter.MoveTo(from + dir * at);
                painter.LineTo(from + dir * Mathf.Min(at + ContourDash, length));
                painter.Stroke();
            }
        }

        /// <summary>
        /// Цвета связей и контуров берутся из USS (<c>--tree-edge-owned</c>, <c>--tree-edge-idle</c>,
        /// <c>--tree-contour-open</c>, <c>--tree-contour-next</c>): палитра живёт в стилях.
        /// </summary>
        private void OnEdgeStyle(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(EdgeOwnedColor, out Color owned)) _edgeOwned = owned;
            if (evt.customStyle.TryGetValue(EdgeIdleColor, out Color idle)) _edgeIdle = idle;
            if (evt.customStyle.TryGetValue(ContourOpenColor, out Color contourOpen)) _contourOpen = contourOpen;
            if (evt.customStyle.TryGetValue(ContourNextColor, out Color contourNext)) _contourNext = contourNext;
            _edges.MarkDirtyRepaint();
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            _pressed = true;
            _dragging = false;
            _swallowClick = false;
            _pressPosition = evt.position;
            _pressPan = _pan;
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!_pressed) return;

            Vector2 delta = (Vector2)evt.position - _pressPosition;
            if (!_dragging && delta.magnitude < DragThreshold) return;

            if (!_dragging)
            {
                _dragging = true;
                _hovered = null;
                _tooltip.Hide();
                // Отпускание уйдёт захватившему холсту, а не плитке: «зажатая» плитка отжимается здесь.
                foreach (NodeTile tile in _tiles) tile.Root.RemoveFromClassList(PressedClass);
                _viewport.CapturePointer(evt.pointerId);
            }

            _pan = _pressPan + delta;
            PlaceContent();
        }

        /// <summary>
        /// Конец протяжки снимает флаг сразу, иначе наведение молчало бы до следующего нажатия; клик, который придёт
        /// следом за отпусканием, гасится отдельно, чтобы протяжка не покупала узел под курсором.
        /// </summary>
        private void OnPointerUp(PointerUpEvent evt)
        {
            _pressed = false;
            _swallowClick = _dragging;
            _dragging = false;
            if (_viewport.HasPointerCapture(evt.pointerId)) _viewport.ReleasePointer(evt.pointerId);
        }

        private void OnWheel(WheelEvent evt)
        {
            _zoom = Mathf.Clamp(_zoom * (1f - evt.delta.y * 0.05f), MinZoom, MaxZoom);
            PlaceContent();
            evt.StopPropagation();
        }

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));

        /// <summary>
        /// Плитка узла: подложка формы вида узла с глифом поверх, счётчик «2/5» слева сверху, галочка вкачанного до конца
        /// справа сверху, рамка «по карману», цена следующего уровня под плиткой. Замочек — та же плитка без глифа узла,
        /// счётчика и цены. У автокаста вместо глифа — буква «A».
        /// </summary>
        private sealed class NodeTile
        {
            private readonly VisualElement _glyph;
            private readonly StyleBackground _icon;

            public NodeTile(UpgradeNode node)
            {
                Node = node;
                Root = new VisualElement { name = node.Id };
                Root.AddToClassList("tree-node");
                Root.EnableInClassList("tree-node--root", node.IsRoot);
                if (!node.IsRoot) Root.AddToClassList(KindClass(node.Kind));

                Glow = Part<VisualElement>("tree-node__glow");
                Root.Add(Glow);

                Ring = Part<VisualElement>("tree-node__ring");
                Ring.style.display = DisplayStyle.None;
                Root.Add(Ring);

                // Фигуру несёт подложка: ромб поворачивает её, а не плитку, поэтому глиф и подписи стоят ровно.
                Root.Add(Part<VisualElement>("tree-node__plate"));
                if (node.Kind == UpgradeNodeKind.Breaker) Root.Add(Part<VisualElement>("tree-node__frame"));

                _icon = new StyleBackground(node.Icon);
                _glyph = Part<VisualElement>("tree-node__glyph");
                _glyph.style.backgroundImage = _icon;
                Root.Add(_glyph);
                if (node.Kind == UpgradeNodeKind.Autocast)
                {
                    _icon = new StyleBackground(StyleKeyword.Null);
                    _glyph.style.backgroundImage = _icon;
                    var letter = Part<Label>("tree-node__letter");
                    letter.text = "A";
                    _glyph.Add(letter);
                }

                Counter = Part<Label>("tree-node__counter");
                Counter.EnableInClassList(Ui.Hidden, node.MaxLevel == 0);
                Root.Add(Counter);

                Check = Part<VisualElement>("tree-node__check");
                Check.Add(new ShapeIcon { Shape = IconShape.Check, Thickness = 2.5f });
                Root.Add(Check);

                Price = Part<VisualElement>("tree-node__price");
                Price.Add(new ShapeIcon { Shape = IconShape.Circle, Filled = true });
                PriceText = Part<Label>("tree-node__price-text");
                Price.Add(PriceText);
                Root.Add(Price);
            }

            public UpgradeNode Node { get; }
            public VisualElement Root { get; }
            public VisualElement Glow { get; }

            /// <summary>Кольцо-вспышка покупки.</summary>
            public VisualElement Ring { get; }

            /// <summary>Твин подскока плитки.</summary>
            public MotionHandle Pop { get; set; }

            /// <summary>Твин кольца.</summary>
            public MotionHandle RingMotion { get; set; }
            public Label Counter { get; }
            public VisualElement Check { get; }
            public VisualElement Price { get; }
            public Label PriceText { get; }

            /// <summary>Узел шагом дальше доступного: виден замочком.</summary>
            public bool Sealed { get; private set; }

            /// <summary>
            /// Замочек прячет всё, что выдало бы узел: глиф уступает замку из USS (инлайн-фон снимается), счётчик, цена и
            /// галочка скрыты.
            /// </summary>
            public void SetSealed(bool sealedNode)
            {
                if (Sealed == sealedNode && Root.ClassListContains("tree-node--sealed") == sealedNode) return;

                Sealed = sealedNode;
                Root.EnableInClassList("tree-node--sealed", sealedNode);
                _glyph.style.backgroundImage = sealedNode ? new StyleBackground(StyleKeyword.Null) : _icon;
                Counter.EnableInClassList(Ui.Hidden, sealedNode || Node.MaxLevel == 0);
                if (!sealedNode) return;

                Price.AddToClassList(Ui.Hidden);
                Check.AddToClassList(Ui.Hidden);
            }

            private static string KindClass(UpgradeNodeKind kind)
            {
                switch (kind)
                {
                    case UpgradeNodeKind.Stat: return "tree-node--stat";
                    case UpgradeNodeKind.Key: return "tree-node--key";
                    case UpgradeNodeKind.Breaker: return "tree-node--breaker";
                    case UpgradeNodeKind.Skill: return "tree-node--skill";
                    case UpgradeNodeKind.Ascension: return "tree-node--ascension";
                    case UpgradeNodeKind.Autocast: return "tree-node--autocast";
                    case UpgradeNodeKind.Gigantism: return "tree-node--gigantism";
                    case UpgradeNodeKind.Seal: return "tree-node--seal";
                    default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "No tile class for this node kind.");
                }
            }

            private static T Part<T>(string className) where T : VisualElement, new()
            {
                var part = new T { pickingMode = PickingMode.Ignore };
                part.AddToClassList(className);
                return part;
            }
        }
    }
}
