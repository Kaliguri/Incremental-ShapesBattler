using ShapesBattler.Content;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Вес ударов боя кинетика: травма для тряски камеры, хит-стоп, замедление финала, вспышка краёв экрана и выцветание
    /// кадра на поражении. Читает пачку событий тика и отдаёт такту множитель времени кадра.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решение 2026-11-27/1: тряска и хит-стоп только на тяжёлом, выключатели — в настройках. Время здесь
    /// реальное: стоп-кадр и замедление не должны растягиваться вместе со скоростью игры. Хит-стоп останавливает сим
    /// множителем времени, а не паузой: такт отдаёт часам нулевое время, и тики просто не набираются — скорость игры по-
    /// прежнему доходит до сима только числом тиков. Стоп-кадры не идут цепочкой: после каждого — откат, иначе пачка
    /// разбитых щитов съела бы темп боя.
    /// </remarks>
    public sealed class KineticJuice
    {
        private readonly KineticJuiceSettings _settings;
        private float _trauma;
        private float _stop;
        private float _stopCooldown;
        private float _edge;
        private float _finale;
        private float _fade;
        private bool _defeat;
        private float _time;

        public KineticJuice(KineticJuiceSettings settings)
        {
            _settings = settings;
        }

        /// <summary>Трясти камеру (настройка игрока).</summary>
        public bool ShakeEnabled { get; set; } = true;

        /// <summary>Делать стоп-кадры (настройка игрока).</summary>
        public bool HitStopEnabled { get; set; } = true;

        /// <summary>Вспыхивать краями экрана (настройка игрока).</summary>
        public bool FlashesEnabled { get; set; } = true;

        /// <summary>Сила вспышки краёв экрана на этот кадр, 0..1.</summary>
        public float Edge { get; private set; }

        /// <summary>Насколько выцвел кадр после поражения, 0..1.</summary>
        public float Fade => _fade;

        /// <summary>Настройки, по которым считается вес.</summary>
        public KineticJuiceSettings Settings => _settings;

        /// <summary>Снимает весь накопленный вес: новая попытка.</summary>
        public void Clear()
        {
            _trauma = 0f;
            _stop = 0f;
            _stopCooldown = 0f;
            _edge = 0f;
            _finale = 0f;
            _fade = 0f;
            _defeat = false;
            Edge = 0f;
        }

        /// <summary>Копит травму, стоп-кадры и вспышки по событиям последнего шага сима.</summary>
        public void Absorb(NativeArray<KineticEvent> events)
        {
            int kills = 0;
            foreach (KineticEvent e in events)
            {
                switch (e.Kind)
                {
                    case KineticEventKind.Kill:
                        kills++;
                        break;

                    case KineticEventKind.HeroHit:
                    case KineticEventKind.Rammed:
                        AddTrauma(_settings.HeroHitTrauma);
                        _edge = math.max(_edge, _settings.HitEdge);
                        break;

                    case KineticEventKind.CollapseCrush:
                    case KineticEventKind.Destruction:
                    case KineticEventKind.SlashRelease:
                        AddTrauma(_settings.HeavyTrauma);
                        Stop(_settings.HeavyStop);
                        break;

                    case KineticEventKind.ShieldBroken:
                        AddTrauma(_settings.ShieldTrauma);
                        Stop(_settings.ShieldStop);
                        break;
                }
            }

            if (kills >= _settings.MassKill) AddTrauma(_settings.MassKillTrauma);
        }

        /// <summary>
        /// Финал боя: замедление на последнем убийстве или смерти героя; поражение ещё и выцветает кадр.
        /// </summary>
        public void Finale(bool victory)
        {
            _finale = _settings.FinaleSeconds;
            _defeat = !victory;
            AddTrauma(victory ? _settings.MassKillTrauma : _settings.HeavyTrauma);
        }

        /// <summary>
        /// Шагает вес на <paramref name="realDt"/> реальных секунд и возвращает множитель времени кадра: ноль — стоп-кадр,
        /// меньше единицы — замедление финала. <paramref name="heroHpShare"/> — доля HP героя, ниже порога края экрана
        /// пульсируют.
        /// </summary>
        public float Advance(float realDt, float heroHpShare)
        {
            _time += realDt;
            _trauma = math.max(0f, _trauma - _settings.TraumaDecay * realDt);
            _edge = math.max(0f, _edge - _settings.EdgeDecay * realDt);
            if (_defeat) _fade = math.min(1f, _fade + realDt / _settings.FinaleSeconds);

            float pulse = 0f;
            if (heroHpShare > 0f && heroHpShare < _settings.LowHpShare)
                pulse = (1f - heroHpShare / _settings.LowHpShare) * (0.18f + 0.12f * math.sin(_time * 6f));
            Edge = FlashesEnabled ? math.saturate(math.max(_edge, pulse)) : 0f;

            if (_stop > 0f)
            {
                _stop -= realDt;
                return 0f;
            }

            _stopCooldown = math.max(0f, _stopCooldown - realDt);
            if (_finale > 0f)
            {
                _finale = math.max(0f, _finale - realDt);
                float back = 1f - _finale / _settings.FinaleSeconds;
                return math.lerp(_settings.FinaleTimeScale, 1f, back * back * back);
            }

            return 1f;
        }

        /// <summary>
        /// Сдвиг камеры по земле на этот кадр, м: растёт как квадрат травмы, масштаб — от расстояния камеры
        /// <paramref name="distance"/>, чтобы тряска читалась одинаково на любом зуме.
        /// </summary>
        public Vector2 ShakeOffset(float distance)
        {
            if (!ShakeEnabled || _trauma <= 0f) return Vector2.zero;

            float amount = _trauma * _trauma * _settings.ShakeShare * distance;
            float t = _time * _settings.ShakeFrequency;
            return new Vector2(noise.snoise(new float2(t, 3.1f)), noise.snoise(new float2(7.7f, t))) * amount;
        }

        private void AddTrauma(float amount) => _trauma = math.min(1f, _trauma + amount);

        private void Stop(float seconds)
        {
            if (!HitStopEnabled || seconds <= 0f || _stopCooldown > 0f) return;

            _stop = math.max(_stop, seconds);
            _stopCooldown = _settings.StopCooldown;
        }
    }
}
