using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Cardumen.Preview
{
    // Small direct-scan harness for the comparison scene. Production queries and
    // integration belong to the shared simulation.
    internal sealed class SardineTrial
    {
        private static readonly Vector3 HalfExtents = new Vector3(18f, 10f, 15f);
        private const float BoundaryMargin = 4f;
        private const float CruiseSpeed = 3.8f;
        private const float TurnRadiansPerSecond = 2.7f;
        private readonly Random random;
        private readonly PreyAgent[] agents;
        private readonly List<PreySample> neighbors;
        private readonly PreySteeringSettings steering;
        private readonly bool socialRules;
        private PreySample[] current;
        private PreySample[] next;
        private float simulationTime;

        public SardineTrial(int count, int seed, PreySteeringSettings steering, bool socialRules)
        {
            this.steering = steering;
            this.socialRules = socialRules;
            random = new Random(seed);
            agents = new PreyAgent[count];
            neighbors = new List<PreySample>(count - 1);
            current = new PreySample[count];
            next = new PreySample[count];

            for (int i = 0; i < count; i++)
            {
                agents[i] = new PreyAgent();
                Vector3 position = Vector3.Scale(RandomOffset(), HalfExtents - Vector3.one * BoundaryMargin);
                Vector3 forward = RandomOffset().normalized;
                current[i] = new PreySample(i, position, forward == Vector3.zero ? Vector3.forward : forward);
            }
        }

        public PreySample GetSample(int index) => current[index];

        public void Step(float deltaTime)
        {
            float queryRadius = Mathf.Max(steering.SeparationRadius, steering.PerceptionRadius);
            float queryRadiusSquared = queryRadius * queryRadius;

            for (int i = 0; i < current.Length; i++)
            {
                PreySample self = current[i];
                neighbors.Clear();
                for (int j = 0; j < current.Length; j++)
                {
                    if (i != j && (current[j].Position - self.Position).sqrMagnitude <= queryRadiusSquared)
                        neighbors.Add(current[j]);
                }

                Vector3 exploration = self.Forward + RandomOffset() * 0.65f;
                Vector3 desired = agents[i].Decide(self, neighbors, exploration, steering, socialRules, simulationTime);
                desired += Containment(self.Position) * 2f;
                Vector3 forward = desired.sqrMagnitude > 0.000001f
                    ? Vector3.RotateTowards(self.Forward, desired.normalized, TurnRadiansPerSecond * deltaTime, 0f)
                    : self.Forward;
                next[i] = new PreySample(i, self.Position + forward * (CruiseSpeed * deltaTime), forward);
            }

            (current, next) = (next, current);
            simulationTime += deltaTime;
        }

        private static Vector3 Containment(Vector3 position)
        {
            return new Vector3(
                InwardForce(position.x, HalfExtents.x),
                InwardForce(position.y, HalfExtents.y),
                InwardForce(position.z, HalfExtents.z));
        }

        private static float InwardForce(float coordinate, float limit)
        {
            float intrusion = Mathf.Max(0f, Mathf.Abs(coordinate) - (limit - BoundaryMargin));
            return -Mathf.Sign(coordinate) * intrusion / BoundaryMargin;
        }

        private Vector3 RandomOffset()
        {
            return new Vector3(
                (float)(2 * random.NextDouble() - 1),
                (float)(2 * random.NextDouble() - 1),
                (float)(2 * random.NextDouble() - 1));
        }
    }
}
