using Steelbond.Core;
using UnityEngine;

namespace Steelbond.RobotArt
{
    /// <summary>
    /// Placed on every per-limb collider of a STEELBOND robot so combat raycasts,
    /// swept fist spherecasts, and trigger checks immediately identify the target BodyPartId and FighterIndex.
    /// </summary>
    public class BodyPartHitbox : MonoBehaviour
    {
        public BodyPartId Part = BodyPartId.TorsoCore;
        public int FighterIndex;
        public RobotRigRefs OwnerRig;
        public bool IsArmorHitZone = true;
        public float DamageMultiplier = 1f;

        public void Configure(RobotRigRefs ownerRig, BodyPartId part, int fighterIndex, float damageMultiplier = 1f, bool isArmorHitZone = true)
        {
            OwnerRig = ownerRig;
            Part = part;
            FighterIndex = fighterIndex;
            DamageMultiplier = damageMultiplier;
            IsArmorHitZone = isArmorHitZone;
        }
    }
}
