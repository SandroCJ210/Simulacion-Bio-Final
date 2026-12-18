using Cardumen.Preview;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardumen.View
{
    /// <summary>
    /// Controles de demostración: pausa (Espacio), velocidad de reproducción ([ y ]), HUD de la
    /// simulación (H) y ayuda de controles (F1). La pausa usa Time.timeScale, que congela el paso
    /// fijo de PredatorPreyPreview y las animaciones; la cámara usa tiempo no escalado.
    /// </summary>
    public sealed class SimulationPlaybackControls : MonoBehaviour
    {
        [SerializeField] PredatorPreyPreview simulation;
        public float[] speedSteps = { 0.25f, 0.5f, 1f, 2f, 4f };
        [SerializeField] int speedIndex = 2;
        public bool showHelp = true;

        [SerializeField] InputAction pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/space");
        [SerializeField] InputAction slowerAction = new InputAction("Slower", InputActionType.Button, "<Keyboard>/leftBracket");
        [SerializeField] InputAction fasterAction = new InputAction("Faster", InputActionType.Button, "<Keyboard>/rightBracket");
        [SerializeField] InputAction hudAction = new InputAction("ToggleHud", InputActionType.Button, "<Keyboard>/h");
        [SerializeField] InputAction helpAction = new InputAction("ToggleHelp", InputActionType.Button, "<Keyboard>/f1");

        bool paused;
        GUIStyle style;

        public bool Paused => paused;

        InputAction[] All => new[] { pauseAction, slowerAction, fasterAction, hudAction, helpAction };

        void OnEnable()
        {
            foreach (var a in All) a.Enable();
            ApplyTimeScale();
        }

        void OnDisable()
        {
            foreach (var a in All) a.Disable();
            Time.timeScale = 1f;
        }

        void Update()
        {
            if (pauseAction.WasPressedThisFrame())
            {
                paused = !paused;
                ApplyTimeScale();
            }
            if (slowerAction.WasPressedThisFrame())
            {
                speedIndex = Mathf.Max(0, speedIndex - 1);
                ApplyTimeScale();
            }
            if (fasterAction.WasPressedThisFrame())
            {
                speedIndex = Mathf.Min(speedSteps.Length - 1, speedIndex + 1);
                ApplyTimeScale();
            }
            if (hudAction.WasPressedThisFrame() && simulation != null)
                simulation.ShowHud = !simulation.ShowHud;
            if (helpAction.WasPressedThisFrame())
                showHelp = !showHelp;
        }

        void ApplyTimeScale()
        {
            speedIndex = Mathf.Clamp(speedIndex, 0, Mathf.Max(0, speedSteps.Length - 1));
            Time.timeScale = paused || speedSteps.Length == 0 ? 0f : speedSteps[speedIndex];
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { fontSize = 13, alignment = TextAnchor.UpperLeft };
            float speed = speedSteps.Length > 0 ? speedSteps[speedIndex] : 1f;
            string status = paused ? "PAUSA" : $"x{speed:0.##}";
            if (!showHelp)
            {
                GUI.Box(new Rect(Screen.width - 132f, 10f, 120f, 26f), $"{status}  ·  F1 ayuda", style);
                return;
            }
            string help =
                $"Simulación: {status}\n" +
                "Clic der. + ratón: mirar\nWASD: moverse   Q/E: bajar/subir\nShift: rápido   Rueda: velocidad\n" +
                "F: enfocar   O: libre/orbital   R: restaurar\nClic izq.: seleccionar   Esc: soltar\n" +
                "Espacio: pausa   [ ]: velocidad   H: HUD   F1: ayuda";
            GUI.Box(new Rect(Screen.width - 292f, 10f, 280f, 148f), help, style);
        }
    }
}
