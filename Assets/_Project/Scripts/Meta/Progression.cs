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

        /// <summary>Не выполнен гейт: предок или зачистка уровня.</summary>
        Locked = 1,

        /// <summary>Следующий уровень по карману.</summary>
        Affordable = 2,

        /// <summary>Открыт, но золота не хватает.</summary>
        TooExpensive = 3,

        /// <summary>Куплены все уровни (корень — всегда).</summary>
        Maxed = 4,
    }

    /// <summary>Состояние узла для холста.</summary>
    public readonly struct NodeInfo
    {
        public NodeInfo(NodeStatus status, int level, double nextCost, bool parentMissing, int missingClear)
        {
            Status = status;
            Level = level;
            NextCost = nextCost;
            ParentMissing = parentMissing;
            MissingClear = missingClear;
        }

        public NodeStatus Status { get; }

        /// <summary>Купленный уровень.</summary>
        public int Level { get; }

        /// <summary>Цена следующего уровня; 0 у прокачанного до конца.</summary>
        public double NextCost { get; }

        /// <summary>Запирает предок: не куплен или не прокачан до нужного.</summary>
        public bool ParentMissing { get; }

        /// <summary>Номер уровня, победа на котором ещё нужна; 0 — этот гейт выполнен.</summary>
        public int MissingClear { get; }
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
        private readonly ProfileStore _store;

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
            if (node.ComingSoon) return new NodeInfo(NodeStatus.ComingSoon, level, node.MaxLevel > 0 ? node.Levels[0].Cost : 0d, false, 0);
            if (level >= node.MaxLevel) return new NodeInfo(NodeStatus.Maxed, level, 0d, false, 0);

            double cost = node.Levels[level].Cost;
            bool parentMissing = !ParentSatisfied(node);
            int missingClear = node.RequiredClearedLevel > 0 && !_profile.IsCleared(node.RequiredClearedLevel) ? node.RequiredClearedLevel : 0;
            if (parentMissing || missingClear > 0) return new NodeInfo(NodeStatus.Locked, level, cost, parentMissing, missingClear);

            return new NodeInfo(_profile.Gold >= cost ? NodeStatus.Affordable : NodeStatus.TooExpensive, level, cost, false, 0);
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

        private bool ParentSatisfied(UpgradeNode node)
        {
            if (node.IsRoot) return true;

            UpgradeNode parent = _tree.Get(node.ParentId);
            if (parent.IsRoot) return true;

            int parentLevel = _profile.LevelOf(parent.Id);
            return node.ParentRule == ParentRule.MaxLevel ? parentLevel >= parent.MaxLevel : parentLevel >= 1;
        }

        private bool HasLevel(int levelNumber) => LevelByNumberOrNull(levelNumber) != null;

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
