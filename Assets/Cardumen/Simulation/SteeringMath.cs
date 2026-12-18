using UnityEngine;

namespace Cardumen
{
    // Managed vector helpers. Unity's Vector3.RotateTowards is a native call, so the
    // simulation uses this version to stay runnable outside the editor in checks.
    public static class SteeringMath
    {
        public static Vector3 RotateTowards(Vector3 current, Vector3 target, float maxRadians)
        {
            float dot = Mathf.Clamp(Vector3.Dot(current, target), -1f, 1f);
            if (Mathf.Acos(dot) <= maxRadians)
                return target;

            Vector3 axis = Vector3.Cross(current, target);
            if (axis.sqrMagnitude < 1e-10f)
            {
                axis = Vector3.Cross(current, Vector3.up);
                if (axis.sqrMagnitude < 1e-10f)
                    axis = Vector3.Cross(current, Vector3.right);
            }

            axis.Normalize();
            // Rodrigues rotation; the axis is perpendicular to current.
            return (current * Mathf.Cos(maxRadians) + Vector3.Cross(axis, current) * Mathf.Sin(maxRadians)).normalized;
        }

        // Soft inward push that grows linearly inside the margin of each face.
        public static Vector3 Containment(Vector3 position, Vector3 halfExtents, float margin)
        {
            return new Vector3(
                Inward(position.x, halfExtents.x, margin),
                Inward(position.y, halfExtents.y, margin),
                Inward(position.z, halfExtents.z, margin));
        }

        public static Vector3 ClampToVolume(Vector3 position, Vector3 halfExtents)
        {
            return new Vector3(
                Mathf.Clamp(position.x, -halfExtents.x, halfExtents.x),
                Mathf.Clamp(position.y, -halfExtents.y, halfExtents.y),
                Mathf.Clamp(position.z, -halfExtents.z, halfExtents.z));
        }

        public static bool InFieldOfView(Vector3 origin, Vector3 forward, Vector3 point, float cosHalfAngle)
        {
            Vector3 offset = point - origin;
            float distance = offset.magnitude;
            return distance < 1e-5f || Vector3.Dot(forward, offset) >= cosHalfAngle * distance;
        }

        // Closest distance during a tick for two points moving linearly from a0->a1
        // and b0->b1, so a fast lunge cannot skip over the capture radius.
        public static float ClosestApproach(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            Vector3 start = b0 - a0;
            Vector3 delta = (b1 - a1) - start;
            float lengthSquared = delta.sqrMagnitude;
            float t = lengthSquared > 1e-10f ? Mathf.Clamp01(-Vector3.Dot(start, delta) / lengthSquared) : 0f;
            return (start + delta * t).magnitude;
        }

        private static float Inward(float coordinate, float limit, float margin)
        {
            float intrusion = Mathf.Max(0f, Mathf.Abs(coordinate) - (limit - margin));
            return -Mathf.Sign(coordinate) * intrusion / margin;
        }
    }
}
