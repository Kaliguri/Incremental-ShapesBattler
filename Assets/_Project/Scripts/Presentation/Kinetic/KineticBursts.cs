using ShapesBattler.Content;
using ShapesBattler.Sim.Kinetic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShapesBattler.Presentation.Kinetic
{
    /// <summary>
    /// Короткие вспышки боя из фигур: выстрел врага и героя, попадание, отражение, падение стрелы, уклонение, касты,
    /// печать ки под героем, лучи тяжёлых навыков, ожоги на земле, послеобразы рывка, золото с убитых и финал боя.
    /// Кольцо расходится по земле, кубики разлетаются и гаснут.
    /// </summary>
    /// <remarks>
    /// Замысел — ГД-решения 2026-11-23/10 и /18 («поработай над VFX… для трейлов, для наших заклинаний, для создания
    /// снарядов противниками и выстрелами») и 2026-11-27/1 (святое золото героя, срыв набухшего снаряда врага, вес
    /// тяжёлых навыков, золото с убитых, финал). Вспышки рождаются из пачки событий тика, а не поштучной рассылкой, и их
    /// число за кадр ограничено: на сотнях выстрелов в секунду поштучный фидбэк превращается в шум и съедает кадр
    /// (карточка стиля, «Джус на массах»). Золото с убитых — тоже пачкой: не больше <see cref="CoinsPerBatch"/> кубиков
    /// на пачку, сколько бы ни погибло. Пул кольцевой: новая вспышка вытесняет самую старую. Финал рождается вне
    /// потолка кадра — он бывает раз за бой.
    /// </remarks>
    public sealed class KineticBursts
    {
        private const int Capacity = 2400;
        private const int MaxSpawnsPerFrame = 110;
        private const float Gravity = 18f;

        /// <summary>Сколько золотых кубиков рождает одна пачка убийств.</summary>
        private const int CoinsPerBatch = 8;

        /// <summary>Сколько секунд кубик золота подлетает над убитым, прежде чем потянуться к герою.</summary>
        private const float CoinHang = 0.3f;

        /// <summary>Сколько пылинок за кадр дают рвущиеся враги.</summary>
        private const int DustPerFrame = 12;

        private readonly KineticTheme _theme;
        private readonly Vector2 _heroSize;
        private readonly Particle[] _particles = new Particle[Capacity];
        private int _next;
        private int _spawnedThisFrame;
        private int _dustThisFrame;
        private Random _random = new Random(0xB0A5u);

        public KineticBursts(KineticTheme theme, Vector2 heroSize)
        {
            _theme = theme;
            _heroSize = heroSize;
        }

        /// <summary>Сколько секунд ещё белеет герой после попадания.</summary>
        public float HeroFlash { get; private set; }

        /// <summary>Убирает все вспышки.</summary>
        public void Clear()
        {
            System.Array.Clear(_particles, 0, _particles.Length);
            HeroFlash = 0f;
        }

        /// <summary>Рождает вспышки по событиям тика; <paramref name="hero"/> — где стоит герой.</summary>
        public void Absorb(NativeArray<KineticEvent> events, float2 hero)
        {
            Color enemy = _theme.EnemyShot;
            Color ki = _theme.HeroLight;
            Color accent = _theme.HeroAccentLight;
            var heroGround = new Vector3(hero.x, 0.04f, hero.y);
            int kills = 0;
            foreach (KineticEvent e in events)
            {
                if (e.Kind == KineticEventKind.Kill) kills++;
            }

            int coinStride = math.max(1, (kills + CoinsPerBatch - 1) / CoinsPerBatch);
            int killIndex = 0;
            foreach (KineticEvent e in events)
            {
                if (_spawnedThisFrame >= MaxSpawnsPerFrame) break;

                var at = new Vector3(e.Position.x, 0.35f, e.Position.y);
                var ground = new Vector3(e.Position.x, 0.04f, e.Position.y);
                var forward = new Vector3(e.Direction.x, 0f, e.Direction.y);
                Vector3 ahead = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
                switch (e.Kind)
                {
                    case KineticEventKind.Kill:
                        // Золото с убитых: каждый N-й убитый пачки роняет кубик, и тот летит к герою.
                        if (e.Gold > 0f && killIndex++ % coinStride == 0) Coin(new Vector3(e.Position.x, 0.5f, e.Position.y));
                        break;

                    case KineticEventKind.EnemyShot:
                        // Выстрел врага: набухший над головой снаряд срывается вперёд и сжимается в стрелу; у ног — хлопок,
                        // назад — пыль отдачи.
                        Pop(new Vector3(e.Position.x, 0.95f, e.Position.y), ahead * 7f + Vector3.down * 2f, 0.26f, 0.07f, 0.12f, enemy);
                        Ring(ground, 0.2f, 0.9f, 0.25f, enemy, 0.6f);
                        Sparks(new Vector3(e.Position.x, 0.12f, e.Position.y), -ahead * 1.5f + Vector3.up * 0.8f, 3, 0.07f, _theme.Marker, 0.35f, 0.8f);
                        break;

                    case KineticEventKind.Punch:
                        Ring(at, 0.3f, 1.4f, 0.3f, ki, 0.8f);
                        Sparks(at, ahead * 6f, 3, 0.1f, accent, 0.35f, 2f);
                        break;

                    case KineticEventKind.ShotHit:
                        // Попадание: искры разлетаются белыми и остывают в цвет героя.
                        Ring(at, 0.2f, 1.1f, 0.25f, accent, 0.9f);
                        Sparks(at, ahead * 2f + Vector3.up * 2f, 5, 0.09f, accent, 0.45f, 3f);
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
                        Seal(heroGround);
                        Ring(at, 0.4f, 3f, 0.35f, ki, 0.9f);
                        Sparks(at, ahead * 9f, 10, 0.12f, accent, 0.6f, 3f);
                        break;

                    case KineticEventKind.Tornado:
                        Seal(heroGround);
                        Ring(new Vector3(at.x, 0.04f, at.z), 0.5f, e.Value * 2f, 0.5f, ki, 0.9f);
                        break;

                    case KineticEventKind.Destruction:
                        Seal(heroGround);
                        Pillars(ground, e.Value * 0.6f, 6, ki);
                        Scorch(ground, e.Value * 0.9f);
                        Ring(at, e.Value * 0.3f, e.Value * 1.1f, 0.3f, accent, 0.95f);
                        Sparks(at, Vector3.up * 3f, 10, 0.1f, ki, 0.5f, 4f);
                        break;

                    case KineticEventKind.ShotDestroyed:
                        // Погашенный снаряд рассыпается золотыми искрами.
                        Sparks(at, Vector3.up * 1.5f, 3, 0.07f, ki, 0.3f, 2f);
                        break;

                    case KineticEventKind.NegationPull:
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value, 0.5f, 0.45f, accent, 0.7f);
                        break;

                    case KineticEventKind.NegationPush:
                        Seal(heroGround);
                        Sparks(at, Vector3.up * 4f, 12, 0.1f, accent, 0.6f, 4f);
                        break;

                    case KineticEventKind.EnergyDash:
                        // Рывок: послеобразы героя тянутся по пути и гаснут один за другим.
                        Seal(heroGround);
                        Ring(at, 0.3f, 2f, 0.3f, ki, 0.9f);
                        Sparks(at, -ahead * 4f, 8, 0.1f, accent, 0.4f, 1.5f);
                        Ghosts(ground, ahead, e.Value);
                        break;

                    case KineticEventKind.Impale:
                        // Конус пронзания: веер искр вперёд и вверх.
                        Seal(heroGround);
                        Sparks(at + Vector3.up, ahead * e.Value * 1.5f + Vector3.up * 3f, 16, 0.12f, accent, 0.45f, 3f);
                        break;

                    case KineticEventKind.Collapse:
                        Seal(heroGround);
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value, e.Value * 0.6f, 0.4f, ki, 0.8f);
                        break;

                    case KineticEventKind.CollapseCrush:
                        Pillars(ground, e.Value * 0.45f, 5, ki);
                        Scorch(ground, e.Value * 0.75f);
                        Ring(new Vector3(at.x, 0.05f, at.z), e.Value * 0.2f, e.Value, 0.35f, accent, 1f);
                        Sparks(new Vector3(at.x, 4f, at.z), Vector3.down * 12f, 14, 0.12f, ki, 0.35f, 3f);
                        break;

                    case KineticEventKind.Shift:
                        Seal(heroGround);
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.3f, e.Value, 0.4f, accent, 0.8f);
                        break;

                    case KineticEventKind.SlashGuard:
                        Ring(at, 0.4f, 1.6f, 0.25f, ki, 0.9f);
                        break;

                    case KineticEventKind.SlashRelease:
                        Seal(heroGround);
                        Pillars(ground, 1.2f, 4, ki);
                        Ring(at, 0.5f, 3.5f, 0.3f, accent, 1f);
                        Sparks(at, ahead * 10f, 14, 0.13f, ki, 0.5f, 3f);
                        break;

                    case KineticEventKind.BulletGrab:
                        Ring(new Vector3(at.x, 0.05f, at.z), 2.5f, 0.6f, 0.3f, accent, 0.9f);
                        break;

                    case KineticEventKind.BulletThrow:
                        Seal(heroGround);
                        Sparks(at, ahead * 12f, 10, 0.12f, accent, 0.4f, 1.5f);
                        break;

                    case KineticEventKind.Stasis:
                        Seal(heroGround);
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.3f, e.Value, 0.35f, accent, 0.9f);
                        break;

                    case KineticEventKind.SquadRouted:
                        // Отряд побежал: блёклое кольцо по строю — «сломались».
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.5f, 3.5f, 0.6f, _theme.Corpse, 0.7f);
                        break;

                    case KineticEventKind.Revealed:
                        // Отряд вышел из теней: широкое кольцо цвета врагов — «вот они» — и тень, стряхнутая тёмными кубиками.
                        Ring(new Vector3(at.x, 0.05f, at.z), 0.5f, 4f, 0.45f, enemy, 0.8f);
                        Sparks(new Vector3(at.x, 0.6f, at.z), Vector3.up * 2.5f, 10, 0.1f, _theme.Marker, 0.6f, 3f);
                        break;

                    case KineticEventKind.ShieldBroken:
                        // Щит разбит: осколки летят назад, прочь от удара.
                        Ring(at, 0.2f, 1.2f, 0.25f, enemy, 0.8f);
                        Sparks(at + Vector3.up * 0.3f, ahead * 3f + Vector3.up * 2.5f, 6, 0.1f, enemy, 0.5f, 2.5f);
                        break;

                    case KineticEventKind.Rammed:
                        // Удар телом: вспышка героя и толчок по ходу удара.
                        HeroFlash = 0.12f;
                        Ring(at, 0.3f, 1.8f, 0.3f, enemy, 0.9f);
                        Sparks(at, ahead * 5f + Vector3.up * 1.5f, 5, 0.1f, enemy, 0.4f, 2f);
                        break;
                }
            }
        }

        /// <summary>Пылинка из-под рвущегося врага: кава на таране, ассасин в рывке. Число за кадр ограничено.</summary>
        public void Dust(Vector3 at, Vector3 back)
        {
            if (_dustThisFrame >= DustPerFrame || _spawnedThisFrame >= MaxSpawnsPerFrame) return;

            _dustThisFrame++;
            Sparks(at, back * 2f + Vector3.up * 1.2f, 1, 0.12f, _theme.Corpse, 0.45f, 0.8f);
        }

        /// <summary>Победа: от героя расходится золотая волна, в небо бьют лучи ки.</summary>
        public void Victory(float2 hero)
        {
            var ground = new Vector3(hero.x, 0.05f, hero.y);
            for (int k = 0; k < 3; k++)
                Ring(ground, 0.5f, 30f + k * 10f, 1.6f, _theme.HeroAccentLight, 0.9f - k * 0.2f, k * 0.18f);
            Pillars(ground, 2f, 8, _theme.HeroLight);
            Sparks(ground + Vector3.up, Vector3.up * 7f, 30, 0.13f, _theme.HeroLight, 1.2f, 4f);
        }

        /// <summary>Поражение: герой рассыпается золотыми кубиками.</summary>
        public void Defeat(float2 hero)
        {
            var body = new Vector3(hero.x, _heroSize.y * 0.5f, hero.y);
            Sparks(body, Vector3.up * 3f, 40, _heroSize.x * 0.3f, _theme.HeroBody, 1.6f, 5f);
            Ring(new Vector3(hero.x, 0.05f, hero.y), 0.3f, 4f, 0.6f, _theme.HeroAccent, 0.8f);
        }

        /// <summary>
        /// Двигает вспышки на <paramref name="dt"/> игрового времени и кладёт их в пачки вида; <paramref name="hero"/> —
        /// куда летит золото с убитых.
        /// </summary>
        public void Draw(KineticView view, float dt, float2 hero)
        {
            _spawnedThisFrame = 0;
            _dustThisFrame = 0;
            HeroFlash = math.max(0f, HeroFlash - dt);
            var heroChest = new Vector3(hero.x, _heroSize.y * 0.6f, hero.y);
            int arrivals = 0;
            for (int i = 0; i < _particles.Length; i++)
            {
                ref Particle p = ref _particles[i];
                if (!p.Alive) continue;

                p.Age += dt;
                if (p.Age < 0f) continue;
                if (p.Age >= p.Life)
                {
                    p.Alive = false;
                    continue;
                }

                float t = p.Age / p.Life;
                float size = math.lerp(p.StartSize, p.EndSize, t);
                switch (p.Kind)
                {
                    case ParticleKind.Ring:
                        view.Rings.Add(Matrix4x4.TRS(p.Position, Quaternion.identity, new Vector3(size * 2f, 1f, size * 2f)),
                            KineticView.WithAlpha(p.Color, p.Alpha * (1f - t)));
                        break;

                    case ParticleKind.Scorch:
                        // Ожог держится и гаснет только в последней трети жизни.
                        float scorch = 1f - math.smoothstep(0.6f, 1f, t);
                        view.Discs.Add(Matrix4x4.TRS(p.Position, Quaternion.identity, new Vector3(size * 2f, 1f, size * 2f)),
                            new Color(0f, 0f, 0f, p.Alpha * scorch));
                        view.Rings.Add(Matrix4x4.TRS(p.Position + Vector3.up * 0.005f, Quaternion.identity, new Vector3(size * 2f, 1f, size * 2f)),
                            KineticView.WithAlpha(p.Color, 0.35f * scorch * (1f - t)));
                        break;

                    case ParticleKind.Pillar:
                        // Луч ки: брусок вырастает из земли за первую четверть жизни и тает.
                        float height = p.Extra * math.saturate(t * 4f);
                        view.FxBoxes.Add(Matrix4x4.TRS(p.Position + Vector3.up * (height * 0.5f), Quaternion.Euler(0f, 45f, 0f),
                            new Vector3(size, height, size)), KineticView.WithAlpha(p.Color, p.Alpha * (1f - t)));
                        break;

                    case ParticleKind.Ghost:
                        view.FxBoxes.Add(Matrix4x4.TRS(p.Position, Quaternion.Euler(0f, p.Extra, 0f),
                            new Vector3(_heroSize.x, _heroSize.y, _heroSize.x)), KineticView.WithAlpha(p.Color, p.Alpha * (1f - t)));
                        break;

                    case ParticleKind.Seal:
                        DrawSeal(view, ref p, t, size);
                        break;

                    case ParticleKind.Pop:
                        p.Position += p.Velocity * dt;
                        view.Cubes.Add(Matrix4x4.TRS(p.Position, Quaternion.Euler(45f, p.Age * 720f, 45f), Vector3.one * size), p.Color);
                        break;

                    case ParticleKind.Coin:
                        if (MoveCoin(ref p, dt, heroChest))
                        {
                            p.Alive = false;
                            if (arrivals++ < 3) Ring(new Vector3(hero.x, 0.04f, hero.y), 0.6f, 1.4f, 0.2f, _theme.HeroLight, 0.5f);
                            break;
                        }

                        view.Cubes.Add(Matrix4x4.TRS(p.Position, Quaternion.Euler(45f, p.Age * 400f, 45f), Vector3.one * p.StartSize), p.Color);
                        break;

                    default:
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
                        break;
                }
            }
        }

        /// <summary>
        /// Печать ки: кольцо под героем и четыре ромбика на нём, проворачиваются и расходятся. Святое золото каста
        /// (ГД-решение 2026-11-27/1).
        /// </summary>
        private void DrawSeal(KineticView view, ref Particle p, float t, float radius)
        {
            float fade = 1f - t * t;
            view.Rings.Add(Matrix4x4.TRS(p.Position, Quaternion.identity, new Vector3(radius * 2f, 1f, radius * 2f)),
                KineticView.WithAlpha(p.Color, p.Alpha * fade));
            float turn = math.radians(45f) + t * 1.6f;
            for (int k = 0; k < 4; k++)
            {
                float angle = turn + k * math.PI * 0.5f;
                var at = p.Position + new Vector3(math.cos(angle) * radius, 0.08f, math.sin(angle) * radius);
                view.Cubes.Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, -math.degrees(angle), 0f) * Quaternion.Euler(0f, 45f, 0f),
                    new Vector3(0.16f, 0.05f, 0.16f) * (0.4f + fade * 0.6f)), _theme.HeroAccentLight);
            }
        }

        /// <summary>Кубик золота: подлетает над убитым, потом тянется к груди героя и ускоряется. Возвращает, долетел ли.</summary>
        private static bool MoveCoin(ref Particle p, float dt, Vector3 target)
        {
            if (p.Age < CoinHang)
            {
                p.Velocity.y -= Gravity * 0.5f * dt;
                p.Position += p.Velocity * dt;
                return false;
            }

            Vector3 to = target - p.Position;
            float distance = to.magnitude;
            if (distance < 0.5f) return true;

            float speed = 10f + (p.Age - CoinHang) * 40f;
            p.Velocity = Vector3.Lerp(p.Velocity, to / distance * speed, math.saturate(dt * 10f));
            p.Position += p.Velocity * dt;
            return false;
        }

        private void Ring(Vector3 at, float from, float to, float life, Color color, float alpha, float delay = 0f)
        {
            ref Particle p = ref Take();
            p = new Particle
            {
                Alive = true,
                Kind = ParticleKind.Ring,
                Position = at,
                StartSize = from,
                EndSize = to,
                Age = -delay,
                Life = life,
                Color = color,
                Alpha = alpha,
            };
        }

        private void Seal(Vector3 hero)
        {
            ref Particle p = ref Take();
            p = new Particle
            {
                Alive = true,
                Kind = ParticleKind.Seal,
                Position = hero,
                StartSize = 0.7f,
                EndSize = 1.9f,
                Life = 0.55f,
                Color = _theme.HeroLight,
                Alpha = 0.95f,
            };
        }

        /// <summary>Лучи ки из земли вокруг точки: тяжёлые навыки (ГД-решение 2026-11-27/1).</summary>
        private void Pillars(Vector3 at, float radius, int count, Color color)
        {
            for (int k = 0; k < count; k++)
            {
                ref Particle p = ref Take();
                float angle = (k + _random.NextFloat(-0.3f, 0.3f)) * math.PI * 2f / count;
                float r = k == 0 ? 0f : radius * _random.NextFloat(0.5f, 1f);
                p = new Particle
                {
                    Alive = true,
                    Kind = ParticleKind.Pillar,
                    Position = new Vector3(at.x + math.cos(angle) * r, 0f, at.z + math.sin(angle) * r),
                    StartSize = k == 0 ? 0.32f : 0.14f,
                    EndSize = 0.04f,
                    Age = -k * 0.03f,
                    Life = 0.55f,
                    Extra = k == 0 ? 9f : _random.NextFloat(3.5f, 6.5f),
                    Color = color,
                    Alpha = 0.8f,
                };
            }
        }

        /// <summary>Ожог на земле: тёмный круг с тлеющим золотым ободом, гаснет за пару секунд.</summary>
        private void Scorch(Vector3 at, float radius)
        {
            ref Particle p = ref Take();
            p = new Particle
            {
                Alive = true,
                Kind = ParticleKind.Scorch,
                Position = new Vector3(at.x, 0.008f, at.z),
                StartSize = radius,
                EndSize = radius * 1.05f,
                Life = 2.6f,
                Color = _theme.HeroLight,
                Alpha = 0.4f,
            };
        }

        /// <summary>Послеобразы рывка: копии героя по пути, дальние гаснут раньше.</summary>
        private void Ghosts(Vector3 from, Vector3 direction, float length)
        {
            const int count = 5;
            float yaw = math.degrees(math.atan2(direction.x, direction.z));
            for (int k = 0; k < count; k++)
            {
                ref Particle p = ref Take();
                p = new Particle
                {
                    Alive = true,
                    Kind = ParticleKind.Ghost,
                    Position = from + direction * (length * k / count) + Vector3.up * (_heroSize.y * 0.5f),
                    Age = -k * 0.03f,
                    Life = 0.35f + k * 0.04f,
                    Extra = yaw,
                    Color = _theme.HeroLight,
                    Alpha = 0.35f,
                };
            }
        }

        private void Pop(Vector3 at, Vector3 velocity, float from, float to, float life, Color color)
        {
            ref Particle p = ref Take();
            p = new Particle
            {
                Alive = true,
                Kind = ParticleKind.Pop,
                Position = at,
                Velocity = velocity,
                StartSize = from,
                EndSize = to,
                Life = life,
                Color = color,
            };
        }

        private void Coin(Vector3 at)
        {
            ref Particle p = ref Take();
            float2 side = _random.NextFloat2Direction() * _random.NextFloat(0.5f, 1.5f);
            p = new Particle
            {
                Alive = true,
                Kind = ParticleKind.Coin,
                Position = at,
                Velocity = new Vector3(side.x, _random.NextFloat(3.5f, 5f), side.y),
                StartSize = 0.16f,
                Life = 3f,
                Color = _theme.HeroLight,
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
                    Kind = ParticleKind.Spark,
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

        private enum ParticleKind : byte
        {
            Spark,
            Ring,
            Scorch,
            Pillar,
            Ghost,
            Seal,
            Pop,
            Coin,
        }

        private struct Particle
        {
            public bool Alive;
            public ParticleKind Kind;
            public Vector3 Position;
            public Vector3 Velocity;
            public float StartSize;
            public float EndSize;

            /// <summary>Возраст, с; ниже нуля — вспышка ещё ждёт своей очереди.</summary>
            public float Age;
            public float Life;
            public float Alpha;

            /// <summary>Число вида: высота луча, курс послеобраза.</summary>
            public float Extra;
            public Color Color;
        }
    }
}
