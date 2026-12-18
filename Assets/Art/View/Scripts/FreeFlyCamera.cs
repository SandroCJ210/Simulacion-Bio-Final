using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardumen.View
{
    /// <summary>
    /// Cámara de demostración con el Input System. Usa tiempo no escalado: sigue funcionando con la
    /// simulación en pausa (Time.timeScale = 0). Independiente del volumen de simulación.
    ///   Botón derecho: mirar · WASD: moverse · Q/E: bajar/subir · Shift: rápido
    ///   Rueda: velocidad (libre) o distancia (orbital) · F: enfocar · O: libre/orbital · R: restaurar
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FreeFlyCamera : MonoBehaviour
    {
        public enum CameraMode { Free, Orbit }

        [Header("Objetivos")]
        [Tooltip("Centro de la simulación: objetivo de F sin selección y pivote orbital por defecto.")]
        public Transform simulationCenter;
        [Tooltip("Agente seleccionado (lo asigna SimulationVisualLayer al hacer clic).")]
        public Transform selectedTarget;
        public CameraMode startMode = CameraMode.Free;

        [Header("Movimiento libre")]
        [Min(0.01f)] public float moveSpeed = 10f;
        public Vector2 speedLimits = new Vector2(0.5f, 120f);
        [Min(1f)] public float boostMultiplier = 3.5f;
        [Tooltip("Factor por cada paso de la rueda.")]
        [Range(1.01f, 2f)] public float scrollFactor = 1.2f;
        [Tooltip("WASD se mueve en el plano horizontal; Q/E controlan la altura.")]
        public bool planarMovement = true;
        [Tooltip("Tiempo de aceleración/frenado (s).")]
        [Min(0f)] public float movementSmoothing = 0.15f;

        [Header("Rotación")]
        [Min(0f)] public float lookSensitivity = 0.12f;
        public bool invertY;
        [Range(10f, 89.9f)] public float pitchLimit = 88f;

        [Header("Órbita")]
        [Min(0.1f)] public float orbitDistance = 45f;
        public Vector2 orbitDistanceLimits = new Vector2(3f, 220f);
        [Tooltip("Grados por segundo para A/D y Q/E en modo orbital.")]
        [Min(0f)] public float orbitKeySpeed = 60f;
        [Tooltip("Giro automático en modo orbital (grados por segundo).")]
        public float autoOrbitSpeed = 0f;
        [Min(0f)] public float pivotSmoothing = 0.2f;

        [Header("Enfoque (F)")]
        [Min(0.5f)] public float focusDistanceAgent = 9f;
        [Min(0.5f)] public float focusDistanceCenter = 55f;
        [Min(0.01f)] public float focusDuration = 0.6f;

        [Header("Límites")]
        public bool stayBelowSurface = true;
        [Tooltip("Altura máxima (Y global) de la cámara, justo bajo la superficie del agua.")]
        public float maxHeight = 21f;

        [Header("Entrada (Input System)")]
        [SerializeField] InputAction lookAction = new InputAction("Look", InputActionType.PassThrough, expectedControlType: "Vector2");
        [SerializeField] InputAction lookButtonAction = new InputAction("LookButton", InputActionType.Button);
        [SerializeField] InputAction moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        [SerializeField] InputAction verticalAction = new InputAction("Vertical", InputActionType.Value, expectedControlType: "Axis");
        [SerializeField] InputAction boostAction = new InputAction("Boost", InputActionType.Button);
        [SerializeField] InputAction scrollAction = new InputAction("Scroll", InputActionType.PassThrough, expectedControlType: "Vector2");
        [SerializeField] InputAction focusAction = new InputAction("Focus", InputActionType.Button);
        [SerializeField] InputAction toggleModeAction = new InputAction("ToggleMode", InputActionType.Button);
        [SerializeField] InputAction resetAction = new InputAction("Reset", InputActionType.Button);

        public CameraMode Mode { get; private set; }

        float yaw, pitch;
        Vector3 velocity;
        Vector3 pivot;
        Vector3 initialPosition;
        Quaternion initialRotation;
        float initialSpeed, initialOrbitDistance;

        bool transitioning;
        float transitionTime;
        Vector3 fromPosition, toPosition;
        float fromYaw, fromPitch, toYaw, toPitch;

        InputAction[] AllActions => new[]
        {
            lookAction, lookButtonAction, moveAction, verticalAction, boostAction,
            scrollAction, focusAction, toggleModeAction, resetAction
        };

        void Reset() => ResetBindings();

        /// <summary>Restaura los atajos por defecto (también se usa si alguna acción no tiene bindings).</summary>
        [ContextMenu("Restaurar atajos por defecto")]
        public void ResetBindings()
        {
            foreach (var a in AllActions)
                a.Disable();
            lookAction = new InputAction("Look", InputActionType.PassThrough, "<Mouse>/delta", expectedControlType: "Vector2");
            lookButtonAction = new InputAction("LookButton", InputActionType.Button, "<Mouse>/rightButton");
            moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            verticalAction = new InputAction("Vertical", InputActionType.Value, expectedControlType: "Axis");
            verticalAction.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/q").With("Positive", "<Keyboard>/e");
            boostAction = new InputAction("Boost", InputActionType.Button, "<Keyboard>/leftShift");
            boostAction.AddBinding("<Keyboard>/rightShift");
            scrollAction = new InputAction("Scroll", InputActionType.PassThrough, "<Mouse>/scroll", expectedControlType: "Vector2");
            focusAction = new InputAction("Focus", InputActionType.Button, "<Keyboard>/f");
            toggleModeAction = new InputAction("ToggleMode", InputActionType.Button, "<Keyboard>/o");
            resetAction = new InputAction("Reset", InputActionType.Button, "<Keyboard>/r");
            if (isActiveAndEnabled && Application.isPlaying)
                foreach (var a in AllActions)
                    a.Enable();
        }

        void Awake()
        {
            foreach (var a in AllActions)
            {
                if (a == null || a.bindings.Count == 0)
                {
                    ResetBindings();
                    break;
                }
            }
        }

        void OnEnable()
        {
            foreach (var a in AllActions)
                a.Enable();
        }

        void OnDisable()
        {
            foreach (var a in AllActions)
                a.Disable();
            Cursor.lockState = CursorLockMode.None;
        }

        void Start()
        {
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            initialSpeed = moveSpeed;
            initialOrbitDistance = orbitDistance;
            ReadAngles(transform.rotation);
            pivot = CenterPoint();
            Mode = CameraMode.Free;
            if (startMode == CameraMode.Orbit)
                EnterOrbit();
        }

        Vector3 CenterPoint() => simulationCenter != null ? simulationCenter.position : Vector3.zero;

        Vector3 FocusPoint() => selectedTarget != null && selectedTarget.gameObject.activeInHierarchy
            ? selectedTarget.position
            : CenterPoint();

        void ReadAngles(Quaternion rotation)
        {
            Vector3 e = rotation.eulerAngles;
            pitch = e.x > 180f ? e.x - 360f : e.x;
            yaw = e.y;
        }

        static void AnglesFromDirection(Vector3 dir, out float yaw, out float pitch)
        {
            dir.Normalize();
            yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (resetAction.WasPressedThisFrame())
                ResetView();
            if (toggleModeAction.WasPressedThisFrame())
            {
                if (Mode == CameraMode.Free) EnterOrbit(); else Mode = CameraMode.Free;
            }
            if (focusAction.WasPressedThisFrame())
                Focus();

            bool looking = lookButtonAction.IsPressed();
            Cursor.lockState = looking ? CursorLockMode.Locked : CursorLockMode.None;
            if (looking)
            {
                Vector2 delta = lookAction.ReadValue<Vector2>() * lookSensitivity;
                yaw += delta.x;
                pitch += invertY ? delta.y : -delta.y;
                pitch = Mathf.Clamp(pitch, -pitchLimit, pitchLimit);
                if (delta.sqrMagnitude > 0f)
                    transitioning = false;
            }

            float scroll = scrollAction.ReadValue<Vector2>().y;
            int steps = Mathf.Abs(scroll) > 0.01f ? (int)Mathf.Sign(scroll) : 0;
            Vector2 move = moveAction.ReadValue<Vector2>();
            float vertical = verticalAction.ReadValue<float>();

            if (Mode == CameraMode.Free)
                UpdateFree(dt, steps, move, vertical);
            else
                UpdateOrbit(dt, steps, move, vertical);

            if (stayBelowSurface && transform.position.y > maxHeight)
            {
                Vector3 p = transform.position;
                p.y = maxHeight;
                transform.position = p;
            }
        }

        void UpdateFree(float dt, int scrollSteps, Vector2 move, float vertical)
        {
            if (scrollSteps != 0)
                moveSpeed = Mathf.Clamp(moveSpeed * Mathf.Pow(scrollFactor, scrollSteps), speedLimits.x, speedLimits.y);

            if (move.sqrMagnitude > 0f || Mathf.Abs(vertical) > 0f)
                transitioning = false;

            if (transitioning)
            {
                transitionTime += dt / focusDuration;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(transitionTime));
                transform.position = Vector3.Lerp(fromPosition, toPosition, t);
                yaw = Mathf.LerpAngle(fromYaw, toYaw, t);
                pitch = Mathf.Lerp(fromPitch, toPitch, t);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                velocity = Vector3.zero;
                if (transitionTime >= 1f)
                    transitioning = false;
                return;
            }

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
            Vector3 forward = planarMovement ? heading * Vector3.forward : rotation * Vector3.forward;
            Vector3 right = heading * Vector3.right;
            float speed = moveSpeed * (boostAction.IsPressed() ? boostMultiplier : 1f);
            Vector3 desired = (forward * move.y + right * move.x + Vector3.up * vertical) * speed;
            float k = movementSmoothing > 0f ? 1f - Mathf.Exp(-dt / movementSmoothing) : 1f;
            velocity = Vector3.Lerp(velocity, desired, k);
            transform.position += velocity * dt;
            transform.rotation = rotation;
        }

        void UpdateOrbit(float dt, int scrollSteps, Vector2 move, float vertical)
        {
            if (scrollSteps != 0)
                orbitDistance *= Mathf.Pow(scrollFactor, -scrollSteps);
            float boost = boostAction.IsPressed() ? boostMultiplier : 1f;
            orbitDistance -= move.y * moveSpeed * boost * dt;
            orbitDistance = Mathf.Clamp(orbitDistance, orbitDistanceLimits.x, orbitDistanceLimits.y);
            yaw -= move.x * orbitKeySpeed * dt;
            pitch = Mathf.Clamp(pitch + vertical * orbitKeySpeed * dt, -pitchLimit, pitchLimit);
            yaw += autoOrbitSpeed * dt;

            float k = pivotSmoothing > 0f ? 1f - Mathf.Exp(-dt / pivotSmoothing) : 1f;
            pivot = Vector3.Lerp(pivot, FocusPoint(), k);
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * orbitDistance, rotation);
            velocity = Vector3.zero;
        }

        void EnterOrbit()
        {
            Mode = CameraMode.Orbit;
            transitioning = false;
            pivot = FocusPoint();
            Vector3 offset = transform.position - pivot;
            if (offset.sqrMagnitude < 0.01f)
                offset = -transform.forward * orbitDistance;
            orbitDistance = Mathf.Clamp(offset.magnitude, orbitDistanceLimits.x, orbitDistanceLimits.y);
            AnglesFromDirection(-offset, out yaw, out pitch);
            pitch = Mathf.Clamp(pitch, -pitchLimit, pitchLimit);
        }

        /// <summary>Enfoca el agente seleccionado o, si no hay, el centro de la simulación.</summary>
        public void Focus()
        {
            bool agent = selectedTarget != null && selectedTarget.gameObject.activeInHierarchy;
            float distance = agent ? focusDistanceAgent : focusDistanceCenter;
            Vector3 target = FocusPoint();
            if (Mode == CameraMode.Orbit)
            {
                pivot = target;
                orbitDistance = Mathf.Clamp(distance, orbitDistanceLimits.x, orbitDistanceLimits.y);
                return;
            }
            Vector3 dir = target - transform.position;
            if (dir.sqrMagnitude < 0.01f)
                dir = transform.forward;
            dir.Normalize();
            fromPosition = transform.position;
            toPosition = target - dir * distance;
            if (stayBelowSurface)
                toPosition.y = Mathf.Min(toPosition.y, maxHeight);
            fromYaw = yaw;
            fromPitch = pitch;
            AnglesFromDirection(target - toPosition, out toYaw, out toPitch);
            toPitch = Mathf.Clamp(toPitch, -pitchLimit, pitchLimit);
            transitionTime = 0f;
            transitioning = true;
        }

        /// <summary>Vuelve a la posición, orientación, velocidad y modo iniciales.</summary>
        public void ResetView()
        {
            transitioning = false;
            velocity = Vector3.zero;
            moveSpeed = initialSpeed;
            orbitDistance = initialOrbitDistance;
            transform.SetPositionAndRotation(initialPosition, initialRotation);
            ReadAngles(initialRotation);
            Mode = CameraMode.Free;
            if (startMode == CameraMode.Orbit)
                EnterOrbit();
        }
    }
}
