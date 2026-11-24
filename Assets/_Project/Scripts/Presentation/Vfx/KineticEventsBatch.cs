using ShapesBattler.Sim.Kinetic;
using Unity.Collections;

namespace ShapesBattler.Presentation.Vfx
{
    /// <summary>
    /// События боя за кадр одной пачкой (MessagePipe): цифры, звук и всё, что подпишется, разбирают её сами.
    /// </summary>
    /// <remarks>
    /// Кор «толпа — данные»: события наружу — пачкой за тик, а не по одному на убийство. Массив принадлежит симу и
    /// действителен только внутри обработчика: подписчик копит то, что ему нужно, и не держит ссылку.
    /// </remarks>
    public readonly struct KineticEventsBatch
    {
        public KineticEventsBatch(NativeArray<KineticEvent> events)
        {
            Events = events;
        }

        public NativeArray<KineticEvent> Events { get; }
    }
}
