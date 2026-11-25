using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Presentation.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace ShapesBattler.Presentation.Editor
{
    /// <summary>
    /// Окно редактора дерева прокачки: холст с узлами-плитками на сетке, перетаскивание с привязкой, связь с родителем
    /// мышью, панель выбранного узла, добавление и удаление узлов. Правит <c>ProgressionConfig.asset</c> вне play.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-24/4 («настраивалось удобно все для нас как разрабов»), карточка
    /// <c>gdd/40-progression/upgrade-tree.md</c>. Все правки идут через <see cref="SerializedObject"/>, поэтому Undo,
    /// грязный ассет и инспектор работают как у любого ассета; протяжка узла сворачивается в один шаг Undo. Позиции —
    /// в тех же шагах сетки, что читает игровой холст, а размер плиток берётся из <see cref="TreeScreen"/>: что видно в
    /// окне, то и будет в игре. Тексты узла (EN, RU) правятся тут же и ездят за id через <see cref="UpgradeTexts"/>.
    /// Ошибку сборки дерева окно показывает строкой <see cref="ProgressionConfig.Validate"/>, а не прячет.
    /// </remarks>
    public sealed class TreeEditorWindow : EditorWindow
    {
        private const string ConfigPath = "Assets/_Project/Config/ProgressionConfig.asset";
        private const string SnapPref = "Alebardium.TreeEditor.Snap";
        private const string NewIdBase = ProgressionConfig.IdPrefix + "new_node";
        private const float PanelWidth = 380f;
        private const float HandleSize = 12f;
        private const float MinZoom = 0.2f;
        private const float MaxZoom = 2f;

        private static readonly Color Accent = new Color(0.91f, 0.64f, 0.24f);
        private static readonly Color Edge = new Color(0.55f, 0.53f, 0.49f);
        private static readonly Color TileColor = new Color(0.2f, 0.196f, 0.18f);
        private static readonly Color TileBorder = new Color(0.08f, 0.08f, 0.07f);
        private static readonly Color GridMinor = new Color(1f, 1f, 1f, 0.035f);
        private static readonly Color GridMajor = new Color(1f, 1f, 1f, 0.09f);
        private static readonly Color CanvasColor = new Color(0.15f, 0.145f, 0.135f);
        private static readonly Color Contour = new Color(0.91f, 0.64f, 0.24f, 0.35f);

        private enum DragMode
        {
            None,
            Pan,
            Move,
            Link,
        }

        private ProgressionConfig _config;
        private SerializedObject _so;
        private SerializedProperty _nodes;
        private int _selected = -1;
        private Vector2 _pan;
        private float _zoom = 0.6f;
        private bool _frameRequested = true;
        private DragMode _drag;
        private int _dragNode = -1;
        private Vector2 _dragMouse;
        private Vector2 _dragOrigin;
        private int _undoGroup;
        private Vector2 _panelScroll;
        private string _problem;
        private Rect _canvas;

        [MenuItem("Alebardium/Tree/Editor")]
        private static void Open()
        {
            GetWindow<TreeEditorWindow>("Tree Editor").Show();
        }

        /// <summary>Шаг привязки в шагах сетки; 0 — без привязки. Хранится в настройках редактора.</summary>
        private static float Snap
        {
            get => EditorPrefs.GetFloat(SnapPref, 0.25f);
            set => EditorPrefs.SetFloat(SnapPref, Mathf.Max(0f, value));
        }

        private float PixelsPerUnit => _config.CanvasSpacing * _zoom;

        private Vector2 Origin => _canvas.center + _pan;

        private void OnEnable()
        {
            wantsMouseMove = false;
            Undo.undoRedoPerformed += OnUndoRedo;
            Load();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private void OnUndoRedo()
        {
            if (_so == null) return;

            _so.Update();
            if (_selected >= _nodes.arraySize) _selected = -1;
            Repaint();
        }

        private void Load()
        {
            _config = AssetDatabase.LoadAssetAtPath<ProgressionConfig>(ConfigPath);
            _so = _config == null ? null : new SerializedObject(_config);
            _nodes = _so?.FindProperty("_nodes");
        }

        private void OnGUI()
        {
            if (_config == null || _so == null || _so.targetObject == null)
            {
                Load();
                if (_config == null)
                {
                    EditorGUILayout.HelpBox($"No ProgressionConfig at {ConfigPath}.", MessageType.Error);
                    return;
                }
            }

            _so.Update();
            if (_selected >= _nodes.arraySize) _selected = -1;

            Event e = Event.current;
            if (e.type == EventType.Layout) _problem = Problem();

            float toolbarHeight = EditorStyles.toolbar.fixedHeight;
            DrawToolbar();
            _canvas = new Rect(0f, toolbarHeight, Mathf.Max(100f, position.width - PanelWidth), position.height - toolbarHeight);
            var panel = new Rect(_canvas.xMax, toolbarHeight, position.width - _canvas.width, _canvas.height);

            if (_frameRequested && _canvas.width > 0f)
            {
                _frameRequested = false;
                Frame();
            }

            HandleCanvasInput(e);
            if (e.type == EventType.Repaint) DrawCanvas();
            DrawPanel(panel);

            _so.ApplyModifiedProperties();
        }

        // ---------- Данные ----------

        private SerializedProperty Node(int index) => _nodes.GetArrayElementAtIndex(index);

        private string IdOf(int index) => Node(index).FindPropertyRelative("_id").stringValue;

        private string ParentIdOf(int index) => Node(index).FindPropertyRelative("_parentId").stringValue;

        private bool IsRoot(int index) => string.IsNullOrEmpty(ParentIdOf(index));

        private Vector2 PositionOf(int index) => Node(index).FindPropertyRelative("_position").vector2Value;

        private int IndexOf(string id)
        {
            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (IdOf(i) == id) return i;
            }

            return -1;
        }

        private int RootIndex()
        {
            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (IsRoot(i)) return i;
            }

            return -1;
        }

        private bool HasChildren(int index)
        {
            string id = IdOf(index);
            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (ParentIdOf(i) == id) return true;
            }

            return false;
        }

        /// <summary>Лежит ли <paramref name="candidate"/> в поддереве <paramref name="ancestor"/> (или совпадает с ним).</summary>
        private bool InSubtree(int candidate, int ancestor)
        {
            string target = IdOf(ancestor);
            int walker = candidate;
            for (int step = 0; walker >= 0 && step <= _nodes.arraySize; step++)
            {
                if (IdOf(walker) == target) return true;
                if (IsRoot(walker)) return false;

                walker = IndexOf(ParentIdOf(walker));
            }

            return false;
        }

        /// <summary>Строка ошибки сборки дерева или <c>null</c>; правки в окне ещё не применены — читает применённое.</summary>
        private string Problem()
        {
            try
            {
                _config.Validate();
                return null;
            }
            catch (Exception exception)
            {
                return exception.Message;
            }
        }

        // ---------- Правки ----------

        private void AddChild(int parent)
        {
            if (parent < 0) parent = RootIndex();
            if (parent < 0) return;

            string id = UniqueId(NewIdBase);
            SerializedProperty from = Node(parent);
            int stat = from.FindPropertyRelative("_stat").intValue;
            Texture2D icon = (Texture2D)from.FindPropertyRelative("_icon").objectReferenceValue;
            // Ребёнок встаёт дальше от корня по лучу предка: ветки растут наружу, как на игровом холсте.
            Vector2 parentPosition = PositionOf(parent);
            Vector2 outward = parentPosition.sqrMagnitude > 1e-4f ? parentPosition.normalized : Vector2.right;
            Vector2 spot = FreeSpot(parentPosition + outward * 1.25f);

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            UpgradeTexts.Record("Add Tree Node");
            UpgradeTexts.Add(id);

            int index = _nodes.arraySize;
            _nodes.arraySize++;
            SerializedProperty node = Node(index);
            node.FindPropertyRelative("_id").stringValue = id;
            node.FindPropertyRelative("_parentId").stringValue = IdOf(parent);
            node.FindPropertyRelative("_parentRule").intValue = (int)ParentRule.AnyLevel;
            node.FindPropertyRelative("_position").vector2Value = spot;
            node.FindPropertyRelative("_kind").intValue = (int)UpgradeNodeKind.Stat;
            node.FindPropertyRelative("_stage").intValue = from.FindPropertyRelative("_stage").intValue;
            node.FindPropertyRelative("_icon").objectReferenceValue = icon;
            node.FindPropertyRelative("_stat").intValue = stat != (int)UpgradeStat.None ? stat : (int)UpgradeStat.PunchDamage;
            node.FindPropertyRelative("_comingSoon").boolValue = false;
            node.FindPropertyRelative("_bonusStat").intValue = (int)UpgradeStat.None;
            node.FindPropertyRelative("_bonusValue").floatValue = 0f;
            SerializedProperty levels = node.FindPropertyRelative("_levels");
            levels.arraySize = 1;
            levels.GetArrayElementAtIndex(0).FindPropertyRelative("_cost").doubleValue = 10d;
            levels.GetArrayElementAtIndex(0).FindPropertyRelative("_value").floatValue = 1f;
            _so.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("Add Tree Node");
            Undo.CollapseUndoOperations(group);

            _selected = index;
        }

        private void Delete(int index)
        {
            if (index < 0) return;

            string id = IdOf(index);
            if (IsRoot(index))
            {
                ShowNotification(new GUIContent("The root stays"));
                return;
            }

            if (HasChildren(index))
            {
                EditorUtility.DisplayDialog("Delete node", $"'{id}' has children. Delete or re-link them first.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Delete node", $"Delete '{id}' and its EN/RU texts? Undo brings both back.", "Delete", "Cancel"))
                return;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            UpgradeTexts.Record("Delete Tree Node");
            UpgradeTexts.Remove(id);
            _nodes.DeleteArrayElementAtIndex(index);
            _so.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("Delete Tree Node");
            Undo.CollapseUndoOperations(group);
            _selected = -1;
        }

        private void Rename(int index, string newId)
        {
            string oldId = IdOf(index);
            newId = newId.Trim();
            if (newId == oldId) return;

            if (!newId.StartsWith(ProgressionConfig.IdPrefix, StringComparison.Ordinal) || newId.Length <= ProgressionConfig.IdPrefix.Length)
            {
                ShowNotification(new GUIContent($"Id must look like {ProgressionConfig.IdPrefix}name"));
                return;
            }

            if (IndexOf(newId) >= 0)
            {
                ShowNotification(new GUIContent($"'{newId}' is taken"));
                return;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            UpgradeTexts.Record("Rename Tree Node");
            UpgradeTexts.Rename(oldId, newId);
            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (ParentIdOf(i) == oldId) Node(i).FindPropertyRelative("_parentId").stringValue = newId;
            }

            Node(index).FindPropertyRelative("_id").stringValue = newId;
            _so.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("Rename Tree Node");
            Undo.CollapseUndoOperations(group);
        }

        /// <summary>Делает <paramref name="parent"/> предком <paramref name="child"/>, если связь не замыкает цикл.</summary>
        private void Link(int child, int parent)
        {
            if (child < 0 || parent < 0 || child == parent) return;

            if (IsRoot(child))
            {
                ShowNotification(new GUIContent("The root has no parent"));
                return;
            }

            if (InSubtree(parent, child))
            {
                ShowNotification(new GUIContent("That link would close a cycle"));
                return;
            }

            Node(child).FindPropertyRelative("_parentId").stringValue = IdOf(parent);
            _so.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("Link Tree Node");
        }

        private string UniqueId(string stem)
        {
            if (IndexOf(stem) < 0) return stem;

            for (int n = 2; ; n++)
            {
                string id = $"{stem}_{n}";
                if (IndexOf(id) < 0) return id;
            }
        }

        /// <summary>Свободная клетка рядом с желаемой: идёт вниз по шагу сетки, пока позиция занята.</summary>
        private Vector2 FreeSpot(Vector2 wanted)
        {
            float step = Snap > 0f ? Mathf.Max(Snap, 0.25f) : 0.5f;
            Vector2 spot = SnapTo(wanted);
            for (int guard = 0; guard < 400; guard++)
            {
                bool taken = false;
                for (int i = 0; i < _nodes.arraySize && !taken; i++) taken = (PositionOf(i) - spot).sqrMagnitude < 1e-4f;
                if (!taken) return spot;

                spot.y += step;
            }

            return spot;
        }

        private static Vector2 SnapTo(Vector2 position)
        {
            float step = Snap;
            if (step <= 0f) return position;

            return new Vector2(Mathf.Round(position.x / step) * step, Mathf.Round(position.y / step) * step);
        }

        // ---------- Холст: ввод ----------

        private Vector2 ToScreen(Vector2 position) => Origin + position * PixelsPerUnit;

        private Vector2 ToWorld(Vector2 screen) => (screen - Origin) / PixelsPerUnit;

        private Rect RectOf(int index)
        {
            var kind = (UpgradeNodeKind)Node(index).FindPropertyRelative("_kind").intValue;
            float size = TreeScreen.SizeOf(kind, IsRoot(index)) * _zoom;
            Vector2 center = ToScreen(PositionOf(index));
            return new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
        }

        /// <summary>Ручка связи над выбранным узлом: протяжка от неё к другому узлу делает тот предком.</summary>
        private Rect HandleOf(int index)
        {
            Rect rect = RectOf(index);
            return new Rect(rect.center.x - HandleSize * 0.5f, rect.yMin - HandleSize - 4f, HandleSize, HandleSize);
        }

        private int HitTest(Vector2 mouse)
        {
            for (int i = _nodes.arraySize - 1; i >= 0; i--)
            {
                if (RectOf(i).Contains(mouse)) return i;
            }

            return -1;
        }

        private void HandleCanvasInput(Event e)
        {
            bool inside = _canvas.Contains(e.mousePosition);
            switch (e.type)
            {
                case EventType.MouseDown when inside:
                    GUI.FocusControl(null);
                    if (e.button == 2 || (e.button == 0 && e.alt))
                    {
                        BeginDrag(DragMode.Pan, e, -1);
                    }
                    else if (e.button == 0)
                    {
                        int hit = HitTest(e.mousePosition);
                        bool onHandle = _selected >= 0 && !IsRoot(_selected) && HandleOf(_selected).Contains(e.mousePosition);
                        if (onHandle) BeginDrag(DragMode.Link, e, _selected);
                        else if (hit >= 0)
                        {
                            _selected = hit;
                            BeginDrag(e.shift ? DragMode.Link : DragMode.Move, e, hit);
                        }
                        else
                        {
                            _selected = -1;
                            BeginDrag(DragMode.Pan, e, -1);
                        }
                    }

                    e.Use();
                    break;

                case EventType.MouseDrag when _drag != DragMode.None:
                    if (_drag == DragMode.Pan) _pan += e.delta;
                    if (_drag == DragMode.Move)
                    {
                        Vector2 moved = _dragOrigin + (e.mousePosition - _dragMouse) / PixelsPerUnit;
                        if (!e.control) moved = SnapTo(moved);
                        SerializedProperty position = Node(_dragNode).FindPropertyRelative("_position");
                        if (position.vector2Value != moved)
                        {
                            position.vector2Value = moved;
                            _so.ApplyModifiedProperties();
                        }
                    }

                    e.Use();
                    Repaint();
                    break;

                case EventType.MouseUp when _drag != DragMode.None:
                    if (_drag == DragMode.Link)
                    {
                        Undo.IncrementCurrentGroup();
                        Link(_dragNode, HitTest(e.mousePosition));
                    }

                    if (_drag == DragMode.Move)
                    {
                        Undo.SetCurrentGroupName("Move Tree Node");
                        Undo.CollapseUndoOperations(_undoGroup);
                    }

                    _drag = DragMode.None;
                    _dragNode = -1;
                    e.Use();
                    Repaint();
                    break;

                case EventType.ScrollWheel when inside:
                    Vector2 anchor = ToWorld(e.mousePosition);
                    _zoom = Mathf.Clamp(_zoom * (1f - e.delta.y * 0.04f), MinZoom, MaxZoom);
                    _pan = e.mousePosition - anchor * PixelsPerUnit - _canvas.center;
                    e.Use();
                    Repaint();
                    break;

                case EventType.KeyDown when inside || _selected >= 0:
                    if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && GUIUtility.keyboardControl == 0)
                    {
                        Delete(_selected);
                        e.Use();
                    }
                    else if (e.keyCode == KeyCode.F && GUIUtility.keyboardControl == 0)
                    {
                        Frame();
                        e.Use();
                    }

                    break;
            }
        }

        private void BeginDrag(DragMode mode, Event e, int node)
        {
            _drag = mode;
            _dragNode = node;
            _dragMouse = e.mousePosition;
            if (mode != DragMode.Move) return;

            _dragOrigin = PositionOf(node);
            Undo.IncrementCurrentGroup();
            _undoGroup = Undo.GetCurrentGroup();
        }

        /// <summary>Вписывает всё дерево в холст.</summary>
        private void Frame()
        {
            if (_nodes.arraySize == 0) return;

            Vector2 min = PositionOf(0);
            Vector2 max = min;
            for (int i = 1; i < _nodes.arraySize; i++)
            {
                min = Vector2.Min(min, PositionOf(i));
                max = Vector2.Max(max, PositionOf(i));
            }

            Vector2 span = (max - min) * _config.CanvasSpacing + Vector2.one * (TreeScreen.RootSize * 2f);
            _zoom = Mathf.Clamp(Mathf.Min(_canvas.width / span.x, _canvas.height / span.y), MinZoom, MaxZoom);
            _pan = -(min + max) * 0.5f * PixelsPerUnit;
            Repaint();
        }

        // ---------- Холст: рисование ----------

        private void DrawCanvas()
        {
            EditorGUI.DrawRect(_canvas, CanvasColor);
            DrawGrid();
            DrawContours();

            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (IsRoot(i)) continue;

                int parent = IndexOf(ParentIdOf(i));
                if (parent < 0) continue;

                bool lit = i == _selected || parent == _selected;
                Line(ToScreen(PositionOf(parent)), ToScreen(PositionOf(i)), lit ? Accent : Edge, lit ? 4f : 2.5f);
            }

            for (int i = 0; i < _nodes.arraySize; i++) DrawNode(i);

            if (_selected >= 0 && !IsRoot(_selected))
            {
                Rect handle = HandleOf(_selected);
                EditorGUI.DrawRect(handle, Accent);
            }

            if (_drag == DragMode.Link && _dragNode >= 0)
                Line(ToScreen(PositionOf(_dragNode)), Event.current.mousePosition, Accent, 3f);

            var help = new Rect(_canvas.x + 8f, _canvas.yMax - 20f, _canvas.width - 16f, 18f);
            GUI.Label(help, "Drag: move (Ctrl — no snap) · Shift+drag or top handle: link to parent · Empty/MMB drag: pan · Wheel: zoom · Del · F", EditorStyles.miniLabel);
        }

        private void DrawGrid()
        {
            float ppu = PixelsPerUnit;
            Vector2 min = ToWorld(_canvas.min);
            Vector2 max = ToWorld(_canvas.max);
            float snap = Snap;
            if (snap > 0f && snap * ppu >= 8f) GridLines(min, max, snap, GridMinor);
            GridLines(min, max, 1f, GridMajor);
        }

        /// <summary>Контуры стадий — ромбы «Ромба героя»: узел стадии должен лежать внутри своего (ГД-решение 2026-11-25/9).</summary>
        private void DrawContours()
        {
            SerializedProperty stages = _so.FindProperty("_stages");
            for (int i = 0; i < stages.arraySize; i++)
            {
                float r = stages.GetArrayElementAtIndex(i).FindPropertyRelative("_radius").floatValue + 0.5f;
                Vector2 top = ToScreen(new Vector2(0f, -r));
                Vector2 right = ToScreen(new Vector2(r, 0f));
                Vector2 bottom = ToScreen(new Vector2(0f, r));
                Vector2 left = ToScreen(new Vector2(-r, 0f));
                Handles.color = Contour;
                Handles.DrawAAPolyLine(2f, top, right, bottom, left, top);
                GUI.Label(new Rect(top.x + 6f, top.y + 2f, 80f, 16f), $"stage {i}", EditorStyles.miniLabel);
            }
        }

        private void GridLines(Vector2 min, Vector2 max, float step, Color color)
        {
            for (float x = Mathf.Floor(min.x / step) * step; x <= max.x; x += step)
            {
                float sx = ToScreen(new Vector2(x, 0f)).x;
                EditorGUI.DrawRect(new Rect(sx, _canvas.y, 1f, _canvas.height), color);
            }

            for (float y = Mathf.Floor(min.y / step) * step; y <= max.y; y += step)
            {
                float sy = ToScreen(new Vector2(0f, y)).y;
                EditorGUI.DrawRect(new Rect(_canvas.x, sy, _canvas.width, 1f), color);
            }
        }

        private void DrawNode(int index)
        {
            Rect rect = RectOf(index);
            if (!rect.Overlaps(_canvas)) return;

            SerializedProperty node = Node(index);
            bool selected = index == _selected;
            float border = selected ? 3f : 2f;
            EditorGUI.DrawRect(rect, selected ? Accent : TileBorder);
            EditorGUI.DrawRect(new Rect(rect.x + border, rect.y + border, rect.width - border * 2f, rect.height - border * 2f), TileColor);

            var icon = node.FindPropertyRelative("_icon").objectReferenceValue as Texture2D;
            Rect glyph = new Rect(rect.x + rect.width * 0.19f, rect.y + rect.height * 0.19f, rect.width * 0.62f, rect.height * 0.62f);
            if (icon != null) GUI.DrawTexture(glyph, icon, ScaleMode.ScaleToFit, true);
            else GUI.Label(glyph, "no icon", EditorStyles.centeredGreyMiniLabel);

            if (node.FindPropertyRelative("_comingSoon").boolValue)
                GUI.Label(new Rect(rect.x, rect.y, rect.width, 14f), "soon", EditorStyles.centeredGreyMiniLabel);

            string id = IdOf(index);
            string shortId = id.StartsWith(ProgressionConfig.IdPrefix, StringComparison.Ordinal) ? id.Substring(ProgressionConfig.IdPrefix.Length) : id;
            int levels = node.FindPropertyRelative("_levels").arraySize;
            string caption = levels > 0 ? $"{shortId} ×{levels}" : shortId;
            GUI.Label(new Rect(rect.center.x - 80f, rect.yMax + 2f, 160f, 16f), caption, EditorStyles.centeredGreyMiniLabel);
        }

        private static void Line(Vector2 from, Vector2 to, Color color, float width)
        {
            Handles.color = color;
            Handles.DrawAAPolyLine(width, from, to);
        }

        // ---------- Панель и тулбар ----------

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Asset", EditorStyles.toolbarButton))
                {
                    Selection.activeObject = _config;
                    EditorGUIUtility.PingObject(_config);
                }

                if (GUILayout.Button("Save", EditorStyles.toolbarButton)) AssetDatabase.SaveAssets();
                if (GUILayout.Button("Frame", EditorStyles.toolbarButton)) Frame();
                if (GUILayout.Button(_selected >= 0 ? "Add Child" : "Add Under Root", EditorStyles.toolbarButton)) AddChild(_selected);

                using (new EditorGUI.DisabledScope(_selected < 0))
                {
                    if (GUILayout.Button("Delete", EditorStyles.toolbarButton)) Delete(_selected);
                }

                GUILayout.Space(12f);
                GUILayout.Label("Snap", EditorStyles.miniLabel);
                Snap = EditorGUILayout.FloatField(Snap, EditorStyles.toolbarTextField, GUILayout.Width(40f));
                GUILayout.FlexibleSpace();

                var status = _problem == null ? "Tree is valid" : "Tree is broken — see the panel";
                var style = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = _problem == null ? Edge : new Color(0.9f, 0.35f, 0.3f) } };
                GUILayout.Label($"{_nodes.arraySize} nodes · {status}", style);
            }
        }

        private void DrawPanel(Rect panel)
        {
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            _panelScroll = EditorGUILayout.BeginScrollView(_panelScroll);

            if (_problem != null) EditorGUILayout.HelpBox(_problem, MessageType.Error);

            if (_selected < 0)
            {
                EditorGUILayout.HelpBox("Select a node on the canvas. Spacing and attempt gold live on the asset itself.", MessageType.Info);
                EditorGUILayout.PropertyField(_so.FindProperty("_canvasSpacing"));
                EditorGUILayout.PropertyField(_so.FindProperty("_baseAttemptGold"));
                EditorGUILayout.PropertyField(_so.FindProperty("_stages"), true);
            }
            else
            {
                DrawNodePanel(_selected);
            }

            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawNodePanel(int index)
        {
            SerializedProperty node = Node(index);
            bool root = IsRoot(index);

            EditorGUILayout.LabelField(root ? "Root" : "Node", EditorStyles.boldLabel);
            string id = IdOf(index);
            string newId = EditorGUILayout.DelayedTextField("Id", id);
            if (newId != id) Rename(index, newId);

            if (!root) DrawParentPopup(index);
            using (new EditorGUI.DisabledScope(root)) EditorGUILayout.PropertyField(node.FindPropertyRelative("_parentRule"));

            EditorGUILayout.PropertyField(node.FindPropertyRelative("_position"));
            using (new EditorGUI.DisabledScope(root))
            {
                EditorGUILayout.PropertyField(node.FindPropertyRelative("_kind"));
                EditorGUILayout.PropertyField(node.FindPropertyRelative("_stage"));
            }

            SerializedProperty icon = node.FindPropertyRelative("_icon");
            icon.objectReferenceValue = EditorGUILayout.ObjectField("Icon", icon.objectReferenceValue, typeof(Texture2D), false, GUILayout.Height(64f));

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_stat"));
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_comingSoon"));
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_hasMedia"), new GUIContent("Has Media", "Mini-sim planned: the tooltip keeps a media block"));
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_levels"), true);
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_bonusStat"));
            EditorGUILayout.PropertyField(node.FindPropertyRelative("_bonusValue"));

            EditorGUILayout.Space();
            DrawTexts(id);
        }

        private void DrawParentPopup(int index)
        {
            var options = new List<string>();
            var indices = new List<int>();
            for (int i = 0; i < _nodes.arraySize; i++)
            {
                if (InSubtree(i, index)) continue;

                options.Add(IdOf(i));
                indices.Add(i);
            }

            int current = options.IndexOf(ParentIdOf(index));
            int chosen = EditorGUILayout.Popup("Parent", current, options.ToArray());
            if (chosen != current && chosen >= 0)
            {
                Undo.IncrementCurrentGroup();
                Link(index, indices[chosen]);
            }
        }

        /// <summary>Тексты узла во всех локалях: имя, описание (<c>{0}</c> — вклад), бонус за максимум.</summary>
        private static void DrawTexts(string id)
        {
            EditorGUILayout.LabelField("Texts ({0} — value)", EditorStyles.boldLabel);
            foreach (StringTable table in UpgradeTexts.Collection.StringTables)
            {
                EditorGUILayout.LabelField(table.LocaleIdentifier.Code.ToUpperInvariant(), EditorStyles.miniBoldLabel);
                foreach (string suffix in UpgradeTexts.Suffixes)
                {
                    string key = id + suffix;
                    string value = UpgradeTexts.Get(table, key);
                    string edited = EditorGUILayout.DelayedTextField(suffix.Substring(1), value);
                    if (edited == value) continue;

                    UpgradeTexts.Record("Edit Upgrade Text");
                    UpgradeTexts.Set(table, key, edited);
                }
            }
        }
    }
}
