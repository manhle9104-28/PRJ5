using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Placed on every tight per-limb collider (layer "RobotHitbox") of a STEELBOND robot so
    /// centimetre-accurate swept SphereCasts and Collider.ClosestPoint queries return exact contact points.
    /// </summary>
    public class BodyPartHitbox : MonoBehaviour
    {
        public BodyPartId Part = BodyPartId.TorsoCore;
        public int FighterIndex;
        public RobotRigRefs OwnerRig;
        public bool IsArmorHitZone = true;
        public bool IsGuardSurface;
        public float DamageMultiplier = 1f;
        public Collider HitCollider;

        public void Configure(
            RobotRigRefs ownerRig,
            BodyPartId part,
            int fighterIndex,
            float damageMultiplier = 1f,
            bool isArmorHitZone = true,
            bool isGuardSurface = false)
        {
            OwnerRig = ownerRig;
            Part = part;
            FighterIndex = fighterIndex;
            DamageMultiplier = damageMultiplier;
            IsArmorHitZone = isArmorHitZone;
            IsGuardSurface = isGuardSurface;

            if (HitCollider == null)
                HitCollider = GetComponent<Collider>();

            int hitboxLayer = LayerMask.NameToLayer("RobotHitbox");
            if (hitboxLayer >= 0)
                gameObject.layer = hitboxLayer;
        }
    }
}
