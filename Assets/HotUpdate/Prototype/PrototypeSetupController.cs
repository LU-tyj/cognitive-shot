using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Prototype
{
    /// <summary>
    /// OnGUI setup screen shown before battle start, plus Esc handling to return to it mid-battle.
    /// Scene-placed; BattleManager defers battle init while SetupPending is true.
    /// Starting or aborting a battle reloads the battle scene so everything rebuilds from the new settings.
    /// </summary>
    public class PrototypeSetupController : MonoBehaviour
    {
        private Rect _windowRect;
        private bool _rectReady;

        // Statics survive scene reloads within a play session, so the setup screen shows
        // only on the first scene load of the session (and after Esc), not after Start.
        private static bool _sFirstLoadHandled;

        private void Awake()
        {
            if (!_sFirstLoadHandled)
            {
                _sFirstLoadHandled = true;
                PrototypeMatchSettings.SetupPending = true;
            }
        }

        private void Update()
        {
            if (PrototypeMatchSettings.SetupPending) return;

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                PrototypeMatchSettings.SetupPending = true;
                ReloadScene();
            }
        }

        private void OnGUI()
        {
            if (!PrototypeMatchSettings.SetupPending) return;

            var prevColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prevColor;

            if (!_rectReady)
            {
                _windowRect = new Rect((Screen.width - 440f) / 2f, (Screen.height - 320f) / 2f, 440f, 320f);
                _rectReady = true;
            }

            _windowRect = GUILayout.Window(99, _windowRect, DrawSetupWindow, "Cognitive Shot - Prototype Setup");
        }

        private void DrawSetupWindow(int windowId)
        {
            GUILayout.BeginVertical();

            GUILayout.Space(10);
            GUILayout.Label($"Battlefield size: {PrototypeMatchSettings.GridSize} x {PrototypeMatchSettings.GridSize}");
            PrototypeMatchSettings.GridSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(
                PrototypeMatchSettings.GridSize, PrototypeMatchSettings.MinGridSize, PrototypeMatchSettings.MaxGridSize));

            GUILayout.Space(14);
            GUILayout.Label($"Cores per side: {PrototypeMatchSettings.CoresPerSide}  (max {PrototypeMatchSettings.MaxCoresPerSide})");
            PrototypeMatchSettings.CoresPerSide = Mathf.RoundToInt(GUILayout.HorizontalSlider(
                PrototypeMatchSettings.CoresPerSide, 1, PrototypeMatchSettings.MaxCoresPerSide));

            GUILayout.Space(18);
            if (GUILayout.Button("Start Battle", GUILayout.Height(40)))
            {
                PrototypeMatchSettings.SetupPending = false;
                ReloadScene();
            }

            GUILayout.Space(14);
            GUILayout.Label("During battle, press ESC to return to this screen and restart.");

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        public static void ResetSession() => _sFirstLoadHandled = false;

        private static async void ReloadScene()
        {
            try { await HotUpdate.BattleSceneService.ReloadAsync(); }
            catch (System.Exception exception) { Debug.LogException(exception); }
        }
    }
}
