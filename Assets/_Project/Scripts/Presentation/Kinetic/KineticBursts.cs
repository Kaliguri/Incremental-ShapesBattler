using ShapesBattler.Content;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Короткие вспышки боя из фигур: выстрел врага и героя, попадание, отражение, падение стрелы, уклонение, касты.
    /// Кольцо расходится по земле, кубики разлетаются и гаснут. Без свечения — язык мокапа <c>look-v1</c>, вариант «А».
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-23/10 и /18 («поработай над VFX… для трейлов, для наших заклинаний, для создания
    /// снарядов противниками и выстрелами»). Вспышки рождаются из пачки событий тика, а не поштучной рассылкой, и их
    /// число за кадр ограничено: на сотнях выстрелов в секунду поштучный фидбэк превращается в шум и съедает кадр
    /// (карточка стиля, «Джус на массах»). Пул кольцевой: новая вспышка вытесняет самую старую.
    /// </remarks>
    public sealed class KineticBursts
    {
        private const int Capacity = 1600;
        private const int MaxSpawnsPerFrame = 90;
        private const float Gravity = 18f;

        private readonly KineticTheme _theme;
        private readonly Particle[] _particles = new Particle[Capacity];
        private int _next;
        private int _spawnedThisFrame;
        private Random _random = new Random(0xB0A5u);

        public KineticBursts(KineticTheme theme)
        {
            _theme = theme;
        }

        /// <summary>Сколько секунд ещё белеет герой после попадания.</summary>
        public float HeroFlash { get; private set; }

        /// <summary>Убирает все вспышки.</summary>
        public void Clear()
        {
            System.Array.Clear(_particles, 0, _particles.Length);
            HeroFlash = 0f;
        }

        /// <summary>Рождает вспышки по событиям тика.</summary>
        public void Absorb(NativeArray<KineticEvent> events)
        {
            Color enemy = _theme.EnemyShot;
            Color hero = _theme.Hero;
            Color accent = _theme.HeroAccent;
            foreach (KineticEvent e in events)
            {
                if (_spawnedThisFrame >= MaxSpawnsPerFrame) break;

                var at = new Vector3(e.Position.x, 0.35f, e.Position.y);
                var forward = new Vector3(e.Direction.x, 0f, e.Direction.y);
                switch (e.Kind)
                {
                    case KineticEventKind.EnemyShot:
                        // Выстрел врага: короткое кольцо у ног и пара искр вперёд — снаряд «рождается».
                        Ring(at, 0.25f, 1f, 0.3f, enemy, 0.7f);
                        Sparks(at, forward.normalized * 3f, 2, 0.08f, enemy, 0.35f, 1.5f);
                        break;

                    case KineticEventKind.Punch:
                        Ring(at, 0.3f, 1.4f, 0.3f, hero, 0.8f);
                        Sparks(at, forward.normalized * 6f, 3, 0.1f, accent, 0.35f, 2f);
                        break;

                    case KineticEventKind.ShotHit:
                        // Попадание: искры разлетаются белыми и остывают в цвет героя.
                        Ring(at, 0.2f, 1.1f, 0.25f, accent, 0.9f);
                        Sparks(at, forward.normalized * 2f + Vector3.up * 2f, 5, 0.09f, accent, 0.45f, 3f);
                        break;

                    case KineticEventKind.Reflect:
                        Ring(at, 0.15f, 0.9f, 0.2f, accent, 0.9f);
                        break;

                    case KineticEventKind.LobImpact:
                        Ring(new Vector3(at.x, 0.03f, at.z), 0.2f, e.Value * 2.4f, 0.35f, enemy, 0.6f);
                        Sparks(new Vector3(at.x, 0.1f, at.z), Vector3.up * 2.5f, 3, 0.07f, enemy, 0.4f, 1.5f);
                        break;

                    case KineticEventKind.Dodge:
                        Ring(at, 0.6f, 2f, 0.3f, accent, 0.8f);
                        break;

                    case KineticEventKind.HeroHit:
                        HeroFlash = 0.12f;
                        break;

                    case KineticEventKind.EnergyFist:
                        // Каст кулака: кольцо-толчок у героя и сноп искр вперёд по пути бруска.
                        Ring(at, 0.4f, 3f, 0.35f, hero, 0.9f);
                        Sparks(at, forward.normalized * 9f, 10, 0.12f, accent, 0.6f, 3f);
                        break;

                    case KineticEventKind.Tornado:
                        Ring(new Vector3(at.x, 0.04f, at.z), 0.5f, e.Value * 2f, 0.5f, hero, 0.9f);
                        break;

                    case KineticEventKind.Destruction:
                        Ring(at, e.Value * 0.3f, e.Value * 1.1f, 0.3f, accent, 0.95f);
                        Sparks(at, Vector3.up * 3f, 10, 0.1f, hero, 0.5f, 4f);
                        break;

                    case KineticEventKind.ShotDestroyed:
                        // Погашенный снаряд рассыпается золотыми искрами.
                        Sparks(at, Vector3.up * 1.5f, 3, 0.07f, hero, 0.3f, 2f);
                        break;

                    case KineticEventKind.NegationPull:
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value, 0.5f, 0.45f, accent, 0.7f);
                        break;

                    case KineticEventKind.NegationPush:
                        Sparks(at, Vector3.up * 4f, 12, 0.1f, accent, 0.6f, 4f);
                        break;

                    case KineticEventKind.EnergyDash:
                        Ring(at, 0.3f, 2f, 0.3f, hero, 0.9f);
                        Sparks(at, -forward.normalized * 4f, 8, 0.1f, accent, 0.4f, 1.5f);
                        break;

                    case KineticEventKind.Impale:
                        // Конус пронзания: веер искр вперёд и вверх.
                        Sparks(at + Vector3.up, forward.normalized * e.Value * 1.5f + Vector3.up * 3f, 16, 0.12f, accent, 0.45f, 3f);
                        break;

                    case KineticEventKind.Collapse:
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value, e.Value * 0.6f, 0.4f, hero, 0.8f);
                        break;

                    case KineticEventKind.CollapseCrush:
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value * 0.2f, e.Value, 0.35f, accent, 1f);
                        Sparks(new Vector3(at.x, 4f, at.z), Vector3.down * 12f, 14, 0.12f, hero, 0.35f, 3f);
                        break;

                    case KineticEventKind.Shift:
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.3f, e.Value, 0.4f, accent, 0.8f);
                        break;

                    case KineticEventKind.SlashGuard:
                        Ring(at, 0.4f, 1.6f, 0.25f, hero, 0.9f);
                        break;

                    case KineticEventKind.SlashRelease:
                        Ring(at, 0.5f, 3.5f, 0.3f, accent, 1f);
                        Sparks(at, forward.normalized * 10f, 14, 0.13f, hero, 0.5f, 3f);
                        break;

                    case KineticEventKind.BulletGrab:
                        Ring(new Vector3(at.x, 0.05f, at.z), 2.5f, 0.6f, 0.3f, accent, 0.9f);
                        break;

                    case KineticEventKind.BulletThrow:
                        Sparks(at, forward.normalized * 12f, 10, 0.12f, accent, 0.4f, 1.5f);
                        break;

                    case KineticEventKind.Stasis:
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.3f, e.Value, 0.35f, accent, 0.9f);
                        break;

                    case KineticEventKind.Revealed:
                        // Отряд вышел из теней: широкое кольцо цвета врагов — «вот они».
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.5f, 4f, 0.45f, enemy, 0.8f);
                        break;

                    case KineticEventKind.ShieldBroken:
                        // Щит разбит: осколки летят назад, прочь от удара.
                        Ring(at, 0.2f, 1.2f, 0.25f, enemy, 0.8f);
                        Sparks(at + Vector3.up * 0.3f, forward.normalized * 3f + Vector3.up * 2.5f, 6, 0.1f, enemy, 0.5f, 2.5f);
                        break;

                    case KineticEventKind.Rammed:
                        // Удар телом: вспышка героя и толчок по ходу удара.
                        HeroFlash = 0.12f;
                        Ring(at, 0.3f, 1.8f, 0.3f, enemy, 0.9f);
                        Sparks(at, forward.normalized * 5f + Vector3.up * 1.5f, 5, 0.1f, enemy, 0.4f, 2f);
                        break;
                }
            }
        }

        /// <summary>Двигает вспышки на <paramref name="dt"/> игрового времени и кладёт их в пачки вида.</summary>
        public void Draw(KineticView view, float dt)
        {
            _spawnedThisFrame = 0;
            HeroFlash = math.max(0f, HeroFlash - dt);
            for (int i = 0; i < _particles.Length; i++)
            {
                ref Particle p = ref _particles[i];
                if (!p.Alive) continue;

                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p.Alive = false;
                    continue;
                }

                float t = p.Age / p.Life;
                float size = math.lerp(p.StartSize, p.EndSize, t);
                if (p.IsRing)
                {
                    view.Rings.Add(Matrix4x4.TRS(p.Position, Quaternion.identity, new Vector3(size * 2f, 1f, size * 2f)),
                        KineticView.WithAlpha(p.Color, p.Alpha * (1f - t)));
                    continue;
                }

                p.Velocity.y -= Gravity * dt;
                p.Position += p.Velocity * dt;
                if (p.Position.y < size * 0.5f)
                {
                    p.Position.y = size * 0.5f;
                    p.Velocity = new Vector3(p.Velocity.x * 0.5f, -p.Velocity.y * 0.25f, p.Velocity.z * 0.5f);
                }

                // Искра вылетает белой и остывает в свой цвет, как осколки мокапа.
                Color color = Color.Lerp(_theme.HeroAccent, p.Color, math.saturate(t * 2f));
                view.Cubes.Add(Matrix4x4.TRS(p.Position, Quaternion.Euler(p.Age * 540f, p.Age * 380f, 0f), Vector3.one * size), color);
            }
        }

        private void Ring(Vector3 at, float from, float to, float life, Color color, float alpha)
        {
            ref Particle p = ref Take();
            p = new Particle
            {
                Alive = true,
                IsRing = true,
                Position = at,
                StartSize = from,
                EndSize = to,
                Life = life,
                Color = color,
                Alpha = alpha,
            };
        }

        private void Sparks(Vector3 at, Vector3 velocity, int count, float size, Color color, float life, float spread)
        {
            for (int i = 0; i < count; i++)
            {
                ref Particle p = ref Take();
                Vector3 jitter = _random.NextFloat3(-1f, 1f) * spread;
                p = new Particle
                {
                    Alive = true,
                    Position = at,
                    Velocity = velocity + new Vector3(jitter.x, math.abs(jitter.y), jitter.z),
                    StartSize = size,
                    EndSize = size * 0.3f,
                    Life = life * _random.NextFloat(0.7f, 1.2f),
                    Color = color,
                };
            }
        }

        private ref Particle Take()
        {
            ref Particle p = ref _particles[_next];
            _next = (_next + 1) % _particles.Length;
            _spawnedThisFrame++;
            return ref p;
        }

        private struct Particle
        {
            public bool Alive;
            public bool IsRing;
            public Vector3 Position;
            public Vector3 Velocity;
            public float StartSize;
            public float EndSize;
            public float Age;
            public float Life;
            public float Alpha;
            public Color Color;
        }
    }
}
