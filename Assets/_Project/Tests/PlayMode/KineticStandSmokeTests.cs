using System.Collections;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShapesBattler.Tests.Stand
{
    /// <summary>
    /// Стенд кинетика поднимается, бой стартует пробелом, все четыре навыка жмутся — и ни одной ошибки в логе.
    /// Ловит то, чего не видят тесты сима: DI-проводку сцены, шейдеры, панель и показ.
    /// </summary>
    public sealed class KineticStandSmokeTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/KineticStand.unity";

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator StandFightsWithEverySkillWithoutErrors()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Press(keyboard, Key.Space);
                yield return new WaitForSecondsRealtime(1.5f);

                // Все 12 слотов (ГД-решение 2026-11-26/1); 4, Z и X — дважды: рекаст Волны, бросок Пули, разрядка Стазиса.
                Key[] keys =
                {
                    Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit4, Key.Digit5, Key.Q, Key.E, Key.R, Key.F, Key.Z, Key.Z,
                    Key.X, Key.X, Key.C,
                };
                foreach (Key key in keys)
                {
                    yield return Press(keyboard, key);
                    yield return new WaitForSecondsRealtime(0.6f);
                }

                yield return Press(keyboard, Key.Tab);
                yield return new WaitForSecondsRealtime(2f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }
#endif

        private static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }
    }
}
