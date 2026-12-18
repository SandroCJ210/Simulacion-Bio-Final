using System.Collections.Generic;
using Cardumen.Preview;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cardumen.View
{
    /// <summary>
    /// Capa visual independiente del motor: refleja SimulationWorld con los modelos de sardina y
    /// marlín. Lee posición, dirección, rapidez, estado y eventos (Attack, Captured) del motor y nunca
    /// escribe en él, de modo que Q-Learning, capturas, sensores y métricas no cambian.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class SimulationVisualLayer : MonoBehaviour
    {
        [Header("Fuente y modelos")]
        [SerializeField] PredatorPreyPreview simulation;
        [SerializeField] SardineSwimAnimator sardinePrefab;
        [SerializeField] MarlinAnimatorView marlinPrefab;
        [SerializeField] FreeFlyCamera cameraRig;
        [Tooltip("Particle System compartido (espacio mundo) para el destello de escamas al capturar.")]
        [SerializeField] ParticleSystem captureBurst;
        [Min(0)] public int captureBurstCount = 28;

        [Header("Movimiento visual")]
        [Tooltip("Suavizado de posición (s): elimina los saltos de los ticks fijos de 0.02 s.")]
        [Min(0f)] public float positionSmoothing = 0.04f;
        [Min(0f)] public float rotationSmoothing = 0.08f;
        [Tooltip("Distancia a partir de la cual se teletransporta (reinicio de episodio).")]
        [Min(0.1f)] public float snapDistance = 4f;
        [Tooltip("Alabeo (grados) por cada grado/segundo de giro horizontal.")]
        [Min(0f)] public float bankPerTurnRate = 0.12f;
        [Range(0f, 80f)] public float maxBank = 30f;

        [Header("Selección")]
        [Min(1f)] public float pickRadiusPixels = 32f;
        public bool showSelectionInfo = true;
        [SerializeField] InputAction selectAction = new InputAction("Select", InputActionType.Button, "<Mouse>/leftButton");
        [SerializeField] InputAction clearSelectionAction = new InputAction("ClearSelection", InputActionType.Button, "<Keyboard>/escape");

        sealed class Agent
        {
            public Transform Transform;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 LastForward;
            public float Bank;
            public bool Initialized;
        }

        SimulationWorld world;
        Agent[] prey = System.Array.Empty<Agent>();
        Agent[] predators = System.Array.Empty<Agent>();
        SardineSwimAnimator[] preyViews = System.Array.Empty<SardineSwimAnimator>();
        MarlinAnimatorView[] predatorViews = System.Array.Empty<MarlinAnimatorView>();
        readonly Queue<CaptureEvent> captures = new Queue<CaptureEvent>();
        readonly Queue<Vector3> capturePositions = new Queue<Vector3>();
        readonly Queue<int> attacks = new Queue<int>();
        int lastEpisode = -1;
        Camera pickCamera;
        GUIStyle infoStyle;
        int selectedPrey = -1, selectedPredator = -1;

        public SimulationWorld World => world;

        void OnEnable()
        {
            selectAction.Enable();
            clearSelectionAction.Enable();
        }

        void OnDisable()
        {
            selectAction.Disable();
            clearSelectionAction.Disable();
        }

        void OnDestroy() => Unbind();

        /// <summary>Vincula la capa a un mundo y crea las instancias. Normalmente se llama solo.</summary>
        public void Bind(SimulationWorld source)
        {
            Unbind();
            world = source;
            if (world == null)
                return;
            world.Attack += OnAttack;
            world.Captured += OnCaptured;

            preyViews = new SardineSwimAnimator[world.PreyCount];
            prey = new Agent[world.PreyCount];
            for (int i = 0; i < prey.Length; i++)
            {
                preyViews[i] = Instantiate(sardinePrefab, transform);
                preyViews[i].name = $"Sardina {i}";
                prey[i] = new Agent { Transform = preyViews[i].transform };
            }
            predatorViews = new MarlinAnimatorView[world.PredatorCount];
            predators = new Agent[world.PredatorCount];
            for (int j = 0; j < predators.Length; j++)
            {
                predatorViews[j] = Instantiate(marlinPrefab, transform);
                predatorViews[j].name = $"Marlín {j}";
                predators[j] = new Agent { Transform = predatorViews[j].transform };
            }
            lastEpisode = world.Episode;
            Sync(0f, true);
        }

        void Unbind()
        {
            if (world != null)
            {
                world.Attack -= OnAttack;
                world.Captured -= OnCaptured;
            }
            world = null;
            foreach (var v in preyViews)
                if (v != null) DestroyView(v.gameObject);
            foreach (var v in predatorViews)
                if (v != null) DestroyView(v.gameObject);
            preyViews = System.Array.Empty<SardineSwimAnimator>();
            predatorViews = System.Array.Empty<MarlinAnimatorView>();
            prey = predators = System.Array.Empty<Agent>();
        }

        static void DestroyView(GameObject go)
        {
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        // Los eventos llegan dentro de SimulationWorld.Step(); sólo se encolan.
        void OnAttack(AttackEvent e)
        {
            if (e.Outcome == AttackOutcome.Started)
                attacks.Enqueue(e.PredatorId - world.PreyCount);
        }

        void OnCaptured(CaptureEvent e)
        {
            captures.Enqueue(e);
            capturePositions.Enqueue(world.PreyBodies[e.PreyId].Position);
        }

        void LateUpdate()
        {
            if (world == null)
            {
                if (simulation != null && simulation.World != null)
                    Bind(simulation.World);
                if (world == null)
                    return;
            }
            bool episodeChanged = world.Episode != lastEpisode;
            lastEpisode = world.Episode;
            Sync(Time.deltaTime, episodeChanged);
            ProcessEvents();
            HandleSelection();
        }

        /// <summary>Actualiza las instancias a partir del estado actual del mundo.</summary>
        public void Sync(float dt, bool snap)
        {
            Transform origin = simulation != null ? simulation.transform : null;
            SimulationConfig cfg = world.Config;
            float preyCruise = Mathf.Max(0.01f, cfg.PreyLocomotion.CruiseSpeed);
            float predatorCruise = Mathf.Max(0.01f, cfg.PredatorLocomotion.CruiseSpeed);

            for (int i = 0; i < prey.Length; i++)
            {
                bool alive = world.IsPreyAlive(i);
                GameObject go = preyViews[i].gameObject;
                if (go.activeSelf != alive)
                {
                    go.SetActive(alive);
                    prey[i].Initialized = false;
                }
                if (!alive)
                    continue;
                AgentBody body = world.PreyBodies[i];
                Pose(prey[i], body, origin, dt, snap);
                preyViews[i].SetFromSimulation(world.GetPrey(i).State, body.Speed / preyCruise);
            }
            for (int j = 0; j < predators.Length; j++)
            {
                AgentBody body = world.PredatorBodies[j];
                Pose(predators[j], body, origin, dt, snap);
                predatorViews[j].SetFromSimulation(world.GetPredator(j).State, body.Speed / predatorCruise);
            }
        }

        void Pose(Agent a, AgentBody body, Transform origin, float dt, bool snap)
        {
            Vector3 pos = origin != null ? origin.TransformPoint(body.Position) : body.Position;
            Vector3 fwd = body.Forward.sqrMagnitude > 1e-6f ? body.Forward.normalized : Vector3.forward;
            if (origin != null)
                fwd = origin.TransformDirection(fwd);

            if (!a.Initialized || snap || (pos - a.Position).sqrMagnitude > snapDistance * snapDistance)
            {
                a.Position = pos;
                a.LastForward = fwd;
                a.Bank = 0f;
                a.Rotation = Quaternion.LookRotation(fwd, Vector3.up);
                a.Initialized = true;
            }
            else if (dt > 0f)
            {
                float kp = positionSmoothing > 0f ? 1f - Mathf.Exp(-dt / positionSmoothing) : 1f;
                float kr = rotationSmoothing > 0f ? 1f - Mathf.Exp(-dt / rotationSmoothing) : 1f;
                a.Position = Vector3.Lerp(a.Position, pos, kp);

                // Alabeo hacia el interior de la curva, proporcional a la velocidad de giro.
                Vector3 h0 = Vector3.ProjectOnPlane(a.LastForward, Vector3.up);
                Vector3 h1 = Vector3.ProjectOnPlane(fwd, Vector3.up);
                float turnRate = h0.sqrMagnitude > 1e-6f && h1.sqrMagnitude > 1e-6f
                    ? Vector3.SignedAngle(h0, h1, Vector3.up) / dt : 0f;
                float targetBank = Mathf.Clamp(-turnRate * bankPerTurnRate, -maxBank, maxBank);
                a.Bank = Mathf.Lerp(a.Bank, targetBank, kr);
                a.LastForward = fwd;

                Quaternion look = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, a.Bank);
                a.Rotation = Quaternion.Slerp(a.Rotation, look, kr);
            }
            a.Transform.SetPositionAndRotation(a.Position, a.Rotation);
        }

        void ProcessEvents()
        {
            while (attacks.Count > 0)
            {
                int j = attacks.Dequeue();
                if (j >= 0 && j < predatorViews.Length)
                    predatorViews[j].PlayAttack();
            }
            Transform origin = simulation != null ? simulation.transform : null;
            while (captures.Count > 0)
            {
                CaptureEvent e = captures.Dequeue();
                Vector3 local = capturePositions.Dequeue();
                int j = e.PredatorId - world.PreyCount;
                if (j >= 0 && j < predatorViews.Length)
                    predatorViews[j].PlayBite();
                if (captureBurst != null && captureBurstCount > 0)
                {
                    var p = new ParticleSystem.EmitParams
                    {
                        position = origin != null ? origin.TransformPoint(local) : local,
                        applyShapeToPosition = true
                    };
                    captureBurst.Emit(p, captureBurstCount);
                }
                if (e.PreyId == selectedPrey)
                    ClearSelection();
            }
        }

        void HandleSelection()
        {
            if (clearSelectionAction.WasPressedThisFrame())
                ClearSelection();
            if (!selectAction.WasPressedThisFrame() || Mouse.current == null)
                return;
            pickCamera = cameraRig != null ? cameraRig.GetComponent<Camera>() : Camera.main;
            if (pickCamera == null)
                return;
            Vector2 mouse = Mouse.current.position.ReadValue();
            float best = pickRadiusPixels * pickRadiusPixels;
            int bestPrey = -1, bestPredator = -1;
            for (int i = 0; i < prey.Length; i++)
            {
                if (!preyViews[i].gameObject.activeSelf)
                    continue;
                float d = ScreenDistanceSq(prey[i].Position, mouse);
                if (d < best) { best = d; bestPrey = i; bestPredator = -1; }
            }
            for (int j = 0; j < predators.Length; j++)
            {
                // Los marlines son más grandes: se eligen con un radio el doble de amplio.
                float d = ScreenDistanceSq(predators[j].Position, mouse) * 0.25f;
                if (d < best) { best = d; bestPredator = j; bestPrey = -1; }
            }
            if (bestPrey < 0 && bestPredator < 0)
                return;
            selectedPrey = bestPrey;
            selectedPredator = bestPredator;
            if (cameraRig != null)
                cameraRig.selectedTarget = bestPrey >= 0 ? prey[bestPrey].Transform : predators[bestPredator].Transform;
        }

        float ScreenDistanceSq(Vector3 worldPos, Vector2 mouse)
        {
            Vector3 s = pickCamera.WorldToScreenPoint(worldPos);
            if (s.z <= 0f)
                return float.MaxValue;
            return ((Vector2)s - mouse).sqrMagnitude;
        }

        void ClearSelection()
        {
            selectedPrey = selectedPredator = -1;
            if (cameraRig != null)
                cameraRig.selectedTarget = null;
        }

        void OnGUI()
        {
            if (!showSelectionInfo || world == null || (selectedPrey < 0 && selectedPredator < 0))
                return;
            infoStyle ??= new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.UpperLeft, wordWrap = false };
            string text;
            if (selectedPrey >= 0)
            {
                AgentBody b = world.PreyBodies[selectedPrey];
                text = $"Sardina {selectedPrey}\nEstado: {world.GetPrey(selectedPrey).State}\n" +
                       $"Rapidez: {b.Speed:F2} u/s\nEnergía: {b.Energy:P0}";
            }
            else
            {
                AgentBody b = world.PredatorBodies[selectedPredator];
                text = $"Marlín {selectedPredator}\nEstado: {world.GetPredator(selectedPredator).State}\n" +
                       $"Rapidez: {b.Speed:F2} u/s\nEnergía: {b.Energy:P0}";
            }
            text += "\nF: enfocar · Esc: soltar";
            GUI.Box(new Rect(12f, Screen.height - 128f, 230f, 116f), text, infoStyle);
        }
    }
}
