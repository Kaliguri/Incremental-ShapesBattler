using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>Что требуется от предка, чтобы узел открылся.</summary>
    public enum ParentRule
    {
        /// <summary>Любой купленный уровень предка — обычный путь вглубь ветки.</summary>
        AnyLevel = 0,

        /// <summary>Предок прокачан до максимума — для «тяжёлых» узлов.</summary>
        MaxLevel = 1,
    }

    /// <summary>
    /// Дерево прокачки как данные: узлы, их связи, гейты предка, цены и вклад каждого уровня; плюс плата за попытку.
    /// </summary>
    /// <remarks>
    /// Замысел — карточки <c>gdd/40-progression/upgrade-tree.md</c> и <c>gdd/40-progression/economy.md</c>. Узел
    /// открывают только купленный предок и цена, гейтов зачистки уровня нет (ГД-решение 2026-11-24/4). Узел, чьей
    /// механики в бою ещё нет, помечен <see cref="UpgradeNode.ComingSoon"/> и не покупается. Связь — по строковому id
    /// предка, а не по ссылке: узлы живут массивом в одном ассете, и сейв хранит те же id.
    ///
    /// Стадии — вложенные ромбы «Ромба героя» (ГД-решение 2026-11-25/9): демо у корня, дальше каждая ступень
    /// Гигантизма распахивает следующий ромб. Ромб — точки с <c>|x| + |y| ≤ радиус</c> в шагах сетки: узел обязан
    /// лежать внутри ромба своей стадии, иначе контур на холсте врал бы о том, что за ним.
    /// </remarks>
    [CreateAssetMenu(fileName = "ProgressionConfig", menuName = "ShapesBattler/Progression Config")]
    public sealed class ProgressionConfig : ScriptableObject
    {
        /// <summary>Префикс id узла: <c>upgrade.name</c>.</summary>
        public const string IdPrefix = "upgrade.";

        [Tooltip("Узлы дерева. Ровно один корень — узел без предка и без уровней.")]
        [SerializeField] private UpgradeNode[] _nodes = Array.Empty<UpgradeNode>();

        [Tooltip("Плата золотом за любую попытку, до прокачки ветки «Золото за попытку».")]
        [SerializeField] private double _baseAttemptGold = 2d;

        [Tooltip("Расстояние между соседними узлами на холсте в пикселях: позиция узла задана в этих шагах.")]
        [SerializeField] private float _canvasSpacing = 130f;

        [Tooltip("Стадии дерева от корня наружу — вложенные ромбы. Первая открыта всегда.")]
        [SerializeField] private TreeStage[] _stages = { new TreeStage() };

        /// <summary>Все узлы дерева.</summary>
        public IReadOnlyList<UpgradeNode> Nodes => _nodes;

        /// <summary>Плата за попытку без прокачки.</summary>
        public double BaseAttemptGold => _baseAttemptGold;

        /// <summary>Пикселей холста на единицу позиции узла.</summary>
        public float CanvasSpacing => _canvasSpacing;

        /// <summary>Стадии дерева по порядку от корня.</summary>
        public IReadOnlyList<TreeStage> Stages => _stages;

        /// <summary>«Ромбовое» расстояние от корня в шагах сетки: точка лежит в ромбе радиуса r, если оно не больше r.</summary>
        public static float RhombusDistance(Vector2 position) => Mathf.Abs(position.x) + Mathf.Abs(position.y);

        /// <summary>Узел по id; бросает, если такого нет — id приходит из нашего же авторинга или сейва.</summary>
        public UpgradeNode Get(string id)
        {
            UpgradeNode node = Find(id);
            if (node == null) throw new KeyNotFoundException($"{name}: no upgrade node '{id}'.");
            return node;
        }

        /// <summary>Узел по id или <c>null</c>: для сейва, в котором может остаться удалённый узел.</summary>
        public UpgradeNode Find(string id)
        {
            foreach (UpgradeNode node in _nodes)
            {
                if (node != null && node.Id == id) return node;
            }

            return null;
        }

        /// <summary>
        /// Бросает, если дерево собрано неверно: id, связи, корень, уровни, позиции.
        /// </summary>
        public void Validate()
        {
            if (_nodes == null || _nodes.Length == 0) throw new InvalidOperationException($"{name}: no nodes.");
            if (!(_baseAttemptGold >= 0d)) throw new InvalidOperationException($"{name}: base attempt gold must be non-negative.");
            if (!(_canvasSpacing > 0f)) throw new InvalidOperationException($"{name}: canvas spacing must be positive.");
            ValidateStages();

            var ids = new HashSet<string>();
            var positions = new HashSet<Vector2>();
            int roots = 0;
            foreach (UpgradeNode node in _nodes)
            {
                if (node == null) throw new InvalidOperationException($"{name}: a node slot is empty.");
                node.Validate(name);
                if (!ids.Add(node.Id)) throw new InvalidOperationException($"{name}: duplicate node id '{node.Id}'.");
                if (!positions.Add(node.Position)) throw new InvalidOperationException($"{name}: two nodes sit at {node.Position}.");
                if (node.IsRoot) roots++;
                if (node.Stage >= _stages.Length) throw new InvalidOperationException($"{name}: '{node.Id}' sits in a missing stage {node.Stage}.");
                if (RhombusDistance(node.Position) > _stages[node.Stage].Radius + 1e-3f)
                    throw new InvalidOperationException($"{name}: '{node.Id}' at {node.Position} lies outside the rhombus of its stage {node.Stage}.");
            }

            if (roots != 1) throw new InvalidOperationException($"{name}: the tree needs exactly one root, found {roots}.");

            foreach (UpgradeNode node in _nodes)
            {
                if (node.IsRoot) continue;

                UpgradeNode parent = Find(node.ParentId);
                if (parent == null) throw new InvalidOperationException($"{name}: '{node.Id}' names a missing parent '{node.ParentId}'.");
                if (parent.ComingSoon && !node.ComingSoon)
                    throw new InvalidOperationException($"{name}: '{node.Id}' is buyable under the coming-soon parent '{parent.Id}'.");
                if (node.Stage < parent.Stage)
                    throw new InvalidOperationException($"{name}: '{node.Id}' sits in stage {node.Stage}, inside its parent's stage {parent.Stage}.");

                // Подъём к корню длиннее числа узлов — значит, связи замкнулись в цикл.
                UpgradeNode walker = node;
                for (int step = 0; !walker.IsRoot; step++)
                {
                    if (step > _nodes.Length) throw new InvalidOperationException($"{name}: '{node.Id}' sits in a parent cycle.");
                    walker = Find(walker.ParentId);
                }
            }

            // Стадия за Гигантизмом без узла Гигантизма на предыдущей не открылась бы никогда.
            for (int stage = 1; stage < _stages.Length; stage++)
            {
                if (!_stages[stage].OpensWithGigantism) continue;

                bool gate = false;
                foreach (UpgradeNode node in _nodes) gate |= node.Kind == UpgradeNodeKind.Gigantism && node.Stage == stage - 1;
                if (!gate) throw new InvalidOperationException($"{name}: stage {stage} opens with Gigantism, but stage {stage - 1} has no Gigantism node.");
            }
        }

        private void ValidateStages()
        {
            if (_stages == null || _stages.Length == 0) throw new InvalidOperationException($"{name}: the tree needs at least one stage.");
            if (_stages[0] == null || _stages[0].OpensWithGigantism) throw new InvalidOperationException($"{name}: the first stage is always open.");

            float previous = 0f;
            for (int i = 0; i < _stages.Length; i++)
            {
                TreeStage stage = _stages[i];
                if (stage == null) throw new InvalidOperationException($"{name}: stage {i} is empty.");
                if (!(stage.Radius > previous)) throw new InvalidOperationException($"{name}: stage {i} must be wider than the one inside it.");
                previous = stage.Radius;
            }
        }
    }

    /// <summary>
    /// Стадия дерева — один ромб «Ромба героя»: до какого ромбового радиуса лежат её узлы и что её открывает.
    /// </summary>
    [Serializable]
    public sealed class TreeStage
    {
        [Tooltip("Ромбовый радиус стадии в шагах сетки: |x| + |y| её узлов не больше него; по нему же рисуется контур.")]
        [SerializeField] private float _radius = 4f;

        [Tooltip("Стадию открывает купленная ступень Гигантизма с предыдущей стадии; иначе она открыта вместе с предыдущей.")]
        [SerializeField] private bool _opensWithGigantism;

        /// <summary>Ромбовый радиус в шагах сетки.</summary>
        public float Radius => _radius;

        /// <summary>Открывается ли стадия ступенью Гигантизма с предыдущей.</summary>
        public bool OpensWithGigantism => _opensWithGigantism;
    }

    /// <summary>
    /// Один узел дерева: место и глиф на холсте, предок и гейт, стат и уровни I, II, III… с ценой и вкладом каждого.
    /// </summary>
    [Serializable]
    public sealed class UpgradeNode
    {
        [Tooltip("Строковый id вида upgrade.name: ключ сейва и лок-ключей {id}.name / {id}.desc.")]
        [SerializeField] private string _id;

        [Tooltip("Id предка; пусто только у корня.")]
        [SerializeField] private string _parentId;

        [Tooltip("Что нужно от предка: любой уровень или максимум.")]
        [SerializeField] private ParentRule _parentRule;

        [Tooltip("Позиция на холсте в шагах сетки; ось Y смотрит вниз, корень в (0, 0).")]
        [SerializeField] private Vector2 _position;

        [Tooltip("Чем узел служит: от вида зависят форма и размер плитки (ГД-решение 2026-11-25/9).")]
        [SerializeField] private UpgradeNodeKind _kind;

        [Tooltip("Номер стадии — ромба, в котором лежит узел; 0 — демо у корня.")]
        [SerializeField] private int _stage;

        [Tooltip("Белый глиф на прозрачном фоне для плитки узла; библиотека — Art/UI/GameIcons (ГД-решение 2026-11-24/4).")]
        [SerializeField] private Texture2D _icon;

        [Tooltip("Какую величину героя двигает узел.")]
        [SerializeField] private UpgradeStat _stat;

        [Tooltip("Механики узла в бою ещё нет: виден на холсте, но не покупается.")]
        [SerializeField] private bool _comingSoon;

        [Tooltip("У узла запланирован мини-сим (ГД-решение 2026-11-25/1): тултип держит под него место с заглушкой. Без флага блока медиа нет.")]
        [SerializeField] private bool _hasMedia;

        [Tooltip("Уровни по порядку: цена и вклад каждого. У корня уровней нет.")]
        [SerializeField] private UpgradeLevel[] _levels = Array.Empty<UpgradeLevel>();

        [Tooltip("Бонус за максимальный уровень (ГД-решение 2026-11-23/32): какой стат он двигает; None — бонуса нет.")]
        [SerializeField] private UpgradeStat _bonusStat;

        [Tooltip("Вклад бонуса по правилу его стата; действует, только пока узел прокачан до конца.")]
        [SerializeField] private float _bonusValue;

        /// <summary>Строковый id узла.</summary>
        public string Id => _id;

        /// <summary>Id предка; пусто у корня.</summary>
        public string ParentId => _parentId;

        /// <summary>Что требуется от предка.</summary>
        public ParentRule ParentRule => _parentRule;

        /// <summary>Позиция на холсте в шагах сетки.</summary>
        public Vector2 Position => _position;

        /// <summary>Вид узла: форма и размер плитки.</summary>
        public UpgradeNodeKind Kind => _kind;

        /// <summary>Стадия — ромб, в котором лежит узел.</summary>
        public int Stage => _stage;

        /// <summary>Глиф плитки: белый на прозрачном, цвет даёт тема.</summary>
        public Texture2D Icon => _icon;

        /// <summary>Какую величину двигает узел.</summary>
        public UpgradeStat Stat => _stat;

        /// <summary>Механики нет в бою: виден, но заперт.</summary>
        public bool ComingSoon => _comingSoon;

        /// <summary>Тултип показывает медиа узла: мини-сим запланирован.</summary>
        public bool HasMedia => _hasMedia;

        /// <summary>Уровни узла по порядку.</summary>
        public IReadOnlyList<UpgradeLevel> Levels => _levels;

        /// <summary>Есть ли у узла бонус за максимальный уровень.</summary>
        public bool HasBonus => _bonusStat != UpgradeStat.None;

        /// <summary>Стат бонуса за максимальный уровень; <see cref="UpgradeStat.None"/> — бонуса нет.</summary>
        public UpgradeStat BonusStat => _bonusStat;

        /// <summary>Вклад бонуса за максимальный уровень по правилу его стата.</summary>
        public float BonusValue => _bonusValue;

        /// <summary>Лок-ключ строки бонуса; <c>{0}</c> — вклад бонуса.</summary>
        public string BonusKey => _id + ".bonus";

        /// <summary>Сколько уровней можно купить.</summary>
        public int MaxLevel => _levels.Length;

        /// <summary>Корень: без предка, есть сразу.</summary>
        public bool IsRoot => string.IsNullOrEmpty(_parentId);

        /// <summary>Лок-ключ имени узла.</summary>
        public string NameKey => _id + ".name";

        /// <summary>Лок-ключ описания узла; <c>{0}</c> — вклад следующего уровня.</summary>
        public string DescriptionKey => _id + ".desc";

        /// <summary>Бросает, если узел собран неверно сам по себе; связи проверяет <see cref="ProgressionConfig"/>.</summary>
        public void Validate(string owner)
        {
            if (string.IsNullOrWhiteSpace(_id) || !_id.StartsWith(ProgressionConfig.IdPrefix, StringComparison.Ordinal))
                throw new InvalidOperationException($"{owner}: node id '{_id}' must look like {ProgressionConfig.IdPrefix}name.");
            if (_parentId == _id) throw new InvalidOperationException($"{owner}: '{_id}' is its own parent.");
            if (_icon == null) throw new InvalidOperationException($"{owner}: '{_id}' has no icon.");
            if (_stage < 0) throw new InvalidOperationException($"{owner}: '{_id}' has a negative stage.");

            if (IsRoot)
            {
                if (_levels.Length != 0 || _stat != UpgradeStat.None || HasBonus)
                    throw new InvalidOperationException($"{owner}: the root '{_id}' must have no levels, no stat and no bonus.");
                return;
            }

            if (_stat == UpgradeStat.None) throw new InvalidOperationException($"{owner}: '{_id}' moves no stat.");
            if (_stat == UpgradeStat.Planned && !_comingSoon)
                throw new InvalidOperationException($"{owner}: '{_id}' is buyable, but its stat is only planned.");
            if (_levels == null || _levels.Length == 0) throw new InvalidOperationException($"{owner}: '{_id}' has no levels.");
            for (int i = 0; i < _levels.Length; i++)
            {
                UpgradeLevel level = _levels[i];
                if (level == null) throw new InvalidOperationException($"{owner}: '{_id}' level {i + 1} is empty.");
                if (!(level.Cost > 0d)) throw new InvalidOperationException($"{owner}: '{_id}' level {i + 1} must cost gold.");
                if (float.IsNaN(level.Value) || float.IsInfinity(level.Value))
                    throw new InvalidOperationException($"{owner}: '{_id}' level {i + 1} has a broken value.");
            }

            if (HasBonus && (float.IsNaN(_bonusValue) || float.IsInfinity(_bonusValue)))
                throw new InvalidOperationException($"{owner}: '{_id}' has a broken max-level bonus.");
        }
    }

    /// <summary>Один уровень узла: сколько стоит и сколько даёт.</summary>
    [Serializable]
    public sealed class UpgradeLevel
    {
        [Tooltip("Цена уровня в золоте.")]
        [SerializeField] private double _cost;

        [Tooltip("Вклад уровня; как он читается — по стату узла (прибавка, доля, срез кулдауна).")]
        [SerializeField] private float _value;

        /// <summary>Цена в золоте.</summary>
        public double Cost => _cost;

        /// <summary>Вклад уровня по правилу стата узла.</summary>
        public float Value => _value;
    }
}
