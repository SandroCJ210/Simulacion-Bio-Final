using System.IO;
using UnityEngine;

namespace Cardumen.Preview
{
    // View only: advances SimulationWorld in fixed ticks and mirrors its state with
    // primitives. No simulation rule lives here.
    public sealed class PredatorPreyPreview : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private SimulationConfig config = new SimulationConfig();
        [SerializeField, Range(0f, 8f)] private float speedMultiplier = 1f;
        [SerializeField] private bool autoRestart = true;
        [SerializeField] private bool orbitCamera = true;
        [SerializeField] private RunMode runMode = RunMode.Train;
        [SerializeField] private string checkpointFileName = "";
        [SerializeField] private TextAsset evaluationCheckpoint;
        // Off when a separate visual layer (models, animation) mirrors the world instead.
        [SerializeField] private bool drawPrimitiveAgents = true;
        [SerializeField] private bool showHud = true;

        private SimulationWorld world;
        private Transform[] preyViews;
        private Renderer[] preyRenderers;
        private Transform[] predatorViews;
        private Renderer[] predatorRenderers;
        private float accumulator;
        private float orbitAngle;
        private GUIStyle labelStyle;

        // Read-only access for view layers; null until Start has created the world.
        public SimulationWorld World => world;
        public SimulationConfig Config => config;
        public bool ShowHud
        {
            get => showHud;
            set => showHud = value;
        }

        private static readonly Color[] PreyColors =
        {
            new Color(0.75f, 0.82f, 0.9f),  // Exploring
            new Color(0.3f, 0.85f, 0.95f),  // Schooling
            new Color(1f, 0.85f, 0.2f),     // Evading
            new Color(1f, 0.5f, 0.2f)       // Recovering
        };

        private static readonly Color[] PredatorColors =
        {
            new Color(0.45f, 0.4f, 0.95f),  // Exploring
            new Color(0.95f, 0.3f, 0.85f),  // Chasing
            new Color(1f, 0.15f, 0.15f),    // Attacking
            new Color(0.35f, 0.35f, 0.4f)   // Recovering
        };

        private void Start()
        {
            world = new SimulationWorld(config);
            int episode = 0;
            int seed = config.Seed;
            if (config.UsesLearning)
            {
                try
                {
                    string path = string.IsNullOrWhiteSpace(checkpointFileName) ? null :
                        Path.Combine(Application.persistentDataPath, checkpointFileName);
                    if (runMode == RunMode.Evaluate && evaluationCheckpoint != null)
                    {
                        QLearningCheckpoint.Load(world, evaluationCheckpoint.bytes);
                    }
                    else if (path != null && File.Exists(path))
                    {
                        var saved = QLearningCheckpoint.Load(world, path);
                        if (runMode == RunMode.Train)
                        {
                            episode = saved.Episode + 1;
                            seed = saved.Seed + 1;
                        }
                    }
                    else if (runMode == RunMode.Evaluate)
                        throw new FileNotFoundException("Select an existing Q-Learning checkpoint for evaluation.", path);

                    if (path != null && runMode == RunMode.Train)
                        world.EpisodeEnded += _ => SaveCheckpoint(path);
                }
                catch (System.Exception error)
                {
                    Debug.LogError(error.Message, this);
                    enabled = false;
                    return;
                }
            }
            world.ResetEpisode(episode, seed, runMode);

            int primitivePrey = drawPrimitiveAgents ? world.PreyCount : 0;
            int primitivePredators = drawPrimitiveAgents ? world.PredatorCount : 0;
            preyViews = new Transform[primitivePrey];
            preyRenderers = new Renderer[primitivePrey];
            for (int i = 0; i < preyViews.Length; i++)
                preyViews[i] = CreateView(PrimitiveType.Sphere, $"Sardina {i}", new Vector3(0.42f, 0.5f, 1.35f), out preyRenderers[i]);

            predatorViews = new Transform[primitivePredators];
            predatorRenderers = new Renderer[primitivePredators];
            for (int j = 0; j < predatorViews.Length; j++)
                predatorViews[j] = CreateView(PrimitiveType.Cube, $"Marlin {j}", new Vector3(0.9f, 1.1f, 4f), out predatorRenderers[j]);

            if (viewCamera != null)
            {
                viewCamera.orthographic = false;
                viewCamera.fieldOfView = 55f;
            }
            ApplyViews();
        }

        private void SaveCheckpoint(string path)
        {
            try
            {
                QLearningCheckpoint.Save(world, path);
            }
            catch (System.Exception error)
            {
                Debug.LogError($"Checkpoint save failed: {error.Message}", this);
                enabled = false;
            }
        }

        private Transform CreateView(PrimitiveType type, string viewName, Vector3 scale, out Renderer viewRenderer)
        {
            GameObject view = GameObject.CreatePrimitive(type);
            view.name = viewName;
            Destroy(view.GetComponent<Collider>());
            view.transform.SetParent(transform, false);
            view.transform.localScale = scale;
            viewRenderer = view.GetComponent<Renderer>();
            return view.transform;
        }

        private void Update()
        {
            // Fixed simulation ticks, decoupled from the frame rate; capped to avoid a spiral.
            accumulator += Time.deltaTime * speedMultiplier;
            int steps = 0;
            while (accumulator >= config.TimeStep && steps < 40)
            {
                accumulator -= config.TimeStep;
                steps++;
                if (world.IsEpisodeOver)
                {
                    if (!autoRestart)
                        break;
                    world.ResetEpisode(world.Episode + 1, world.Seed + 1, runMode);
                }
                world.Step();
                if (!enabled)
                    break;
            }
            if (steps == 40)
                accumulator = 0f;
        }

        private void LateUpdate()
        {
            ApplyViews();
            if (viewCamera == null)
                return;

            if (orbitCamera)
                orbitAngle += Time.deltaTime * 6f;
            float distance = config.HalfExtents.magnitude * 1.9f;
            Quaternion orbit = Quaternion.Euler(18f, orbitAngle, 0f);
            viewCamera.transform.SetPositionAndRotation(transform.position + orbit * new Vector3(0f, 0f, -distance), orbit);
        }

        private void ApplyViews()
        {
            for (int i = 0; i < preyViews.Length; i++)
            {
                bool alive = world.IsPreyAlive(i);
                if (preyViews[i].gameObject.activeSelf != alive)
                    preyViews[i].gameObject.SetActive(alive);
                if (!alive)
                    continue;

                AgentBody body = world.PreyBodies[i];
                preyViews[i].SetLocalPositionAndRotation(body.Position, Quaternion.LookRotation(body.Forward));
                preyRenderers[i].material.color = PreyColors[(int)world.GetPrey(i).State];
            }

            for (int j = 0; j < predatorViews.Length; j++)
            {
                AgentBody body = world.PredatorBodies[j];
                predatorViews[j].SetLocalPositionAndRotation(body.Position, Quaternion.LookRotation(body.Forward));
                predatorRenderers[j].material.color = PredatorColors[(int)world.GetPredator(j).State];
            }
        }

        private void OnGUI()
        {
            if (world == null || !showHud)
                return;

            labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 14 };
            string text =
                $"Episodio {world.Episode}  (semilla {world.Seed})  {config.Scenario} / {world.Mode}\n" +
                $"t = {world.Time:F1} s / {config.MaxEpisodeSeconds:F0} s   tick {world.Tick}\n" +
                $"Sardinas vivas: {world.AlivePreyCount}/{world.PreyCount}   capturas: {world.Captures}   ataques: {world.AttackAttempts}\n";
            if (config.UsesLearning)
            {
                long updates = 0;
                float reward = 0f;
                for (int i = 0; i < world.PreyCount; i++)
                {
                    var controller = (QLearningPreyController)world.GetPrey(i);
                    updates += controller.Updates;
                    reward += controller.EpisodeReward;
                }
                text += $"Actualizaciones Q acumuladas: {updates}   recompensa del episodio: {reward:F2}\n";
            }
            for (int j = 0; j < world.PredatorCount; j++)
                text += $"Marlín {j}: {world.GetPredator(j).State}  energía {world.PredatorBodies[j].Energy:P0}\n";
            if (drawPrimitiveAgents)
                text += "Sardina: gris explora · cian agrupa · amarillo evade · naranja recupera\n" +
                        "Marlín: azul explora · magenta persigue · rojo ataca · gris recupera";
            GUI.Label(new Rect(12f, 10f, 640f, 200f), text, labelStyle);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.7f, 1f, 0.5f);
            Gizmos.DrawWireCube(transform.position, config.HalfExtents * 2f);
        }
    }
}
