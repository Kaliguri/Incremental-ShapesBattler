using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta;
using ShapesBattler.Presentation.Beam;
using UnityEngine;
using UnityEngine.UIElements;

namespace ShapesBattler.Presentation.Game
{
    /// <summary>
    /// Холст дерева прокачки на языке Beam: рейл, узлы-плитки на своих позициях, связи тонкими линиями, справа
    /// панель выбранного узла со слотом превью и покупкой, золото плашкой, хоткеи и «в бой» с выбором уровня.
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/40-progression/upgrade-tree.md</c> §«Холст»: плитка с римской цифрой уровня, купленное
    /// подсвечено, недоступное блеклое; позиция узла — его данные. Дерево показано целиком (ГД-решение
    /// 2026-11-22/15), узлы «скоро» видны, но не покупаются. Вид — ГД-решение 2026-11-23/4, раскладка —
    /// <c>UI/Beam/Tree.uxml</c>; экран — оболочка, состав узлов приходит данными (фаза 8, ГД-решение /25).
    ///
    /// Холст двигается протяжкой с порогом в несколько пикселей: короче — это клик по узлу, длиннее — сдвиг, и клик
    /// по узлу под отпущенной кнопкой гасится. Колесо меняет масштаб вокруг корня.
    /// </remarks>
    public sealed class TreeScreen
    {
        private const float DragThreshold = 6f;
        private const float MinZoom = 0.5f;
        private const float MaxZoom = 1.6f;
        private const float NodeWidth = 124f;
        private const float NodeHeight = 64f;

        private static readonly string[] StatusClasses =
        {
            "tree-node--soon", "tree-node--locked", "tree-node--affordable", "tree-node--expensive", "tree-node--maxed",
        };

        private static readonly CustomStyleProperty<Color> EdgeOwnedColor = new CustomStyleProperty<Color>("--tree-edge-owned");
        private static readonly CustomStyleProperty<Color> EdgeIdleColor = new CustomStyleProperty<Color>("--tree-edge-idle");

        private readonly MetaText _text;
        private readonly Progression _progression;
        private readonly UiKit _kit;
        private readonly HotkeyRouter _hotkeys;
        private readonly List<NodeTile> _tiles = new List<NodeTile>();

        private VisualElement _root;
        private Label _title;
        private Label _gold;
        private HotkeyBar _bar;
        private Button _prevLevel;
        private Button _battle;
        private Button _nextLevel;
        private VisualElement _viewport;
        private VisualElement _content;
        private VisualElement _edges;
        private Label _hint;
        private Label _detailName;
        private Label _detailLevel;
        private Label _detailDescription;
        private Label _detailStatus;
        private Button _buy;
        private UpgradeNode _selected;
        private Vector2 _pan;
        private float _zoom = 1f;
        private float _edgeExtent;
        private Color _edgeOwned = Color.white;
        private Color _edgeIdle = Color.gray;
        private bool _pressed;
        private bool _dragging;
        private Vector2 _pressPosition;
        private Vector2 _pressPan;

        public TreeScreen(MetaText text, Progression progression, UiKit kit, HotkeyRouter hotkeys)
        {
            _text = text;
            _progression = progression;
            _kit = kit;
            _hotkeys = hotkeys;
        }

        public event Action MenuRequested;

        /// <summary>Игрок нажал пункт рейла.</summary>
        public event Action<RailDestination> Navigated;

        /// <summary>«В бой»: попытка на выбранном уровне.</summary>
        public event Action BattleRequested;

        public void Build(VisualElement parent)
        {
            _root = UiKit.Clone(_kit.Tree, parent, "tree-screen");
            _root.AddToClassList(Ui.Hidden);

            var rail = new BeamRail(UiKit.Find<VisualElement>(_root, "tree-rail"), RailDestination.Tree);
            rail.Navigated += destination => Navigated?.Invoke(destination);
            _title = UiKit.Find<Label>(_root, "tree-title");
            _gold = UiKit.Find<Label>(_root, "tree-gold");
            _hint = UiKit.Find<Label>(_root, "tree-hint");

            BuildViewport();
            BuildBattleRow();
            BuildDetails();
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "tree-hotkeys"))
                .Add(HotkeyKey.Escape, () => MenuRequested?.Invoke())
                .Add(HotkeyKey.Enter, OnBuy)
                .AddPair(HotkeyKey.Q, () => StepLevel(-1), HotkeyKey.E, () => StepLevel(1));

            _selected = FindRoot();
            _progression.Profile.Changed += RefreshState;
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Ui.SetVisible(_root, visible);
            _bar.SetActive(visible);
            if (visible) RefreshState();
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _title.text = BeamStyle.Caps(_text.Get(MetaText.TreeTitle));
            _hint.text = BeamStyle.Caps(_text.Get(MetaText.TreeHint));
            _bar.SetLabels(
                BeamStyle.Caps(_text.Get(MetaText.TreeMenu)),
                BeamStyle.Caps(_text.Get(MetaText.HotkeyBuy)),
                BeamStyle.Caps(_text.Get(MetaText.HotkeyLevel)));
            foreach (NodeTile tile in _tiles) tile.Name.text = BeamStyle.Caps(_text.NodeName(tile.Node));
            RefreshState();
        }

        private void BuildBattleRow()
        {
            _prevLevel = Clickable("tree-level-prev", () => StepLevel(-1));
            _battle = Clickable("tree-battle", () => BattleRequested?.Invoke());
            _nextLevel = Clickable("tree-level-next", () => StepLevel(1));
        }

        private Button Clickable(string elementName, Action action)
        {
            Button button = UiKit.Find<Button>(_root, elementName);
            button.RegisterCallback<ClickEvent>(_ => action());
            return button;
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
            _edgeExtent = extent + NodeWidth;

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
                tile.Root.style.left = node.Position.x * spacing - NodeWidth * 0.5f;
                tile.Root.style.top = node.Position.y * spacing - NodeHeight * 0.5f;
                tile.Root.style.width = NodeWidth;
                tile.Root.style.height = NodeHeight;
                UpgradeNode captured = node;
                tile.Root.RegisterCallback<ClickEvent>(_ => OnNodeClicked(captured));
                _content.Add(tile.Root);
                _tiles.Add(tile);
            }

            _viewport.RegisterCallback<GeometryChangedEvent>(_ => PlaceContent());
            _viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _viewport.RegisterCallback<WheelEvent>(OnWheel);
        }

        private void BuildDetails()
        {
            _detailName = UiKit.Find<Label>(_root, "tree-detail-name");
            _detailLevel = UiKit.Find<Label>(_root, "tree-detail-level");
            _detailDescription = UiKit.Find<Label>(_root, "tree-detail-description");
            _detailStatus = UiKit.Find<Label>(_root, "tree-detail-status");
            _buy = Clickable("tree-buy", OnBuy);
        }

        private void RefreshState()
        {
            if (_root == null) return;

            _gold.text = BeamStyle.Caps(_text.Format(MetaText.Gold, MetaText.GoldAmount(_progression.Profile.Gold)));
            _battle.text = BeamStyle.Caps(_text.Format(MetaText.TreeBattle, _progression.Profile.SelectedLevel));
            _prevLevel.SetEnabled(NeighbourLevel(-1) > 0);
            _nextLevel.SetEnabled(NeighbourLevel(1) > 0);

            foreach (NodeTile tile in _tiles)
            {
                NodeInfo info = _progression.Inspect(tile.Node);
                for (int i = 0; i < StatusClasses.Length; i++) tile.Root.EnableInClassList(StatusClasses[i], i == (int)info.Status);
                tile.Root.EnableInClassList("tree-node--owned", info.Level > 0 || tile.Node.IsRoot);
                tile.Root.EnableInClassList("tree-node--selected", tile.Node == _selected);
                tile.Level.text = tile.Node.MaxLevel == 0
                    ? string.Empty
                    : $"{(info.Level > 0 ? UpgradeFormat.Roman(info.Level) : "–")} / {UpgradeFormat.Roman(tile.Node.MaxLevel)}";
            }

            _edges.MarkDirtyRepaint();
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            UpgradeNode node = _selected;
            NodeInfo info = _progression.Inspect(node);
            _detailName.text = BeamStyle.Caps(_text.NodeName(node));
            _detailLevel.text = node.MaxLevel == 0 ? string.Empty : BeamStyle.Caps(_text.Format(MetaText.TreeLevel, info.Level, node.MaxLevel));
            _detailDescription.text = _text.NodeDescription(node, Math.Min(info.Level, Math.Max(0, node.MaxLevel - 1)));

            string status;
            switch (info.Status)
            {
                case NodeStatus.ComingSoon:
                    status = _text.Get(MetaText.TreeComingSoon);
                    break;
                case NodeStatus.Maxed:
                    status = node.MaxLevel == 0 ? string.Empty : _text.Get(MetaText.TreeMaxed);
                    break;
                case NodeStatus.Locked:
                    status = info.ParentMissing
                        ? _text.Get(node.ParentRule == ParentRule.MaxLevel ? MetaText.TreeNeedsParentMax : MetaText.TreeNeedsParent)
                        : _text.Format(MetaText.TreeNeedsClear, info.MissingClear);
                    break;
                case NodeStatus.TooExpensive:
                    status = _text.Format(MetaText.TreeNeedsGold, MetaText.GoldAmount(info.NextCost));
                    break;
                default:
                    status = string.Empty;
                    break;
            }

            _detailStatus.text = status;
            Ui.SetVisible(_detailStatus, status.Length > 0);

            bool buyable = info.Status == NodeStatus.Affordable || info.Status == NodeStatus.TooExpensive;
            Ui.SetVisible(_buy, buyable);
            _buy.SetEnabled(info.Status == NodeStatus.Affordable);
            _buy.text = BeamStyle.Caps(_text.Format(MetaText.TreeBuy, MetaText.GoldAmount(info.NextCost)));
            _bar.SetAvailable(HotkeyKey.Enter, info.Status == NodeStatus.Affordable);
        }

        private void OnNodeClicked(UpgradeNode node)
        {
            if (_dragging) return;

            _selected = node;
            RefreshState();
        }

        private void OnBuy()
        {
            if (_progression.TryBuy(_selected.Id)) RefreshState();
        }

        private void StepLevel(int direction)
        {
            int target = NeighbourLevel(direction);
            if (target > 0) _progression.SelectLevel(target);
        }

        /// <summary>Ближайший открытый уровень в сторону <paramref name="direction"/>; 0 — такого нет.</summary>
        private int NeighbourLevel(int direction)
        {
            IReadOnlyList<LevelDefinition> levels = _progression.Levels;
            int current = -1;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i].Number == _progression.Profile.SelectedLevel) current = i;
            }

            for (int i = current + direction; i >= 0 && i < levels.Count; i += direction)
            {
                if (_progression.IsUnlocked(levels[i].Number)) return levels[i].Number;
            }

            return 0;
        }

        private UpgradeNode FindRoot()
        {
            foreach (UpgradeNode node in _progression.Tree.Nodes)
            {
                if (node.IsRoot) return node;
            }

            throw new InvalidOperationException("The upgrade tree has no root.");
        }

        private void PlaceContent()
        {
            Rect rect = _viewport.contentRect;
            _content.style.left = rect.width * 0.5f + _pan.x;
            _content.style.top = rect.height * 0.5f + _pan.y;
            _content.style.scale = new Scale(new Vector3(_zoom, _zoom, 1f));
        }

        private void DrawEdges(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.lineWidth = 1.5f;
            painter.lineCap = LineCap.Butt;
            float spacing = _progression.Tree.CanvasSpacing;
            var offset = new Vector2(_edgeExtent, _edgeExtent);

            foreach (UpgradeNode node in _progression.Tree.Nodes)
            {
                if (node.IsRoot) continue;

                UpgradeNode parent = _progression.Tree.Get(node.ParentId);
                bool owned = _progression.Profile.LevelOf(node.Id) > 0;
                painter.strokeColor = owned ? _edgeOwned : _edgeIdle;
                painter.BeginPath();
                painter.MoveTo(parent.Position * spacing + offset);
                painter.LineTo(node.Position * spacing + offset);
                painter.Stroke();
            }
        }

        /// <summary>Цвет связей берётся из USS (<c>--tree-edge-owned</c>, <c>--tree-edge-idle</c>): палитра живёт в стилях.</summary>
        private void OnEdgeStyle(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(EdgeOwnedColor, out Color owned)) _edgeOwned = owned;
            if (evt.customStyle.TryGetValue(EdgeIdleColor, out Color idle)) _edgeIdle = idle;
            _edges.MarkDirtyRepaint();
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            _pressed = true;
            _dragging = false;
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
                _viewport.CapturePointer(evt.pointerId);
            }

            _pan = _pressPan + delta;
            PlaceContent();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            _pressed = false;
            if (_viewport.HasPointerCapture(evt.pointerId)) _viewport.ReleasePointer(evt.pointerId);
        }

        private void OnWheel(WheelEvent evt)
        {
            _zoom = Mathf.Clamp(_zoom * (1f - evt.delta.y * 0.05f), MinZoom, MaxZoom);
            PlaceContent();
            evt.StopPropagation();
        }

        /// <summary>Плитка узла: корень, имя и уровень римской цифрой.</summary>
        private sealed class NodeTile
        {
            public NodeTile(UpgradeNode node)
            {
                Node = node;
                Root = new VisualElement { name = node.Id };
                Root.AddToClassList("tree-node");
                Name = new Label();
                Name.AddToClassList("tree-node-name");
                Name.pickingMode = PickingMode.Ignore;
                Root.Add(Name);
                Level = new Label();
                Level.AddToClassList("tree-node-level");
                Level.pickingMode = PickingMode.Ignore;
                Root.Add(Level);
            }

            public UpgradeNode Node { get; }
            public VisualElement Root { get; }
            public Label Name { get; }
            public Label Level { get; }
        }
    }
}
