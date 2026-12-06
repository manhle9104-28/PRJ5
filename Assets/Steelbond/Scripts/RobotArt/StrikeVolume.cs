using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Exact geometric strike volume mounted on each boxing glove (centred on the knuckle pad),
    /// each shin/foot, and each knee for centimetre-accurate swept SphereCast hit detection.
    /// Assigned to physics layer "RobotStrike" with a trigger SphereCollider matching the real visual mesh radius.
    /// </summary>
    public class StrikeVolume : MonoBehaviour
    {
        public BodyPartId SourceLimb = BodyPartId.LeftArm;
        public int FighterIndex;
        public float Radius = 0.145f;
        public bool IsKick;
        public bool IsKnee;
        public bool IsLeftSide = true;
        public Vector3 LocalCenter = Vector3.zero;
        public RobotRigRefs OwnerRig;
        public SphereCollider VolumeCollider;

        public Vector3 WorldCenter => transform.TransformPoint(LocalCenter);

        public float WorldRadius
        {
            get
            {
                Vector3 s = transform.lossyScale;
                float maxScale = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                return Radius * (maxScale > 1e-4f ? maxScale : 1f);
            }
        }

        public void Configure(
            RobotRigRefs ownerRig,
            BodyPartId sourceLimb,
            int fighterIndex,
            float radius,
            bool isKick,
            bool isLeftSide,
            Vector3 localCenter = default,
            bool isKnee = false)
        {
            OwnerRig = ownerRig;
            SourceLimb = sourceLimb;
            FighterIndex = fighterIndex;
            Radius = Mathf.Max(0.02f, radius);
            IsKick = isKick;
            IsLeftSide = isLeftSide;
            LocalCenter = localCenter;
            IsKnee = isKnee;

            if (VolumeCollider == null)
                VolumeCollider = GetComponent<SphereCollider>();
            if (VolumeCollider == null)
                VolumeCollider = gameObject.AddComponent<SphereCollider>();

            VolumeCollider.isTrigger = true;
            VolumeCollider.center = LocalCenter;
            VolumeCollider.radius = Radius;

            int strikeLayer = LayerMask.NameToLayer("RobotStrike");
            if (strikeLayer >= 0)
                gameObject.layer = strikeLayer;
        }
    }
}
