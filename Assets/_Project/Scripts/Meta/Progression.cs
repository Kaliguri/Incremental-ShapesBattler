using System;
using System.Collections.Generic;
using ShapesBattler.Content;
using ShapesBattler.Meta.Save;

namespace ShapesBattler.Meta
{
    /// <summary>Чем кончилась попытка с точки зрения меты.</summary>
    public enum AttemptEnd
    {
        Victory = 0,
        Defeat = 1,

        /// <summary>Игрок вышел из боя сам: зачисляется золото за убийства, без платы за попытку.</summary>
        Retreat = 2,
    }

    /// <summary>Что игрок может сделать с узлом прямо сейчас.</summary>
    public enum NodeStatus
    {
        /// <summary>Механики нет в бою: виден, но не покупается.</summary>
        ComingSoon = 0,

        /// <summary>Не выполнен гейт предка: он не куплен или не прокачан до нужного.</summary>
        Locked = 1,

        /// <summary>Следующий уровень по карману.</summary>
        Affordable = 2,

        /// <summary>Открыт, но золота не хватает.</summary>
        TooExpensive = 3,

        /// <summary>Куплены все уровни (корень — всегда).</summary>
        Maxed = 4,
    }

    /// <summary>Как узел виден на холсте (ГД-решения 2026-11-24/4, 2026-11-25/1).</summary>
    public enum NodeVisibility
    {
        /// <summary>Не виден: до него больше одного шага.</summary>
        Hidden = 0,

        /// <summary>Шаг вперёд: силуэт с замком, без иконки и цены.</summary>
        Sealed = 1,

        /// <summary>Виден целиком: корень, купленный узел или ребёнок купленного.</summary>
        Open = 2,
    }

    /// <summary>Состояние узла для холста.</summary>
    public readonly struct NodeInfo
    {
        public NodeInfo(NodeStatus status, int level, double nextCost)
        {
            Status = status;
            Level = level;
            NextCost = nextCost;
        }

        public NodeStatus Status { get; }

        /// <summary>Купленный уровень.</summary>
        public int Level { get; }

        /// <summary>Цена следующего уровня; 0 у прокачанного до конца.</summary>
        public double NextCost { get; }
    }

    /// <summary>Итог попытки: из чего сложилось зачисленное золото.</summary>
    public readonly struct AttemptResult
    {
        public AttemptResult(AttemptEnd end, int levelNumber, bool devLevel, double killGold, double attemptGold, double firstClearGold)
        {
            End = end;
            LevelNumber = levelNumber;
            DevLevel = devLevel;
            KillGold = killGold;
            AttemptGold = attemptGold;
            FirstClearGold = firstClearGold;
        }

        public AttemptEnd End { get; }
        public int LevelNumber { get; }

        /// <summary>Попытка на dev-полигоне: зачистка не засчитывается.</summary>
        public bool DevLevel { get; }

        public double KillGold { get; }
        public double AttemptGold { get; }

        /// <summary>Бонус первой зачистки; 0, если это не первая победа.</summary>
        public double FirstClearGold { get; }

        /// <summary>Всё зачисленное за попытку.</summary>
        public double Total => KillGold + AttemptGold + FirstClearGold;
    }

    /// <summary>
    /// Мета между попытками: покупки в дереве, открытые уровни, зачисление золота попытки и сохранение.
    /// </summary>
    /// <remarks>
    /// Замысел — <c>gdd/40-progression/upgrade-tree.md</c> и <c>gdd/40-progression/economy.md</c>. Каждый глагол,
    /// меняющий прогресс, сразу пишет сейв: золото попытки сохраняется при любом исходе, и выход из игры между
    /// попытками его не теряет. Плата за попытку идёт за доигранную попытку (победа или смерть), отступление
    /// приносит только золото за убийства. Уровень N открыт, если он первый или на N−1 была победа; после первой победы
    /// выбор уровня сам переезжает на следующий.
    /// </remarks>
    public sealed class Progression
    {
        private readonly BattleConfig _battle;
        private readonly ProgressionConfig _tree;
        private readonly ProfileState _profile;
        private ProfileStore _store;

        public Progression(BattleConfig battle, ProgressionConfig tree, ProfileState profile, ProfileStore store)
        {
            _battle = battle;
            _tree = tree;
            _profile = profile;
            _store = store;
        }

        /// <summary>Прогресс игрока.</summary>
        public ProfileState Profile => _profile;

        /// <summary>Дерево прокачки.</summary>
        public ProgressionConfig Tree => _tree;

        /// <summary>Игровые уровни по порядку.</summary>
        public IReadOnlyList<LevelDefinition> Levels => _battle.Levels;

        /// <summary>Чем кончилось чтение сейва прогресса — для строки о беде в меню.</summary>
        public SaveLoadStatus ProfileStatus => _store.Status;

        /// <summary>Уровень следующей попытки.</summary>
        public LevelDefinition SelectedLevel => LevelByNumber(_profile.SelectedLevel);

        /// <summary>
        /// Переключает прогресс на другой слот сохранения и читает его (ГД-решение 2026-11-23/27). Пустой слот — новая
        /// игра; вход в слот отмечается временем и сразу пишется, так слот появляется на диске и в «Продолжить».
        /// </summary>
        public void OpenSlot(ProfileStore store, DateTime utcNow)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            Load();
            _profile.MarkPlayed(utcNow);
            _store.Save(_profile);
        }

        /// <summary>Пишет прогресс сейчас: время в игре копится без записи и сохраняется на выходе из слота.</summary>
        public void SaveNow() => _store.Save(_profile);

        /// <summary>Доля дерева, купленная в профиле: уровни узлов к сумме максимальных; узлы «скоро» не в счёт.</summary>
        public float TreeShare() => TreeShare(_profile.LevelOf);

        /// <summary>Доля дерева по сейву слота — для карточки слота.</summary>
        public float TreeShare(ProfileData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return TreeShare(id => data.Nodes != null && data.Nodes.TryGetValue(id, out int level) ? level : 0);
        }

        /// <summary>Сколько узлов можно купить прямо сейчас — для плитки «Прокачка» в хабе (ГД-решение 2026-11-23/29).</summary>
        public int AffordableCount()
        {
            int count = 0;
            foreach (UpgradeNode node in _tree.Nodes)
            {
                if (Inspect(node).Status == NodeStatus.Affordable) count++;
            }

            return count;
        }

        /// <summary>Самый дальний открытый уровень по сейву слота: «Уровень 7 из 11» на карточке.</summary>
        public int FarthestLevel(ProfileData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            int farthest = _battle.Levels[0].Number;
            foreach (LevelDefinition level in _battle.Levels)
            {
                bool cleared = data.ClearedLevels != null && data.ClearedLevels.Contains(level.Number);
                if (cleared && HasLevel(level.Number + 1)) farthest = Math.Max(farthest, level.Number + 1);
                else if (cleared) farthest = Math.Max(farthest, level.Number);
            }

            return farthest;
        }

        /// <summary>Читает сейв; выбранный уровень, который больше не открыт или не существует, сбрасывается на первый.</summary>
        public void Load()
        {
            _store.Load(_profile);
            if (!HasLevel(_profile.SelectedLevel) || !IsUnlocked(_profile.SelectedLevel)) _profile.SelectLevel(_battle.Levels[0].Number);
        }

        /// <summary>Состояние узла.</summary>
        public NodeInfo Inspect(UpgradeNode node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));

            int level = node.IsRoot ? 0 : Math.Min(_profile.LevelOf(node.Id), node.MaxLevel);
            if (node.ComingSoon) return new NodeInfo(NodeStatus.ComingSoon, level, node.MaxLevel > 0 ? node.Levels[0].Cost : 0d);
            if (level >= node.MaxLevel) return new NodeInfo(NodeStatus.Maxed, level, 0d);

            // Узел открывают только предок и цена: гейтов зачистки уровня нет (ГД-решение 2026-11-24/4).
            double cost = node.Levels[level].Cost;
            if (!ParentSatisfied(node) || !IsStageOpen(node.Stage)) return new NodeInfo(NodeStatus.Locked, level, cost);

            return new NodeInfo(_profile.Gold >= cost ? NodeStatus.Affordable : NodeStatus.TooExpensive, level, cost);
        }

        /// <summary>
        /// Как узел виден на холсте: корень, купленные узлы и их прямые дети — целиком; дети тех, что видны целиком, но не
        /// куплены, — замочком на шаг вперёд; остальное скрыто (ГД-решения 2026-11-24/4, 2026-11-25/1). Узлы закрытой
        /// стадии скрыты целиком: за ней виден только контур ромба (ГД-решение 2026-11-25/9).
        /// </summary>
        public NodeVisibility Visibility(UpgradeNode node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));
            if (!IsStageOpen(node.Stage)) return NodeVisibility.Hidden;
            if (IsOpen(node)) return NodeVisibility.Open;

            return IsOpen(_tree.Get(node.ParentId)) ? NodeVisibility.Sealed : NodeVisibility.Hidden;
        }

        /// <summary>
        /// Открыта ли стадия — ромб дерева: первая всегда, следующая — вместе с предыдущей или, если она за Гигантизмом,
        /// когда куплена ступень Гигантизма с предыдущей стадии (ГД-решение 2026-11-25/9).
        /// </summary>
        public bool IsStageOpen(int stage)
        {
            if (stage < 0 || stage >= _tree.Stages.Count) throw new ArgumentOutOfRangeException(nameof(stage), stage, "No such tree stage.");

            for (int i = 1; i <= stage; i++)
            {
                if (_tree.Stages[i].OpensWithGigantism && !OwnsGigantism(i - 1)) return false;
            }

            return true;
        }

        /// <summary>Сколько стадий открыто подряд от корня: контуры до этой — сплошные, следующий — пунктиром.</summary>
        public int OpenStageCount()
        {
            int count = 1;
            while (count < _tree.Stages.Count && IsStageOpen(count)) count++;
            return count;
        }

        private bool OwnsGigantism(int stage)
        {
            foreach (UpgradeNode node in _tree.Nodes)
            {
                if (node.Kind == UpgradeNodeKind.Gigantism && node.Stage == stage && _profile.LevelOf(node.Id) > 0) return true;
            }

            return false;
        }

        /// <summary>Покупает следующий уровень узла, если он открыт и по карману.</summary>
        public bool TryBuy(string nodeId)
        {
            UpgradeNode node = _tree.Get(nodeId);
            NodeInfo info = Inspect(node);
            if (info.Status != NodeStatus.Affordable) return false;
            if (!_profile.TrySpend(info.NextCost)) return false;

            _profile.SetNodeLevel(node.Id, info.Level + 1);
            _store.Save(_profile);
            return true;
        }

        /// <summary>Золото, потраченное на купленные уровни: ровно столько вернёт <see cref="ForgetAll"/>.</summary>
        public double SpentGold()
        {
            double spent = 0d;
            foreach (UpgradeNode node in _tree.Nodes)
            {
                int level = node.IsRoot ? 0 : Math.Min(_profile.LevelOf(node.Id), node.MaxLevel);
                for (int i = 0; i < level; i++) spent += node.Levels[i].Cost;
            }

            return spent;
        }

        /// <summary>
        /// «Забыть всё» (ГД-решение 2026-11-25/2): все узлы дерева в 0, потраченное на них золото возвращается целиком.
        /// Пишет сейв и возвращает сумму возврата.
        /// </summary>
        public double ForgetAll()
        {
            double refund = SpentGold();
            foreach (UpgradeNode node in _tree.Nodes)
            {
                if (!node.IsRoot && _profile.LevelOf(node.Id) > 0) _profile.SetNodeLevel(node.Id, 0);
            }

            _profile.AddGold(refund);
            _store.Save(_profile);
            return refund;
        }

        /// <summary>Что дерево даёт следующей попытке.</summary>
        public ProgressionSnapshot Snapshot()
        {
            return LoadoutBuilder.Build(_battle.BaseLoadout, _tree.Nodes, _profile.LevelOf, _tree.BaseAttemptGold);
        }

        /// <summary>Открыт ли уровень.</summary>
        public bool IsUnlocked(int levelNumber)
        {
            if (!HasLevel(levelNumber)) return false;
            return levelNumber == _battle.Levels[0].Number || _profile.IsCleared(levelNumber - 1);
        }

        /// <summary>Выбирает уровень следующей попытки; закрытый уровень не выбирается.</summary>
        public void SelectLevel(int levelNumber)
        {
            if (!IsUnlocked(levelNumber)) throw new InvalidOperationException($"Level {levelNumber} is not unlocked.");

            _profile.SelectLevel(levelNumber);
            _store.Save(_profile);
        }

        /// <summary>
        /// Зачисляет попытку: золото за убийства и плату за попытку при любом исходе, бонус первой зачистки за первую
        /// победу. Пишет сейв.
        /// </summary>
        public AttemptResult Settle(LevelDefinition level, AttemptEnd end, double killGold)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (!(killGold >= 0d)) throw new ArgumentOutOfRangeException(nameof(killGold), killGold, null);

            // Отступление платит только за убийства: иначе «В бой → Выйти» печатало бы плату за попытку кликами, и
            // доход в минуту был бы выше на месте, чем на передовом уровне (анти-гринд, economy.md).
            double attemptGold = end == AttemptEnd.Retreat ? 0d : Snapshot().AttemptGold;
            bool firstClear = end == AttemptEnd.Victory && !level.DevOnly && !_profile.IsCleared(level.Number);
            double firstClearGold = firstClear ? level.FirstClearGold : 0d;

            _profile.AddGold(killGold + attemptGold + firstClearGold);
            if (firstClear)
            {
                _profile.MarkCleared(level.Number);
                if (HasLevel(level.Number + 1)) _profile.SelectLevel(level.Number + 1);
            }

            _store.Save(_profile);
            return new AttemptResult(end, level.Number, level.DevOnly, killGold, attemptGold, firstClearGold);
        }

        /// <summary>Dev-чит: зачисляет золото.</summary>
        public void GrantGold(double amount)
        {
            _profile.AddGold(amount);
            _store.Save(_profile);
        }

        /// <summary>Dev-чит: покупает все уровни всех покупаемых узлов, минуя гейты и цены.</summary>
        public void BuyAll()
        {
            foreach (UpgradeNode node in _tree.Nodes)
            {
                if (!node.IsRoot && !node.ComingSoon) _profile.SetNodeLevel(node.Id, node.MaxLevel);
            }

            _store.Save(_profile);
        }

        /// <summary>Dev-чит: прогресс новой игры.</summary>
        public void ResetProfile()
        {
            _profile.Reset();
            _store.Save(_profile);
        }

        private float TreeShare(Func<string, int> levelOf)
        {
            int owned = 0;
            int total = 0;
            foreach (UpgradeNode node in _tree.Nodes)
            {
                if (node.IsRoot || node.ComingSoon) continue;

                total += node.MaxLevel;
                owned += Math.Min(levelOf(node.Id), node.MaxLevel);
            }

            return total == 0 ? 0f : (float)owned / total;
        }

        private bool IsOpen(UpgradeNode node)
        {
            if (node.IsRoot || _profile.LevelOf(node.Id) > 0) return true;

            UpgradeNode parent = _tree.Get(node.ParentId);
            return parent.IsRoot || _profile.LevelOf(parent.Id) > 0;
        }

        private bool ParentSatisfied(UpgradeNode node)
        {
            if (node.IsRoot) return true;

            UpgradeNode parent = _tree.Get(node.ParentId);
            if (parent.IsRoot) return true;

            int parentLevel = _profile.LevelOf(parent.Id);
            return node.ParentRule == ParentRule.MaxLevel ? parentLevel >= parent.MaxLevel : parentLevel >= 1;
        }

        private bool HasLevel(int levelNumber) => LevelByNumberOrNull(levelNumber) != null;

        /// <summary>Уровень, следующий за <paramref name="level"/>, если он есть в игре и открыт; иначе <c>null</c>.</summary>
        public LevelDefinition NextOpenLevel(LevelDefinition level)
        {
            if (level == null || level.DevOnly) return null;

            LevelDefinition next = LevelByNumberOrNull(level.Number + 1);
            return next != null && IsUnlocked(next.Number) ? next : null;
        }

        private LevelDefinition LevelByNumber(int levelNumber)
        {
            return LevelByNumberOrNull(levelNumber) ?? throw new KeyNotFoundException($"No game level number {levelNumber}.");
        }

        private LevelDefinition LevelByNumberOrNull(int levelNumber)
        {
            foreach (LevelDefinition level in _battle.Levels)
            {
                if (level.Number == levelNumber) return level;
            }

            return null;
        }
    }
}
