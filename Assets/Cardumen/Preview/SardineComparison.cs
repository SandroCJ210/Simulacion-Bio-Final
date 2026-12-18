using UnityEngine;

namespace Cardumen.Preview
{
    public sealed class SardineComparison : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private int seed = 1729;
        [SerializeField, Range(1, 30)] private int sardineCount = 24;
        [SerializeField] private PreySteeringSettings steering = new PreySteeringSettings();

        private SardineTrial independent;
        private SardineTrial social;
        private Transform[] independentViews;
        private Transform[] socialViews;
        private GUIStyle headingStyle;

        private const float PopulationOffset = 23f;

        private void Start()
        {
            int count = Mathf.Clamp(sardineCount, 1, 30);
            independent = new SardineTrial(count, seed, steering, false);
            social = new SardineTrial(count, seed, steering, true);
            independentViews = CreateViews("Sardinas independientes", count, -PopulationOffset);
            socialViews = CreateViews("Sardinas con reglas sociales", count, PopulationOffset);
            ApplyViews(independent, independentViews);
            ApplyViews(social, socialViews);
        }

        private Transform[] CreateViews(string groupName, int count, float offset)
        {
            var group = new GameObject(groupName).transform;
            group.SetParent(transform, false);
            group.localPosition = Vector3.right * offset;

            var views = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                GameObject fish = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fish.name = $"Sardina {i + 1}";
                Collider collider = fish.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                views[i] = fish.transform;
                views[i].SetParent(group, false);
                views[i].localScale = new Vector3(0.42f, 0.5f, 1.35f);
            }
            return views;
        }

        private void FixedUpdate()
        {
            independent.Step(Time.fixedDeltaTime);
            social.Step(Time.fixedDeltaTime);
        }

        private void LateUpdate()
        {
            // Keep both volumes visible when the Game view changes aspect ratio.
            viewCamera.orthographicSize = Mathf.Max(23f, 45f / viewCamera.aspect);
            ApplyViews(independent, independentViews);
            ApplyViews(social, socialViews);
        }

        private static void ApplyViews(SardineTrial trial, Transform[] views)
        {
            for (int i = 0; i < views.Length; i++)
            {
                PreySample sample = trial.GetSample(i);
                views[i].SetLocalPositionAndRotation(sample.Position, Quaternion.LookRotation(sample.Forward));
            }
        }

        private void OnGUI()
        {
            headingStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15
            };
            float halfWidth = Screen.width * 0.5f;
            GUI.Label(new Rect(0f, 8f, halfWidth, 26f), "Sardinas independientes", headingStyle);
            GUI.Label(new Rect(halfWidth, 8f, halfWidth, 26f), "Sardinas con reglas sociales", headingStyle);
        }
    }
}
