using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Analytic capsule volume hugging the torso, abdomen, pelvis, head, and neck
    /// for arm-body self-collision push-out / spring-damper bounce and clinch separation.
    /// Zero-GC geometric math driven live by PointA and PointB transforms.
    /// </summary>
    public class SelfCollisionCapsule : MonoBehaviour
    {
        public Transform PointA;
        public Transform PointB;
        public float Radius = 0.14f;
        public BodyPartId Part = BodyPartId.TorsoCore;
        public RobotRigRefs OwnerRig;
        public int FighterIndex;

        public Vector3 WorldPointA => PointA != null ? PointA.position : transform.position;
        public Vector3 WorldPointB => PointB != null ? PointB.position : transform.position;

        public void Configure(
            RobotRigRefs ownerRig,
            BodyPartId part,
            int fighterIndex,
            Transform pointA,
            Transform pointB,
            float radius)
        {
            OwnerRig = ownerRig;
            Part = part;
            FighterIndex = fighterIndex;
            PointA = pointA;
            PointB = pointB;
            Radius = Mathf.Max(0.02f, radius);
        }

        /// <summary>
        /// Returns the closest point on the capsule's interior axis segment [PointA, PointB] in world space.
        /// </summary>
        public Vector3 ClosestPoint(Vector3 worldPoint)
        {
            Vector3 a = WorldPointA;
            Vector3 b = WorldPointB;
            Vector3 ab = b - a;
            float abSqr = ab.sqrMagnitude;
            if (abSqr < 1e-8f)
                return a;

            float t = Mathf.Clamp01(Vector3.Dot(worldPoint - a, ab) / abSqr);
            return a + ab * t;
        }

        /// <summary>
        /// Computes penetration depth (> 0 if intersecting) between a world-space sphere and this capsule.
        /// When penetrating, pushOutWorld is the exact minimum translation vector pushing the sphere outside the capsule surface.
        /// </summary>
        public float Penetration(Vector3 sphereCenter, float sphereRadius, out Vector3 pushOutWorld)
        {
            Vector3 closest = ClosestPoint(sphereCenter);
            Vector3 delta = sphereCenter - closest;
            float dist = delta.magnitude;
            float minDist = Radius + Mathf.Max(0f, sphereRadius);

            if (dist >= minDist)
            {
                pushOutWorld = Vector3.zero;
                return 0f;
            }

            float depth = minDist - dist;
            Vector3 normal;
            if (dist > 1e-5f)
            {
                normal = delta / dist;
            }
            else
            {
                // Degenerate exact-center overlap fallback: push forward in owner root frame
                normal = (OwnerRig != null && OwnerRig.Root != null)
                    ? OwnerRig.Root.forward
                    : transform.forward;
                if (normal.sqrMagnitude < 1e-6f) normal = Vector3.forward;
                normal.Normalize();
            }

            pushOutWorld = normal * depth;
            return depth;
        }
    }
}
