using System;
using UnityEngine;

namespace ShapesBattler.Content
{
    /// <summary>Числа разрушения тел: когда тело распадается, когда откалывается, сколько всё живёт и сколько влезает.</summary>
    [Serializable]
    public sealed class KineticDebrisSettings
    {
        [Tooltip("Перебор урона в долях HP, начиная с которого тело распадается на куски, а не отлетает трупом.")]
        [SerializeField] private float _shatterOverkill = 2f;

        [Tooltip("Скорость удара, м/с, начиная с которой тело распадается на куски, а не отлетает трупом.")]
        [SerializeField] private float _shatterSpeed = 20f;

        [Tooltip("Скорость удара, м/с, начиная с которой от отлетающего трупа откалываются небольшие куски.")]
        [SerializeField] private float _chipSpeed = 4f;

        [Tooltip("Сколько секунд труп лежит целым, прежде чем начать таять.")]
        [SerializeField] private float _corpseLie = 6f;

        [Tooltip("За сколько секунд труп тает в землю.")]
        [SerializeField] private float _corpseMelt = 3f;

        [Tooltip("Сколько секунд живёт осколок.")]
        [SerializeField] private float _shardLife = 3f;

        [Tooltip("Гравитация трупов и осколков, м/с².")]
        [SerializeField] private float _gravity = 25f;

        [Tooltip("Потолок трупов на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxCorpses = 1500;

        [Tooltip("Потолок осколков на арене: новый вытесняет самый старый.")]
        [SerializeField] private int _maxShards = 4000;

        public float ShatterOverkill => _shatterOverkill;
        public float ShatterSpeed => _shatterSpeed;
        public float ChipSpeed => _chipSpeed;
        public float CorpseLie => _corpseLie;
        public float CorpseMelt => _corpseMelt;
        public float ShardLife => _shardLife;
        public float Gravity => _gravity;
        public int MaxCorpses => _maxCorpses;
        public int MaxShards => _maxShards;

        public void Validate()
        {
            if (!(_shatterOverkill >= 0f && _shatterSpeed > 0f && _chipSpeed >= 0f))
                throw new InvalidOperationException("Debris: broken shatter or chip thresholds.");
            if (!(_corpseLie >= 0f && _corpseMelt > 0f && _shardLife > 0f && _gravity > 0f))
                throw new InvalidOperationException("Debris: broken lifetimes or gravity.");
            if (_maxCorpses <= 0 || _maxShards <= 0) throw new InvalidOperationException("Debris: pool caps must be positive.");
        }
    }
}
