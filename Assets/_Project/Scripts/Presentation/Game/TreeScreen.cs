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
    /// Холст дерева прокачки: узлы-плитки с глифом на своих позициях, связи линиями, сверху полоса статистики и
    /// валюты, инфа узла — тултип у курсора, покупка — клик по узлу, снизу хоткеи и «Вернуться».
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/40-progression/upgrade-tree.md</c> §«Холст»: плитка с белым глифом и римской цифрой уровня,
    /// галочка у купленного, цена под некупленным, связи купленного пути горят акцентом, корень крупнее — по рефу We
    /// March as One (ГД-решение 2026-11-24/4). Видны только купленные узлы и их прямые дети
    /// (<see cref="Progression.IsVisible"/>). Вид — страница «3 Дерево» вайрфреймов: покупка сразу и без отката, «Вернуться» вместо
    /// «Применить / Отменить» (ГД-решение 2026-11-23/28), верх целиком под статистику (/29), тултип Макса (/30–/32).
    /// Экран — оболочка, состав узлов приходит данными (фаза 8, /25). Из паузы дерево открывается только для
    /// просмотра (/32): клик по узлу ничего не покупает.
    ///
    /// Холст двигается протяжкой с порогом в несколько пикселей: короче — это клик по узлу, длиннее — сдвиг, и клик
    /// по узлу под отпущенной кнопкой гасится. Колесо меняет масштаб вокруг корня.
    /// </remarks>
    public sealed class TreeScreen
    {
        /// <summary>Сторона плитки узла на холсте при масштабе 1; окно редактора дерева рисует узлы тем же размером.</summary>
        public const float TileSize = 72f;

        /// <summary>Сторона плитки корня: герой крупнее веток, как на рефе.</summary>
        public const float RootSize = 108f;

        private const float DragThreshold = 6f;
        private const float MinZoom = 0.5f;
        private const float MaxZoom = 1.6f;
        private const float OwnedEdgeWidth = 3f;
        private const float IdleEdgeWidth = 2f;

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
        private BeamTitle _title;
        private Label _gold;
        private Label _share;
        private Label _affordable;
        private Label _modeLabel;
        private BeamBackButton _back;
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

        /// <summary>«Вернуться»: в хаб, а из паузы — обратно в паузу.</summary>
        public event Action BackRequested;

        /// <summary>Открыто ли дерево только для просмотра.</summary>
        public bool ReadOnly => _readOnly;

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
            _tooltip = UiKit.Find<BeamTooltip>(_root, "tree-tooltip");

            BuildViewport();
            _bar = new HotkeyBar(_hotkeys, UiKit.Find<VisualElement>(_root, "tree-hotkeys"))
                .Bind(HotkeyKey.Escape, _back);

            _progression.Profile.Changed += RefreshState;
            Refresh();
        }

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
            if (visible) RefreshState();
        }

        /// <summary>Пересобирает текст на текущем языке.</summary>
        public void Refresh()
        {
            _title.text = Caps(MetaText.TreeTitle);
            _back.Text = Caps(MetaText.TreeBack);
            _modeLabel.text = _readOnly ? Caps(MetaText.TreeReadOnly) : string.Empty;
            _bar.SetLabels();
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
                float size = node.IsRoot ? RootSize : TileSize;
                tile.Root.style.left = node.Position.x * spacing - size * 0.5f;
                tile.Root.style.top = node.Position.y * spacing - size * 0.5f;
                tile.Root.style.width = size;
                tile.Root.style.height = size;
                tile.Root.RegisterCallback<ClickEvent>(_ => OnNodeClicked(tile));
                tile.Root.RegisterCallback<PointerEnterEvent>(evt => OnNodeEnter(tile, evt.position));
                tile.Root.RegisterCallback<PointerMoveEvent>(evt => OnNodeMove(tile, evt.position));
                tile.Root.RegisterCallback<PointerLeaveEvent>(_ => OnNodeLeave(tile));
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

            _gold.text = BeamStyle.Caps(_text.Format(MetaText.Gold, MetaText.GoldAmount(_progression.Profile.Gold)));
            _share.text = BeamStyle.Caps(_text.Format(MetaText.SlotsTree, Mathf.RoundToInt(_progression.TreeShare() * 100f)));
            _affordable.text = BeamStyle.Caps(_text.Format(MetaText.TreeAffordable, _progression.AffordableCount()));

            foreach (NodeTile tile in _tiles)
            {
                bool visible = _progression.IsVisible(tile.Node);
                Ui.SetVisible(tile.Root, visible);
                if (!visible) continue;

                NodeInfo info = _progression.Inspect(tile.Node);
                bool owned = info.Level > 0 || tile.Node.IsRoot;
                for (int i = 0; i < StatusClasses.Length; i++) tile.Root.EnableInClassList(StatusClasses[i], i == (int)info.Status);
                tile.Root.EnableInClassList("tree-node--owned", owned);
                tile.Root.EnableInClassList("tree-node--selected", tile == _hovered);
                tile.Level.text = info.Level > 0 ? UpgradeFormat.Roman(info.Level) : string.Empty;
                tile.Check.EnableInClassList(Ui.Hidden, !owned || tile.Node.IsRoot);
                // Цена следующего уровня висит под каждым узлом, который ещё можно качать: и некупленным, и купленным
                // не до конца, — чтобы «что купить дальше» читалось с холста, без наведения.
                bool priced = info.Status == NodeStatus.Affordable || info.Status == NodeStatus.TooExpensive || info.Status == NodeStatus.Locked;
                tile.Price.EnableInClassList(Ui.Hidden, !priced);
                if (priced) tile.PriceText.text = MetaText.GoldAmount(info.NextCost);
            }

            _edges.MarkDirtyRepaint();
            if (_hovered != null) FillTooltip(_hovered.Node);
        }

        /// <summary>
        /// Тултип узла: картинка-алерт до мини-сима, название, «Ур. II / V · Цена 120» или условие открытия,
        /// описание «было → станет (+дельта)» (ГД-решения 2026-11-23/30–/32).
        /// </summary>
        private void FillTooltip(UpgradeNode node)
        {
            NodeInfo info = _progression.Inspect(node);
            _tooltip.SetMedia(null);
            _tooltip.SetText(BeamStyle.Caps(_text.NodeName(node)), MetaLine(node, info), Description(node, info.Level));
            // Бонус за максимальный уровень — данные узла (ГД-решение 2026-11-23/32): звёздочка горит, когда узел прокачан
            // до конца; у узла без бонуса строка спрятана.
            _tooltip.SetBonus(node.HasBonus ? _text.NodeBonus(node) : string.Empty, node.HasBonus && info.Level >= node.MaxLevel);
        }

        private string MetaLine(UpgradeNode node, NodeInfo info)
        {
            if (node.MaxLevel == 0) return string.Empty;

            string levels = _text.Format(MetaText.TreeTooltipLevel, info.Level > 0 ? UpgradeFormat.Roman(info.Level) : "–", UpgradeFormat.Roman(node.MaxLevel));
            string tail;
            switch (info.Status)
            {
                case NodeStatus.ComingSoon:
                    tail = _text.Get(MetaText.TreeComingSoon);
                    break;
                case NodeStatus.Maxed:
                    tail = _text.Get(MetaText.TreeMaxed);
                    break;
                case NodeStatus.Locked:
                    tail = _text.Get(node.ParentRule == ParentRule.MaxLevel ? MetaText.TreeNeedsParentMax : MetaText.TreeNeedsParent);
                    break;
                default:
                    tail = _text.Format(MetaText.TreeTooltipCost, MetaText.GoldAmount(info.NextCost));
                    break;
            }

            return BeamStyle.Caps(levels + " · " + tail);
        }

        /// <summary>«+30 дальности → +45 дальности (+15)»: сумма купленных уровней и сумма после следующего.</summary>
        private string Description(UpgradeNode node, int level)
        {
            if (node.MaxLevel == 0) return _text.NodeDescriptionFor(node, 0f);

            float before = 0f;
            for (int i = 0; i < level && i < node.MaxLevel; i++) before += node.Levels[i].Value;
            if (level >= node.MaxLevel) return _text.NodeDescriptionFor(node, before);

            float step = node.Levels[level].Value;
            string after = _text.NodeDescriptionFor(node, before + step);
            if (level == 0) return after;

            string delta = UpgradeFormat.Value(node.Stat, step);
            string change = _text.NodeDescriptionFor(node, before) + " → " + after;
            return delta.Length == 0 ? change : $"{change} ({delta})";
        }

        private void OnNodeEnter(NodeTile tile, Vector2 panelPosition)
        {
            if (_dragging) return;

            _hovered = tile;
            FillTooltip(tile.Node);
            _tooltip.ShowAt(_root.WorldToLocal(panelPosition));
            RefreshState();
        }

        private void OnNodeMove(NodeTile tile, Vector2 panelPosition)
        {
            if (_hovered == tile && !_dragging) _tooltip.Follow(_root.WorldToLocal(panelPosition));
        }

        private void OnNodeLeave(NodeTile tile)
        {
            if (_hovered != tile) return;

            _hovered = null;
            _tooltip.Hide();
            RefreshState();
        }

        /// <summary>Клик по узлу — покупка сразу и без отката (ГД-решение 2026-11-23/28); из паузы — ничего.</summary>
        private void OnNodeClicked(NodeTile tile)
        {
            if (_dragging || _readOnly) return;

            if (_progression.TryBuy(tile.Node.Id)) RefreshState();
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
            painter.lineCap = LineCap.Butt;
            // Сначала приглушённые связи, поверх — купленный путь: акцент не перекрывается серым на перекрёстках.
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
                if (node.IsRoot || !_progression.IsVisible(node)) continue;
                if (_progression.Profile.LevelOf(node.Id) > 0 != owned) continue;

                UpgradeNode parent = _progression.Tree.Get(node.ParentId);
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
                _tooltip.Hide();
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

        private string Caps(string key) => BeamStyle.Caps(_text.Get(key));

        /// <summary>
        /// Плитка узла: квадрат с глифом, римская цифра купленного уровня слева сверху, галочка купленного справа сверху,
        /// цена следующего уровня под плиткой.
        /// </summary>
        private sealed class NodeTile
        {
            public NodeTile(UpgradeNode node)
            {
                Node = node;
                Root = new VisualElement { name = node.Id };
                Root.AddToClassList("tree-node");
                Root.EnableInClassList("tree-node--root", node.IsRoot);

                var glyph = Part<VisualElement>("tree-node__glyph");
                glyph.style.backgroundImage = new StyleBackground(node.Icon);
                Root.Add(glyph);

                Level = Part<Label>("tree-node__level");
                Root.Add(Level);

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
            public Label Level { get; }
            public VisualElement Check { get; }
            public VisualElement Price { get; }
            public Label PriceText { get; }

            private static T Part<T>(string className) where T : VisualElement, new()
            {
                var part = new T { pickingMode = PickingMode.Ignore };
                part.AddToClassList(className);
                return part;
            }
        }
    }
}
