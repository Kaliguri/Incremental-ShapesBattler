using System;
using System.Collections.Generic;
using ShapesBattler.Meta.Save;

namespace ShapesBattler.Meta
{
    /// <summary>
    /// Прогресс игрока между попытками: золото, купленные уровни узлов, зачищенные уровни, выбранный уровень.
    /// </summary>
    /// <remarks>
    /// Состояние меняется только глаголами: так каждый, кто его правит, поднимает <see cref="Changed"/>, и экраны
    /// не опрашивают его каждый кадр. Сохранение — забота <see cref="Progression"/>, а не этого класса.
    /// </remarks>
    public sealed class ProfileState
    {
        private readonly Dictionary<string, int> _nodeLevels = new Dictionary<string, int>();
        private readonly HashSet<int> _clearedLevels = new HashSet<int>();

        /// <summary>Золото на руках.</summary>
        public double Gold { get; private set; }

        /// <summary>Номер уровня, в который уходит следующая попытка.</summary>
        public int SelectedLevel { get; private set; } = 1;

        /// <summary>Купленные уровни по id узла; отсутствие ключа — ноль.</summary>
        public IReadOnlyDictionary<string, int> NodeLevels => _nodeLevels;

        /// <summary>Номера уровней, на которых уже была победа.</summary>
        public IReadOnlyCollection<int> ClearedLevels => _clearedLevels;

        /// <summary>Время в игре, секунды.</summary>
        public double PlayedSeconds { get; private set; }

        /// <summary>Последний вход в слот, UTC; <see cref="DateTime.MinValue"/> — не входили.</summary>
        public DateTime LastPlayedUtc { get; private set; } = DateTime.MinValue;

        /// <summary>Что-то в прогрессе поменялось.</summary>
        public event Action Changed;

        /// <summary>Купленный уровень узла.</summary>
        public int LevelOf(string nodeId) => _nodeLevels.TryGetValue(nodeId, out int level) ? level : 0;

        /// <summary>Была ли победа на уровне.</summary>
        public bool IsCleared(int levelNumber) => _clearedLevels.Contains(levelNumber);

        /// <summary>Зачисляет золото.</summary>
        public void AddGold(double amount)
        {
            if (!(amount >= 0d)) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Gold income must be non-negative.");
            if (amount == 0d) return;

            Gold += amount;
            Changed?.Invoke();
        }

        /// <summary>Списывает золото, если его хватает.</summary>
        public bool TrySpend(double amount)
        {
            if (!(amount >= 0d)) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Price must be non-negative.");
            if (Gold < amount) return false;

            Gold -= amount;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Ставит купленный уровень узла.</summary>
        public void SetNodeLevel(string nodeId, int level)
        {
            if (string.IsNullOrEmpty(nodeId)) throw new ArgumentException("Node id is empty.", nameof(nodeId));
            if (level < 0) throw new ArgumentOutOfRangeException(nameof(level), level, null);

            if (level == 0) _nodeLevels.Remove(nodeId);
            else _nodeLevels[nodeId] = level;
            Changed?.Invoke();
        }

        /// <summary>Отмечает победу на уровне.</summary>
        public void MarkCleared(int levelNumber)
        {
            if (_clearedLevels.Add(levelNumber)) Changed?.Invoke();
        }

        /// <summary>Выбирает уровень следующей попытки.</summary>
        public void SelectLevel(int levelNumber)
        {
            if (levelNumber < 1) throw new ArgumentOutOfRangeException(nameof(levelNumber), levelNumber, null);
            if (SelectedLevel == levelNumber) return;

            SelectedLevel = levelNumber;
            Changed?.Invoke();
        }

        /// <summary>
        /// Прибавляет время в игре. <see cref="Changed"/> не поднимает: время идёт каждый кадр, а экранам оно нужно
        /// только при открытии.
        /// </summary>
        public void AddPlayTime(double seconds)
        {
            if (!(seconds >= 0d)) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, null);

            PlayedSeconds += seconds;
        }

        /// <summary>Отмечает вход в слот.</summary>
        public void MarkPlayed(DateTime utcNow) => LastPlayedUtc = utcNow;

        /// <summary>Чистый профиль новой игры.</summary>
        public void Reset()
        {
            PlayedSeconds = 0d;
            LastPlayedUtc = DateTime.MinValue;
            Gold = 0d;
            SelectedLevel = 1;
            _nodeLevels.Clear();
            _clearedLevels.Clear();
            Changed?.Invoke();
        }

        /// <summary>Заменяет прогресс прочитанным из сейва.</summary>
        public void Restore(ProfileData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            Gold = data.Gold >= 0d ? data.Gold : throw new ArgumentException($"Saved gold is negative: {data.Gold}.", nameof(data));
            SelectedLevel = Math.Max(1, data.SelectedLevel);
            PlayedSeconds = Math.Max(0d, data.PlayedSeconds);
            LastPlayedUtc = data.LastPlayedUtc;
            _nodeLevels.Clear();
            if (data.Nodes != null)
            {
                foreach (KeyValuePair<string, int> pair in data.Nodes)
                {
                    if (pair.Value > 0) _nodeLevels[pair.Key] = pair.Value;
                }
            }

            _clearedLevels.Clear();
            if (data.ClearedLevels != null)
            {
                foreach (int level in data.ClearedLevels) _clearedLevels.Add(level);
            }

            Changed?.Invoke();
        }

        /// <summary>Плоский снимок для сейва.</summary>
        public ProfileData ToData()
        {
            var cleared = new List<int>(_clearedLevels);
            cleared.Sort();
            return new ProfileData
            {
                Gold = Gold,
                SelectedLevel = SelectedLevel,
                Nodes = new Dictionary<string, int>(_nodeLevels),
                ClearedLevels = cleared,
                PlayedSeconds = PlayedSeconds,
                LastPlayedUtc = LastPlayedUtc,
            };
        }
    }
}
